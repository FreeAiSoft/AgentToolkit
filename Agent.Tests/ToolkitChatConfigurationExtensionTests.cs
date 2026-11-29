using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using Agent.Core.Checkpoints;
using Agent.Core.Mcp;
using Agent.Models;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the P2 extension of <see cref="ToolkitChatConfiguration"/> /
    /// <see cref="ToolkitChatContext"/>: MCP configuration, checkpoint environment and host action
    /// descriptors are carried through the UI-free host factory so a host can supply them without
    /// reaching into WPF controls.
    /// </summary>
    [TestFixture]
    public class ToolkitChatConfigurationExtensionTests
    {
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "ToolkitChatConfigurationExtensionTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_tempRoot, recursive: true); } catch { /* best effort */ }
        }

        [Test]
        public void ToolkitChatConfiguration_ExposesMcpCheckpointAndActionSeams()
        {
            var config = new ToolkitChatConfiguration();
            var servers = new List<McpServerConfig> { new McpServerConfig { Name = "playwright", Command = "npx" } };
            var checkpointIntegration = new FakeCheckpointIntegration();
            var actions = new List<HostActionDefinition> { CoreHostActions.Commit };

            config.McpServersJson = "{}";
            config.McpServers = servers;
            config.CheckpointIntegration = checkpointIntegration;
            config.HostActionDefinitions = actions;

            Assert.That(config.McpServersJson, Is.EqualTo("{}"));
            Assert.That(config.McpServers, Is.SameAs(servers));
            Assert.That(config.CheckpointIntegration, Is.SameAs(checkpointIntegration));
            Assert.That(config.HostActionDefinitions, Is.SameAs(actions));
        }

        [Test]
        public void ToolkitHostFactory_ForwardsExtensionSeams()
        {
            var servers = new List<McpServerConfig> { new McpServerConfig { Name = "playwright", Command = "npx" } };
            var checkpointIntegration = new FakeCheckpointIntegration();
            var actions = new List<HostActionDefinition> { CoreHostActions.CreateRobot };

            var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration
            {
                AppDataDirectory = _tempRoot,
                McpServersJson = "{\"mcpServers\":{}}",
                McpServers = servers,
                CheckpointIntegration = checkpointIntegration,
                HostActionDefinitions = actions
            });

            Assert.That(context.McpServersJson, Is.EqualTo("{\"mcpServers\":{}}"));
            Assert.That(context.McpServers, Is.SameAs(servers));
            Assert.That(context.CheckpointIntegration, Is.SameAs(checkpointIntegration));
            Assert.That(context.HostActionDefinitions, Is.SameAs(actions));
        }

        [Test]
        public void ToolkitHostFactory_ExtensionSeamsDefaultToNull()
        {
            var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration { AppDataDirectory = _tempRoot });

            Assert.That(context.McpServersJson, Is.Null);
            Assert.That(context.McpServers, Is.Null);
            Assert.That(context.CheckpointIntegration, Is.Null);
            Assert.That(context.HostActionDefinitions, Is.Null);
        }

        private sealed class FakeCheckpointIntegration : ICheckpointHostIntegration
        {
            public string GetSolutionDirectory() => Path.GetTempPath();

            public string GetStateDirectory() => Path.Combine(Path.GetTempPath(), "AgentToolkitCheckpoints");

            public Task<bool> SaveAllDocumentsAsync() => Task.FromResult(true);
        }
    }
}
