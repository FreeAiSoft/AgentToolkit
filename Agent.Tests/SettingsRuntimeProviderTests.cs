using System;

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Agent.Core.AgentTools;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Services;
using Agent.Models;
using Agent.Tests.Fakes;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the settings-driven runtime used by the standalone chat host: a configured provider
    /// must be used instead of the deterministic stub, while an unconfigured provider still falls
    /// back to the stub answer.
    /// </summary>
    [TestFixture]
    public class SettingsRuntimeProviderTests
    {
        [Test]
        public async Task CreateRunner_WithConfiguredProvider_UsesRealProvider()
        {
            var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ProviderId = "openai",
                ApiKey = "sk-test",
                Model = "gpt-test"
            }));
            settings.Run();

            var fake = new FakeStreamingAiProvider((call, progress, ct) =>
            {
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "real answer" });
                progress.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "real answer" });
                return Task.FromResult(new ChatResponse { Answer = "real answer" });
            });

            var provider = new SettingsRuntimeProvider(settings, aiProviderFactory: _ => fake);
            var runner = provider.CreateRunner();

            var result = await runner.RunAsync("hello", AgentMode.Act, CancellationToken.None, new Progress<ChatStreamDelta>(_ => { }));

            Assert.That(result.FinalText, Is.EqualTo("real answer"));
            Assert.That(fake.StreamCalls, Is.EqualTo(1));
        }

        [Test]
        public async Task CreateRunner_WithoutApiKey_FallsBackToStub()
        {
            var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ProviderId = "openai",
                ApiKey = ""
            }));
            settings.Run();

            var provider = new SettingsRuntimeProvider(settings);
            var runner = provider.CreateRunner();

            var result = await runner.RunAsync("ты утл", AgentMode.Act, CancellationToken.None);

            Assert.That(result.FinalText, Does.Contain("Заглушка"));
        }

        [Test]
        public async Task CreateRunner_DefaultRegistry_ExposesNativeToolsInPlan()
        {
            var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ProviderId = "openai",
                ApiKey = "sk-test",
                Model = "gpt-test"
            }));
            settings.Run();

            var fake = new CapturingAiProvider();
            var provider = new SettingsRuntimeProvider(settings, aiProviderFactory: _ => fake);
            var runner = provider.CreateRunner();

            await runner.RunAsync("hello", AgentMode.Plan, CancellationToken.None, new Progress<ChatStreamDelta>(_ => { }));

            Assert.That(fake.LastSystemPrompt, Does.Contain("read_files"));
            Assert.That(fake.LastSystemPrompt, Does.Contain("list_files"));
            Assert.That(fake.LastSystemPrompt, Does.Not.Contain("Available tools:\n(none)"));
            Assert.That(fake.LastTools, Is.Not.Null);
            Assert.That(fake.LastTools.Select(t => t.Name), Does.Contain("read_files"));
            Assert.That(fake.LastTools.Select(t => t.Name), Does.Contain("list_files"));
        }

        [Test]
        public async Task CreateRunner_DefaultRegistry_AppliesDisabledTools()
        {
            var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ProviderId = "openai",
                ApiKey = "sk-test",
                Model = "gpt-test",
                DisabledAgentTools = new List<string> { "git_status" }
            }));
            settings.Run();

            var fake = new CapturingAiProvider();
            var provider = new SettingsRuntimeProvider(settings, aiProviderFactory: _ => fake);
            var runner = provider.CreateRunner();

            await runner.RunAsync("hello", AgentMode.Plan, CancellationToken.None, new Progress<ChatStreamDelta>(_ => { }));

            Assert.That(fake.LastSystemPrompt, Does.Not.Contain("git_status"));
            Assert.That(fake.LastTools.Select(t => t.Name), Does.Not.Contain("git_status"));
        }

        [Test]
        public async Task CreateRunner_AdditionalReadPaths_FlowIntoPrompt()
        {
            var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ProviderId = "openai",
                ApiKey = "sk-test",
                Model = "gpt-test",
                AdditionalReadPaths = new List<string> { @"C:\work\logs" }
            }));
            settings.Run();

            var fake = new CapturingAiProvider();
            var provider = new SettingsRuntimeProvider(settings, aiProviderFactory: _ => fake);
            var runner = provider.CreateRunner();

            await runner.RunAsync("hello", AgentMode.Plan, CancellationToken.None, new Progress<ChatStreamDelta>(_ => { }));

            Assert.That(fake.LastSystemPrompt, Does.Contain(@"C:\work\logs"));
            Assert.That(fake.LastSystemPrompt, Does.Not.Contain("Allowed read paths (Plan mode). You may read files only inside these paths:\n(none)"));
        }


        [Test]
        public void CreateRunner_AttachesChatLogger_ToConfiguredDirectory()
        {
            var temp = Path.Combine(Path.GetTempPath(), "srp_chatlog", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
                {
                    ProviderId = "openai",
                    ApiKey = "sk-test",
                    Model = "gpt-test",
                    LogDirectory = temp
                }));
                settings.Run();

                var fake = new CapturingAiProvider();
                var provider = new SettingsRuntimeProvider(settings, aiProviderFactory: _ => fake);
                provider.CreateRunner();

                var file = Path.Combine(temp, ChatLogPaths.DefaultFileName);
                Assert.That(File.Exists(file), Is.True, "CreateRunner must attach the chat transcript logger.");
                Assert.That(File.ReadAllText(file), Does.Contain("\"kind\":\"session\""));
            }
            finally
            {
                try { Directory.Delete(temp, recursive: true); } catch { }
            }
        }

        [Test]
        public void ConversationId_ForwardsToChatTranscriptScope()
        {
            var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ProviderId = "openai",
                ApiKey = "sk-test",
                Model = "gpt-test"
            }));
            settings.Run();

            var provider = new SettingsRuntimeProvider(settings, aiProviderFactory: _ => new CapturingAiProvider());
            var scope = (IConversationTranscriptScope)provider;

            scope.ConversationId = "conv-42";

            Assert.That(scope.ConversationId, Is.EqualTo("conv-42"));
        }

        [Test]
        public void CreateRunner_InjectedDependencies_MergesRepositoryRootAndAdditionalReadPaths()
        {
            var temp = Path.Combine(Path.GetTempPath(), "srp_deps", Guid.NewGuid().ToString("N"));
            var root = Path.Combine(temp, "repo");
            var existing = Path.Combine(temp, "existing");
            var extra = Path.Combine(temp, "extra");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(existing);
            Directory.CreateDirectory(extra);
            try
            {
                var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
                {
                    ProviderId = "openai",
                    ApiKey = "sk-test",
                    Model = "gpt-test",
                    LogDirectory = Path.Combine(temp, "logs"),
                    AdditionalReadPaths = new List<string> { extra }
                }));
                settings.Run();

                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { existing }
                };

                var provider = new SettingsRuntimeProvider(
                    settings,
                    dependencies: deps,
                    aiProviderFactory: _ => new CapturingAiProvider(),
                    solutionPathProvider: new FakeSolutionPathProvider(root));
                provider.CreateRunner();

                Assert.That(deps.AllowedReadPaths, Does.Contain(existing), "existing injected read roots must be preserved.");
                Assert.That(deps.AllowedReadPaths, Does.Contain(root), "repository/solution root must be merged into read roots.");
                Assert.That(deps.AllowedReadPaths, Does.Contain(extra), "AdditionalReadPaths must be merged even for injected dependencies.");
            }
            finally
            {
                try { Directory.Delete(temp, recursive: true); } catch { }
            }
        }

        [Test]
        public void CreateRunner_InjectedDependencies_LogsResolvedDependenciesDetails()
        {
            var temp = Path.Combine(Path.GetTempPath(), "srp_deps_log", Guid.NewGuid().ToString("N"));
            var root = Path.Combine(temp, "repo");
            var extra = Path.Combine(temp, "extra");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(extra);
            try
            {
                var logger = new CapturingLogger();
                var settings = new SettingsModel(new CapturingSettingsStore(new SettingsData
                {
                    ProviderId = "openai",
                    ApiKey = "sk-test",
                    Model = "gpt-test",
                    LogDirectory = Path.Combine(temp, "logs"),
                    AdditionalReadPaths = new List<string> { extra }
                }));
                settings.Run();

                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root }
                };

                var provider = new SettingsRuntimeProvider(
                    settings,
                    dependencies: deps,
                    aiProviderFactory: _ => new CapturingAiProvider(),
                    solutionPathProvider: new FakeSolutionPathProvider(root),
                    logger: logger);
                provider.CreateRunner();

                var line = logger.Infos.FirstOrDefault(i => i.Contains("dependencies resolved"));
                Assert.That(line, Is.Not.Null, "CreateRunner must log the resolved dependencies.");
                Assert.That(line, Does.Contain("repositoryRoot="));
                Assert.That(line, Does.Contain("skillsPath="));
                Assert.That(line, Does.Contain("additionalReadPaths="));
                Assert.That(line, Does.Contain("logger="));
                Assert.That(line, Does.Contain("logger=CapturingLogger"));
            }
            finally
            {
                try { Directory.Delete(temp, recursive: true); } catch { }
            }
        }

        private sealed class CapturingAiProvider : IAiProvider, IStreamingAiProvider
        {
            public string LastSystemPrompt { get; private set; }
            public IReadOnlyList<ToolDefinition> LastTools { get; private set; }

            public Task<ChatResponse> ChatAsync(string message, CancellationToken cancellationToken = default)
                => Task.FromResult(Ok());

            public Task<ChatResponse> ChatAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, CancellationToken cancellationToken = default)
            {
                LastSystemPrompt = systemPrompt;
                return Task.FromResult(Ok());
            }

            public Task<ChatResponse> ChatAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, IReadOnlyList<ToolDefinition> tools, CancellationToken cancellationToken = default)
            {
                LastSystemPrompt = systemPrompt;
                LastTools = tools;
                return Task.FromResult(Ok());
            }

            public Task<ChatResponse> ChatStreamingAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, IProgress<ChatStreamDelta> progress, CancellationToken cancellationToken = default)
            {
                LastSystemPrompt = systemPrompt;
                return Task.FromResult(Ok());
            }

            public Task<ChatResponse> ChatStreamingAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, IReadOnlyList<ToolDefinition> tools, IProgress<ChatStreamDelta> progress, CancellationToken cancellationToken = default)
            {
                LastSystemPrompt = systemPrompt;
                LastTools = tools;
                progress?.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentBegin, SegmentId = "c1" });
                progress?.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentDelta, Text = "ok" });
                progress?.Report(new ChatStreamDelta { Phase = ChatStreamPhase.ContentEnd, Text = "ok" });
                return Task.FromResult(Ok());
            }

            private static ChatResponse Ok() => new ChatResponse { Answer = "ok" };
        }

        private sealed class CapturingSettingsStore : ISettingsStore
        {
            private SettingsData _data;

            public CapturingSettingsStore(SettingsData data) => _data = data ?? new SettingsData();

            public SettingsData Load() => _data;

            public void Save(SettingsData settings) => _data = settings;
        }

        private sealed class CapturingLogger : IAgentLogger
        {
            public readonly List<string> Infos = new List<string>();
            public readonly List<string> Warns = new List<string>();
            public readonly List<string> Errors = new List<string>();

            public void Info(string message) => Infos.Add(message);
            public void Warn(string message) => Warns.Add(message);
            public void Error(string message) => Errors.Add(message);
            public void Error(Exception exception, string message = null) => Errors.Add(message ?? exception?.Message ?? "");
        }

        private sealed class FakeSolutionPathProvider : ISolutionPathProvider
        {
            private readonly string _root;

            public FakeSolutionPathProvider(string root) => _root = root;

            public string GetSolutionDirectory() => _root;
        }

    }
}
