using System;
using System.IO;
using System.Reflection;

namespace Agent.Core.Services
{
    /// <summary>
    /// Single source of truth for the consolidated agent log folder. Diagnostics (core + WPF
    /// controls) and the chat transcript are all written into one directory that defaults to
    /// <c>%Documents%\[HostName]\AgentToolkit\logs</c>. The host name is resolved from the entry
    /// assembly (falling back to <c>AgentToolkit</c>) and can be overridden once through
    /// <see cref="InitializeHostName"/>.
    /// </summary>
    public static class AgentLogPaths
    {
        /// <summary>Folder name that holds all agent logs under the default location.</summary>
        public const string LogFolderName = "logs";

        /// <summary>File name used for the textual diagnostics log.</summary>
        public const string DiagnosticsFileName = "agent.log";

        private static string _hostName;

        /// <summary>
        /// Host name segment of the default log folder. Explicitly set through
        /// <see cref="InitializeHostName"/>; otherwise derived from the entry assembly name with a
        /// fallback to <c>AgentToolkit</c>.
        /// </summary>
        public static string HostName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(_hostName))
                    return _hostName;
                return ResolveDefaultHostName();
            }
        }

        /// <summary>Sets the host name once; a null/whitespace value is ignored (idempotent).</summary>
        public static void InitializeHostName(string hostName)
        {
            if (!string.IsNullOrWhiteSpace(_hostName) || string.IsNullOrWhiteSpace(hostName))
                return;

            _hostName = hostName.Trim();
        }

        /// <summary>
        /// Default log directory: <c>%Documents%\[HostName]\AgentToolkit\logs</c>.
        /// </summary>
        public static string DefaultDirectory =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                HostName,
                "AgentToolkit",
                LogFolderName);

        /// <summary>
        /// Resolves the effective log directory. Null, empty or whitespace falls back to
        /// <see cref="DefaultDirectory"/>; otherwise the configured value is used unchanged.
        /// </summary>
        public static string ResolveDirectory(string configured)
        {
            return string.IsNullOrWhiteSpace(configured) ? DefaultDirectory : configured;
        }

        /// <summary>Resolves the full diagnostics log file path inside <paramref name="directory"/>.</summary>
        public static string ResolveDiagnosticsFile(string directory)
        {
            return Path.Combine(ResolveDirectory(directory), DiagnosticsFileName);
        }

        private static string ResolveDefaultHostName()
        {
            var name = Assembly.GetEntryAssembly()?.GetName()?.Name;
            return string.IsNullOrWhiteSpace(name) ? "AgentToolkit" : name;
        }
    }
}
