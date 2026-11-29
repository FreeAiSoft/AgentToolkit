using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the completion-sound setting. The shared <c>SettingsControl</c>
    /// must expose a checkbox bound to <c>SettingsModel.PlayCompletionSound</c>, otherwise the
    /// user cannot disable the sound played at the end of a successful agent turn.
    /// </summary>
    [TestFixture]
    public class SettingsPlayCompletionSoundBindingGuardTests
    {
        private static string XamlPath => Path.Combine(FindRepoRoot(), "Agent.Toolkit.Wpf", "Controls", "SettingsControl.xaml");

        [Test]
        public void SettingsControl_Xaml_BindsPlayCompletionSound()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"PlayCompletionSoundCheckBox\""),
                "SettingsControl.xaml must host a PlayCompletionSoundCheckBox.");
            Assert.That(xaml, Does.Contain("IsChecked=\"{Binding Settings.PlayCompletionSound, Mode=TwoWay}\""),
                "The completion-sound checkbox must bind TwoWay to SettingsModel.PlayCompletionSound.");
        }

        [Test]
        public void SettingsControl_Xaml_BindsCompletionSound()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"CompletionSoundCombo\""),
                "SettingsControl.xaml must host a CompletionSoundCombo.");
            Assert.That(xaml, Does.Contain("SelectedIndex=\"{Binding Settings.CompletionSoundIndex, Mode=TwoWay}\""),
                "The completion-sound combo must bind TwoWay to SettingsModel.CompletionSoundIndex.");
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
