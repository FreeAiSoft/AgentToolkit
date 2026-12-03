using System;
using System.Collections.Generic;
using Agent.Core.AgentTools;
using Agent.Core.Checkpoints;
using Agent.Core.Contracts;
using Agent.Core.Mcp;

namespace Agent.Models
{
    /// <summary>
    /// UI-free configuration for <see cref="ToolkitHostFactory"/>. Every property is optional: a
    /// null value selects the toolkit's self-contained default (in-memory history, SQLite settings
    /// under %AppData%\AgentToolkit, stub runtime, no-op host actions).
    /// </summary>
    public sealed class ToolkitChatConfiguration
    {
        /// <summary>Host's app-data root. When null, the user's <c>%AppData%</c> root is used.</summary>
        public string AppDataDirectory { get; set; }

        /// <summary>Host name segment of the default log folder; null derives it from the entry assembly.</summary>
        public string HostName { get; set; }

        /// <summary>Settings store override; null selects <c>ToolkitSettingsStore</c>.</summary>
        public ISettingsStore SettingsStore { get; set; }

        /// <summary>History store override; null selects <c>InMemoryChatHistoryStore</c>.</summary>
        public IChatHistoryStore HistoryStore { get; set; }

        /// <summary>Optional per-session UI-state store.</summary>
        public IUiStateStore UiStateStore { get; set; }

        /// <summary>Optional workspace provider used to scope history/log settings.</summary>
        public IWorkspaceProvider WorkspaceProvider { get; set; }

        /// <summary>Agent runtime override; null selects the stub runtime.</summary>
        public IAgentRuntimeProvider RuntimeProvider { get; set; }

        /// <summary>Optional native-tool host dependencies (repository root, read roots, skills path, ...).</summary>
        public NativeToolHostDependencies NativeToolDependencies { get; set; }

        /// <summary>Optional callback that registers additional tools into the default registry.</summary>
        public Action<AgentToolRegistry> RegisterTools { get; set; }

        /// <summary>Optional explicit tool catalog shown on the Native tools settings tab; null derives it from the native catalog plus <see cref="RegisterTools"/>.</summary>
        public IReadOnlyList<IAgentTool> ToolCatalog { get; set; }

        /// <summary>Host-specific actions override; null selects <c>NullHostActions</c>.</summary>
        public IChatHostActions HostActions { get; set; }

        /// <summary>Optional theme service override; null selects the shared <c>AgentThemeManager</c> facade in the WPF host.</summary>
        public IAgentThemeService ThemeService { get; set; }

        /// <summary>Host-supplied MCP server configuration as <c>mcpServers</c> JSON; null selects no MCP servers.</summary>
        public string McpServersJson { get; set; }

        /// <summary>Host-supplied MCP server configurations; null selects no MCP servers. When set, takes precedence over <see cref="McpServersJson"/>.</summary>
        public IReadOnlyList<McpServerConfig> McpServers { get; set; }

        /// <summary>Host-provided checkpoint environment (workspace/state paths and save-all documents); null disables toolkit-owned checkpoints.</summary>
        public ICheckpointHostIntegration CheckpointIntegration { get; set; }

        /// <summary>Ordered host action descriptors rendered by the shared <c>HostActionBar</c>; null selects the default <see cref="CoreHostActions.All"/> set.</summary>
        public IReadOnlyList<HostActionDefinition> HostActionDefinitions { get; set; }

        /// <summary>Optional logger; null selects the built-in <c>FileAgentLogger</c>.</summary>
        public IAgentLogger Logger { get; set; }

        /// <summary>Optional folder picker used by settings commands (e.g. Browse chat log folder).</summary>
        public IFolderPicker FolderPicker { get; set; }

        /// <summary>Optional file writer; null selects <see cref="Services.SystemFileWriter.Instance"/>.</summary>
        public IFileWriter FileWriter { get; set; }

        /// <summary>Optional file opener; null selects <see cref="Services.SystemFileOpener.Instance"/>.</summary>
        public IFileOpener FileOpener { get; set; }

        /// <summary>Resolver for the host extension log file (Log file path → Open log).</summary>
        public Func<string> LogFilePathResolver { get; set; }




        /// <summary>Resolver for the active conversation's transcript file.</summary>
        public Func<string> ConversationChatLogFilePathResolver { get; set; }
    }
}
