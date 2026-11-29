using System;
using System.IO;
using NUnit.Framework;
using Agent.Models;

namespace Agent.Tests
{
    /// <summary>
    /// Covers the UI-free <see cref="HostActionDefinition"/> descriptor and its core action keys,
    /// plus text-based guards for the net472 WPF <see cref="Agent.Toolkit.Wpf.Controls.HostActionBar"/>
    /// (which the net8 test project cannot reference directly).
    /// </summary>
    [TestFixture]
    public class HostActionBarTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string DefinitionPath => Path.Combine(RepoRoot, "Agent.Models", "HostActionDefinition.cs");

        private static string XamlPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "HostActionBar.xaml");

        private static string CodePath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "HostActionBar.xaml.cs");

        private static string ChatXamlPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatControl.xaml");

        // ---- descriptor ----

        [Test]
        public void Constructor_NullKey_Throws()
        {
            Assert.Throws<ArgumentException>(() => new HostActionDefinition(null, "Header"));
        }

        [Test]
        public void Constructor_EmptyKey_Throws()
        {
            Assert.Throws<ArgumentException>(() => new HostActionDefinition("", "Header"));
        }

        [Test]
        public void Constructor_NullHeader_Throws()
        {
            Assert.Throws<ArgumentException>(() => new HostActionDefinition("Key", null));
        }

        [Test]
        public void Constructor_EmptyHeader_Throws()
        {
            Assert.Throws<ArgumentException>(() => new HostActionDefinition("Key", ""));
        }

        [Test]
        public void Constructor_ValidArgs_SetsAllProperties()
        {
            var action = new HostActionDefinition("Commit", "Commit", "Commit tooltip", "SourceCommit");

            Assert.That(action.Key, Is.EqualTo("Commit"));
            Assert.That(action.Header, Is.EqualTo("Commit"));
            Assert.That(action.ToolTip, Is.EqualTo("Commit tooltip"));
            Assert.That(action.MaterialIconKey, Is.EqualTo("SourceCommit"));
        }

        [Test]
        public void CoreHostActions_All_ContainsKnownActionsInOrder()
        {
            Assert.That(CoreHostActions.All.Count, Is.EqualTo(3));
            Assert.That(CoreHostActions.All[0].Key, Is.EqualTo(CoreHostActions.CommitKey));
            Assert.That(CoreHostActions.All[1].Key, Is.EqualTo(CoreHostActions.BuildErrorsKey));
            Assert.That(CoreHostActions.All[2].Key, Is.EqualTo(CoreHostActions.CreateRobotKey));
        }

        [Test]
        public void CoreHostActions_KnownIcons()
        {
            Assert.That(CoreHostActions.Commit.MaterialIconKey, Is.EqualTo("SourceCommit"));
            Assert.That(CoreHostActions.BuildErrors.MaterialIconKey, Is.EqualTo("AlertCircleOutline"));
            Assert.That(CoreHostActions.CreateRobot.MaterialIconKey, Is.EqualTo("RobotOutline"));
        }

        // ---- WPF bar (text guards) ----

        [Test]
        public void HostActionBar_Xaml_DeclaresButtonsPanel()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"Buttons\""), "HostActionBar must own the button panel.");
            Assert.That(xaml, Does.Contain("Orientation=\"Horizontal\""), "HostActionBar buttons must lay out horizontally.");
        }

        [Test]
        public void HostActionBar_Code_MapsKeysToHostActions()
        {
            var code = File.ReadAllText(CodePath);

            Assert.That(code, Does.Contain("OpenCommitControl"), "Commit key must map to IChatHostActions.OpenCommitControl.");
            Assert.That(code, Does.Contain("SendBuildErrors"), "BuildErrors key must map to IChatHostActions.SendBuildErrors.");
            Assert.That(code, Does.Contain("OpenCreateRobot"), "CreateRobot key must map to IChatHostActions.OpenCreateRobot.");
            Assert.That(code, Does.Contain("NullHostActions"), "No-op host actions must hide the bar.");
            Assert.That(code, Does.Contain("ActionsProperty"), "HostActionBar must expose the Actions dependency property.");
            Assert.That(code, Does.Contain("HostActionsProperty"), "HostActionBar must expose the HostActions dependency property.");
        }

        [Test]
        public void ChatControl_Xaml_UsesHostActionBar()
        {
            var xaml = File.ReadAllText(ChatXamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"HostActionBar\""), "ChatControl must render host actions through HostActionBar.");
            Assert.That(xaml, Does.Not.Contain("Click=\"OnCommit\""), "ChatControl must not hard-code the commit action anymore.");
            Assert.That(xaml, Does.Not.Contain("Click=\"OnSendErrors\""), "ChatControl must not hard-code the send-errors action anymore.");
        }

        [Test]
        public void HostActionDefinition_DeclaresDeclarativeFields()
        {
            var code = File.ReadAllText(DefinitionPath);

            Assert.That(code, Does.Contain("public string Key { get; }"));
            Assert.That(code, Does.Contain("public string Header { get; }"));
            Assert.That(code, Does.Contain("public string ToolTip { get; }"));
            Assert.That(code, Does.Contain("public string MaterialIconKey { get; }"));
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
