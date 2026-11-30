using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using Agent.Core.AgentTools;
using Agent.Core.Models;
using Agent.Core.Stores;
using Agent.Models;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the dynamic Native tools tab catalog: category/availability metadata, the registry
    /// snapshot and the SettingsModel grouping used by the settings table grid.
    /// </summary>
    [TestFixture]
    public class ToolCatalogSettingsTests
    {
        private static AgentTool Make(string name, string category = null)
        {
            var tool = new AgentTool(name, "desc " + name, "{}", mutates: false, (a, c) => Task.FromResult("ok"));
            tool.Category = category;
            return tool;
        }

        private static AgentTool MakeMcp(string name)
        {
            return new AgentTool(name, "mcp " + name, "{}", mutates: false,
                (a, c) => Task.FromResult("ok"), permission: AgentPermissions.Mcp);
        }

        [Test]
        public void ToolMetadata_CategoryOf_FallsBackToOtherAndRecognizesMcp()
        {
            Assert.That(ToolMetadata.CategoryOf(Make("plain")), Is.EqualTo("Other"));
            Assert.That(ToolMetadata.CategoryOf(Make("host", "Host tools")), Is.EqualTo("Host tools"));
            Assert.That(ToolMetadata.CategoryOf(MakeMcp("mcp_x")), Is.EqualTo("MCP"));
        }

        [Test]
        public void ToolMetadata_IsAvailable_DefaultsTrue()
        {
            Assert.That(ToolMetadata.IsAvailable(Make("plain")), Is.True);

            var unavailable = Make("missing");
            unavailable.IsAvailable = false;
            Assert.That(ToolMetadata.IsAvailable(unavailable), Is.False);
        }

        [Test]
        public void AgentToolRegistry_All_ReturnsNativeAndHostTools()
        {
            var registry = NativeToolCatalog.BuildRegistry();
            registry.Register(Make("host_extra", "Host tools"));

            var names = registry.All().Select(t => t.Name).ToList();

            Assert.That(names, Does.Contain("read_files"));
            Assert.That(names, Does.Contain("host_extra"));
        }

        [Test]
        public void SettingsModel_SetToolCatalog_GroupsByCategory()
        {
            var settings = new SettingsModel(new InMemorySettingsStore());
            settings.SetToolCatalog(new IAgentTool[]
            {
                Make("native_files", "Files & navigation"),
                Make("host_tool", "Host tools"),
                MakeMcp("mcp_tool")
            });

            var groupNames = settings.NativeToolGroups.Select(g => g.Name).ToList();

            Assert.That(groupNames, Does.Contain("Files & navigation"));
            Assert.That(groupNames, Does.Contain("Host tools"));
            Assert.That(groupNames, Does.Contain("MCP"));
            Assert.That(settings.NativeToolGroups.SelectMany(g => g.Items).Select(i => i.Name),
                Does.Contain("host_tool"));
        }

        [Test]
        public void SettingsModel_UnavailableTool_IsListedWithNote()
        {
            var unavailable = Make("missing_impl", "Host tools");
            unavailable.IsAvailable = false;

            var settings = new SettingsModel(new InMemorySettingsStore());
            settings.SetToolCatalog(new IAgentTool[] { unavailable });

            var item = settings.NativeToolGroups.Single().Items.Single();

            Assert.That(item.IsAvailable, Is.False);
            Assert.That(item.DisplayDescription, Does.Contain("недоступен в этом хосте"));
        }

        [Test]
        public void ToolkitHostFactory_PopulatesSettingsCatalogFromRegistry()
        {
            var root = Path.Combine(Path.GetTempPath(), "ToolCatalogSettingsTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration { AppDataDirectory = root });

                var names = context.Settings.NativeToolGroups
                    .SelectMany(g => g.Items)
                    .Select(i => i.Name)
                    .ToList();

                Assert.That(names, Does.Contain("read_files"));
                Assert.That(names, Does.Contain("editor"));
            }
            finally
            {
                try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
            }
        }
    }
}
