using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the "Ask before each tool" setting location. The permission was moved
    /// out of <c>ChatControl</c>'s PermissionsOverlay into the shared <c>SettingsControl</c> General
    /// section, where it is persisted through the normal "Save settings" flow.
    /// </summary>
    [TestFixture]
    public class SettingsAskBeforeEachToolPlacementGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string ChatControlXamlPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatControl.xaml");

        private static string ChatControlCodePath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatControl.xaml.cs");

        private static string SettingsControlXamlPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "SettingsControl.xaml");

        [Test]
        public void ChatControl_Xaml_NoLongerHostsAskBeforeEachToolCheckBox()
        {
            var xaml = File.ReadAllText(ChatControlXamlPath);

            Assert.That(xaml, Does.Not.Contain("AskBeforeEachToolCheckBox"),
                "ChatControl.xaml must not host the AskBeforeEachToolCheckBox anymore; the setting lives in SettingsControl.xaml.");
        }

        [Test]
        public void ChatControl_CodeBehind_NoLongerReferencesAskBeforeEachToolCheckBox()
        {
            var code = File.ReadAllText(ChatControlCodePath);

            Assert.That(code, Does.Not.Contain("AskBeforeEachToolCheckBox"),
                "ChatControl.xaml.cs must not read or write AskBeforeEachToolCheckBox anymore.");
        }

        [Test]
        public void SettingsControl_Xaml_BindsAskBeforeEachTool()
        {
            var xaml = File.ReadAllText(SettingsControlXamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"AskBeforeEachToolCheckBox\""),
                "SettingsControl.xaml must host the AskBeforeEachToolCheckBox in the General section.");
            Assert.That(xaml, Does.Contain("IsChecked=\"{Binding Settings.AskBeforeEachTool, Mode=TwoWay}\""),
                "The AskBeforeEachTool checkbox must bind TwoWay to SettingsModel.AskBeforeEachTool.");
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
