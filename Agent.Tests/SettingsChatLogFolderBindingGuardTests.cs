using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the core chat transcript folder setting. The shared
    /// <c>SettingsControl</c> must bind the directory to <c>SettingsModel.ChatLogDirectory</c>
    /// and expose the folder-picker command, otherwise the user cannot change where the full chat
    /// transcript is written.
    /// </summary>
    [TestFixture]
    public class SettingsChatLogFolderBindingGuardTests
    {
        private static string XamlPath => Path.Combine(FindRepoRoot(), "Agent.Toolkit.Wpf", "Controls", "SettingsControl.xaml");

        [Test]
        public void SettingsControl_Xaml_BindsChatLogDirectory()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"ChatLogDirectoryBox\""),
                "SettingsControl.xaml must host a ChatLogDirectoryBox.");
            Assert.That(xaml, Does.Contain("Text=\"{Binding Settings.ChatLogDirectory, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\""),
                "The chat log directory box must bind TwoWay to SettingsModel.ChatLogDirectory.");
            Assert.That(xaml, Does.Contain("CommandParameter=\"BrowseChatLogFolderCommand\""),
                "The browse button must invoke SettingsModel.BrowseChatLogFolderCommand.");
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
