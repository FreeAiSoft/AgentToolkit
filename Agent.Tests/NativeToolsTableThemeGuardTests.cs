using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the Settings → Native tools table. The ListView/GridView used there has
    /// no theme of its own, so without explicit templates the stock WPF chrome paints header hover/
    /// pressed and row hover/selection with a light system color while the text stays light in dark
    /// mode. This test pins those templates to the shared Theme.* palette and pins the mouse-wheel
    /// forwarding that keeps the page scrolling when the pointer is over a table.
    /// </summary>
    [TestFixture]
    public class NativeToolsTableThemeGuardTests
    {
        private static string SettingsControlPath => Path.Combine(FindRepoRoot(), "Agent.Toolkit.Wpf", "Controls", "SettingsControl.xaml");

        [Test]
        public void GridViewColumnHeaderStyle_UsesThemePaletteForHoverAndPressed()
        {
            var style = ExtractStyle(File.ReadAllText(SettingsControlPath), "GridViewColumnHeader");

            Assert.That(style, Does.Contain("Property=\"Template\""),
                "GridViewColumnHeader must override the default template.");
            Assert.That(style, Does.Contain("x:Name=\"PART_HeaderGripper\""),
                "GridViewColumnHeader template must keep PART_HeaderGripper so columns stay resizable.");
            Assert.That(style, Does.Contain("Property=\"IsMouseOver\""),
                "GridViewColumnHeader must have an IsMouseOver trigger.");
            Assert.That(style, Does.Contain("Value=\"{DynamicResource Theme.ControlHover}\""),
                "Header hover background must use Theme.ControlHover.");
            Assert.That(style, Does.Contain("Property=\"IsPressed\""),
                "GridViewColumnHeader must have an IsPressed trigger.");
            Assert.That(style, Does.Contain("Value=\"{DynamicResource Theme.ControlPressed}\""),
                "Header pressed background must use Theme.ControlPressed.");
        }

        [Test]
        public void ListViewItemStyle_UsesThemePaletteForHoverAndSelection()
        {
            var style = ExtractStyle(File.ReadAllText(SettingsControlPath), "ListViewItem");

            Assert.That(style, Does.Contain("GridViewRowPresenter"),
                "ListViewItem template must use GridViewRowPresenter to render grid columns.");
            Assert.That(style, Does.Contain("Columns=\"{TemplateBinding GridView.ColumnCollection}\""),
                "Rows must bind columns to the GridView.ColumnCollection attached property.");
            Assert.That(style, Does.Contain("Property=\"IsMouseOver\""),
                "ListViewItem must have an IsMouseOver trigger.");
            Assert.That(style, Does.Contain("Value=\"{DynamicResource Theme.ControlHover}\""),
                "Row hover background must use Theme.ControlHover.");
            Assert.That(style, Does.Contain("Property=\"IsSelected\""),
                "ListViewItem must have an IsSelected trigger.");
            Assert.That(style, Does.Contain("Value=\"{DynamicResource Theme.Accent}\""),
                "Selected row background must use Theme.Accent.");
        }

        [Test]
        public void NativeToolsTable_ForwardsMouseWheelToOuterScrollViewer()
        {
            var xaml = File.ReadAllText(SettingsControlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"NativeToolsScroll\""),
                "The Native tools tab outer ScrollViewer must be named NativeToolsScroll.");
            Assert.That(xaml, Does.Contain("PreviewMouseWheel=\"OnNativeToolsTablePreviewMouseWheel\""),
                "The Native tools table must forward its mouse wheel to the outer ScrollViewer.");
        }

        private static string ExtractStyle(string xaml, string targetType)
        {
            var match = Regex.Match(xaml, $@"<Style\s+TargetType=""{targetType}"">(?<body>.*?)</Style>", RegexOptions.Singleline);
            Assert.That(match.Success, Is.True, $"Could not locate the {targetType} style in SettingsControl.xaml.");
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
            throw new DirectoryNotFoundException("Could not locate the AgentToolkit repository root.");
        }
    }
}
