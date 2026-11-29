using System;
using System.IO;

namespace Agent.Core.Services
{
    /// <summary>
    /// Single source of truth for the per-user data directory.
    ///
    /// Visual Studio 2022 (17.x) and Visual Studio 2026 (18.x) can be installed side by side,
    /// so persisted state must not be shared between them. All state is therefore stored under
    /// <c>%AppData%\AgentChat\&lt;version&gt;</c>, where <c>&lt;version&gt;</c> is the Visual
    /// Studio major version ("17" or "18") reported by the host.
    /// </summary>
    public static class AppDataPaths
    {
        private static readonly string AppData =
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        private static readonly string LocalAppData =
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        /// <summary>Name of the root folder used under AppData/LocalAppData/Temp for persisted state.</summary>
        private const string RootFolderName = "AgentChat";

        private static readonly string TempRoot = Path.Combine(Path.GetTempPath(), RootFolderName);

        /// <summary>
        /// Major Visual Studio version the extension is running in ("17" or "18").
        /// Empty until the VSIX host initializes it; an empty value falls back to the
        /// legacy unversioned folder so tests and early startup keep working.
        /// </summary>
        public static string VersionScope { get; private set; } = "";

        /// <summary>Shared root, used when no version scope is active.</summary>
        public static string Root => Path.Combine(AppData, RootFolderName);

        /// <summary>Current versioned root (<c>%AppData%\AgentChat\&lt;version&gt;</c>).</summary>
        public static string ScopedRoot =>
            string.IsNullOrWhiteSpace(VersionScope) ? Root : Path.Combine(Root, VersionScope);

        /// <summary>Shared local root (<c>%LocalAppData%\AgentChat</c>).</summary>
        public static string LocalRoot => Path.Combine(LocalAppData, RootFolderName);

        /// <summary>Current versioned local root (<c>%LocalAppData%\AgentChat\&lt;version&gt;</c>).</summary>
        public static string LocalScopedRoot =>
            string.IsNullOrWhiteSpace(VersionScope) ? LocalRoot : Path.Combine(LocalRoot, VersionScope);

        /// <summary>Current versioned temp root (<c>%Temp%\AgentChat\&lt;version&gt;</c>).</summary>
        public static string TempScopedRoot =>
            string.IsNullOrWhiteSpace(VersionScope) ? TempRoot : Path.Combine(TempRoot, VersionScope);

        /// <summary>Sets the version scope once from the host's DTE version string (e.g. "17.13.2").</summary>
        public static void InitializeScope(string vsVersion)
        {
            if (!string.IsNullOrWhiteSpace(VersionScope))
                return;

            if (!string.IsNullOrWhiteSpace(vsVersion))
            {
                var parts = vsVersion.Split('.');
                if (parts.Length > 0 && int.TryParse(parts[0], out var major) && major > 0)
                {
                    VersionScope = major.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return;
                }
            }

            VersionScope = "";
        }

        /// <summary>Builds a path under the versioned roaming root.</summary>
        public static string Resolve(params string[] segments) => CombinePath(ScopedRoot, segments);

        /// <summary>Builds a path under the versioned local root.</summary>
        public static string ResolveLocal(params string[] segments) => CombinePath(LocalScopedRoot, segments);

        /// <summary>Builds a path under the versioned temp root.</summary>
        public static string ResolveTemp(params string[] segments) => CombinePath(TempScopedRoot, segments);

        /// <summary>
        /// Id of the currently open workspace, or empty when no solution is open. Set by the host
        /// via <see cref="SetWorkspaceScope"/>; storage scopes resolve their files through it.
        /// </summary>
        public static string WorkspaceId { get; private set; } = "";

        /// <summary>Root folder holding every per-workspace folder (<c>...\workspaces</c>).</summary>
        public static string WorkspacesRoot => Path.Combine(ScopedRoot, "workspaces");

        /// <summary>Folder of the current workspace, or empty when no workspace is active.</summary>
        public static string WorkspaceScopedRoot =>
            string.IsNullOrWhiteSpace(WorkspaceId) ? "" : Path.Combine(WorkspacesRoot, WorkspaceId);

        /// <summary>Sets the current workspace scope; an empty or whitespace id clears it.</summary>
        public static void SetWorkspaceScope(string workspaceId)
        {
            WorkspaceId = string.IsNullOrWhiteSpace(workspaceId) ? "" : workspaceId;
        }

        /// <summary>Builds a path under the workspace folder of the given id.</summary>
        public static string ResolveWorkspace(string workspaceId, params string[] segments) =>
            CombinePath(Path.Combine(WorkspacesRoot, workspaceId), segments);

        /// <summary>
        /// Builds a path under the current workspace folder; falls back to the versioned root when
        /// no workspace is active (so global stores keep working without a solution open).
        /// </summary>
        public static string ResolveWorkspaceCurrent(params string[] segments) =>
            string.IsNullOrWhiteSpace(WorkspaceId) ? CombinePath(ScopedRoot, segments) : CombinePath(WorkspaceScopedRoot, segments);

        /// <summary>Creates the current workspace directory; a no-op when no workspace is active.</summary>
        public static void EnsureWorkspaceDirectory()
        {
            if (string.IsNullOrWhiteSpace(WorkspaceId))
                return;

            Directory.CreateDirectory(WorkspaceScopedRoot);
        }

        private static string CombinePath(string root, string[] segments)
        {
            var path = root;
            foreach (var segment in segments)
                path = Path.Combine(path, segment);
            return path;
        }

    }
}
