using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for <c>Agent.ChatHost.Extended</c>: the host must honor the provider
    /// configured on the Settings tab instead of forcing <c>StubRuntimeProvider</c>. Forcing the
    /// stub makes every message (including "Do it!!!") answer with the deterministic offline
    /// "Заглушка: ..." reply even when a valid OpenAI-compatible provider is configured.
    /// </summary>
    [TestFixture]
    public class AgentChatHostExtendedProviderGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string CodePath => Path.Combine(RepoRoot, "Agent.ChatHost.Extended", "MainWindow.xaml.cs");

        [Test]
        public void MainWindow_UsesSettingsDrivenRuntime_NotStubRuntimeProvider()
        {
            var code = File.ReadAllText(CodePath);

            Assert.That(code, Does.Not.Contain("RuntimeProvider = new StubRuntimeProvider"),
                "Agent.ChatHost.Extended must not force StubRuntimeProvider; it must use the settings-driven runtime so a configured OpenAI-compatible provider is honored.");
        }

        [Test]
        public void MainWindow_BuildsChatThroughAgentChatControlRun()
        {
            var code = File.ReadAllText(CodePath);

            Assert.That(code, Does.Contain("Chat.Run()"),
                "Agent.ChatHost.Extended must build the chat through AgentChatControl.Run so the control's default settings-driven runtime applies.");
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "Agent.Toolkit.Wpf")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "Agent.Tests")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate the AgentShared repository root.");
        }
    }
}
