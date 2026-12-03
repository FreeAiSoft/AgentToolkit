using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the consolidated log folder setting. The shared
    /// <c>SettingsControl</c> must bind the directory to <c>SettingsModel.LogDirectory</c>
    /// and expose the folder-picker command, otherwise the user cannot change where the
    /// diagnostics and transcript logs are written.
    /// </summary>
    [TestFixture]
    public class SettingsChatLogFolderBindingGuardTests
    {
        private static string XamlPath => Path.Combine(FindRepoRoot(), "Agent.Toolkit.Wpf", "Controls", "SettingsControl.xaml");

        [Test]
        public void SettingsControl_Xaml_BindsLogDirectory()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"LogDirectoryBox\""),
                "SettingsControl.xaml must host a LogDirectoryBox.");
            Assert.That(xaml, Does.Contain("Text=\"{Binding Settings.LogDirectory, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\""),
                "The log folder box must bind TwoWay to SettingsModel.LogDirectory.");
            Assert.That(xaml, Does.Contain("CommandParameter=\"BrowseLogFolderCommand\""),
                "The browse button must invoke SettingsModel.BrowseLogFolderCommand.");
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
