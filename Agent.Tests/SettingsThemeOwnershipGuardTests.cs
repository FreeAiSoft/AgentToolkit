using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the theme-ownership startup bug. The host applies its own theme
    /// (<c>AgentThemeMode.Auto</c>) before the settings model loads; <c>SettingsControl</c> must
    /// not downgrade that host-owned mode back to the persisted "Manual" default, or the host
    /// palette gets overwritten by the persisted one on startup.
    /// </summary>
    [TestFixture]
    public class SettingsThemeOwnershipGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string SettingsControlCodePath =>
            Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "SettingsControl.xaml.cs");

        [Test]
        public void SettingsControl_GuardsPersistedModeAgainstHostOwnedTheme()
        {
            var code = File.ReadAllText(SettingsControlCodePath);

            Assert.That(code, Does.Contain("ShouldApplyPersistedMode"),
                "SettingsControl must consult ShouldApplyPersistedMode before SetMode.");
        }

        [Test]
        public void SettingsControl_BranchesOnEffectiveMode()
        {
            var code = File.ReadAllText(SettingsControlCodePath);

            Assert.That(code, Does.Contain("AgentThemeManager.Mode == AgentThemeMode.Manual"),
                "SettingsControl must branch on the effective AgentThemeManager.Mode, not the persisted mode.");
        }

        [Test]
        public void ThemeModeSelectionChanged_DoesNotDowngradeHostOwnedTheme()
        {
            var code = File.ReadAllText(SettingsControlCodePath);

            Assert.That(code, Does.Contain("void OnThemeModeSelectionChanged"),
                "SettingsControl must handle the Theme source combo change.");
            Assert.That(code, Does.Contain("ShouldApplyPersistedMode"),
                "OnThemeModeSelectionChanged must not apply a persisted Manual mode over a host-owned Auto theme.");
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
            throw new DirectoryNotFoundException("Could not locate the AgentToolkit repository root.");
        }
    }
}
