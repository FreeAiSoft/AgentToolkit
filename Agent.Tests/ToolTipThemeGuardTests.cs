using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the dark-theme tooltip fix. The implicit TextBlock style paints text
    /// with <c>Theme.Text</c>, so without an explicit tooltip background the system tooltip shows
    /// light text on a light background (white-on-white in dark mode). This test pins the tooltip
    /// chrome to the shared palette.
    /// </summary>
    [TestFixture]
    public class ToolTipThemeGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string ShieldPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Styles", "ImplicitControlStyles.xaml");

        [Test]
        public void ChatResources_DefinesImplicitToolTipStyle()
        {
            var xaml = File.ReadAllText(ShieldPath);
            Assert.That(xaml, Does.Contain("TargetType=\"ToolTip\""),
                "ImplicitControlStyles.xaml must define the implicit ToolTip style.");
        }

        [Test]
        public void ToolTipStyle_UsesThemePaletteBrushes()
        {
            var style = ExtractToolTipStyle(File.ReadAllText(ShieldPath));

            Assert.That(style, Does.Contain("Property=\"Background\" Value=\"{DynamicResource Theme.Control}\""),
                "ToolTip background must use Theme.Control.");
            Assert.That(style, Does.Contain("Property=\"Foreground\" Value=\"{DynamicResource Theme.Text}\""),
                "ToolTip foreground must use Theme.Text.");
            Assert.That(style, Does.Contain("Property=\"BorderBrush\" Value=\"{DynamicResource Theme.Border}\""),
                "ToolTip border must use Theme.Border.");
        }

        private static string ExtractToolTipStyle(string xaml)
        {
            var match = Regex.Match(xaml, @"<Style\s+TargetType=""ToolTip"">(?<body>.*?)</Style>", RegexOptions.Singleline);
            Assert.That(match.Success, Is.True, "Could not locate the ToolTip style in ImplicitControlStyles.xaml.");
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
