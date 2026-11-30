using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Agent.Core.Models;

namespace Agent.Core.AgentTools
{
    /// <summary>
    /// Static catalog of the native (non-RPA-domain) agent tools that are individually
    /// toggleable in Settings → Native tools. MCP tools are not listed here: they are governed
    /// by the MCP permission category and the configured MCP servers.
    /// </summary>
    public static class NativeToolCatalog
    {
        public const string GroupFiles = "Files & navigation";
        public const string GroupEdit = "Edit & execute";
        public const string GroupWeb = "Web";
        public const string GroupBrowser = "Browser";
        public const string GroupInteraction = "Interaction";
        public const string GroupMemory = "Memory bank";

        public static readonly IReadOnlyList<AgentToolCatalogEntry> All = new List<AgentToolCatalogEntry>
        {
            new AgentToolCatalogEntry("read_files", GroupFiles, "Read text or image files by absolute path, with optional line ranges; several files per call.", false),
            new AgentToolCatalogEntry("list_files", GroupFiles, "List files and directories in a directory (recursively or top-level only).", false),
            new AgentToolCatalogEntry("git_status", GroupFiles, "Show the git working-tree status of the open solution's repository.", false),
            new AgentToolCatalogEntry("git_diff", GroupFiles, "Show the uncommitted git diff of the repository (optionally for one path).", false),

            new AgentToolCatalogEntry("editor", GroupEdit, "Controlled filesystem edits: insert or replace text, or create a file.", true),
            new AgentToolCatalogEntry("run_commands", GroupEdit, "Run non-interactive PowerShell shell commands.", true),

            new AgentToolCatalogEntry("fetch_web_content", GroupWeb, "Fetch URLs and analyze them against a prompt.", false),
            new AgentToolCatalogEntry("download_file", GroupWeb, "Download a file from a URL and save it to disk.", true),
            new AgentToolCatalogEntry("browser", GroupBrowser, "Control a web browser via Playwright (open, navigate, click, type, get_text, close). Uses only already-installed browsers; never downloads or installs them.", true),

            new AgentToolCatalogEntry("ask_question", GroupInteraction, "Ask the user one clarifying question with 2-5 answer options.", false),
            new AgentToolCatalogEntry("skills", GroupInteraction, "Execute a skill (slash command) from the skills directory.", false),
            new AgentToolCatalogEntry("submit_and_exit", GroupInteraction, "Submit the final answer and exit the conversation.", false),
            new AgentToolCatalogEntry("spawn_agent", GroupInteraction, "Spawn a sub-agent with a separate context window.", false),

            new AgentToolCatalogEntry("read_memory", GroupMemory, "Read a project memory bank file (memory-bank/*.md).", false),
            new AgentToolCatalogEntry("update_memory", GroupMemory, "Write a project memory bank file (memory-bank/*.md).", true),
        };

        private static readonly IReadOnlyDictionary<string, string> Schemas =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["read_files"] = "{\"paths\":[\"string\"],\"start_line\":\"integer\",\"end_line\":\"integer\"}",
                ["list_files"] = "{\"path\":\"string\",\"recursive\":\"boolean\"}",
                ["git_status"] = "{}",
                ["git_diff"] = "{\"path\":\"string\"}",
                ["editor"] = "{\"path\":\"string\",\"new_text\":\"string\",\"old_text\":\"string\",\"insert_line\":\"integer\"}",
                ["run_commands"] = "{\"commands\":[\"string\"]}",
                ["fetch_web_content"] = "{\"requests\":[{\"url\":\"string\",\"prompt\":\"string\"}]}",
                ["download_file"] = "{\"url\":\"string\",\"path\":\"string\"}",
                ["browser"] = "{\"action\":\"string\",\"url\":\"string\",\"selector\":\"string\",\"text\":\"string\",\"headless\":\"boolean\",\"browser\":\"string\",\"channel\":\"string\",\"executable_path\":\"string\"}",
                ["ask_question"] = "{\"question\":\"string\",\"options\":[\"string\"]}",
                ["skills"] = "{\"command\":\"string\",\"arguments\":\"object\"}",
                ["submit_and_exit"] = "{\"summary\":\"string\",\"verified\":\"boolean\"}",
                ["spawn_agent"] = "{\"system_prompt\":\"string\",\"task\":\"string\"}",
                ["read_memory"] = "{\"path\":\"string\"}",
                ["update_memory"] = "{\"path\":\"string\",\"content\":\"string\"}"
            };

        /// <summary>
        /// Builds an <see cref="AgentToolRegistry"/> containing one registered tool per catalog
        /// entry. When <paramref name="handlers"/> is null the catalog is populated with the
        /// dependency-backed defaults from <see cref="DefaultNativeToolHandlers"/>, so every
        /// native tool works out of the box; a tool whose slot is still null stays visible to the
        /// model but answers "not available in this host".
        /// </summary>
        public static AgentToolRegistry BuildRegistry(
            NativeToolHandlers handlers = null,
            NativeToolHostDependencies dependencies = null,
            IEnumerable<IAgentTool> extraTools = null)
        {
            handlers = handlers ?? DefaultNativeToolHandlers.Create(dependencies ?? NativeToolHostDependencies.AutoDetect());
            var registry = new AgentToolRegistry();

            foreach (var entry in All)
                registry.Register(Create(entry, handlers));

            if (extraTools != null)
            {
                foreach (var tool in extraTools)
                {
                    if (tool != null)
                        registry.Register(tool);
                }
            }

            return registry;
        }

        private static AgentTool Create(AgentToolCatalogEntry entry, NativeToolHandlers handlers)
        {
            var rawHandler = handlers.Get(entry.Name);
            var handler = WithFallback(rawHandler, entry.Name);
            var tool = new AgentTool(
                entry.Name,
                entry.Description,
                Schema(entry.Name),
                entry.Mutates,
                handler,
                permission: PermissionFor(entry.Name, entry.Mutates),
                completesRun: string.Equals(entry.Name, "submit_and_exit", StringComparison.OrdinalIgnoreCase));
            tool.Category = entry.Group;
            tool.IsAvailable = rawHandler != null;
            return tool;
        }

        private static string Schema(string name)
            => Schemas.TryGetValue(name, out var schema) ? schema : "{}";

        private static AgentPermissions PermissionFor(string name, bool mutates)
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

        private static Func<JObject, CancellationToken, Task<string>> WithFallback(
            Func<JObject, CancellationToken, Task<string>> handler, string name)
        {
            if (handler != null)
                return handler;

            return (a, c) => Task.FromResult(
                "Tool \"" + name + "\" is not available in this host: no implementation was injected.");
        }
    }
}