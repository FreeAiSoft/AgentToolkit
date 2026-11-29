using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Agent.Core.Contracts;
using Agent.Core.Models;

namespace Agent.Core.Services
{
    /// <summary>
    /// Deterministic AI provider stub (offline/demo mode). Provides generic chat
    /// responses only; RPA capabilities live in <c>StubRpaAiProvider</c> (Agent.Rpa).
    /// </summary>
    internal sealed class StubAiProvider : IAiProvider, IChatResponseNotifier
    {
        /// <summary>Raised after each completed response is returned to the caller.</summary>
        public event EventHandler<ChatResponseEventArgs> ResponseReceived;

        private void RaiseResponseReceived(ChatResponse response)
        {
            var handler = ResponseReceived;
            if (handler == null || response == null)
                return;

            handler(this, new ChatResponseEventArgs
            {
                Answer = response.Answer ?? "",
                Reasoning = response.Reasoning ?? "",
                FinishReason = response.FinishReason ?? "",
                ToolCalls = response.ToolCalls ?? new List<NativeToolCall>()
            });
        }

        public Task<ChatResponse> ChatAsync(string message, CancellationToken cancellationToken = default)
        {
            return ChatAsync(
                new List<ChatMessageData> { new ChatMessageData { Role = "user", Content = message } },
                "",
                cancellationToken);
        }

        public Task<ChatResponse> ChatAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, CancellationToken cancellationToken = default)
        {
            var lastUser = (messages ?? new List<ChatMessageData>())
                .LastOrDefault(m => m != null && string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
            var text = lastUser?.Content ?? "";
            var result = new ChatResponse
            {
                Reasoning = "",
                Answer = "Заглушка: получено сообщение \"" + text + "\". Настройте OpenAI-совместимый провайдер на вкладке Settings."
            };
            RaiseResponseReceived(result);
            return Task.FromResult(result);
        }

        public Task<ChatResponse> ChatAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, IReadOnlyList<ToolDefinition> tools, CancellationToken cancellationToken = default)
        {
            return ChatAsync(messages, systemPrompt, cancellationToken);
        }
    }
}
