using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the global 10 px scrollbar styling. <c>DarkScrollBars.xaml</c> is the
    /// single source of truth: it overrides the system scrollbar width/height keys and defines the
    /// implicit <c>ScrollBar</c> style, so every ScrollViewer/ListBox/TextBox/ComboBox/DataGrid
    /// scrollbar inside the merged trees is thin. The host applications merge
    /// <c>AgentTheme.xaml</c> (which merges this dictionary), and the toolkit controls merge either
    /// <c>AgentTheme.xaml</c> or <c>ChatResources.xaml</c>.
    /// </summary>
    [TestFixture]
    public class DarkScrollBarsGuardTests
    {
        private static string XamlPath => Path.Combine(FindRepoRoot(), "Agent.Toolkit.Wpf", "Styles", "DarkScrollBars.xaml");

        [Test]
        public void DarkScrollBars_SetsTenPixelSystemKeys()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Key=\"{x:Static SystemParameters.VerticalScrollBarWidthKey}\">10</sys:Double>"),
                "DarkScrollBars.xaml must set SystemParameters.VerticalScrollBarWidthKey to 10.");
            Assert.That(xaml, Does.Contain("x:Key=\"{x:Static SystemParameters.HorizontalScrollBarHeightKey}\">10</sys:Double>"),
                "DarkScrollBars.xaml must set SystemParameters.HorizontalScrollBarHeightKey to 10.");
        }

        [Test]
        public void DarkScrollBars_ImplicitScrollBarStyle_IsTenPixelsPerOrientation()
        {
            var xaml = File.ReadAllText(XamlPath);
            var style = ExtractImplicitScrollBarStyle(xaml);

            Assert.That(style, Does.Contain("<Style TargetType=\"ScrollBar\">"),
                "DarkScrollBars.xaml must define an implicit ScrollBar style (no x:Key).");

            Assert.That(style, Does.Contain("<Trigger Property=\"Orientation\" Value=\"Vertical\">"),
                "The implicit ScrollBar style must have a Vertical orientation trigger.");
            Assert.That(style, Does.Contain("<Setter Property=\"Width\" Value=\"10\"/>"),
                "The Vertical scrollbar must be 10 px wide.");

            Assert.That(style, Does.Contain("<Trigger Property=\"Orientation\" Value=\"Horizontal\">"),
                "The implicit ScrollBar style must have a Horizontal orientation trigger.");
            Assert.That(style, Does.Contain("<Setter Property=\"Height\" Value=\"10\"/>"),
                "The Horizontal scrollbar must be 10 px tall.");
        }

        [Test]
        public void HostApplications_MergeAgentTheme_SoScrollbarStyleApplies()
        {
            var root = FindRepoRoot();
            foreach (var relative in new[] { "Agent.ChatHost/App.xaml", "Agent.ChatHost.Extended/App.xaml" })
            {
                var xaml = File.ReadAllText(Path.Combine(root, relative));
                Assert.That(xaml, Does.Contain("component/Styles/AgentTheme.xaml"),
                    $"{relative} must merge AgentTheme.xaml (which merges DarkScrollBars.xaml).");
            }
        }

        [Test]
        public void DarkScrollBars_ImplicitScrollViewerStyle_PinsTenPixelScrollbars()
        {
            var xaml = File.ReadAllText(XamlPath);
            var style = ExtractImplicitScrollViewerStyle(xaml);

            Assert.That(style, Does.Contain("<Style TargetType=\"ScrollViewer\">"),
                "DarkScrollBars.xaml must define an implicit ScrollViewer style (no x:Key).");
            Assert.That(style, Does.Contain("x:Name=\"PART_ScrollContentPresenter\""),
                "The ScrollViewer template must keep PART_ScrollContentPresenter so scrolling still works.");
            Assert.That(style, Does.Contain("x:Name=\"PART_VerticalScrollBar\""),
                "The ScrollViewer template must expose PART_VerticalScrollBar.");
            Assert.That(style, Does.Contain("x:Name=\"PART_HorizontalScrollBar\""),
                "The ScrollViewer template must expose PART_HorizontalScrollBar.");
            Assert.That(style, Does.Contain("Width=\"10\""),
                "The vertical scrollbar must be pinned to 10 px in the ScrollViewer template.");
            Assert.That(style, Does.Contain("Height=\"10\""),
                "The horizontal scrollbar must be pinned to 10 px in the ScrollViewer template.");
        }

        private static string ExtractImplicitScrollViewerStyle(string xaml)
        {
            const string marker = "<Style TargetType=\"ScrollViewer\">";
            int start = xaml.IndexOf(marker, StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThanOrEqualTo(0), "Could not locate the implicit ScrollViewer style in DarkScrollBars.xaml.");

            int end = xaml.IndexOf("</Style>", start, StringComparison.Ordinal);
            Assert.That(end, Is.GreaterThan(start), "Could not locate the end of the implicit ScrollViewer style.");

            return xaml.Substring(start, end - start);
        }

        private static string ExtractImplicitScrollBarStyle(string xaml)
        {
            const string marker = "<Style TargetType=\"ScrollBar\">";
            int start = xaml.IndexOf(marker, StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThanOrEqualTo(0), "Could not locate the implicit ScrollBar style in DarkScrollBars.xaml.");

            int end = xaml.IndexOf("</Style>", start, StringComparison.Ordinal);
            Assert.That(end, Is.GreaterThan(start), "Could not locate the end of the implicit ScrollBar style.");

            return xaml.Substring(start, end - start);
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
