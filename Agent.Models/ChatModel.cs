using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Agent.Core.Context;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Services;
using Agent.Mvvm;


namespace Agent.Models
{
    /// <summary>
    /// Chat tab model: owns the conversation state (messages, queue, attachments, history) and
    /// every scenario that changes it (new chat, open, delete, clear, save, view switch).
    /// <para>
    /// The model is UI-free by contract: it is constructed, exercised and asserted without a
    /// <see cref="BaseViewModel"/> and without a view (see <c>documentation/13-model-layer.md</c>).
    /// Layout state (element visibility, focus, scroll) stays in the view; persistence is injected
    /// through <see cref="IChatHistoryStore"/> and <see cref="IUiStateStore"/>.
    /// </para>
    /// <para>
    /// The view host may add messages straight into <see cref="Messages"/> (the chat list control
    /// shares that collection); the model reacts through <see cref="ObservableCollection{T}.CollectionChanged"/>
    /// so the pinned message and the dirty flag stay in sync in both directions.
    /// </para>
    /// </summary>
    public sealed class ChatModel : BaseModel
    {
        private readonly IChatHistoryStore _historyStore;
        private readonly IUiStateStore _uiStateStore;
        private IChatPromptSink _chatSink;
        private readonly IWorkspaceProvider _workspaceProvider;
        private readonly IAgentLogger _logger;

        /// <summary>
        /// Backing field of <see cref="ActiveChatConversation"/> — the single source of truth for
        /// "which chat is active". Activity is never stored, cached or mirrored anywhere else.
        /// </summary>
        private ChatConversation _activeChatConversation;
        private ChatConversation _contextObservedConversation;
        private ChatViewMode _viewMode = ChatViewMode.Conversation;
        private MarkdownRenderMode _markdownRenderMode = MarkdownRenderMode.Legacy;
        private ChatMessage _pinnedMessage;
        private AgentMode _mode = AgentMode.Plan;

        /// <summary>
        /// Mode of the previously completed provider request (diagnostic only). Compared against
        /// <see cref="Mode"/> when a cache-hit drop is explained; updated by <see cref="RecordTokenUsage"/>.
        /// </summary>
        private AgentMode _lastRequestMode = AgentMode.Plan;
        private AgentPhase _phase = AgentPhase.Idle;
        private bool _hasResumableRun;
        private bool _suppressModeSwitch;
        private bool _isDirty;
        private bool _suppressDirty;
        private bool _initialized;
        private IChatChildModel _childModel;
        private string _lastError = "";
        private int _contextWindowSize;
        private int _compactThresholdTokens;
        private int _maxInputTokens;

        /// <summary>
        /// Append-only transcript used as the persistence source. Unlike <see cref="Messages"/>
        /// (the visible/working transcript, which compaction and scope switches may shrink), this
        /// buffer is only ever added to within an active conversation and is reset when the
        /// conversation is detached, so <see cref="SaveHistoryNow"/> can never overwrite a stored
        /// conversation with a truncated snapshot.
        /// </summary>
        private readonly List<ChatMessage> _fullHistory = new List<ChatMessage>();

        /// <summary>Suppresses <see cref="_fullHistory"/> tracking while the visible transcript is replaced by compaction.</summary>
        private bool _suppressFullHistory;

        private readonly Func<DateTime> _utcNow;
        private readonly object _statusTimerGate = new object();
        private Timer _statusTimer;
        private DateTime _statusStartedAtUtc;
        private TimeSpan _statusAccumulated;
        private bool _statusPaused;
        private int _statusElapsedSeconds;
        private string _statusText = "";
        private string _statusErrorText = "";

        /// <summary>
        /// Creates the model. <paramref name="uiStateStore"/> may be <c>null</c>: the chat then works
        /// in memory only and nothing is persisted between sessions (headless runs, tests).
        /// <paramref name="childModel"/> is an optional child model the host plugs into the chat
        /// (e.g. a log-analysis panel); it may be assigned later through <see cref="ChildModel"/>
        /// and may stay <c>null</c>.
        /// </summary>
        public ChatModel(IChatHistoryStore historyStore, IUiStateStore uiStateStore = null, IChatChildModel childModel = null, IChatPromptSink chatSink = null, IWorkspaceProvider workspaceProvider = null, Func<DateTime> utcNow = null, IAgentLogger logger = null)
        {
            _historyStore = historyStore ?? throw new ArgumentNullException(nameof(historyStore));
            _uiStateStore = uiStateStore;
            _chatSink = chatSink;
            _workspaceProvider = workspaceProvider;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _logger = logger;
            ChildModel = childModel;

            Messages = new ObservableCollection<ChatMessage>();
            Pending = new ObservableCollection<PendingMessage>();
            Attachments = new ObservableCollection<ChatAttachment>();
            History = new ObservableCollection<ChatConversation>();

            // No conversation is created here: "no active chat" is the model's ordinary starting
            // state (see CloseActiveChat). The host activates a conversation as soon as something
            // has to be displayed or sent (EnsureActiveConversation, StartNewChat, OpenConversation).
            _activeChatConversation = null;
            Messages.CollectionChanged += OnMessagesChanged;
        }

        /// <summary>
        /// Replaces the prompt sink used by <see cref="DoItCommand"/>. The view wires this to the
        /// host when the chat is attached, so the "Do it!!!" footer button can send the prompt
        /// through the real agent loop; a <c>null</c> sink keeps the command a pure mode switch
        /// (headless runs, tests).
        /// </summary>
        public void SetChatPromptSink(IChatPromptSink chatSink)
        {
            _chatSink = chatSink;
        }

        #region State

        /// <summary>
        /// Optional child model the host plugs into the chat (e.g. a log-analysis panel). The host
        /// assigns it before Run(); the chat works without it, keeping the models testable in isolation.
        /// </summary>
        public IChatChildModel ChildModel
        {
            get => _childModel;
            set
            {
                // Assigned late (after Run), the child still has to start.
                if (SetProperty(ref _childModel, value) && _initialized)
                    _childModel?.Run();
            }
        }

        /// <summary>Transcript of the active conversation, in display order.</summary>
        public ObservableCollection<ChatMessage> Messages { get; }

        /// <summary>Messages queued while the agent was busy (drained by the host after a turn).</summary>
        public ObservableCollection<PendingMessage> Pending { get; }

        /// <summary>Files attached to the next message.</summary>
        public ObservableCollection<ChatAttachment> Attachments { get; }

        /// <summary>Saved conversations, newest first.</summary>
        public ObservableCollection<ChatConversation> History { get; }

        /// <summary>
        /// The active conversation — the one and only definition of "which chat is active":
        /// a chat is active while this property is not <c>null</c>.
        /// <para>
        /// Assigning this property is the only way activity changes (open, new chat, restore, close,
        /// delete). Every other member that looks like an activity flag is a derived projection and is
        /// never a second source: <see cref="ActiveConversationId"/>, <see cref="HasActiveConversation"/>
        /// and <see cref="ChatConversation.IsActive"/> (recomputed from here by
        /// <see cref="UpdateActiveFlags"/>). Do not duplicate the state — read this property instead of
        /// caching, copying or persisting "is active" anywhere else.
        /// </para>
        /// <para>
        /// "Closed" is expressed by <c>null</c> and by nothing else — not by <see cref="ViewMode"/>, not
        /// by <see cref="UiStateData.LastConversationId"/> and not by a host flag (a running agent turn is
        /// no activity flag either). A closed chat owns no transcript and is reopened lazily by
        /// <see cref="EnsureActiveConversation"/>.
        /// </para>
        /// </summary>
        public ChatConversation ActiveChatConversation
        {
            get => _activeChatConversation;
            set
            {
                if (!SetProperty(ref _activeChatConversation, value))
                    return;

                OnPropertyChanged(nameof(ActiveConversationId));
                OnPropertyChanged(nameof(HasActiveConversation));
                UpdateActiveFlags();
                ObserveContextConversation();
                OnPropertyChanged(nameof(ContextUsage));
            }
        }

        /// <summary>
        /// Id of <see cref="ActiveChatConversation"/> — a read-only projection, not a second source of
        /// activity. Never cache it and never branch on it instead of the property itself.
        /// </summary>
        public string ActiveConversationId => _activeChatConversation?.Id ?? "";

        /// <summary>
        /// Convenience projection: <c>true</c> when <see cref="ActiveChatConversation"/> is set.
        /// Derived only - never mirror or persist it.
        /// </summary>
        public bool HasActiveConversation => !string.IsNullOrWhiteSpace(ActiveConversationId);

        /// <summary>
        /// Which focus of the chat tab is active. Persisted between sessions
        /// (<see cref="UiStateData.ChatViewMode"/>).
        /// </summary>
        public ChatViewMode ViewMode
        {
            get => _viewMode;
            set
            {
                if (!SetProperty(ref _viewMode, value))
                    return;

                OnPropertyChanged(nameof(IsHistoryView));
                OnPropertyChanged(nameof(IsConversationView));
            }
        }

        public bool IsHistoryView => _viewMode == ChatViewMode.History;

        public bool IsConversationView => _viewMode == ChatViewMode.Conversation;

        /// <summary>
        /// How Markdown is rendered in chat result cards and the documentation viewer.
        /// Persisted between sessions (<see cref="UiStateData.MarkdownRenderMode"/>).
        /// </summary>
        public MarkdownRenderMode MarkdownRenderMode
        {
            get => _markdownRenderMode;
            set
            {
                if (!SetProperty(ref _markdownRenderMode, value))
                    return;

                OnPropertyChanged(nameof(MarkdownRenderMode));
            }
        }

        /// <summary>
        /// Message summarised above the transcript: the first user message, or the first entry when
        /// the user has not written anything yet. Updated automatically when messages are added.
        /// </summary>
        public ChatMessage PinnedMessage
        {
            get => _pinnedMessage;
            private set
            {
                if (!SetProperty(ref _pinnedMessage, value))
                    return;

                OnPropertyChanged(nameof(HasPinnedMessage));
            }
        }

        public bool HasPinnedMessage => _pinnedMessage != null;

        /// <summary>
        /// Agent mode (Plan/Act/Help) of the current session. Assigning it records the switch in the
        /// transcript, so the mode is owned entirely by the model and the two-way toggle binding only
        /// reflects it. <see cref="RestoreMode"/> is the one assignment that does not record.
        /// </summary>
        public AgentMode Mode
        {
            get => _mode;
            set
            {
                if (!SetProperty(ref _mode, value))
                    return;

                RecordModeSwitch(value);
            }
        }

        /// <summary>
        /// Phase of the current agent turn. Drives the footer through bindings (Cancel while
        /// <see cref="AgentPhase.Streaming"/>, "Do it!!!" otherwise), so the host only assigns it
        /// and never touches the controls.
        /// </summary>
        public AgentPhase Phase
        {
            get => _phase;
            set
            {
                if (!SetProperty(ref _phase, value))
                    return;

                // The Resume button is a projection of the phase as well.
                OnPropertyChanged(nameof(CanResume));
            }
        }

        /// <summary>
        /// True while a cancelled turn left a breakpoint the host can still continue. Only the flag
        /// lives here: the breakpoint itself (agent snapshot, mode, context budget) is runner
        /// infrastructure and stays with the host.
        /// </summary>
        public bool HasResumableRun
        {
            get => _hasResumableRun;
            set
            {
                if (!SetProperty(ref _hasResumableRun, value))
                    return;

                OnPropertyChanged(nameof(CanResume));
            }
        }

        /// <summary>
        /// Read-only projection behind the "Resume task" button: a breakpoint exists and no turn is
        /// running. Derived only - never persisted or mirrored in a second field.
        /// </summary>
        public bool CanResume => _hasResumableRun && _phase == AgentPhase.Idle;

        /// <summary>
        /// Elapsed seconds of the current turn, frozen while the agent waits for the user's answer.
        /// Part of the chat domain (not the view): the model owns the turn timer and the view only
        /// binds to this and <see cref="StatusText"/>.
        /// </summary>
        public int StatusElapsedSeconds
        {
            get => _statusElapsedSeconds;
            private set => SetProperty(ref _statusElapsedSeconds, value);
        }

        /// <summary>
        /// Shimmer status line text: "Sending request…", "Thinking… (N s)" or "Waiting for answer…".
        /// Empty when no turn is running.
        /// </summary>
        public string StatusText
        {
            get => _statusText;
            private set => SetProperty(ref _statusText, value);
        }

        /// <summary>
        /// Red error line text shown when the last turn failed ("Error: …"). Empty when none.
        /// </summary>
        public string StatusErrorText
        {
            get => _statusErrorText;
            private set => SetProperty(ref _statusErrorText, value);
        }

        /// <summary>
        /// Starts the turn timer. The model owns the one-second ticker and only raises
        /// <see cref="StatusElapsedSeconds"/>/<see cref="StatusText"/>; the host just binds to them.
        /// </summary>
        public void StartStatus()
        {
            lock (_statusTimerGate)
            {
                _statusTimer?.Dispose();
                _statusStartedAtUtc = _utcNow();
                _statusAccumulated = TimeSpan.Zero;
                _statusPaused = false;
                StatusErrorText = "";
                Phase = AgentPhase.Streaming;
                _statusTimer = new Timer(_ => RefreshStatus(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
                RefreshStatusCore();
            }
        }

        /// <summary>Stops the turn timer and returns the chat to <see cref="AgentPhase.Idle"/>.</summary>
        public void StopStatus()
        {
            lock (_statusTimerGate)
            {
                _statusTimer?.Dispose();
                _statusTimer = null;
                _statusPaused = false;
                _statusAccumulated = TimeSpan.Zero;
                StatusElapsedSeconds = 0;
                StatusText = "";
                StatusErrorText = "";
                Phase = AgentPhase.Idle;
            }
        }

        /// <summary>
        /// Freezes the turn timer while an interactive question waits for the user's answer. The turn
        /// stays <see cref="AgentPhase.Streaming"/> (the Cancel button remains available) but the
        /// elapsed seconds stop counting.
        /// </summary>
        public void PauseStatus()
        {
            lock (_statusTimerGate)
            {
                if (_statusPaused || _statusTimer == null)
                    return;

                _statusAccumulated += _utcNow() - _statusStartedAtUtc;
                _statusPaused = true;
                _statusTimer?.Dispose();
                _statusTimer = null;
                StatusText = "Waiting for answer…";
            }
        }

        /// <summary>Resumes the turn timer after the user answered the pending question.</summary>
        public void ResumeStatus()
        {
            lock (_statusTimerGate)
            {
                if (!_statusPaused)
                    return;

                _statusPaused = false;
                _statusStartedAtUtc = _utcNow();
                _statusTimer = new Timer(_ => RefreshStatus(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
                RefreshStatusCore();
            }
        }

        /// <summary>Stops the turn timer with an error and sets <see cref="AgentPhase.Error"/>.</summary>
        public void ShowStatusError(string message)
        {
            lock (_statusTimerGate)
            {
                _statusTimer?.Dispose();
                _statusTimer = null;
                _statusPaused = false;
                _statusAccumulated = TimeSpan.Zero;
                StatusElapsedSeconds = 0;
                StatusText = "";
                StatusErrorText = string.IsNullOrEmpty(message) ? "" : "Error: " + message;
                Phase = AgentPhase.Error;
            }
        }

        /// <summary>
        /// Recomputes <see cref="StatusElapsedSeconds"/> and <see cref="StatusText"/> from the clock.
        /// Called by the internal one-second ticker; public so headless tests can advance a fake clock
        /// and assert the elapsed computation deterministically.
        /// </summary>
        public void RefreshStatus()
        {
            lock (_statusTimerGate)
            {
                RefreshStatusCore();
            }
        }

        private void RefreshStatusCore()
        {
            var elapsed = _statusPaused
                ? _statusAccumulated
                : _statusAccumulated + (_utcNow() - _statusStartedAtUtc);

            var seconds = elapsed.TotalSeconds < 0 ? 0 : (int)elapsed.TotalSeconds;
            StatusElapsedSeconds = seconds;

            StatusText = _statusPaused
                ? "Waiting for answer…"
                : (seconds < 2 ? "Sending request…" : "Thinking…") + " (" + seconds + " s)";
        }

        /// <summary>
        /// Applies a user-initiated mode switch. The <see cref="Mode"/> setter records the transcript
        /// entry, so this is a thin alias that keeps the public scenario name used by callers and tests.
        /// </summary>
        public void SwitchMode(AgentMode mode)
        {
            Mode = mode;
        }

        /// <summary>
        /// Restores the persisted mode without recording a transcript entry. The host uses this on
        /// startup instead of assigning <see cref="Mode"/> directly, so a session reload never adds a
        /// spurious "Mode: ..." line to the restored transcript.
        /// </summary>
        public void RestoreMode(AgentMode mode)
        {
            _suppressModeSwitch = true;
            try
            {
                Mode = mode;
            }
            finally
            {
                _suppressModeSwitch = false;
            }
        }

        /// <summary>
        /// Quick command behind the "Do it!!!" footer button: switches the agent to Act mode and sends
        /// the user's input text followed by "Do it!!!" through the injected
        /// <see cref="IChatPromptSink"/>. An empty/whitespace input sends a bare "Do it!!!". A missing
        /// sink makes the command a pure mode switch (headless tests); send failures are reported
        /// through <see cref="NotifyMessage"/>.
        /// </summary>
        public async Task DoItCommand(string inputText)
        {
            _logger?.Info(
                "[cache-diag] do-it: mode=" + AgentModeNames.ToValue(_mode) +
                "->Act, hasInput=" + !string.IsNullOrWhiteSpace(inputText));
            SwitchMode(AgentMode.Act);

            if (_chatSink == null)
                return;

            var prompt = string.IsNullOrWhiteSpace(inputText)
                ? "Do it!!!"
                : inputText + Environment.NewLine + "Do it!!!";

            try
            {
                await _chatSink.SendPromptAsync(prompt);
            }
            catch (Exception ex)
            {
                NotifyMessage(new Notify { Message = ex.Message, NotifyLevel = NotifyLevel.Error });
            }
        }

        private void RecordModeSwitch(AgentMode mode)
        {
            if (_suppressModeSwitch)
                return;

            AppendMessage(new ChatMessage
            {
                Kind = ChatMessageKind.ModeSwitch,
                Mode = AgentModeNames.ToValue(mode),
                Text = "Mode: " + AgentModeNames.ToValue(mode)
            });
        }

        /// <summary>
        /// True when the transcript changed since the last successful save. The host turns this
        /// into a debounced <see cref="SaveHistoryNow"/> (the timer is view infrastructure).
        /// </summary>
        public bool IsDirty
        {
            get => _isDirty;
            private set => SetProperty(ref _isDirty, value);
        }

        /// <summary>Last non-fatal failure (history unavailable, chat could not be opened...). Empty when none.</summary>
        public string LastError
        {
            get => _lastError;
            private set => SetProperty(ref _lastError, value);
        }

        #endregion State

        #region Lifecycle

        /// <summary>
        /// Creates the history storage and loads the saved conversations. Idempotent: the host may
        /// call it explicitly and <c>MvvmFactory.Attach</c> calls it again without side effects.
        /// Never throws: a broken store only sets <see cref="LastError"/>.
        /// </summary>
        public override void Run()
        {
            if (_initialized)
                return;

            _initialized = true;
            ChildModel?.Run();

            _historyStore.WorkspaceId = _workspaceProvider?.GetCurrentWorkspace()?.Id ?? "";
            _logger?.Info("[history-init] store=" + _historyStore.GetType().Name + " workspaceId='" + (_historyStore.WorkspaceId ?? "") + "'");
            _logger?.Info("[history-init] uiStateStore=" + (_uiStateStore?.GetType().Name ?? "null") + " workspaceProvider=" + (_workspaceProvider?.GetType().Name ?? "null"));

            try
            {
                _historyStore.Initialize();
                _logger?.Info("[history-init] initialized store=" + _historyStore.GetType().Name);
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "[history-init] initialize failed");
                LastError = "Chat history unavailable: " + ex.Message;
                return;
            }

            RefreshHistory();
        }

        /// <summary>Last synchronous point to flush the transcript before the tab is unloaded.</summary>
        public override void Closing()
        {
            _logger?.Info("[history-closing] activeId='" + ActiveConversationId + "' fullHistoryCount=" + _fullHistory.Count + " visibleCount=" + Messages.Count + " isDirty=" + IsDirty);
            lock (_statusTimerGate)
            {
                _statusTimer?.Dispose();
                _statusTimer = null;
            }
            SaveHistoryNow();
        }

        #endregion Lifecycle

        #region Messages

        /// <summary>
        /// Adds an entry to the transcript. The pinned message and <see cref="IsDirty"/> follow via
        /// <see cref="OnMessagesChanged"/>, so this stays a one-liner for the host.
        /// </summary>
        public ChatMessage AppendMessage(ChatMessage message)
        {
            if (message == null)
                return null;

            Messages.Add(message);
            _logger?.Info("[append] kind=" + message.Kind + " textLen=" + (message.Text?.Length ?? 0) + " reasonLen=" + (message.Reasoning?.Length ?? 0) + " thinking=" + message.IsThinking + " partial=" + message.IsPartial + " fullHistoryCount=" + _fullHistory.Count + " isDirty=" + IsDirty);

            return message;
        }

        /// <summary>
        /// Removes an entry from the visible transcript (used when a streamed segment turns out
        /// to be protocol-only content, e.g. an intermediate <c>tool_call</c> JSON card). The
        /// append-only persistence buffer is kept in sync by <see cref="OnMessagesChanged"/>.
        /// </summary>
        public void RemoveMessage(ChatMessage message)
        {
            if (message == null)
                return;

            Messages.Remove(message);
            _logger?.Info("[remove] kind=" + message.Kind + " textLen=" + (message.Text?.Length ?? 0) + " fullHistoryCount=" + _fullHistory.Count + " isDirty=" + IsDirty);
        }


        /// <summary>Recomputes <see cref="PinnedMessage"/> from the transcript.</summary>
        public void RefreshPinnedMessage()
        {
            PinnedMessage = Messages.FirstOrDefault(m => m.Kind == ChatMessageKind.User)
                         ?? Messages.FirstOrDefault();
        }

        /// <summary>
        /// Replaces the visible transcript with a compacted one without shrinking the persisted
        /// history. The host computes the condensed transcript and calls this so compaction frees
        /// the context window (the next turn is built from <see cref="Messages"/>) while the
        /// append-only buffer that <see cref="SaveHistoryNow"/> writes stays intact.
        /// </summary>
        public void ApplyCompactedTranscript(IEnumerable<ChatMessage> compacted)
        {
            if (compacted == null)
                return;

            _suppressDirty = true;
            _suppressFullHistory = true;
            try
            {
                Messages.Clear();
                foreach (var message in compacted)
                    Messages.Add(message);
            }
            finally
            {
                _suppressFullHistory = false;
                _suppressDirty = false;
            }

            RefreshPinnedMessage();
            IsDirty = true;
        }

        private void OnMessagesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems != null)
            {
                foreach (ChatMessage message in e.NewItems)
                {
                    if (message?.Kind == ChatMessageKind.User && _pinnedMessage == null)
                        RefreshPinnedMessage();

                    // Keep the append-only persistence buffer in sync with real additions. The
                    // compaction path suppresses this (ApplyCompactedTranscript) so a compacted
                    // visible transcript never pollutes the persisted history with duplicates.
                    if (message != null && !_suppressFullHistory)
                        _fullHistory.Add(message);
                }
            }
            else if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems != null)
            {
                foreach (ChatMessage message in e.OldItems)
                {
                    if (message != null)
                        _fullHistory.Remove(message);
                }
            }
            else if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                RefreshPinnedMessage();
                // _fullHistory is deliberately left intact here: Clear() is used both to detach a
                // conversation (callers reset the buffer explicitly) and to replace the visible
                // transcript during compaction (the buffer must survive).
            }

            if (!_suppressDirty && e.Action != NotifyCollectionChangedAction.Reset)
                IsDirty = true;
        }

        #endregion Messages

        #region Pending queue

        /// <summary>
        /// Queues a message while the agent is busy. Empty text without attachments is ignored,
        /// matching the host behaviour (nothing to send).
        /// </summary>
        public PendingMessage Enqueue(string text, IReadOnlyList<ChatAttachment> attachments = null)
        {
            if (string.IsNullOrWhiteSpace(text) && (attachments == null || attachments.Count == 0))
                return null;

            var pending = new PendingMessage
            {
                Text = text ?? "",
                Attachments = attachments ?? new List<ChatAttachment>()
            };

            Pending.Add(pending);
            return pending;
        }

        /// <summary>
        /// Takes the next message to run: the first "Steer" item jumps the queue, otherwise FIFO.
        /// </summary>
        public PendingMessage DequeueNext()
        {
            if (Pending.Count == 0)
                return null;

            var steer = Pending.FirstOrDefault(m => m.Delivery == PendingDelivery.Steer);
            var next = steer ?? Pending[0];
            Pending.Remove(next);
            return next;
        }

        #endregion Pending queue

        #region History scenarios

        /// <summary>Reloads <see cref="History"/> from the store (best effort, newest first).</summary>
        public void RefreshHistory()
        {
            try
            {
                var conversations = _historyStore.ListConversations() ?? new List<ChatConversation>();
                _logger?.Info("[history-list] store=" + _historyStore.GetType().Name + " count=" + conversations.Count);
                _logger?.Info("[history-list] firstIds=" + string.Join(",", conversations.Take(5).Select(c => (c.Id ?? "") + ":'" + (c.Title ?? "") + "'")));
                History.Clear();
                foreach (var conversation in conversations)
                    History.Add(conversation);
            }
            catch (Exception ex)
            {
                // Listing history is best effort: never break the chat because of the store.
                _logger?.Error(ex, "[history-list] failed");
            }

            UpdateActiveFlags();
        }

        /// <summary>
        /// Re-scopes history to another workspace after the open solution changed. The active
        /// conversation is flushed to its previous scope first, then closed; the list is reloaded
        /// from the new scope.
        /// </summary>
        public void SetWorkspaceScope(string workspaceId)
        {
            var normalized = workspaceId ?? "";
            _logger?.Info("[history-scope] requested='" + normalized + "' current='" + (_historyStore.WorkspaceId ?? "") + "'");

            // A solution event that reports the same scope (e.g. a spurious Opened/AfterClosing)
            // must not flush, close the active chat or reload history: doing so on every solution
            // event is what tore an in-progress conversation apart. Only a real scope change acts.
            if (string.Equals(_historyStore.WorkspaceId ?? "", normalized, StringComparison.Ordinal))
                return;

            // Flush while still scoped to the previous workspace, then switch and reload.
            _logger?.Info("[history-scope] flushing before switch workspaceId='" + (_historyStore.WorkspaceId ?? "") + "'");
            SaveHistoryNow();
            _historyStore.WorkspaceId = normalized;
            ClearConversationState(markDirty: false);
            ActiveChatConversation = null;
            ViewMode = ChatViewMode.History;
            LastError = "";
            _logger?.Info("[history-scope] switched to workspaceId='" + normalized + "'");
            RefreshHistory();
        }

        /// <summary>
        /// Starts a new empty conversation: saves the current one first, clears the transcript and
        /// the queue, then switches the tab back to the conversation view.
        /// </summary>
        public void StartNewChat(bool markDirty = true)
        {
            _logger?.Info("[history-new] start, activeId='" + ActiveConversationId + "'");
            SaveHistoryNow();
            ClearConversationState(markDirty);
            ActiveChatConversation = CreateConversation();
            _logger?.Info("[history-new] new conversation id='" + ActiveConversationId + "'");
            ViewMode = ChatViewMode.Conversation;
        }

        /// <summary>
        /// Resets the in-memory conversation without persisting it (used after delete/clear, so the
        /// tab does not keep showing a conversation that no longer exists). The tab is left without an
        /// active conversation — the same "closed" state <see cref="CloseActiveChat"/> produces.
        /// </summary>
        public void ResetConversation()
        {
            ClearConversationState(markDirty: false);
            ActiveChatConversation = null;
        }

        /// <summary>
        /// Returns the active conversation, creating one when the chat is closed. Every entry point that
        /// produces a message on the user's behalf (Send errors, "Send to Agent Chat", "Send exception to
        /// Agent Chat", notification banners) calls this first, so a message can never be written into a
        /// transcript that belongs to no conversation — such a message would be neither displayed nor
        /// saved.
        /// <para>
        /// Idempotent: with a conversation already active it only returns it.
        /// </para>
        /// </summary>
        public ChatConversation EnsureActiveConversation()
        {
            if (_activeChatConversation != null)
                return _activeChatConversation;

            // A closed chat owns no transcript: drop whatever was appended while it was closed, so it
            // does not leak into the conversation created here.
            ClearConversationState(markDirty: false);
            ActiveChatConversation = CreateConversation();
            _logger?.Info("[history-ensure] created conversation id='" + ActiveConversationId + "'");
            return _activeChatConversation;
        }

        /// <summary>
        /// Closes the chat (the close button of the conversation header): flushes the transcript, drops
        /// it from memory and leaves the tab without an active conversation —
        /// <see cref="ActiveChatConversation"/> becomes <c>null</c>, so the next <see cref="PersistUiState"/>
        /// writes an empty <see cref="UiStateData.LastConversationId"/> and the closed chat is not
        /// restored on the next start. The conversation stays in <see cref="History"/> and can be
        /// reopened at any time.
        /// <para>
        /// Closing is not <see cref="ShowHistoryView"/>: browsing the history keeps the conversation
        /// active, so messages keep landing in it and the tab returns to the conversation view.
        /// </para>
        /// </summary>
        public void CloseActiveChat()
        {
            _logger?.Info("[history-close] close active id='" + ActiveConversationId + "'");
            SaveHistoryNow();
            ClearConversationState(markDirty: false);
            ActiveChatConversation = null;
            ViewMode = ChatViewMode.History;
        }

        /// <summary>
        /// Clears what belongs to the conversation in memory (transcript, queue, pinned entry) and
        /// detaches it without creating a replacement: the caller decides whether the tab continues with
        /// a fresh conversation (<see cref="StartNewChat"/>, <see cref="EnsureActiveConversation"/>) or
        /// with none at all (<see cref="CloseActiveChat"/>, <see cref="ResetConversation"/>).
        /// </summary>
        private void ClearConversationState(bool markDirty)
        {
            Pending.Clear();

            _suppressDirty = true;
            try
            {
                Messages.Clear();
                _fullHistory.Clear();
                ActiveChatConversation = null;
            }
            finally
            {
                _suppressDirty = false;
            }

            RefreshPinnedMessage();
            IsDirty = markDirty;
        }

        /// <summary>
        /// Loads a saved conversation into the transcript. Returns <c>false</c> when the id is empty,
        /// already active, unknown or the store failed (see <see cref="LastError"/>).
        /// </summary>
        public bool OpenConversation(string id, bool markDirty = true)
        {
            if (string.IsNullOrWhiteSpace(id))
                return false;
            if (string.Equals(id, ActiveConversationId, StringComparison.Ordinal))
            {
                _logger?.Info("[history-open] already active id='" + id + "'");
                return false;
            }

            LastError = "";
            _logger?.Info("[history-open] loading id='" + id + "'");

            // Load the target first: a missing conversation fails fast without flushing the active
            // one, and the active chat is only saved once the open is known to succeed.
            ChatConversation stored;
            try
            {
                stored = _historyStore.LoadConversation(id);
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "[history-open] load failed id='" + id + "'");
                LastError = "Failed to open chat: " + ex.Message;
                return false;
            }

            if (stored == null)
            {
                _logger?.Warn("[history-open] not found id='" + id + "'");
                return false;
            }

            _logger?.Info("[history-open] loaded id='" + id + "' messages=" + (stored.Messages?.Count ?? 0));

            SaveHistoryNow();
            Pending.Clear();

            _suppressDirty = true;
            try
            {
                Messages.Clear();
                _fullHistory.Clear();
                foreach (var storedMessage in stored.Messages ?? new List<ChatHistoryMessage>())
                    Messages.Add(ChatMessageMapper.FromHistoryMessage(storedMessage));

                ActiveChatConversation = stored;
            }
            finally
            {
                _suppressDirty = false;
            }

            RefreshPinnedMessage();
            IsDirty = markDirty;
            _logger?.Info("[history-open] opened id='" + id + "'");
            return true;
        }

        /// <summary>
        /// Deletes a saved conversation. When it is the active one the tab falls back to a fresh
        /// conversation. Returns <c>false</c> when the store failed (see <see cref="LastError"/>).
        /// </summary>
        public bool DeleteConversation(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return false;

            LastError = "";
            _logger?.Info("[history-delete] id='" + id + "' activeId='" + ActiveConversationId + "'");
            try
            {
                _historyStore.DeleteConversation(id);
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "[history-delete] failed id='" + id + "'");
                LastError = "Failed to delete chat: " + ex.Message;
                return false;
            }

            if (string.Equals(id, ActiveConversationId, StringComparison.Ordinal))
                ResetConversation();

            RefreshHistory();
            _logger?.Info("[history-delete] deleted id='" + id + "'");
            return true;
        }

        /// <summary>
        /// Toggles the important flag of a saved conversation in the history list. The flag is
        /// persisted through a targeted store update (<see cref="IChatHistoryStore.SetConversationImportant"/>),
        /// never through a full save: the history list only holds metadata and a full save would drop
        /// the conversation. Returns <c>false</c> when the id is empty/unknown or the store failed
        /// (see <see cref="LastError"/>).
        /// </summary>
        public bool ToggleImportant(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return false;

            var conversation = History.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
            if (conversation == null)
                return false;

            var target = !conversation.IsImportant;
            LastError = "";
            _logger?.Info("[history-important] id='" + id + "' target=" + target);
            try
            {
                _historyStore.SetConversationImportant(id, target);
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "[history-important] failed id='" + id + "'");
                LastError = "Failed to update chat: " + ex.Message;
                return false;
            }

            conversation.IsImportant = target;
            return true;
        }

        /// <summary>Deletes every saved conversation and resets the tab.</summary>
        public bool ClearHistory()
        {
            LastError = "";
            _logger?.Info("[history-clear] clearing all conversations");
            try
            {
                _historyStore.DeleteAllConversations();
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "[history-clear] failed");
                LastError = "Failed to clear chat history: " + ex.Message;
                return false;
            }

            ResetConversation();
            RefreshHistory();
            return true;
        }

        /// <summary>
        /// Persists the active conversation: stores the transcript snapshot, derives the title from
        /// the first user message when it is still empty and refreshes the history list.
        /// A closed chat has nothing to save: with <see cref="ActiveChatConversation"/> <c>null</c> the call
        /// returns immediately.
        /// Best effort: a failure never interrupts the chat.
        /// </summary>
        public void SaveHistoryNow()
        {
            var conversation = ActiveChatConversation;
            if (conversation == null || string.IsNullOrWhiteSpace(conversation.Id))
            {
                _logger?.Info("[history-save] skip: no active conversation");
                return;
            }

            _logger?.Info(
                "[history-save] begin id='" + conversation.Id + "'" +
                " title='" + (conversation.Title ?? "") + "'" +
                " fullHistoryCount=" + _fullHistory.Count +
                " visibleCount=" + Messages.Count +
                " store=" + _historyStore.GetType().Name +
                " workspaceId='" + (_historyStore.WorkspaceId ?? "") + "'" +
                " isDirty=" + IsDirty);

            // Persist from the append-only full history, not from the visible transcript: compaction
            // and scope switches may shrink Messages without the stored conversation losing its tail.
            conversation.Messages = ChatMessageMapper.ToHistoryMessages(_fullHistory);

            // A fresh conversation (created by EnsureActiveConversation before the user typed
            // anything) has no messages and no title; persisting it would put an empty "(empty)"
            // card into history. Skip it and leave IsDirty untouched.
            if (conversation.Messages.Count == 0 && string.IsNullOrEmpty(conversation.Title))
            {
                _logger?.Info("[history-save] skip: empty conversation id='" + conversation.Id + "'");
                return;
            }

            if (string.IsNullOrEmpty(conversation.Title))
            {
                var firstUser = conversation.Messages.FirstOrDefault(m => m.Kind == ChatMessageKind.User);
                var first = firstUser ?? conversation.Messages.FirstOrDefault();
                if (first != null)
                {
                    conversation.Title = ChatMessageMapper.BuildTitle(first.Text);
                    _logger?.Info("[history-save] derived title='" + conversation.Title + "' from kind=" + first.Kind);
                }
            }

            conversation.UpdatedAtUtc = DateTime.UtcNow;

            var kindSummary = string.Join(", ", conversation.Messages
                .GroupBy(m => m.Kind)
                .Select(g => g.Key + "=" + g.Count()));
            _logger?.Info("[history-save] detail id='" + conversation.Id + "'" +
                " createdAtUtc='" + conversation.CreatedAtUtc.ToString("o") + "'" +
                " updatedAtUtc='" + conversation.UpdatedAtUtc.ToString("o") + "'" +
                " transcriptLen=" + (conversation.ProviderTranscriptJson?.Length ?? 0) +
                " kinds=" + kindSummary);

            try
            {
                _historyStore.SaveConversation(conversation);
                _logger?.Info(
                    "[history-save] saved id='" + conversation.Id + "'" +
                    " title='" + (conversation.Title ?? "") + "'" +
                    " messages=" + conversation.Messages.Count);
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "[history-save] failed id='" + conversation.Id + "'");
                return; // keep IsDirty so the next tick retries
            }

            IsDirty = false;
            RefreshHistory();
        }

        /// <summary>
        /// Picks the conversation to restore at startup: the remembered id when it still exists,
        /// otherwise the most recent one. An empty id means the previous session ended with the chat
        /// closed (<see cref="CloseActiveChat"/> persists it that way) and returns <c>null</c>: nothing is
        /// guessed, so a chat the user closed does not come back on the next start.
        /// </summary>
        public ChatConversation ResolveConversationToOpen(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            try
            {
                var stored = _historyStore.LoadConversation(id);
                if (stored != null)
                    return stored;
            }
            catch
            {
                // fall back to the most recent conversation below
            }

            return History.FirstOrDefault();
        }

        /// <summary>
        /// Projects <see cref="ActiveChatConversation"/> onto the history list and is the single writer
        /// of <see cref="ChatConversation.IsActive"/>. Called from the property setter and after every
        /// history reload; no other code path (the view included) may set that flag.
        /// </summary>
        private void UpdateActiveFlags()
        {
            var activeId = ActiveConversationId;
            foreach (var conversation in History)
                conversation.IsActive = !string.IsNullOrEmpty(activeId)
                                     && string.Equals(conversation.Id, activeId, StringComparison.Ordinal);
        }

        private static ChatConversation CreateConversation()
        {
            return new ChatConversation
            {
                Id = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
        }

        #endregion History scenarios

        #region Context counters

        /// <summary>
        /// Model context window size (tokens) the host mirrors from the provider/settings so the
        /// XAML can bind the context indicator. 0 means "unknown" and hides the fill.
        /// </summary>
        public int ContextWindowSize
        {
            get => _contextWindowSize;
            private set => SetProperty(ref _contextWindowSize, value);
        }

        /// <summary>Token count at which the indicator turns into the warning state.</summary>
        public int CompactThresholdTokens
        {
            get => _compactThresholdTokens;
            private set => SetProperty(ref _compactThresholdTokens, value);
        }

        /// <summary>Maximum input tokens that still leave room for the reserved reply.</summary>
        public int MaxInputTokens
        {
            get => _maxInputTokens;
            private set => SetProperty(ref _maxInputTokens, value);
        }

        /// <summary>
        /// Mirrors the provider/settings-derived context-window numbers into the model so bindings
        /// can read them (the host is the only writer; the model stays UI-free).
        /// </summary>
        public void SetContextWindow(int contextWindowSize, int compactThresholdTokens, int maxInputTokens)
        {
            ContextWindowSize = Math.Max(0, contextWindowSize);
            CompactThresholdTokens = Math.Max(0, compactThresholdTokens);
            MaxInputTokens = Math.Max(0, maxInputTokens);
            OnPropertyChanged(nameof(ContextUsage));
        }

        /// <summary>
        /// Ready-to-render snapshot of the context-window indicator, recomputed on demand from the
        /// active conversation and the window budget. The model is the single owner of this value and
        /// raises <see cref="INotifyPropertyChanged.PropertyChanged"/> for it whenever any input changes,
        /// so the view binds to it instead of pulling the individual counters.
        /// </summary>
        public ContextUsageInfo ContextUsage
        {
            get
            {
                var conversation = ActiveChatConversation;
                return ContextUsageCalculator.Compute(
                    conversation?.UsedTokens ?? 0,
                    ContextWindowSize,
                    CompactThresholdTokens,
                    MaxInputTokens,
                    conversation?.Usage,
                    conversation?.LastCacheHitTokens ?? 0,
                    conversation?.LastCacheMissTokens ?? 0);
            }
        }

        private void ObserveContextConversation()
        {
            if (_contextObservedConversation != null)
                _contextObservedConversation.PropertyChanged -= OnConversationContextChanged;

            _contextObservedConversation = _activeChatConversation;

            if (_contextObservedConversation != null)
                _contextObservedConversation.PropertyChanged += OnConversationContextChanged;
        }

        private void OnConversationContextChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ChatConversation.UsedTokens) ||
                e.PropertyName == nameof(ChatConversation.LastCacheHitTokens) ||
                e.PropertyName == nameof(ChatConversation.LastCacheMissTokens) ||
                e.PropertyName == nameof(ChatConversation.Usage))
            {
                OnPropertyChanged(nameof(ContextUsage));
            }
        }

        /// <summary>
        /// Raised when the prompt-cache input of a request dropped below the previous request
        /// beyond <see cref="CacheLossDropRatioPercent"/>. The payload carries the loss detail.
        /// </summary>
        public event EventHandler<PromptCacheLossInfo> PromptCacheLost;

        /// <summary>
        /// Raised when an agent turn completes successfully (not on cancellation or error).
        /// The WPF host uses it to play a completion sound when enabled in settings.
        /// </summary>
        public event EventHandler TurnCompleted;

        /// <summary>Notifies listeners that the current agent turn completed successfully.</summary>
        public void NotifyTurnCompleted() => TurnCompleted?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// Tolerable cache-hit drop between requests, in percent (0..100). 0 detects any drop,
        /// 100 disables detection. The host mirrors this from the settings model.
        /// </summary>
        public double CacheLossDropRatioPercent { get; set; } = 0;

        /// <summary>
        /// Diagnostic flag set by the host right before sending: true when the transcript that is
        /// about to be sent ended with an unanswered user message (a cancelled turn). Read by
        /// <see cref="RecordTokenUsage"/> only to explain a cache-hit drop; it never changes chat
        /// behaviour. Runtime-only and not persisted.
        /// </summary>
        public bool HasOrphanedUserInTranscript { get; set; }

        /// <summary>
        /// Adds a single request's token usage to the active conversation. No-op while the chat is
        /// closed. This is the single accumulation point, so a future persistence step only has to
        /// mark the conversation dirty here.
        /// </summary>
        public void RecordTokenUsage(TokenUsage usage)
        {
            if (usage == null)
                return;

            var conversation = ActiveChatConversation;
            if (conversation == null)
                return;

            var loss = PromptCacheLossDetector.Detect(
                usage,
                conversation.PreviousCacheHitTokens,
                conversation.PreviousPromptTokens,
                CacheLossDropRatioPercent);

            conversation.AccumulateUsage(usage);

            // Diagnostic-only explanation of a cache-hit drop. The mode of the previous completed
            // request (not the current mode toggle) is the right comparison, so it is tracked
            // separately and updated below after the line has been emitted.
            var cause = CacheLossCauseClassifier.Classify(
                _lastRequestMode,
                Mode,
                HasOrphanedUserInTranscript,
                conversation.PreviousCacheHitTokens,
                usage.CacheHitTokens,
                usage.PromptTokens);

            _logger?.Info(
                "[cache-diag] usage: mode=" + AgentModeNames.ToValue(Mode) +
                ", prevMode=" + AgentModeNames.ToValue(_lastRequestMode) +
                ", prevHit=" + Math.Max(0, conversation.PreviousCacheHitTokens) +
                ", curHit=" + Math.Max(0, usage.CacheHitTokens) +
                ", curPrompt=" + Math.Max(0, usage.PromptTokens) +
                ", orphanedUser=" + HasOrphanedUserInTranscript +
                ", cause=" + cause.Kind + " (" + cause.Message + ")");

            conversation.PreviousCacheHitTokens = Math.Max(0, usage.CacheHitTokens);
            conversation.PreviousPromptTokens = Math.Max(0, usage.PromptTokens);
            _lastRequestMode = Mode;

            if (loss != null)
            {
                _logger?.Warn(loss.Message);
                PromptCacheLost?.Invoke(this, loss);
            }
        }

        #endregion Context counters

        #region UI state

        /// <summary>Loads the persisted session state (defaults when no store is injected).</summary>
        public UiStateData LoadUiState()
        {
            if (_uiStateStore == null)
                return new UiStateData();

            try
            {
                return _uiStateStore.Load() ?? new UiStateData();
            }
            catch
            {
                return new UiStateData();
            }
        }

        /// <summary>
        /// Persists the session state. The active main tab is a view concern, so the host passes it
        /// in; everything else comes from the model.
        /// </summary>
        public void PersistUiState(MainTab activeTab)
        {
            if (_uiStateStore == null)
                return;

            _uiStateStore.Save(new UiStateData
            {
                ChatViewMode = ViewMode,
                // Restore hint for the next session only — not an activity flag.
                LastConversationId = ActiveConversationId,
                AgentMode = Mode,
                MarkdownRenderMode = MarkdownRenderMode,
                ActiveTab = activeTab
            });
        }

        /// <summary>Switches the tab to the conversation view (persisted by the host).</summary>
        public void ShowConversationView()
        {
            ViewMode = ChatViewMode.Conversation;
        }

        /// <summary>Switches the tab to the history list (persisted by the host).</summary>
        public void ShowHistoryView()
        {
            RefreshHistory();
            ViewMode = ChatViewMode.History;
        }

        #endregion UI state

        #region Commands

        /// <summary>Command target: start a new chat.</summary>
        public void NewChatCommand()
        {
            StartNewChat();
        }

        /// <summary>Command target: open a conversation by id (<c>CommandParameter</c> = id).</summary>
        public void OpenConversationCommand(object id)
        {
            OpenConversation(id as string);
        }

        /// <summary>Command target: delete a conversation (<c>CommandParameter</c> = id or conversation).</summary>
        public void DeleteConversationCommand(object target)
        {
            var id = (target as ChatConversation)?.Id ?? target as string;
            DeleteConversation(id);
        }

        /// <summary>Command target: toggle the important flag (<c>CommandParameter</c> = id or conversation).</summary>
        public void ToggleImportantCommand(object target)
        {
            var id = (target as ChatConversation)?.Id ?? target as string;
            ToggleImportant(id);
        }

        /// <summary>Command target: delete every saved conversation.</summary>
        public void ClearHistoryCommand()
        {
            ClearHistory();
        }

        /// <summary>Command target: reload the saved conversations.</summary>
        public void RefreshHistoryCommand()
        {
            RefreshHistory();
        }

        #endregion Commands

    }
}
