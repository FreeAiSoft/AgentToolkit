using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the toolkit-owned chat toasts. <c>ChatControl</c>
    /// exposes <c>Show*Toast</c> / <c>HideToast</c> methods and renders its own
    /// <c>NotificationBanner</c> instances; hosts no longer inject
    /// toast content into the chat view.
    /// </summary>
    [TestFixture]
    public class ChatToastGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string EnumPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatToastSlot.cs");

        private static string XamlPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatControl.xaml");

        private static string CodePath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatControl.xaml.cs");

        [Test]
        public void ChatToastSlot_DeclaresAllSlots()
        {
            var code = File.ReadAllText(EnumPath);

            Assert.That(code, Does.Contain("VoiceError"), "ChatToastSlot must declare VoiceError.");
            Assert.That(code, Does.Contain("OptionsWarning"), "ChatToastSlot must declare OptionsWarning.");
            Assert.That(code, Does.Contain("CommitResult"), "ChatToastSlot must declare CommitResult.");
            Assert.That(code, Does.Contain("CheckpointRestoreError"), "ChatToastSlot must declare CheckpointRestoreError.");
            Assert.That(code, Does.Contain("PromptCacheLoss"), "ChatToastSlot must declare PromptCacheLoss.");
        }

        [Test]
        public void ChatControl_Xaml_OwnsToastBanners()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"VoiceErrorToast\""), "ChatControl must own the voice-error toast banner.");
            Assert.That(xaml, Does.Contain("x:Name=\"OptionsWarningToast\""), "ChatControl must own the options-warning toast banner.");
            Assert.That(xaml, Does.Contain("x:Name=\"CommitResultToast\""), "ChatControl must own the commit-result toast banner.");
            Assert.That(xaml, Does.Contain("x:Name=\"CheckpointRestoreErrorToast\""), "ChatControl must own the checkpoint-restore-error toast banner.");
            Assert.That(xaml, Does.Contain("x:Name=\"PromptCacheLossToast\""), "ChatControl must own the prompt-cache-loss toast banner.");

            Assert.That(xaml, Does.Contain("x:Name=\"CommitEditorSlot\""), "The commit-editor slot must remain a host ContentControl slot.");
            Assert.That(xaml, Does.Contain("x:Name=\"CreateRobotPanelSlot\""), "The create-robot slot must remain a host ContentControl slot.");
        }

        [Test]
        public void ChatControl_CodeBehind_DeclaresToastMethods()
        {
            var code = File.ReadAllText(CodePath);

            Assert.That(code, Does.Contain("public void ShowVoiceErrorToast(string message)"), "ChatControl must expose ShowVoiceErrorToast.");
            Assert.That(code, Does.Contain("public void ShowOptionsWarningToast(string message)"), "ChatControl must expose ShowOptionsWarningToast.");
            Assert.That(code, Does.Contain("public void ShowCommitResultToast(string message, bool success, int autoHideSeconds = 5)"), "ChatControl must expose ShowCommitResultToast.");
            Assert.That(code, Does.Contain("public void ShowCheckpointRestoreErrorToast(string message)"), "ChatControl must expose ShowCheckpointRestoreErrorToast.");
            Assert.That(code, Does.Contain("public void ShowPromptCacheLossToast(string message, int autoHideSeconds = 10)"), "ChatControl must expose ShowPromptCacheLossToast.");
            Assert.That(code, Does.Contain("public void HideToast(ChatToastSlot slot)"), "ChatControl must expose HideToast.");
            Assert.That(code, Does.Contain("SendToChatRequested"), "ChatControl must own the toast send-to-chat action.");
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
