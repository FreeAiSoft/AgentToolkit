using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the dark-theme context menu fix. WPF's built-in TextBox context menu
    /// (Cut/Copy/Paste) paints with the system light palette and ignores the active theme, so
    /// without the implicit ContextMenu/MenuItem/Separator styles in ImplicitControlStyles.xaml it stays light
    /// in dark mode (the stock TextBox menu is handled by TextBoxContextMenuTheme). This test pins the XAML-declared menu chrome to the Theme.* palette.
    /// </summary>
    [TestFixture]
    public class ContextMenuThemeGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string ShieldPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Styles", "ImplicitControlStyles.xaml");

        [Test]
        public void AgentTheme_DefinesImplicitContextMenuStyle()
        {
            var xaml = File.ReadAllText(ShieldPath);
            Assert.That(xaml, Does.Contain("TargetType=\"ContextMenu\""),
                "ImplicitControlStyles.xaml must define the implicit ContextMenu style for XAML-declared menus.");
        }

        [Test]
        public void ContextMenuStyle_UsesThemePaletteBrushes()
        {
            var style = ExtractStyle(File.ReadAllText(ShieldPath), "ContextMenu");

            Assert.That(style, Does.Contain("Property=\"Background\" Value=\"{DynamicResource Theme.Panel}\""),
                "ContextMenu background must use Theme.Panel.");
            Assert.That(style, Does.Contain("Property=\"Foreground\" Value=\"{DynamicResource Theme.Text}\""),
                "ContextMenu foreground must use Theme.Text.");
            Assert.That(style, Does.Contain("Property=\"BorderBrush\" Value=\"{DynamicResource Theme.Border}\""),
                "ContextMenu border must use Theme.Border.");
        }

        [Test]
        public void AgentTheme_DefinesImplicitMenuItemStyle()
        {
            var xaml = File.ReadAllText(ShieldPath);
            Assert.That(xaml, Does.Contain("TargetType=\"MenuItem\""),
                "ImplicitControlStyles.xaml must define the implicit MenuItem style so menu entries follow the theme.");
        }

        [Test]
        public void MenuItemStyle_UsesThemePaletteBrushes()
        {
            var style = ExtractStyle(File.ReadAllText(ShieldPath), "MenuItem");

            Assert.That(style, Does.Contain("Property=\"Foreground\" Value=\"{DynamicResource Theme.Text}\""),
                "MenuItem foreground must use Theme.Text.");
            Assert.That(style, Does.Contain("Property=\"IsHighlighted\" Value=\"True\""),
                "MenuItem must define a highlighted state.");
            Assert.That(style, Does.Contain("Value=\"{DynamicResource Theme.ControlHover}\""),
                "MenuItem highlight must use Theme.ControlHover.");
        }

        [Test]
        public void AgentTheme_DefinesImplicitSeparatorStyle()
        {
            var xaml = File.ReadAllText(ShieldPath);
            Assert.That(xaml, Does.Contain("TargetType=\"Separator\""),
                "ImplicitControlStyles.xaml must define the implicit Separator style so menu separators follow the theme.");
        }

        [Test]
        public void SeparatorStyle_UsesThemePaletteBrushes()
        {
            var style = ExtractStyle(File.ReadAllText(ShieldPath), "Separator");

            Assert.That(style, Does.Contain("Property=\"Background\" Value=\"{DynamicResource Theme.Border}\""),
                "Separator background must use Theme.Border.");
        }

        private static string ExtractStyle(string xaml, string targetType)
        {
            var match = Regex.Match(xaml, $@"<Style\s+TargetType=""{targetType}"">(?<body>.*?)</Style>", RegexOptions.Singleline);
            Assert.That(match.Success, Is.True, $"Could not locate the {targetType} style in ImplicitControlStyles.xaml.");
            return match.Value;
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
