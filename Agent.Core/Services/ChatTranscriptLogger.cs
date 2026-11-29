using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Agent.Core.Contracts;
using Agent.Core.Models;

namespace Agent.Core.Services
{
    /// <summary>
    /// Core full-chat transcript logger. Subscribes to the provider notification seams
    /// (<see cref="IMessageNotifier"/>, <see cref="IPromptNotifier"/> and
    /// <see cref="IChatResponseNotifier"/>) and appends the complete message, prompt and response
    /// text to a single JSON-lines file (<c>chat.log</c>). The previous file-level logging only
    /// recorded lengths and truncated previews; this logger persists the full transcript.
    /// </summary>
    /// <remarks>
    /// The logger is UI-free and lives in <see cref="Agent.Core"/> so any host (standalone, smoke
    /// or VSIX) can reuse it. It never throws into the chat pipeline: append failures are routed
    /// to the injected <see cref="IAgentLogger"/> and swallowed.
    /// </remarks>
    public sealed class ChatTranscriptLogger
    {
        private readonly IAgentLogger _logger;
        private readonly Func<DateTime> _utcNow;
        private readonly object _lock = new object();
        private string _directory;
        private string _fileName;
        private string _conversationId = "";
        private string _sessionHeaderConversationId;
        private bool _sessionHeaderWritten;

        /// <summary>Creates the logger. <paramref name="directory"/> is resolved through <see cref="ChatLogPaths"/>.</summary>
        public ChatTranscriptLogger(string directory, IAgentLogger logger = null, Func<DateTime> utcNow = null, string fileName = null)
        {
            _logger = logger ?? NoOpLogger.Instance;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _directory = ChatLogPaths.ResolveDirectory(directory);
            _fileName = string.IsNullOrWhiteSpace(fileName) ? ChatLogPaths.DefaultFileName : fileName;
        }

        /// <summary>Effective directory the transcript is written to (never null/empty after construction).</summary>
        public string Directory
        {
            get => _directory;
            set => _directory = ChatLogPaths.ResolveDirectory(value);
        }

        /// <summary>Full path of the transcript file.</summary>
        public string FilePath
        {
            get
            {
                var fileName = string.IsNullOrEmpty(_conversationId)
                    ? _fileName
                    : ChatLogPaths.ConversationFileName(_conversationId);
                return Path.Combine(_directory, fileName);
            }
        }

        /// <summary>
        /// Conversation id that scopes the transcript to a per-conversation file. Empty keeps the
        /// shared default file. Changing it starts a fresh file (and a fresh session header).
        /// </summary>
        public string ConversationId
        {
            get => _conversationId;
            set
            {
                var normalized = value ?? "";
                if (string.Equals(_conversationId, normalized, StringComparison.Ordinal))
                    return;

                _conversationId = normalized;
                lock (_lock)
                {
                    _sessionHeaderWritten = false;
                    _sessionHeaderConversationId = null;
                }
            }
        }

        /// <summary>
        /// Subscribes to the provider's notification events. The session header is written only on
        /// the first attach so a single host run is one logical transcript session.
        /// </summary>
        public void Attach(IAiProvider provider)
        {
            if (provider == null)
                return;

            if (provider is IMessageNotifier messageNotifier)
                messageNotifier.MessageSent += OnMessageSent;

            if (provider is IPromptNotifier promptNotifier)
                promptNotifier.PromptAssembled += OnPromptAssembled;

            if (provider is IChatResponseNotifier responseNotifier)
                responseNotifier.ResponseReceived += OnResponseReceived;

            lock (_lock)
            {
                if (!_sessionHeaderWritten)
                {
                    _sessionHeaderWritten = true;
                    try
                    {
                        AppendUnsafe(new
                        {
                        kind = "session",
                        t = _utcNow().ToString("o"),
                        directory = _directory,
                        file = _fileName
                        });
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(ex, "ChatTranscriptLogger.Append failed.");
                    }
                }
            }
        }

        /// <summary>Unsubscribes from the provider's notification events.</summary>
        public void Detach(IAiProvider provider)
        {
            if (provider == null)
                return;

            if (provider is IMessageNotifier messageNotifier)
                messageNotifier.MessageSent -= OnMessageSent;

            if (provider is IPromptNotifier promptNotifier)
                promptNotifier.PromptAssembled -= OnPromptAssembled;

            if (provider is IChatResponseNotifier responseNotifier)
                responseNotifier.ResponseReceived -= OnResponseReceived;
        }

        private void OnMessageSent(object sender, AiMessageEventArgs e)
        {
            Append(new
            {
                kind = "message",
                t = _utcNow().ToString("o"),
                role = e?.Role ?? "",
                content = e?.Content ?? ""
            });
        }

        private void OnPromptAssembled(object sender, PromptAssembledEventArgs e)
        {
            Append(new
            {
                kind = "prompt",
                t = _utcNow().ToString("o"),
                systemPrompt = e?.SystemPrompt ?? "",
                messages = ToMessageEntries(e?.Messages),
                estimatedInputTokens = e?.EstimatedInputTokens ?? 0
            });
        }

        private void OnResponseReceived(object sender, ChatResponseEventArgs e)
        {
            Append(new
            {
                kind = "response",
                t = _utcNow().ToString("o"),
                answer = e?.Answer ?? "",
                reasoning = e?.Reasoning ?? "",
                finishReason = e?.FinishReason ?? "",
                toolCalls = ToToolCallEntries(e?.ToolCalls)
            });
        }

        private void Append(object entry)
        {
            try
            {
                lock (_lock)
                {
                    AppendUnsafe(entry);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "ChatTranscriptLogger.Append failed.");
            }
        }

        private void AppendUnsafe(object entry)
        {
            if (!string.IsNullOrWhiteSpace(_directory))
                System.IO.Directory.CreateDirectory(_directory);

            EnsureSessionHeaderLocked();
            AppendEntryUnsafe(entry);
        }


        private void EnsureSessionHeaderLocked()
        {
            if (_sessionHeaderWritten && string.Equals(_sessionHeaderConversationId ?? "", _conversationId ?? "", StringComparison.Ordinal))
                return;

            _sessionHeaderWritten = true;
            _sessionHeaderConversationId = _conversationId;
            AppendEntryUnsafe(new
            {
                kind = "session",
                t = _utcNow().ToString("o"),
                conversationId = _conversationId,
                directory = _directory,
                file = Path.GetFileName(FilePath)
            });
        }

        private void AppendEntryUnsafe(object entry)
        {
            var line = JsonConvert.SerializeObject(entry, Formatting.None);
            File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
        }
        private static object[] ToMessageEntries(IReadOnlyList<ChatMessageData> messages)
        {
            if (messages == null)
                return new object[0];

            var result = new List<object>();
            foreach (var message in messages)
            {
                if (message == null)
                    continue;

                result.Add(new
                {
                    role = message.Role ?? "",
                    content = message.Content ?? "",
                    toolCallId = message.ToolCallId ?? "",
                    toolCalls = ToToolCallEntries(message.ToolCalls)
                });
            }

            return result.ToArray();
        }

        private static object[] ToToolCallEntries(IReadOnlyList<NativeToolCall> toolCalls)
        {
            if (toolCalls == null)
                return new object[0];

            var result = new List<object>();
            foreach (var toolCall in toolCalls)
            {
                if (toolCall == null)
                    continue;

                result.Add(new
                {
                    id = toolCall.Id ?? "",
                    name = toolCall.Name ?? "",
                    arguments = toolCall.Arguments
                });
            }

            return result.ToArray();
        }
    }
}
