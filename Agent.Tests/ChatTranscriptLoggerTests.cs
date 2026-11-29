using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Services;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the core full-chat transcript logger: it must write the complete (untruncated)
    /// message, prompt and response text, create its directory, honor directory changes and never
    /// throw into the chat pipeline.
    /// </summary>
    [TestFixture]
    public class ChatTranscriptLoggerTests
    {
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "ChatTranscriptLoggerTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_tempRoot, recursive: true); }
            catch { /* best-effort cleanup */ }
        }

        [Test]
        public void Attach_WritesSessionHeader()
        {
            var logger = new ChatTranscriptLogger(Path.Combine(_tempRoot, "logs"));
            logger.Attach(new NotifyingProvider());

            var text = File.ReadAllText(logger.FilePath);
            Assert.That(text, Does.Contain("\"kind\":\"session\""));
        }

        [Test]
        public void MessageSent_WritesFullTextWithoutTruncation()
        {
            var logger = new ChatTranscriptLogger(Path.Combine(_tempRoot, "logs"));
            var provider = new NotifyingProvider();
            logger.Attach(provider);

            var content = new string('m', 500);
            provider.RaiseMessage("user", content);

            var text = File.ReadAllText(logger.FilePath);
            Assert.That(text, Does.Contain(content));
        }

        [Test]
        public void PromptAssembled_WritesFullSystemPromptAndMessages()
        {
            var logger = new ChatTranscriptLogger(Path.Combine(_tempRoot, "logs"));
            var provider = new NotifyingProvider();
            logger.Attach(provider);

            var systemPrompt = new string('s', 300);
            var messageContent = new string('c', 300);
            provider.RaisePrompt(systemPrompt, new List<ChatMessageData>
            {
                new ChatMessageData { Role = "user", Content = messageContent }
            });

            var text = File.ReadAllText(logger.FilePath);
            Assert.That(text, Does.Contain(systemPrompt));
            Assert.That(text, Does.Contain(messageContent));
            Assert.That(text, Does.Contain("\"kind\":\"prompt\""));
        }

        [Test]
        public void ResponseReceived_WritesFullAnswerAndReasoning()
        {
            var logger = new ChatTranscriptLogger(Path.Combine(_tempRoot, "logs"));
            var provider = new NotifyingProvider();
            logger.Attach(provider);

            var answer = new string('a', 400);
            var reasoning = new string('r', 400);
            provider.RaiseResponse(new ChatResponse
            {
                Answer = answer,
                Reasoning = reasoning,
                FinishReason = "stop"
            });

            var text = File.ReadAllText(logger.FilePath);
            Assert.That(text, Does.Contain(answer));
            Assert.That(text, Does.Contain(reasoning));
            Assert.That(text, Does.Contain("\"kind\":\"response\""));
        }

        [Test]
        public void DirectoryChange_WritesToNewFolder()
        {
            var first = Path.Combine(_tempRoot, "first");
            var second = Path.Combine(_tempRoot, "second");
            var logger = new ChatTranscriptLogger(first);
            var provider = new NotifyingProvider();
            logger.Attach(provider);

            logger.Directory = second;
            provider.RaiseMessage("user", "after-change");

            Assert.That(File.Exists(Path.Combine(second, ChatLogPaths.DefaultFileName)), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(second, ChatLogPaths.DefaultFileName)), Does.Contain("after-change"));
        }

        [Test]
        public void Detach_StopsWriting()
        {
            var logger = new ChatTranscriptLogger(Path.Combine(_tempRoot, "logs"));
            var provider = new NotifyingProvider();
            logger.Attach(provider);
            logger.Detach(provider);

            provider.RaiseMessage("user", "after-detach");

            var text = File.ReadAllText(logger.FilePath);
            Assert.That(text, Does.Not.Contain("after-detach"));
        }

        [Test]
        public void InvalidDirectory_DoesNotThrow_AndLogsError()
        {
            var errors = new List<string>();
            var logger = new ChatTranscriptLogger(Path.Combine(_tempRoot, "logs"), new CapturingLogger(errors));
            var provider = new NotifyingProvider();
            logger.Attach(provider);

            logger.Directory = "Z:\\\0invalid\0path";

            Assert.DoesNotThrow(() => provider.RaiseMessage("user", "x"));
            Assert.That(errors, Has.Some.Contain("ChatTranscriptLogger.Append failed"));
        }

        [Test]
        public void ConversationId_WritesToSeparateFile()
        {
            var logger = new ChatTranscriptLogger(Path.Combine(_tempRoot, "logs"));
            var provider = new NotifyingProvider();
            logger.Attach(provider);

            logger.ConversationId = "conv1";
            provider.RaiseMessage("user", "hello-conv1");

            logger.ConversationId = "conv2";
            provider.RaiseMessage("user", "hello-conv2");

            var file1 = Path.Combine(Path.Combine(_tempRoot, "logs"), "chat-conv1.log");
            var file2 = Path.Combine(Path.Combine(_tempRoot, "logs"), "chat-conv2.log");

            Assert.That(File.Exists(file1), Is.True);
            Assert.That(File.Exists(file2), Is.True);
            Assert.That(File.ReadAllText(file1), Does.Contain("hello-conv1"));
            Assert.That(File.ReadAllText(file1), Does.Contain("\"conversationId\":\"conv1\""));
            Assert.That(File.ReadAllText(file2), Does.Contain("hello-conv2"));
            Assert.That(File.ReadAllText(file2), Does.Contain("\"conversationId\":\"conv2\""));
        }

        [Test]
        public void ConversationId_Empty_WritesSharedDefaultFile()
        {
            var logger = new ChatTranscriptLogger(Path.Combine(_tempRoot, "logs"));
            var provider = new NotifyingProvider();
            logger.Attach(provider);

            provider.RaiseMessage("user", "default-entry");

            var file = Path.Combine(Path.Combine(_tempRoot, "logs"), ChatLogPaths.DefaultFileName);
            Assert.That(File.ReadAllText(file), Does.Contain("default-entry"));
        }

        private sealed class CapturingLogger : IAgentLogger
        {
            private readonly List<string> _errors;

            public CapturingLogger(List<string> errors) => _errors = errors;

            public void Info(string message) { }
            public void Warn(string message) { }
            public void Error(string message) { }
            public void Error(Exception exception, string message = null) => _errors.Add(message);
        }

        private sealed class NotifyingProvider : IAiProvider, IMessageNotifier, IPromptNotifier, IChatResponseNotifier
        {
            public event EventHandler<AiMessageEventArgs> MessageSent;
            public event EventHandler<PromptAssembledEventArgs> PromptAssembled;
            public event EventHandler<ChatResponseEventArgs> ResponseReceived;

            public void RaiseMessage(string role, string content)
                => MessageSent?.Invoke(this, new AiMessageEventArgs { Role = role, Content = content });

            public void RaisePrompt(string systemPrompt, IReadOnlyList<ChatMessageData> messages)
                => PromptAssembled?.Invoke(this, new PromptAssembledEventArgs { SystemPrompt = systemPrompt, Messages = messages });

            public void RaiseResponse(ChatResponse response)
                => ResponseReceived?.Invoke(this, new ChatResponseEventArgs
                {
                    Answer = response.Answer,
                    Reasoning = response.Reasoning,
                    FinishReason = response.FinishReason,
                    ToolCalls = response.ToolCalls
                });

            public Task<ChatResponse> ChatAsync(string message, CancellationToken cancellationToken = default)
                => Task.FromResult(new ChatResponse { Answer = "" });

            public Task<ChatResponse> ChatAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, CancellationToken cancellationToken = default)
                => Task.FromResult(new ChatResponse { Answer = "" });

            public Task<ChatResponse> ChatAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, IReadOnlyList<ToolDefinition> tools, CancellationToken cancellationToken = default)
                => Task.FromResult(new ChatResponse { Answer = "" });
        }
    }
}
