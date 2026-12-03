namespace Agent.Core.Services
{
    /// <summary>
    /// Per-workspace settings. Only the consolidated log directory is workspace-scoped;
    /// everything else stays global. Stored as <c>workspaces/&lt;id&gt;/settings.json</c>.
    /// </summary>
    public class WorkspaceLogSettings
    {
        /// <summary>Log folder for the workspace; empty means "use the default location".</summary>
        public string LogDirectory { get; set; } = "";
    }
}
