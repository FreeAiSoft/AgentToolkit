using System;
using System.IO;
using NUnit.Framework;
using Agent.Models;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the UI-free <see cref="IAgentThemeService"/> contract, its forwarding through
    /// <see cref="ToolkitHostFactory"/>, and the WPF facade/implementation shape (which the net8
    /// test project cannot reference directly).
    /// </summary>
    [TestFixture]
    public class AgentThemeServiceTests
    {
        private string _tempRoot;

        private static string RepoRoot => FindRepoRoot();

        private static string ManagerPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Theming", "AgentThemeManager.cs");

        private static string ServicePath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Theming", "AgentThemeService.cs");

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "AgentThemeServiceTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_tempRoot, recursive: true); } catch { /* best effort */ }
        }

        [Test]
        public void IAgentThemeService_IsInterface()
        {
            Assert.That(typeof(IAgentThemeService).IsInterface, Is.True);
        }

        [Test]
        public void ToolkitHostFactory_ForwardsThemeService()
        {
            var themeService = new FakeThemeService();
            var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration
            {
                AppDataDirectory = _tempRoot,
                ThemeService = themeService
            });

            Assert.That(context.ThemeService, Is.SameAs(themeService));
        }

        [Test]
        public void ToolkitHostFactory_DefaultThemeService_IsNull()
        {
            var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration { AppDataDirectory = _tempRoot });

            Assert.That(context.ThemeService, Is.Null,
                "The UI-free factory must not invent a WPF theme service; the WPF facade supplies it.");
        }

        [Test]
        public void ToolkitChatConfiguration_ExposesThemeService()
        {
            var config = new ToolkitChatConfiguration();
            var themeService = new FakeThemeService();
            config.ThemeService = themeService;

            Assert.That(config.ThemeService, Is.SameAs(themeService));
        }

        [Test]
        public void AgentThemeManager_RemainsStaticFacadeOverService()
        {
            var code = File.ReadAllText(ManagerPath);

            Assert.That(code, Does.Contain("public static class AgentThemeManager"),
                "AgentThemeManager must stay a static facade.");
            Assert.That(code, Does.Contain("public static IAgentThemeService Service => AgentThemeService.Instance"),
                "AgentThemeManager must expose the service instance.");
            Assert.That(code, Does.Contain("AgentThemeService.Instance"),
                "AgentThemeManager must forward calls to AgentThemeService.");
        }

        [Test]
        public void AgentThemeService_ImplementsIAgentThemeService()
        {
            var code = File.ReadAllText(ServicePath);

            Assert.That(code, Does.Contain("public sealed class AgentThemeService : IAgentThemeService"),
                "AgentThemeService must implement IAgentThemeService.");
            Assert.That(code, Does.Contain("public static AgentThemeService Instance"),
                "AgentThemeService must be a singleton.");
        }

        private sealed class FakeThemeService : IAgentThemeService
        {
            public AgentThemeMode Mode { get; private set; } = AgentThemeMode.Manual;

            public string Current { get; private set; } = "Dark";

            public event EventHandler ThemeChanged;

            public void SetMode(AgentThemeMode mode) => Mode = mode;

            public void Apply(string baseTheme) => Current = baseTheme;

            public void Apply(bool light) => Current = light ? "Light" : "Dark";

            public void RaiseThemeChanged() => ThemeChanged?.Invoke(this, EventArgs.Empty);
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
