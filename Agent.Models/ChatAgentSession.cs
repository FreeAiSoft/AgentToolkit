using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Agent.Core.AgentTools;
using Agent.Core.Checkpoints;
using Agent.Core.Context;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Services;

namespace Agent.Models
{
    /// <summary>
    /// UI-free owner of the shared agent chat mechanics: drains the pending queue, converts the
    /// visible transcript to the provider format, runs <see cref="AgentRunner"/>, maps the
    /// streamed segments back to <see cref="ChatMessage"/> entries, and manages cancel/resume,
    /// new chat/open/remove and manual compaction. Host-specific operations are delegated to
    /// <see cref="IChatHostActions"/>; the runner is supplied by <see cref="IAgentRuntimeProvider"/>.
    /// </summary>
    public sealed class ChatAgentSession
    {
        private readonly ChatModel _model;
        private readonly IAgentRuntimeProvider _runtimeProvider;
        private readonly IChatHostActions _hostActions;
        private readonly IAgentLogger _logger;

        private AgentRunner _runner;
        private CancellationTokenSource _cts;
        private AgentResumeSnapshot _resumeSnapshot;
        private AgentMode _resumeMode;
        private bool _isRunning;
        private bool _isDraining;
        private int _runVersion;

        private readonly ICheckpointHostIntegration _checkpointIntegration;
        private readonly Func<bool> _checkpointsEnabled;
        private readonly SynchronizationContext _checkpointSyncContext;
        private readonly SemaphoreSlim _checkpointSaveLock = new SemaphoreSlim(1, 1);
        private CheckpointController _checkpointController;

        /// <summary>Minimum interval between UI text updates while an answer/reasoning streams in.</summary>
        private static readonly TimeSpan ChatStreamSegmentFlushInterval = TimeSpan.FromMilliseconds(100);

        /// <summary>
        /// Creates the UI-free agent chat session. When <paramref name="checkpointIntegration"/>
        /// is supplied, the session snapshots the workspace after every successful mutating tool
        /// and renders a checkpoint indicator; <paramref name="checkpointsEnabled"/> (when supplied)
        /// gates that behavior.
        /// </summary>
        public ChatAgentSession(
            ChatModel model,
            IAgentRuntimeProvider runtimeProvider,
            IChatHostActions hostActions,
            IAgentLogger logger = null,
            ICheckpointHostIntegration checkpointIntegration = null,
            Func<bool> checkpointsEnabled = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _runtimeProvider = runtimeProvider ?? throw new ArgumentNullException(nameof(runtimeProvider));
            _hostActions = hostActions ?? throw new ArgumentNullException(nameof(hostActions));
            _logger = logger ?? NoOpLogger.Instance;
            _checkpointIntegration = checkpointIntegration;
            _checkpointsEnabled = checkpointsEnabled;
            _checkpointSyncContext = SynchronizationContext.Current;
            _runner = _runtimeProvider.CreateRunner();
            AttachRunner();
        }

        /// <summary>True while a single agent turn is executing.</summary>
        public bool IsRunning => _isRunning;

        /// <summary>
        /// Queues a message and starts draining the pending queue when no turn is already running.
        /// A message enqueued while a turn is running is picked up automatically after it finishes.
        /// </summary>
        public Task SendAsync(string text, IReadOnlyList<ChatAttachment> attachments)
        {
            if (string.IsNullOrWhiteSpace(text) && (attachments == null || attachments.Count == 0))
                return Task.CompletedTask;

            _model.Enqueue(text, attachments);

            if (_isDraining)
                return Task.CompletedTask;

            return DrainQueueAsync();
        }

        /// <summary>Cancels the running turn and remembers that it can be resumed (when a breakpoint exists).</summary>
        public void Cancel()
        {
            if (!_isRunning)
                return;

            _model.HasResumableRun = _resumeSnapshot != null;
            _cts?.Cancel();
        }

        /// <summary>Continues the last interrupted turn from the stored resume snapshot.</summary>
        public async Task ResumeAsync()
        {
            if (_isDraining || _isRunning || _resumeSnapshot == null)
                return;

            var snapshot = _resumeSnapshot;
            var mode = _resumeMode;
            _resumeSnapshot = null;
            _model.HasResumableRun = false;

            _isDraining = true;
            try
            {
                await RunResumeAsync(snapshot, mode).ConfigureAwait(false);
                await ProcessQueueAsync().ConfigureAwait(false);
            }
            finally
            {
                _isDraining = false;
            }
        }

        /// <summary>Rebuilds the agent runner from the host runtime provider (e.g. after settings changed).</summary>
        public void RebuildRuntime()
        {
            _runner = _runtimeProvider.CreateRunner();
            AttachRunner();
        }

        /// <summary>Restores a previously saved checkpoint through the toolkit-owned controller (when configured).</summary>
        public async Task RestoreCheckpointAsync(string commitHash, CancellationToken ct = default)
        {
            var controller = _checkpointController;
            if (controller == null)
                return;

            await controller.RestoreCheckpointAsync(commitHash, ct).ConfigureAwait(false);

            PostToCheckpointContext(() =>
            {
                foreach (var message in _model.Messages)
                {
                    if (message != null && message.Kind == ChatMessageKind.Checkpoint && message.Payload is CheckpointPayload payload)
                        payload.HasChanges = !string.Equals(payload.CommitHash, commitHash, StringComparison.Ordinal);
                }
            });
        }

        private void AttachRunner()
        {
            if (_runner == null)
                return;

            _runner.ToolExecuted -= OnToolExecuted;
            _runner.ToolExecuted += OnToolExecuted;
        }

        private void OnToolExecuted(object sender, AgentToolCall call)
        {
            if (call == null || call.Blocked || call.Rejected || !call.Mutates)
                return;

            if (_checkpointIntegration == null)
                return;

            if (_checkpointsEnabled != null && !_checkpointsEnabled())
                return;

            var taskId = _model.ActiveConversationId;
            _ = SaveCheckpointAfterToolAsync(taskId, call.ToolName);
        }

        private async Task SaveCheckpointAfterToolAsync(string taskId, string toolName)
        {
            await _checkpointSaveLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var controller = GetCheckpointController();
                controller.TaskId = taskId;

                var result = await controller.SaveCheckpointAsync("Checkpoint after " + toolName, allowEmpty: false).ConfigureAwait(false);
                if (result == null || result.IsEmpty || string.IsNullOrEmpty(result.CommitHash))
                    return;

                var payload = new CheckpointPayload
                {
                    CommitHash = result.CommitHash,
                    Message = "Checkpoint after " + toolName,
                    TaskId = taskId,
                    WorkspaceDir = _checkpointIntegration.GetSolutionDirectory(),
                    CreatedAtUtc = DateTime.UtcNow,
                    HasChanges = false,
                    HasDiff = false
                };

                PostToCheckpointContext(() => AppendCheckpointMessage(payload));
            }
            catch (Exception ex)
            {
                _logger.Error(ex);
            }
            finally
            {
                _checkpointSaveLock.Release();
            }
        }

        private CheckpointController GetCheckpointController()
        {
            return _checkpointController ?? (_checkpointController = new CheckpointController(_checkpointIntegration));
        }

        private void PostToCheckpointContext(Action action)
        {
            if (_checkpointSyncContext == null)
            {
                action();
                return;
            }

            _checkpointSyncContext.Post(_ => action(), null);
        }

        private void AppendCheckpointMessage(CheckpointPayload payload)
        {
            foreach (var message in _model.Messages)
            {
                if (message != null && message.Kind == ChatMessageKind.Checkpoint && message.Payload is CheckpointPayload existing)
                    existing.HasChanges = true;
            }

            _model.AppendMessage(new ChatMessage
            {
                Kind = ChatMessageKind.Checkpoint,
                Payload = payload
            });
        }

        /// <summary>Scopes the optional per-conversation transcript logger to the active conversation.</summary>
        private void SetTranscriptConversation()
        {
            if (_runtimeProvider is IConversationTranscriptScope scoped)
                scoped.ConversationId = _model.ActiveConversationId;
        }

        /// <summary>Starts a new chat: cancels any running turn, resets the model and checkpoint state.</summary>
        public void StartNewChat()
        {
            Cancel();
            _runVersion++;
            _resumeSnapshot = null;
            _model.HasResumableRun = false;
            _model.StartNewChat();
            _model.StopStatus();
            _hostActions.ResetCheckpointState();
        }

        /// <summary>Opens a saved conversation, cancelling any running turn first.</summary>
        public bool OpenConversation(string id)
        {
            Cancel();

            if (!_model.OpenConversation(id))
                return false;

            _runVersion++;
            _resumeSnapshot = null;
            _model.HasResumableRun = false;
            _model.StopStatus();
            _ = RehydrateAsync(id);
            return true;
        }

        /// <summary>Drops host-side state and the resume snapshot after a conversation was removed.</summary>
        public void OnConversationRemoved()
        {
            Cancel();
            _runVersion++;
            _resumeSnapshot = null;
            _model.HasResumableRun = false;
            _model.StopStatus();
            _hostActions.OnConversationRemoved();
        }

        /// <summary>Runs manual context compaction and applies the condensed transcript to the model.</summary>
        public async Task CompactNowAsync()
        {
            var transcript = BuildTranscript(_model.Messages);
            if (transcript.Count == 0)
                return;

            var condensed = await _runner.CompactAsync(transcript, _runtimeProvider.Budget, CancellationToken.None).ConfigureAwait(false);
            if (condensed == null)
                return;

            _model.ApplyCompactedTranscript(condensed.Select(ToChatMessage));
        }

        private async Task DrainQueueAsync()
        {
            if (_isDraining)
                return;

            _isDraining = true;
            try
            {
                await ProcessQueueAsync().ConfigureAwait(false);
            }
            finally
            {
                _isDraining = false;
            }
        }

        private async Task ProcessQueueAsync()
        {
            while (true)
            {
                var pending = _model.DequeueNext();
                if (pending == null)
                    return;

                await RunTurnAsync(pending).ConfigureAwait(false);
            }
        }

        private Task RunTurnAsync(PendingMessage pending)
        {
            _model.EnsureActiveConversation();

            var history = BuildTranscript(_model.Messages);

            var userMessage = new ChatMessage { Kind = ChatMessageKind.User, Text = pending.Text ?? "" };
            _model.AppendMessage(userMessage);

            var images = BuildImages(pending.Attachments);
            var text = BuildEffectiveText(pending);

            return RunNewTurnAsync(history, text, images, _model.Mode);
        }

        private Task RunNewTurnAsync(IReadOnlyList<ChatMessageData> history, string text, IReadOnlyList<ChatImagePart> images, AgentMode mode)
        {
            return RunStreamedAsync(
                (token, progress, resumeProgress) => _runner.RunAsync(history, text, images, mode, _runtimeProvider.Budget, token, progress, resumeProgress),
                mode);
        }

        private Task RunResumeAsync(AgentResumeSnapshot snapshot, AgentMode mode)
        {
            return RunStreamedAsync(
                (token, progress, resumeProgress) => _runner.ResumeAsync(snapshot, mode, _runtimeProvider.Budget, token, progress, resumeProgress),
                mode);
        }

        private async Task RunStreamedAsync(
            Func<CancellationToken, IProgress<ChatStreamDelta>, IProgress<AgentResumeSnapshot>, Task<AgentRunResult>> invoker,
            AgentMode mode)
        {
            SetTranscriptConversation();
            var version = ++_runVersion;
            var cts = new CancellationTokenSource();
            _cts = cts;
            _isRunning = true;
            _resumeSnapshot = null;
            _resumeMode = mode;
            _model.HasResumableRun = false;
            _model.StartStatus();

            AgentRunResult result = null;
            var assembler = new ChatStreamAssembler();
            var segments = new Dictionary<string, ChatMessage>();
            var contentSegments = 0;
            var finalCardEmitted = false;
            var segmentSink = new ChatStreamSegmentSink(
                e => contentSegments += ApplySegment(e, segments, version, mode),
                ChatStreamSegmentFlushInterval);
            assembler.SegmentChanged += (s, e) => segmentSink.Push(e);

            var progress = new ContextProgress<ChatStreamDelta>(delta =>
            {
                if (version == _runVersion)
                {
                    if (delta.Phase == ChatStreamPhase.ContentDiscard)
                    {
                        DiscardStreamedContent(segments, mode);
                        contentSegments = 0;
                    }

                    else if (delta.Phase == ChatStreamPhase.ContentDemoteToText)
                    {
                        DemoteStreamedContentToText(segments, mode);
                        contentSegments = 0;
                    }

                    assembler.OnDelta(delta);

                    if (delta.Phase == ChatStreamPhase.TurnEnd)
                    {
                        if (!finalCardEmitted && result != null && result.FinalTextReplacesStreamedContent && !string.IsNullOrWhiteSpace(result.FinalText))
                        {
                            ReplaceStreamedContentWithFinal(segments.Values, mode, result.FinalText);
                            finalCardEmitted = true;
                            contentSegments = 0;
                        }
                        if (!finalCardEmitted && result != null && !result.FinalRenderedByStream && !result.FinalTextReplacesStreamedContent && !string.IsNullOrWhiteSpace(result.FinalText))
                        {
                            _model.AppendMessage(new ChatMessage
                            {
                                Kind = KindForMode(mode),
                                Mode = AgentModeNames.ToValue(mode),
                                IsPartial = false,
                                Text = result.FinalText
                            });
                            finalCardEmitted = true;
                        }

                        _logger.Info("[stream] finalText len=" + (result?.FinalText?.Length ?? 0) + " contentSegments=" + contentSegments + " turnEnd messages=" + _model.Messages.Count + " kinds=" + string.Join(",", _model.Messages.Select(m => m.Kind)));
                        segments.Clear();
                        contentSegments = 0;

                    }
                }
            }, _logger);

            var resumeProgress = new ContextProgress<AgentResumeSnapshot>(snapshot =>
            {
                if (version == _runVersion)
                    _resumeSnapshot = snapshot;
            }, _logger);

            try
            {
                result = await invoker(cts.Token, progress, resumeProgress).ConfigureAwait(false);

                if (version == _runVersion)
                {
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.TurnEnd });
                    _resumeSnapshot = null;
                    _model.HasResumableRun = false;
                    _model.StopStatus();
                    _model.NotifyTurnCompleted();

                }
            }
            catch (OperationCanceledException)
            {
                if (version == _runVersion)
                {
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.TurnEnd });
                    _model.HasResumableRun = _resumeSnapshot != null;
                    _model.StopStatus();
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex);
                if (version == _runVersion)
                {
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.TurnEnd });
                    _resumeSnapshot = null;
                    _model.ShowStatusError(ex.Message);
                    _model.HasResumableRun = false;
                }
            }
            finally
            {
                if (ReferenceEquals(_cts, cts))
                    _cts = null;
                cts.Dispose();
                segmentSink.Dispose();
                _isRunning = false;
            }
        }

        /// <summary>
        /// Applies one assembler segment operation to the chat transcript. Returns the net change
        /// to the number of visible final-answer content segments: +1 when a content card is
        /// opened, -1 when an opened content card turns out to be hidden tool-call JSON.
        /// Reasoning segments are not final-answer content and therefore contribute 0.
        /// </summary>
        private int ApplySegment(ChatStreamSegmentEventArgs e, IDictionary<string, ChatMessage> segments, int version, AgentMode mode)
        {
            if (version != _runVersion)
                return 0;

            var segmentId = e.SegmentId ?? "";


            switch (e.Event)
            {
                case ChatStreamSegmentEventKind.Opened:
                {
                    // Each streamed segment (reasoning or final content) is its own chat
                    // message. Keeping them separate means the answer is never folded into
                    // the reasoning block: reasoning renders as a collapsed "Reasoning"
                    // expander, and the answer renders as its own mode-styled card
                    // (ResultAnswerPlan / ResultAnswerAct, or plain AgentText for Help).
                    var isReasoning = e.Kind == ChatStreamSegmentKind.Reasoning;
                    var message = new ChatMessage
                    {
                        Kind = isReasoning ? ChatMessageKind.AgentText : KindForMode(mode),
                        Mode = isReasoning ? "" : AgentModeNames.ToValue(mode),
                        IsThinking = isReasoning,
                        IsPartial = e.Kind == ChatStreamSegmentKind.Content
                    };

                    _model.AppendMessage(message);
                    segments[segmentId] = message;
                    return isReasoning ? 0 : 1;
                }

                case ChatStreamSegmentEventKind.Text:
                {
                    if (segments.TryGetValue(segmentId, out var message))
                    {
                        if (e.Kind == ChatStreamSegmentKind.Reasoning)
                            message.Reasoning = e.Text ?? "";
                        else
                            message.Text = e.Text ?? "";
                    }
                    return 0;
                }

                case ChatStreamSegmentEventKind.Closed:
                {
                    if (segments.TryGetValue(segmentId, out var message))
                    {
                        if (e.Kind == ChatStreamSegmentKind.Reasoning)
                        {
                            message.Reasoning = e.Text ?? "";
                            message.IsThinking = false;
                            _logger.Info("[seg] closed reasoning text='" + Preview(e.Text) + "'");
                            return 0;
                        }

                        if (IsToolCallContent(e.Text))
                        {
                            _model.RemoveMessage(message);
                            segments.Remove(segmentId);
                            _logger.Info("[seg] closed content hidden tool-call json='" + Preview(e.Text) + "'");
                            return -1;
                        }

                        message.Text = NormalizeAnswerText(e.Text);
                        message.IsPartial = false;
                        _logger.Info("[seg] closed content text='" + Preview(message.Text) + "'");
                        return 0;
                    }
                    return 0;
                }
            }

            return 0;
        }

        /// <summary>
        /// Discards streamed final-answer content cards that turned out to be only a preamble and
        /// replaces them with the authoritative final text (e.g. a native response that wrote text
        /// and also called a completesRun tool). Reasoning cards are kept.
        /// </summary>
        private void ReplaceStreamedContentWithFinal(IEnumerable<ChatMessage> segments, AgentMode mode, string finalText)
        {
            var content = segments.Where(m => IsFinalAnswerContent(m, mode)).ToList();
            if (content.Count == 0)
            {
                _model.AppendMessage(new ChatMessage
                {
                    Kind = KindForMode(mode),
                    Mode = AgentModeNames.ToValue(mode),
                    IsPartial = false,
                    Text = finalText
                });
                return;
            }

            foreach (var extra in content.Skip(1))
                _model.RemoveMessage(extra);

            var keep = content[0];
            keep.Text = finalText;
            keep.IsPartial = false;
        }

        /// <summary>
        /// Removes streamed final-answer content cards so a truncated answer can be discarded
        /// before a max-tokens nudge re-requests the full answer. Reasoning cards are kept.
        /// </summary>
        private void DiscardStreamedContent(IDictionary<string, ChatMessage> segments, AgentMode mode)
        {
            var content = segments
                .Where(kv => IsFinalAnswerContent(kv.Value, mode))
                .ToList();

            foreach (var kv in content)
            {
                _model.RemoveMessage(kv.Value);
                segments.Remove(kv.Key);
            }
        }

        /// <summary>
        /// Converts streamed final-answer content cards into plain agent-text cards. Used when a
        /// native response writes text and also requests tool calls: the text is a visible preamble,
        /// not the terminal answer, so it must not be styled as <c>ResultAnswerPlan/Act</c>.
        /// </summary>
        private void DemoteStreamedContentToText(IDictionary<string, ChatMessage> segments, AgentMode mode)
        {
            var content = segments
                .Where(kv => IsFinalAnswerContent(kv.Value, mode))
                .ToList();

            foreach (var kv in content)
            {
                kv.Value.Kind = ChatMessageKind.AgentText;
                kv.Value.Mode = "";
                kv.Value.IsPartial = false;
            }
        }

        private static bool IsFinalAnswerContent(ChatMessage message, AgentMode mode)
        {
            if (message == null)
                return false;

            var kind = KindForMode(mode);
            if (message.Kind != kind)
                return false;

            // In Help mode both reasoning and final content render as AgentText; the final
            // content card carries text, the reasoning card carries Reasoning.
            return kind != ChatMessageKind.AgentText || !string.IsNullOrWhiteSpace(message.Text);
        }

        private static ChatMessageKind KindForMode(AgentMode mode)
        {
            switch (mode)
            {
                case AgentMode.Act:
                    return ChatMessageKind.ResultAnswerAct;
                case AgentMode.Help:
                    return ChatMessageKind.AgentText;
                default:
                    return ChatMessageKind.ResultAnswerPlan;
            }
        }

        /// <summary>
        /// JsonChat providers stream the protocol JSON ({"action":"final",...}) as content. The
        /// runner returns the parsed final text, but the streamed segment is what the UI rendered.
        /// Re-parse on close so a final answer shows the user-facing text, not the protocol payload.
        /// Plain text (no JSON) is returned unchanged.
        /// </summary>
        private static string NormalizeAnswerText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return text ?? "";

            var parsed = AgentResponseParser.Parse(text);
            return parsed.IsFinal && !string.IsNullOrEmpty(parsed.Text) ? parsed.Text : text;
        }

        /// <summary>
        /// True when a streamed content segment is an intermediate protocol payload (a JSON or
        /// DSML <c>tool_call</c>) rather than a user-facing answer. Such cards are rendered from
        /// the tool lifecycle bus instead, so the raw protocol JSON must not stay in the transcript.
        /// </summary>
        private static bool IsToolCallContent(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            return !AgentResponseParser.Parse(text).IsFinal;
        }


        private static string Preview(string text, int max = 200)
        {
            if (string.IsNullOrEmpty(text))
                return "<empty>";

            var single = text.Replace("\r", "\\r").Replace("\n", "\\n");
            return single.Length <= max ? single : single.Substring(0, max) + "…";
        }

        private static List<ChatMessageData> BuildTranscript(IEnumerable<ChatMessage> messages)
        {
            var transcript = new List<ChatMessageData>();
            if (messages == null)
                return transcript;

            foreach (var message in messages)
            {
                if (message == null)
                    continue;

                var role = GetRole(message.Kind);
                if (role == null)
                    continue;

                transcript.Add(new ChatMessageData
                {
                    Role = role,
                    Content = message.Text ?? ""
                });
            }

            return transcript;
        }

        private static string GetRole(ChatMessageKind kind)
        {
            switch (kind)
            {
                case ChatMessageKind.User:
                    return "user";
                case ChatMessageKind.AgentText:
                case ChatMessageKind.ResultAnswerPlan:
                case ChatMessageKind.ResultAnswerAct:
                    return "assistant";
                default:
                    return null;
            }
        }

        private static string BuildEffectiveText(PendingMessage pending)
        {
            if (pending == null)
                return "";

            var text = pending.Text ?? "";
            var attachments = pending.Attachments;
            if (attachments == null || attachments.Count == 0)
                return text;

            var parts = attachments
                .Where(a => a != null && !a.IsImage && !string.IsNullOrWhiteSpace(a.TextContent))
                .Select(a => a.TextContent)
                .ToList();

            if (parts.Count == 0)
                return text;

            var builder = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(text))
            {
                builder.AppendLine(text);
                builder.AppendLine();
            }

            foreach (var part in parts)
                builder.AppendLine(part);

            return builder.ToString().Trim();
        }

        private static IReadOnlyList<ChatImagePart> BuildImages(IReadOnlyList<ChatAttachment> attachments)
        {
            if (attachments == null || attachments.Count == 0)
                return new List<ChatImagePart>();

            return attachments
                .Where(a => a != null && a.IsImage)
                .Select(a => a.ToImagePart())
                .ToList();
        }

        private static ChatMessage ToChatMessage(ChatMessageData data)
        {
            if (data == null)
                return new ChatMessage { Kind = ChatMessageKind.SystemNotice, Text = "" };

            switch ((data.Role ?? "").ToLowerInvariant())
            {
                case "user":
                    return new ChatMessage { Kind = ChatMessageKind.User, Text = data.Content ?? "" };
                case "assistant":
                    return new ChatMessage { Kind = ChatMessageKind.AgentText, Text = data.Content ?? "" };
                case "tool":
                    return new ChatMessage
                    {
                        Kind = ChatMessageKind.ToolCall,
                        Payload = new ToolCallPayload { ToolName = "", Result = data.Content ?? "", Blocked = false }
                    };
                default:
                    return new ChatMessage { Kind = ChatMessageKind.SystemNotice, Text = data.Content ?? "" };
            }
        }

        private async Task RehydrateAsync(string conversationId)
        {
            try
            {
                await _hostActions.RehydrateCheckpointAsync(conversationId).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.Error(ex);
            }
        }

        private sealed class ContextProgress<T> : IProgress<T>
        {
            private readonly SynchronizationContext _context;
            private readonly Action<T> _handler;

            private readonly Queue<T> _pending = new Queue<T>();

            private bool _draining;

            public ContextProgress(Action<T> handler, IAgentLogger logger = null)
            {
                _handler = handler ?? throw new ArgumentNullException(nameof(handler));

                _context = SynchronizationContext.Current;
            }

            public void Report(T value)
            {
                if (_context == null)
                {

                    _handler(value);
                    return;
                }

                lock (_pending)
                {


                    _pending.Enqueue(value);
                    if (_draining)
                        return;

                    _draining = true;
                    _context.Post(_ => Drain(), null);
                }
            }

            private void Drain()
            {
                while (true)
                {
                    T value;
                    lock (_pending)
                    {
                        if (_pending.Count == 0)
                        {
                            _draining = false;
                            return;
                        }

                        value = _pending.Dequeue();

                    }

                    _handler(value);
                }
            }


        }
        private sealed class NoOpLogger : IAgentLogger
        {
            public static readonly NoOpLogger Instance = new NoOpLogger();

            public void Info(string message) { }
            public void Warn(string message) { }
            public void Error(string message) { }
            public void Error(Exception exception, string message = null) { }
        }
    }
}
