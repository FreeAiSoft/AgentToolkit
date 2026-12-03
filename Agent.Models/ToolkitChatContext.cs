using System;
using System.Collections.Generic;
using Agent.Core.AgentTools;
using Agent.Core.Checkpoints;
using Agent.Core.Contracts;
using Agent.Core.Mcp;

namespace Agent.Models
{
    /// <summary>
    /// Result of <see cref="ToolkitHostFactory.Build"/>: the initialized chat/settings models and
    /// the resolved seams. The WPF facade consumes this to wire its controls; tests consume it to
    /// assert the default graph without touching WPF.
    /// </summary>
    public sealed class ToolkitChatContext
    {
        public ChatModel Chat { get; set; }
        public IAgentLogger Logger { get; set; }
        public SettingsModel Settings { get; set; }
        public ISettingsStore SettingsStore { get; set; }
        public IChatHistoryStore HistoryStore { get; set; }
        public IUiStateStore UiStateStore { get; set; }
        public IAgentRuntimeProvider RuntimeProvider { get; set; }
        public IChatHostActions HostActions { get; set; }
        public IAgentThemeService ThemeService { get; set; }
        public string McpServersJson { get; set; }
        public IReadOnlyList<McpServerConfig> McpServers { get; set; }
        public ICheckpointHostIntegration CheckpointIntegration { get; set; }
        public IReadOnlyList<HostActionDefinition> HostActionDefinitions { get; set; }
        public NativeToolHostDependencies NativeToolDependencies { get; set; }
        public Action<AgentToolRegistry> RegisterTools { get; set; }
        public string AppDataDirectory { get; set; }
    }
}
