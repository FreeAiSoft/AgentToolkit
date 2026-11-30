using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Agent.Core.AgentTools;
using Agent.Core.Models;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the native tool catalog → registry bridge: every toggleable tool must be
    /// registered with the right mutating flag, permission category, schema and a non-null
    /// handler, so the agent can actually see and invoke the native tools.
    /// </summary>
    [TestFixture]
    public class NativeToolRegistryTests
    {
        [Test]
        public void BuildRegistry_RegistersEveryCatalogTool()
        {
            var registry = NativeToolCatalog.BuildRegistry();

            foreach (var entry in NativeToolCatalog.All)
                Assert.That(registry.Find(entry.Name), Is.Not.Null, "Missing tool: " + entry.Name);
        }

        [Test]
        public void BuildRegistry_MutatesAndPermission_MatchCatalog()
        {
            var registry = NativeToolCatalog.BuildRegistry();

            foreach (var entry in NativeToolCatalog.All)
            {
                var tool = registry.Find(entry.Name);
                Assert.That(tool, Is.Not.Null, "Missing tool: " + entry.Name);
                Assert.That(tool.Mutates, Is.EqualTo(entry.Mutates), entry.Name + ": Mutates mismatch");
                Assert.That(tool.Permission, Is.EqualTo(ExpectedPermission(entry.Name, entry.Mutates)), entry.Name + ": Permission mismatch");
            }
        }

        [Test]
        public async Task BuildRegistry_EveryTool_HasSchemaAndHandler()
        {
            var registry = NativeToolCatalog.BuildRegistry();

            foreach (var entry in NativeToolCatalog.All)
            {
                var tool = registry.Find(entry.Name);
                Assert.That(string.IsNullOrWhiteSpace(tool.ParametersSchema), Is.False, entry.Name + ": empty schema");

                var result = await tool.ExecuteAsync(new JObject(), CancellationToken.None);
                var fallback = "Tool \"" + entry.Name + "\" is not available in this host: no implementation was injected.";
                Assert.That(result ?? "", Is.Not.EqualTo(fallback), entry.Name + ": fallback result instead of a real handler");
            }
        }

        [Test]
        public void BuildRegistry_PlanMode_ExcludesMutatingTools()
        {
            var registry = NativeToolCatalog.BuildRegistry();
            var plan = registry.ForMode(AgentMode.Plan, AgentPermissions.All).Select(t => t.Name).ToList();

            Assert.That(plan, Does.Not.Contain("editor"));
            Assert.That(plan, Does.Not.Contain("run_commands"));
            Assert.That(plan, Does.Not.Contain("download_file"));
            Assert.That(plan, Does.Not.Contain("update_memory"));
            Assert.That(plan, Does.Not.Contain("browser"));

            Assert.That(plan, Does.Contain("read_files"));
            Assert.That(plan, Does.Contain("list_files"));
            Assert.That(plan, Does.Contain("git_status"));
        }

        [Test]
        public void BuildRegistry_DisabledNames_AreHiddenAndBlocked()
        {
            var registry = NativeToolCatalog.BuildRegistry();
            registry.Disable("git_status");

            Assert.That(registry.ForMode(AgentMode.Act, AgentPermissions.All).Select(t => t.Name), Does.Not.Contain("git_status"));
            Assert.That(registry.TryGetExecutableTool("git_status", AgentMode.Act, AgentPermissions.All, out _, out var reason), Is.False);
            Assert.That(reason, Does.Contain("disabled"));
        }

        [Test]
        public void BuildRegistry_ExtraTools_AreRegisteredWithoutOverridingNatives()
        {
            var extra = new AgentTool("extra_tool", "extra", "{}", false, (a, c) => Task.FromResult("extra"));
            var registry = NativeToolCatalog.BuildRegistry(extraTools: new[] { extra });

            Assert.That(registry.Find("extra_tool"), Is.Not.Null);
            Assert.That(registry.Find("read_files"), Is.Not.Null);
            Assert.That(registry.Find("extra_tool").Description, Is.EqualTo("extra"));
        }

        [Test]
        public async Task BuildRegistry_ExplicitHandlers_OverrideDefaults()
        {
            var handlers = new NativeToolHandlers
            {
                GitStatus = (a, c) => Task.FromResult("custom-git-status")
            };

            var registry = NativeToolCatalog.BuildRegistry(handlers);
            var result = await registry.Find("git_status").ExecuteAsync(new JObject(), CancellationToken.None);

            Assert.That(result, Is.EqualTo("custom-git-status"));
        }

        private static AgentPermissions ExpectedPermission(string name, bool mutates)
        {
            switch (name)
            {
                case "run_commands": return AgentPermissions.ExecuteCommand;
                case "fetch_web_content":
                case "download_file":
                case "browser": return AgentPermissions.WebFetch;
                case "spawn_agent": return AgentPermissions.Subagents;
                default: return mutates ? AgentPermissions.EditFiles : AgentPermissions.ReadFiles;
            }
        }
    }

    /// <summary>
    /// Locks the prompt/schema exposure of the native catalog: a non-empty registry must produce
    /// a tool list in the prompt and non-empty native tool definitions, while an empty registry
    /// still renders "(none)".
    /// </summary>
    [TestFixture]
    public class NativeToolExposureTests
    {
        [Test]
        public void PromptBuilder_JsonChat_WithNativeRegistry_ListsTools()
        {
            var registry = NativeToolCatalog.BuildRegistry();
            var prompt = AgentPromptBuilder.Build(AgentMode.Plan, registry, ToolCallingMode.JsonChat, AgentPermissions.All);

            Assert.That(prompt, Does.Contain("- read_files:"));
            Assert.That(prompt, Does.Contain("- list_files:"));
            Assert.That(prompt, Does.Not.Contain("Available tools:\n(none)"));
        }

        [Test]
        public void PromptBuilder_Native_WithNativeRegistry_ListsTools()
        {
            var registry = NativeToolCatalog.BuildRegistry();
            var prompt = AgentPromptBuilder.Build(AgentMode.Plan, registry, ToolCallingMode.Native, AgentPermissions.All);

            Assert.That(prompt, Does.Contain("- read_files:"));
            Assert.That(prompt, Does.Not.Contain("Available tools:\n(none)"));
        }

        [Test]
        public void PromptBuilder_EmptyRegistry_ShowsNone()
        {
            var prompt = AgentPromptBuilder.Build(AgentMode.Act, new AgentToolRegistry(), ToolCallingMode.JsonChat, AgentPermissions.All);

            Assert.That(prompt, Does.Contain("Available tools:\n(none)"));
        }

        [Test]
        public void ToolSchemaConverter_WithNativeRegistry_ProducesDefinitions()
        {
            var registry = NativeToolCatalog.BuildRegistry();
            var plan = ToolSchemaConverter.BuildToolDefinitions(registry, AgentMode.Plan, AgentPermissions.All);
            var act = ToolSchemaConverter.BuildToolDefinitions(registry, AgentMode.Act, AgentPermissions.All);

            Assert.That(plan.Select(t => t.Name), Does.Contain("read_files"));
            Assert.That(plan.Select(t => t.Name), Does.Not.Contain("editor"));
            Assert.That(act.Select(t => t.Name), Does.Contain("editor"));
        }
    }
}
