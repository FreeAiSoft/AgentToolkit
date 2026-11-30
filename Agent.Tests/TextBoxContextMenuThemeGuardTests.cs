using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the stock TextBox/PasswordBox context menu fix. WPF creates that menu in
    /// code as internal EditorContextMenu/EditorMenuItem types, so the implicit
    /// ContextMenu/MenuItem styles in AgentTheme.xaml cannot re-color it. The fix is a dedicated
    /// helper that replaces the default menu with a themed Cut/Copy/Paste menu; these tests pin its
    /// shape in the source (the net8 test project cannot reference the net472 WPF assembly directly).
    /// </summary>
    [TestFixture]
    public class TextBoxContextMenuThemeGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string HelperPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Theming", "TextBoxContextMenuTheme.cs");

        private static string ServicePath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Theming", "AgentThemeService.cs");

        [Test]
        public void Helper_DefinesTextBoxContextMenuTheme()
        {
            var code = File.ReadAllText(HelperPath);

            Assert.That(code, Does.Contain("internal static class TextBoxContextMenuTheme"),
                "TextBoxContextMenuTheme helper must exist.");
        }

        [Test]
        public void Helper_RegistersContextMenuOpeningClassHandlersForTextBoxAndPasswordBox()
        {
            var code = File.ReadAllText(HelperPath);

            Assert.That(code, Does.Contain("EventManager.RegisterClassHandler"),
                "The helper must register class handlers.");
            Assert.That(code, Does.Contain("typeof(TextBoxBase)"),
                "The helper must cover TextBoxBase (TextBox and RichTextBox).");
            Assert.That(code, Does.Contain("typeof(PasswordBox)"),
                "The helper must cover PasswordBox.");
            Assert.That(code, Does.Contain("FrameworkElement.ContextMenuOpeningEvent"),
                "The helper must hook the ContextMenuOpening event.");
        }

        [Test]
        public void Helper_UsesClipboardCommandsWithCommandTarget()
        {
            var code = File.ReadAllText(HelperPath);

            Assert.That(code, Does.Contain("ApplicationCommands.Cut"),
                "The themed menu must offer Cut.");
            Assert.That(code, Does.Contain("ApplicationCommands.Copy"),
                "The themed menu must offer Copy.");
            Assert.That(code, Does.Contain("ApplicationCommands.Paste"),
                "The themed menu must offer Paste.");
            Assert.That(code, Does.Contain("CommandTarget = target"),
                "Menu items must target the owning control so CanExecute/Execute reach it.");
        }

        [Test]
        public void Helper_UsesThemePaletteBrushes()
        {
            var code = File.ReadAllText(HelperPath);

            Assert.That(code, Does.Contain("\"Theme.Panel\""),
                "Menu background must use Theme.Panel.");
            Assert.That(code, Does.Contain("\"Theme.Text\""),
                "Menu item foreground must use Theme.Text.");
            Assert.That(code, Does.Contain("\"Theme.Border\""),
                "Menu border must use Theme.Border.");
            Assert.That(code, Does.Contain("Theme.ControlHover"),
                "Menu item highlight must use Theme.ControlHover.");
        }

        [Test]
        public void AgentThemeService_InstallsHelper()
        {
            var code = File.ReadAllText(ServicePath);

            Assert.That(code, Does.Contain("TextBoxContextMenuTheme.EnsureInstalled()"),
                "AgentThemeService must install the text box context menu theme.");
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
