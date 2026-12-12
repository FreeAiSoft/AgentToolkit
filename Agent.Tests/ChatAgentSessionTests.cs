using System;
using System.Collections.Generic;

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Agent.Core.AgentTools;
using Agent.Core.Context;
using Agent.Core.Models;
using Agent.Core.Contracts;
using Agent.Core.Services;

using Agent.Models;
using Agent.Tests.Fakes;

namespace Agent.Tests
{
    [TestFixture]
    public class ChatAgentSessionTests
    {
        private static AgentRunner CreateRunner(FakeStreamingAiProvider provider, ContextBudget budget, string compactPrompt = null)
        {
            return new AgentRunner(
                provider,
                new AgentToolRegistry(),
                _ => "system prompt",
                budget ?? new ContextBudget { MaxIterations = 4 },
                compactPrompt ?? "Summarize the conversation.",
                ToolCallingMode.JsonChat,
                AgentPermissions.All,
                null);
        }

        private static ChatAgentSession CreateSession(
            ChatModel model,
            FakeStreamingAiProvider provider,
            FakeChatHostActions actions,
            ContextBudget budget = null,
            string compactPrompt = null)
        {
            var effectiveBudget = budget ?? new ContextBudget { MaxIterations = 4 };
            var runtime = new FakeAgentRuntimeProvider(
                () => CreateRunner(provider, effectiveBudget, compactPrompt),
                effectiveBudget,
                compactPrompt);

            return new ChatAgentSession(model, runtime, actions);
        }

        private static ToolCallProgressTracker AttachToolTracker(ChatModel model)
        {
            var tracker = new ToolCallProgressTracker(() => model.Messages, action => action());
            tracker.Attach();
            return tracker;
        }

        [Test]
        public async Task SendAsync_Success_SetsIdlePhaseAndNoResumableRun()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "hello" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "hello" });
                return Task.FromResult(new ChatResponse { Answer = "hello" });
            });

            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions);

            await session.SendAsync("hi", null);

            Assert.That(session.IsRunning, Is.False);
            Assert.That(model.Phase, Is.EqualTo(AgentPhase.Idle));
            Assert.That(model.HasResumableRun, Is.False);

            Assert.That(model.Messages.Count, Is.EqualTo(2));
            Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerPlan));
            Assert.That(model.Messages[1].Text, Is.EqualTo("hello"));
            Assert.That(model.Messages[1].IsPartial, Is.False);
        }

        [Test]
        public async Task SendAsync_JsonFinalContent_ShowsParsedText()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var json = "{\"action\":\"final\",\"text\":\"Привет\"}";
            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = json });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = json });
                return Task.FromResult(new ChatResponse { Answer = json });
            });

            var session = CreateSession(model, provider, new FakeChatHostActions());
            await session.SendAsync("hi", null);

            Assert.That(model.Messages.Count, Is.EqualTo(2));
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerPlan));
            Assert.That(model.Messages[1].Text, Is.EqualTo("Привет"));
        }

        [Test]
        public async Task SendAsync_SubmitAndExitFinal_ShowsSingleResultAnswerWithoutToolCard()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var registry = new AgentToolRegistry();
            registry.Register(new AgentTool("submit_and_exit", "submit", "{}", mutates: false,
                (a, c) => Task.FromResult("The summary result"),
                completesRun: true));

            var jsonToolCall = "{\"action\":\"tool_call\",\"tool\":\"submit_and_exit\",\"arguments\":{\"summary\":\"The summary result\",\"verified\":true}}";

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = jsonToolCall });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = jsonToolCall });
                return Task.FromResult(new ChatResponse { Answer = jsonToolCall });
            });

            var budget = new ContextBudget { MaxIterations = 4 };
            var runner = new AgentRunner(provider, registry, _ => "system prompt", budget, null, ToolCallingMode.JsonChat, AgentPermissions.All, null);
            var runtime = new FakeAgentRuntimeProvider(() => runner, budget);
            var session = new ChatAgentSession(model, runtime, new FakeChatHostActions());

            var tracker = AttachToolTracker(model);
            try
            {
                await session.SendAsync("hi", null);

                var finalAnswers = model.Messages
                    .Where(m => m.Kind == ChatMessageKind.ResultAnswerPlan || m.Kind == ChatMessageKind.ResultAnswerAct)
                    .ToList();

                Assert.Multiple(() =>
                {
                    Assert.That(finalAnswers.Count, Is.EqualTo(1), "submit_and_exit summary should be shown as a single final-answer card");
                    if (finalAnswers.Count == 1)
                        Assert.That(finalAnswers[0].Text, Is.EqualTo("The summary result"));
                    Assert.That(model.Messages.Any(m => m.Kind == ChatMessageKind.ToolCall && ((ToolCallPayload)m.Payload).ToolName == "submit_and_exit"), Is.False, "submit_and_exit must not be shown as a tool-call card");
                });
            }
            finally
            {
                tracker.Detach();
            }
        }

        [Test]
        public async Task SendAsync_NativeContentWithSubmitAndExit_ShowsSingleFinalAnswer()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var registry = new AgentToolRegistry();
            registry.Register(new AgentTool("submit_and_exit", "submit", "{}", mutates: false,
                (a, c) => Task.FromResult("The summary result"),
                completesRun: true));

            var content = "Преамбула перед завершением";

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = content });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = content });
                return Task.FromResult(new ChatResponse
                {
                    Answer = content,
                    ToolCalls = new List<NativeToolCall>
                    {
                        new NativeToolCall { Id = "call_1", Name = "submit_and_exit" }
                    }
                });
            });

            var budget = new ContextBudget { MaxIterations = 4 };
            var runner = new AgentRunner(provider, registry, _ => "system prompt", budget, null, ToolCallingMode.Native, AgentPermissions.All, null);
            var runtime = new FakeAgentRuntimeProvider(() => runner, budget);
            var session = new ChatAgentSession(model, runtime, new FakeChatHostActions());

            var tracker = AttachToolTracker(model);
            try
            {
                await session.SendAsync("hi", null);

                var finalAnswers = model.Messages
                    .Where(m => m.Kind == ChatMessageKind.ResultAnswerPlan || m.Kind == ChatMessageKind.ResultAnswerAct)
                    .ToList();

                Assert.Multiple(() =>
                {
                    Assert.That(finalAnswers.Count, Is.EqualTo(1), "content preamble + submit_and_exit must produce a single final-answer card");
                    if (finalAnswers.Count == 1)
                        Assert.That(finalAnswers[0].Text, Is.EqualTo("The summary result"), "the submit_and_exit summary should be the single final answer");
                    Assert.That(model.Messages.Any(m => m.Kind == ChatMessageKind.ToolCall && ((ToolCallPayload)m.Payload).ToolName == "submit_and_exit"), Is.False, "submit_and_exit must not be shown as a tool-call card");
                });
            }
            finally
            {
                tracker.Detach();
            }
        }

        [Test]
        public async Task SendAsync_NativeSubmitAndExitWithoutContent_WithDispatcherContext_ShowsSingleFinalAnswer()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var registry = new AgentToolRegistry();
            registry.Register(new AgentTool("submit_and_exit", "submit", "{}", mutates: false,
                (a, c) => Task.FromResult("The summary result"),
                completesRun: true));

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
                Task.FromResult(new ChatResponse
                {
                    Answer = null,
                    ToolCalls = new List<NativeToolCall>
                    {
                        new NativeToolCall { Id = "call_1", Name = "submit_and_exit" }
                    }
                }));

            var budget = new ContextBudget { MaxIterations = 4 };
            var runner = new AgentRunner(provider, registry, _ => "system prompt", budget, null,
                ToolCallingMode.Native, AgentPermissions.All, null);
            var runtime = new FakeAgentRuntimeProvider(() => runner, budget);
            var session = new ChatAgentSession(model, runtime, new FakeChatHostActions());

            var dispatcher = new ManualDispatcherSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(dispatcher);
            try
            {
                await session.SendAsync("hi", null);
                dispatcher.Drain();

                var finalAnswers = model.Messages
                    .Where(m => m.Kind == ChatMessageKind.ResultAnswerPlan || m.Kind == ChatMessageKind.ResultAnswerAct)
                    .ToList();

                Assert.Multiple(() =>
                {
                    Assert.That(finalAnswers.Count, Is.EqualTo(1),
                        "duplicate TurnEnd deltas must not add two final-answer cards");
                    if (finalAnswers.Count == 1)
                        Assert.That(finalAnswers[0].Text, Is.EqualTo("The summary result"));
                });
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [Test]
        public async Task SendAsync_NativeTextWithToolCallThenFinal_ShowsSingleFinalAnswer()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var registry = new AgentToolRegistry();
            registry.Register(new AgentTool("dummy_tool", "dummy", "{}", mutates: false,
                (a, c) => Task.FromResult("tool-result")));

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                if (call == 1 || call == 2)
                {
                    var preamble = "Преамбула " + call;
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c" + call });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = preamble });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = preamble });
                    return Task.FromResult(new ChatResponse
                    {
                        Answer = preamble,
                        FinishReason = "tool_calls",
                        ToolCalls = new List<NativeToolCall>
                        {
                            new NativeToolCall { Id = "call_" + call, Name = "dummy_tool" }
                        }
                    });
                }

                var final = "Финальный ответ";
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c3" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = final });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = final });
                return Task.FromResult(new ChatResponse { Answer = final, FinishReason = "stop" });
            });

            var budget = new ContextBudget { MaxIterations = 6 };
            var runner = new AgentRunner(provider, registry, _ => "system prompt", budget, null,
                ToolCallingMode.Native, AgentPermissions.All, null);
            var runtime = new FakeAgentRuntimeProvider(() => runner, budget);
            var session = new ChatAgentSession(model, runtime, new FakeChatHostActions());

            var tracker = AttachToolTracker(model);
            try
            {
                await session.SendAsync("hi", null);

                var finalAnswers = model.Messages
                    .Where(m => m.Kind == ChatMessageKind.ResultAnswerPlan || m.Kind == ChatMessageKind.ResultAnswerAct)
                    .ToList();

                var preambles = model.Messages
                    .Where(m => m.Kind == ChatMessageKind.AgentText)
                    .ToList();

                Assert.Multiple(() =>
                {
                    Assert.That(finalAnswers.Count, Is.EqualTo(1),
                        "text preambles + tool calls must not each render as a final answer");
                    if (finalAnswers.Count == 1)
                        Assert.That(finalAnswers[0].Text, Is.EqualTo("Финальный ответ"));
                    Assert.That(preambles.Count, Is.EqualTo(2),
                        "each text preamble must stay visible as a plain agent-text card");
                    if (preambles.Count == 2)
                    {
                        Assert.That(preambles[0].Text, Is.EqualTo("Преамбула 1"));
                        Assert.That(preambles[1].Text, Is.EqualTo("Преамбула 2"));
                    }
                });
            }
            finally
            {
                tracker.Detach();
            }
        }

        [Test]
        public async Task SendAsync_JsonFinal_ProducesExactlyOneResultAnswerCard()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var json = "{\"action\":\"final\",\"text\":\"Привет\"}";
            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = json });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = json });
                return Task.FromResult(new ChatResponse { Answer = json });
            });

            var session = CreateSession(model, provider, new FakeChatHostActions());
            await session.SendAsync("hi", null);

            var finalAnswers = model.Messages
                .Where(m => m.Kind == ChatMessageKind.ResultAnswerPlan || m.Kind == ChatMessageKind.ResultAnswerAct)
                .ToList();

            Assert.That(finalAnswers.Count, Is.EqualTo(1));
            Assert.That(finalAnswers[0].Text, Is.EqualTo("Привет"));
        }

        [Test]
        public async Task SendAsync_MaxTokensTruncatedThenRecovered_ShowsSingleFinalAnswer()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var truncated = "{\"action\":\"final\",\"text\":\"частич\"}";
            var complete = "{\"action\":\"final\",\"text\":\"полный ответ\"}";

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                if (call == 1)
                {
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = truncated });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = truncated });
                    return Task.FromResult(new ChatResponse { Answer = truncated, FinishReason = "length" });
                }

                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c2" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = complete });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = complete });
                return Task.FromResult(new ChatResponse { Answer = complete, FinishReason = "stop" });
            });

            var session = CreateSession(model, provider, new FakeChatHostActions());
            await session.SendAsync("hi", null);

            var finalAnswers = model.Messages
                .Where(m => m.Kind == ChatMessageKind.ResultAnswerPlan || m.Kind == ChatMessageKind.ResultAnswerAct)
                .ToList();

            Assert.That(finalAnswers.Count, Is.EqualTo(1), "truncated answer must be discarded before the max-tokens nudge re-streams the full answer");
            Assert.That(finalAnswers[0].Text, Is.EqualTo("полный ответ"));
        }

        [Test]
        public async Task SendAsync_ToolCallThenFinal_HidesIntermediateToolCallJson()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var registry = new AgentToolRegistry();
            registry.Register(new AgentTool("my_tool", "test tool", "{}", mutates: false, (a, c) => Task.FromResult("tool-result")));

            var jsonToolCall = "{\"action\":\"tool_call\",\"tool\":\"my_tool\",\"arguments\":{}}";
            var jsonFinal = "{\"action\":\"final\",\"text\":\"готово\"}";

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                if (call == 1)
                {
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = jsonToolCall });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = jsonToolCall });
                    return Task.FromResult(new ChatResponse { Answer = jsonToolCall });
                }

                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c2" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = jsonFinal });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = jsonFinal });
                return Task.FromResult(new ChatResponse { Answer = jsonFinal });
            });

            var budget = new ContextBudget { MaxIterations = 4 };
            var runtime = new FakeAgentRuntimeProvider(
                () => new AgentRunner(provider, registry, _ => "system prompt", budget, null, ToolCallingMode.JsonChat, AgentPermissions.All, null),
                budget);

            var session = new ChatAgentSession(model, runtime, new FakeChatHostActions());
            await session.SendAsync("hi", null);

            Assert.That(model.Messages.Count, Is.EqualTo(2));
            Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerPlan));
            Assert.That(model.Messages[1].Text, Is.EqualTo("готово"));
            Assert.That(model.Messages.Any(m => m.Text != null && m.Text.Contains("tool_call")), Is.False);
        }

        [Test]
        public async Task SendAsync_ToolCallWithReasoning_HidesJsonButKeepsReasoning()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var registry = new AgentToolRegistry();
            registry.Register(new AgentTool("my_tool", "test tool", "{}", mutates: false, (a, c) => Task.FromResult("tool-result")));

            var jsonToolCall = "{\"action\":\"tool_call\",\"tool\":\"my_tool\",\"arguments\":{}}";
            var jsonFinal = "{\"action\":\"final\",\"text\":\"готово\"}";

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                var reason = call == 1 ? "think-1" : "think-2";
                var content = call == 1 ? jsonToolCall : jsonFinal;
                var contentSegment = call == 1 ? "c1" : "c2";

                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ReasoningBegin, SegmentId = "r" + call });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ReasoningDelta, Text = reason });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ReasoningEnd, Text = reason });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = contentSegment });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = content });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = content });
                return Task.FromResult(new ChatResponse { Answer = content, Reasoning = reason });
            });

            var budget = new ContextBudget { MaxIterations = 4 };
            var runtime = new FakeAgentRuntimeProvider(
                () => new AgentRunner(provider, registry, _ => "system prompt", budget, null, ToolCallingMode.JsonChat, AgentPermissions.All, null),
                budget);

            var session = new ChatAgentSession(model, runtime, new FakeChatHostActions());
            await session.SendAsync("hi", null);

            // User + reasoning(turn 1) + reasoning(turn 2) + final answer; the raw tool-call JSON
            // card from turn 1 is removed from the transcript.
            Assert.That(model.Messages.Count, Is.EqualTo(4));
            Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.AgentText));
            Assert.That(model.Messages[1].Reasoning, Is.EqualTo("think-1"));
            Assert.That(model.Messages[1].Text, Is.EqualTo(""));
            Assert.That(model.Messages[2].Kind, Is.EqualTo(ChatMessageKind.AgentText));
            Assert.That(model.Messages[2].Reasoning, Is.EqualTo("think-2"));
            Assert.That(model.Messages[3].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerPlan));
            Assert.That(model.Messages[3].Text, Is.EqualTo("готово"));
            Assert.That(model.Messages.Any(m => m.Text != null && m.Text.Contains("tool_call")), Is.False);
        }
        [Test]
        public async Task SendAsync_DsmlToolCallThenFinal_HidesIntermediateToolCallCard()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var registry = new AgentToolRegistry();
            registry.Register(new AgentTool("my_tool", "test tool", "{}", mutates: false, (a, c) => Task.FromResult("tool-result")));

            var dsmlToolCall =
                "<invoke name=\"tool_call\">" +
                "<parameter name=\"tool\" string=\"true\">my_tool</parameter>" +
                "<parameter name=\"arguments\" string=\"false\">{}</parameter>" +
                "</invoke>";
            var jsonFinal = "{\"action\":\"final\",\"text\":\"готово\"}";

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                if (call == 1)
                {
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = dsmlToolCall });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = dsmlToolCall });
                    return Task.FromResult(new ChatResponse { Answer = dsmlToolCall });
                }

                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c2" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = jsonFinal });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = jsonFinal });
                return Task.FromResult(new ChatResponse { Answer = jsonFinal });
            });

            var budget = new ContextBudget { MaxIterations = 4 };
            var runtime = new FakeAgentRuntimeProvider(
                () => new AgentRunner(provider, registry, _ => "system prompt", budget, null, ToolCallingMode.JsonChat, AgentPermissions.All, null),
                budget);

            var session = new ChatAgentSession(model, runtime, new FakeChatHostActions());
            await session.SendAsync("hi", null);

            Assert.That(model.Messages.Count, Is.EqualTo(2));
            Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerPlan));
            Assert.That(model.Messages[1].Text, Is.EqualTo("готово"));
            Assert.That(model.Messages.Any(m => m.Text != null && m.Text.Contains("invoke")), Is.False);
        }





        [Test]
        public async Task SendAsync_ReasoningThenContent_KeepsAnswerInSeparateMessage()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ReasoningBegin, SegmentId = "r1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ReasoningDelta, Text = "think" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ReasoningEnd, Text = "think" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "answer" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "answer" });
                return Task.FromResult(new ChatResponse { Answer = "answer", Reasoning = "think" });
            });

            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions);

            await session.SendAsync("hi", null);

            Assert.That(model.Messages.Count, Is.EqualTo(3));
            Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));

            // Reasoning is its own message, never folded into the answer.
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.AgentText));
            Assert.That(model.Messages[1].Reasoning, Is.EqualTo("think"));
            Assert.That(model.Messages[1].Text, Is.EqualTo(""));
            Assert.That(model.Messages[1].IsThinking, Is.False);

            // The answer is a separate message with no reasoning.
            Assert.That(model.Messages[2].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerPlan));
            Assert.That(model.Messages[2].Reasoning, Is.EqualTo(""));
            Assert.That(model.Messages[2].Text, Is.EqualTo("answer"));
            Assert.That(model.Messages[2].IsPartial, Is.False);
        }

        [Test]
        public async Task SendAsync_InActMode_UsesResultAnswerAct()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            model.RestoreMode(AgentMode.Act);

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "done" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "done" });
                return Task.FromResult(new ChatResponse { Answer = "done" });
            });

            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions);

            await session.SendAsync("hi", null);

            Assert.That(model.Messages.Count, Is.EqualTo(2));
            Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerAct));
            Assert.That(model.Messages[1].Mode, Is.EqualTo("Act"));
            Assert.That(model.Messages[1].Text, Is.EqualTo("done"));
            Assert.That(model.Messages[1].IsPartial, Is.False);
        }

        [Test]
        public async Task SendAsync_InHelpMode_UsesResultAnswerHelp()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            model.RestoreMode(AgentMode.Help);

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "done" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "done" });
                return Task.FromResult(new ChatResponse { Answer = "done" });
            });

            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions);

            await session.SendAsync("hi", null);

            Assert.That(model.Messages.Count, Is.EqualTo(2));
            Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerHelp));
            Assert.That(model.Messages[1].Mode, Is.EqualTo("Help"));
            Assert.That(model.Messages[1].Text, Is.EqualTo("done"));
            Assert.That(model.Messages[1].IsPartial, Is.False);
        }


        [Test]
        public async Task SendAsync_WithDispatcherContext_DoesNotCloseContentBeforeDeltasAreApplied()
        {
            var model = new ChatModel(new FakeChatHistoryStore());

            var firstPosted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var allowMore = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var provider = new FakeStreamingAiProvider(async (call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "a" });
                firstPosted.TrySetResult(true);
                await allowMore.Task.ConfigureAwait(false);
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "bc" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd });
                return new ChatResponse { Answer = "abc" };
            });

            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions);

            var dispatcher = new ManualDispatcherSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(dispatcher);
            try
            {
                var turnTask = session.SendAsync("hi", null);

                await firstPosted.Task.ConfigureAwait(false);
                dispatcher.ProcessOne(); // ContentBegin -> opens the AgentText message (IsPartial = true)
                dispatcher.ProcessOne(); // ContentDelta "a"

                allowMore.TrySetResult(true);
                await turnTask.ConfigureAwait(false);

                // The turn has completed. Because every stream mutation, including the closing
                // TurnEnd, is marshalled through the dispatcher queue, the message is still open
                // here: its remaining deltas are queued, not applied early on another thread.
                Assert.That(model.Messages.Count, Is.EqualTo(2));
                Assert.That(model.Messages[1].IsPartial, Is.True);

                dispatcher.Drain();

                Assert.That(model.Messages.Count, Is.EqualTo(2));
                Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
                Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerPlan));
                Assert.That(model.Messages[1].Text, Is.EqualTo("abc"));
                Assert.That(model.Messages[1].IsPartial, Is.False);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [Test]
        public async Task SendAsync_WithReorderingContext_PreservesReportOrder()
        {
            var model = new ChatModel(new FakeChatHistoryStore());

            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "a" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "bc" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd });
                return Task.FromResult(new ChatResponse { Answer = "abc" });
            });

            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions);

            var reordering = new ReorderingSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(reordering);
            try
            {
                var turnTask = session.SendAsync("hi", null);
                await turnTask.ConfigureAwait(false);
                reordering.Drain();

                Assert.That(model.Messages.Count, Is.EqualTo(2));
                Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
                Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.ResultAnswerPlan));
                Assert.That(model.Messages[1].Text, Is.EqualTo("abc"));
                Assert.That(model.Messages[1].IsPartial, Is.False);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }


        [Test]
        public async Task SendAsync_WhileRunning_EnqueuesAndDrainsAfterTurn()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var provider = new FakeStreamingAiProvider(async (call, progress, ct) =>
            {
                if (call == 1)
                {
                    firstStarted.TrySetResult(true);
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "first" });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "first" });
                    await releaseFirst.Task.ConfigureAwait(false);
                    return new ChatResponse { Answer = "first" };
                }

                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c2" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "second" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "second" });
                return new ChatResponse { Answer = "second" };
            });

            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions);

            var firstSend = session.SendAsync("first", null);
            await firstStarted.Task.ConfigureAwait(false);

            var secondSend = session.SendAsync("second", null);
            Assert.That(secondSend.IsCompleted, Is.True);

            releaseFirst.TrySetResult(true);
            await firstSend.ConfigureAwait(false);

            Assert.That(model.Messages.Count, Is.EqualTo(4));
            Assert.That(model.Messages[0].Text, Is.EqualTo("first"));
            Assert.That(model.Messages[1].Text, Is.EqualTo("first"));
            Assert.That(model.Messages[2].Text, Is.EqualTo("second"));
            Assert.That(model.Messages[3].Text, Is.EqualTo("second"));
            Assert.That(model.Phase, Is.EqualTo(AgentPhase.Idle));
            Assert.That(model.HasResumableRun, Is.False);
        }

        [Test]
        public async Task CancelThenResume_SetsResumableAndContinues()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var provider = new FakeStreamingAiProvider(async (call, progress, ct) =>
            {
                if (call == 1)
                {
                    firstStarted.TrySetResult(true);
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                    progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "partial" });
                    await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                    return new ChatResponse { Answer = "unreachable" };
                }

                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c2" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "resumed" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "resumed" });
                return new ChatResponse { Answer = "resumed" };
            });

            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions);

            var sendTask = session.SendAsync("hi", null);
            await firstStarted.Task.ConfigureAwait(false);

            session.Cancel();
            await sendTask.ConfigureAwait(false);

            Assert.That(session.IsRunning, Is.False);
            Assert.That(model.Phase, Is.EqualTo(AgentPhase.Idle));
            Assert.That(model.HasResumableRun, Is.True);

            await session.ResumeAsync().ConfigureAwait(false);

            Assert.That(session.IsRunning, Is.False);
            Assert.That(model.Phase, Is.EqualTo(AgentPhase.Idle));
            Assert.That(model.HasResumableRun, Is.False);
            Assert.That(model.Messages.Last().Text, Is.EqualTo("resumed"));
        }

        [Test]
        public async Task CompactNowAsync_AppliesCondensedTranscript()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            model.EnsureActiveConversation();
            model.AppendMessage(new ChatMessage { Kind = ChatMessageKind.User, Text = "u1" });
            model.AppendMessage(new ChatMessage { Kind = ChatMessageKind.AgentText, Text = "a1" });
            model.AppendMessage(new ChatMessage { Kind = ChatMessageKind.User, Text = "u2" });
            model.AppendMessage(new ChatMessage { Kind = ChatMessageKind.AgentText, Text = "a2" });
            model.AppendMessage(new ChatMessage { Kind = ChatMessageKind.User, Text = "u3" });

            var provider = new FakeStreamingAiProvider(
                (call, progress, ct) => Task.FromResult(new ChatResponse { Answer = "" }),
                (messages, systemPrompt, ct) => Task.FromResult(new ChatResponse { Answer = "short summary" }));

            var budget = new ContextBudget { MaxIterations = 2, KeepRecentMessages = 2 };
            var actions = new FakeChatHostActions();
            var session = CreateSession(model, provider, actions, budget);

            await session.CompactNowAsync().ConfigureAwait(false);

            Assert.That(model.Messages.Count, Is.EqualTo(3));
            Assert.That(model.Messages[0].Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(model.Messages[0].Text, Does.Contain("short summary"));
            Assert.That(model.Messages[1].Kind, Is.EqualTo(ChatMessageKind.AgentText));
            Assert.That(model.Messages[1].Text, Is.EqualTo("a2"));
            Assert.That(model.Messages[2].Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(model.Messages[2].Text, Is.EqualTo("u3"));
        }

        [Test]
        public void RebuildRuntime_RecreatesRunnerFromProvider()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var provider = new FakeStreamingAiProvider(
                (call, progress, ct) => Task.FromResult(new ChatResponse { Answer = "ok" }));
            var createCount = 0;

            var runtime = new CountingRuntimeProvider(() =>
            {
                createCount++;
                return CreateRunner(provider, new ContextBudget { MaxIterations = 4 });
            });

            var session = new ChatAgentSession(model, runtime, new FakeChatHostActions());
            Assert.That(createCount, Is.EqualTo(1), "The session must create the initial runner.");

            session.RebuildRuntime();
            Assert.That(createCount, Is.EqualTo(2), "RebuildRuntime must recreate the runner so newly saved settings take effect.");
        }

        [Test]
        public async Task SendAsync_Success_RaisesTurnCompleted()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "hello" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "hello" });
                return Task.FromResult(new ChatResponse { Answer = "hello" });
            });

            var completed = 0;
            model.TurnCompleted += (_, __) => completed++;

            var session = CreateSession(model, provider, new FakeChatHostActions());
            await session.SendAsync("hi", null);

            Assert.That(completed, Is.EqualTo(1), "A successful turn must raise TurnCompleted exactly once.");
        }

        [Test]
        public async Task SendAsync_Cancelled_DoesNotRaiseTurnCompleted()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var provider = new FakeStreamingAiProvider(async (call, progress, ct) =>
            {
                firstStarted.TrySetResult(true);
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "partial" });
                await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                return new ChatResponse { Answer = "unreachable" };
            });

            var completed = 0;
            model.TurnCompleted += (_, __) => completed++;

            var session = CreateSession(model, provider, new FakeChatHostActions());
            var sendTask = session.SendAsync("hi", null);
            await firstStarted.Task.ConfigureAwait(false);

            session.Cancel();
            await sendTask.ConfigureAwait(false);

            Assert.That(completed, Is.EqualTo(0), "A cancelled turn must not raise TurnCompleted.");
        }

        [Test]
        public async Task SendAsync_Error_DoesNotRaiseTurnCompleted()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var provider = new FakeStreamingAiProvider((call, progress, ct) => throw new InvalidOperationException("boom"));

            var completed = 0;
            model.TurnCompleted += (_, __) => completed++;

            var session = CreateSession(model, provider, new FakeChatHostActions());
            await session.SendAsync("hi", null);

            Assert.That(completed, Is.EqualTo(0), "A failed turn must not raise TurnCompleted.");
        }

        [Test]
        public async Task SendAsync_ScopesTranscriptToActiveConversation()
        {
            var model = new ChatModel(new FakeChatHistoryStore());
            var provider = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "ok" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "ok" });
                return Task.FromResult(new ChatResponse { Answer = "ok" });
            });

            var budget = new ContextBudget { MaxIterations = 4 };
            var scoped = new ScopedRuntimeProvider(() => CreateRunner(provider, budget), budget);
            var session = new ChatAgentSession(model, scoped, new FakeChatHostActions());

            await session.SendAsync("hi", null);

            Assert.That(scoped.ConversationId, Is.EqualTo(model.ActiveConversationId));
            Assert.That(scoped.ConversationId, Is.Not.Empty);
        }


        private sealed class CountingRuntimeProvider : IAgentRuntimeProvider
        {
            private readonly Func<AgentRunner> _factory;

            public CountingRuntimeProvider(Func<AgentRunner> factory) => _factory = factory;

            public AgentRunner CreateRunner() => _factory();

            public ContextBudget Budget { get; } = new ContextBudget();

            public string CompactSystemPrompt { get; } = "Summarize the conversation.";
        }

        private sealed class ScopedRuntimeProvider : IAgentRuntimeProvider, IConversationTranscriptScope
        {
            private readonly Func<AgentRunner> _factory;

            public ScopedRuntimeProvider(Func<AgentRunner> factory, ContextBudget budget)
            {
                _factory = factory;
                Budget = budget;
                CompactSystemPrompt = "Summarize the conversation.";
            }

            public AgentRunner CreateRunner() => _factory();

            public ContextBudget Budget { get; }

            public string CompactSystemPrompt { get; }

            public string ConversationId { get; set; }
        }

        private sealed class ManualDispatcherSynchronizationContext : SynchronizationContext
        {
            private readonly System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback Callback, object State)> _queue =
                new System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback Callback, object State)>();

            public override void Post(SendOrPostCallback d, object state) => _queue.Enqueue((d, state));

            public override void Send(SendOrPostCallback d, object state) => d(state);

            public void ProcessOne()
            {
                if (_queue.TryDequeue(out var item))
                    item.Callback(item.State);
            }

            public void Drain()
            {
                while (_queue.TryDequeue(out var item))
                    item.Callback(item.State);
            }
        }

        private sealed class ReorderingSynchronizationContext : SynchronizationContext
        {
            private readonly Stack<(SendOrPostCallback Callback, object State)> _stack =
                new Stack<(SendOrPostCallback Callback, object State)>();

            public override void Post(SendOrPostCallback d, object state) => _stack.Push((d, state));

            public override void Send(SendOrPostCallback d, object state) => d(state);

            public void Drain()
            {
                while (_stack.Count > 0)
                {
                    var item = _stack.Pop();
                    item.Callback(item.State);
                }
            }
        }


    }
}
