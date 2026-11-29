using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the per-conversation chat log UX. The shared
    /// <c>SettingsControl</c> must expose an "Open folder" button bound to
    /// <c>SettingsModel.OpenChatLogFolderCommand</c> so users can reach the folder where each
    /// conversation writes its own <c>chat-&lt;id&gt;.log</c>.
    /// </summary>
    [TestFixture]
    public class SettingsChatLogOpenFolderGuardTests
    {
        private static string XamlPath => Path.Combine(FindRepoRoot(), "Agent.Toolkit.Wpf", "Controls", "SettingsControl.xaml");

        [Test]
        public void SettingsControl_Xaml_HostsOpenFolderButton()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"OpenChatLogFolderButton\""),
                "SettingsControl.xaml must host an OpenChatLogFolderButton.");
            Assert.That(xaml, Does.Contain("Content=\"Open folder\""),
                "The chat-log folder button must be labelled \"Open folder\".");
            Assert.That(xaml, Does.Contain("CommandParameter=\"OpenChatLogFolderCommand\""),
                "The open-folder button must invoke SettingsModel.OpenChatLogFolderCommand.");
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
