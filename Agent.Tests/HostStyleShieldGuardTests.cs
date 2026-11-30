using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the host-style shield. Every toolkit control must merge a dictionary
    /// that carries the full set of implicit control styles (<c>ImplicitControlStyles.xaml</c>), so a
    /// host's own App-level implicit styles (e.g. a host-wide <c>Style TargetType="Button"</c>) can
    /// never leak into the toolkit visuals. This pins both the shield contents and the fact that no
    /// control is left unshielded.
    /// </summary>
    [TestFixture]
    public class HostStyleShieldGuardTests
    {
        private static readonly string[] RequiredImplicitTargets =
        {
            "TextBlock", "TextBox", "PasswordBox", "Button", "ToggleButton", "CheckBox",
            "RadioButton", "ContextMenu", "MenuItem", "Separator", "GridSplitter",
            "TabControl", "TabItem", "ComboBox", "ComboBoxItem", "ListBox", "ListBoxItem",
            "ListView", "ListViewItem", "Expander", "Slider", "ProgressBar", "ToolTip",
        };

        private static string RepoRoot => FindRepoRoot();

        private static string ShieldPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Styles", "ImplicitControlStyles.xaml");

        private static string ControlsDir => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls");

        [Test]
        public void Shield_DefinesAllRequiredImplicitStyles()
        {
            var xaml = File.ReadAllText(ShieldPath);

            var failures = RequiredImplicitTargets
                .Where(t => !Regex.IsMatch(xaml, $@"<Style\s+TargetType=""{t}"">"))
                .ToList();

            Assert.That(failures, Is.Empty,
                "ImplicitControlStyles.xaml must define an implicit style (no x:Key) for every used control type:\n"
                + string.Join("\n", failures));
        }

        [Test]
        public void EveryControl_MergesAShieldDictionary()
        {
            var shieldSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "component/Styles/ImplicitControlStyles.xaml",
                "component/Styles/AgentTheme.xaml",
                "component/Styles/ChatResources.xaml",
            };

            var failures = new List<string>();
            foreach (var file in Directory.EnumerateFiles(ControlsDir, "*.xaml", SearchOption.AllDirectories))
            {
                var content = File.ReadAllText(file);
                if (!shieldSources.Any(content.Contains))
                    failures.Add(Relative(file));
            }

            Assert.That(failures, Is.Empty,
                "Every toolkit control must merge ImplicitControlStyles.xaml (directly or through AgentTheme.xaml / ChatResources.xaml):\n"
                + string.Join("\n", failures));
        }

        [Test]
        public void AgentThemeAndChatResources_ReachTheShield()
        {
            var chatResources = File.ReadAllText(Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Styles", "ChatResources.xaml"));
            Assert.That(chatResources, Does.Contain("component/Styles/ImplicitControlStyles.xaml"),
                "ChatResources.xaml must merge ImplicitControlStyles.xaml.");

            var agentTheme = File.ReadAllText(Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Styles", "AgentTheme.xaml"));
            Assert.That(agentTheme, Does.Contain("component/Styles/ChatResources.xaml"),
                "AgentTheme.xaml must merge ChatResources.xaml (which reaches ImplicitControlStyles.xaml).");
        }

        private static string Relative(string path) =>
            path.Substring(RepoRoot.Length + 1).Replace('\\', '/');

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
