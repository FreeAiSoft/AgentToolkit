using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Agent.Core.Contracts;
using Agent.Core.Models;

namespace Agent.Core.Services
{
    /// <summary>
    /// Strict, mode-independent path policy for the agent's read tools. A path is allowed only when
    /// it lies inside one of the allowed roots AND does not hit a denied service directory or match a
    /// sensitive/secret file name. Callers decide whether to apply the policy (e.g. only in Plan mode).
    /// </summary>
    public static class ReadPathPolicy
    {
        private static readonly HashSet<string> DeniedDirectoryNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "bin", "obj", ".git", ".vs", "node_modules", "packages",
                "TestResults", ".idea", ".vscode", "__pycache__"
            };

        private static readonly HashSet<string> DeniedExactFileNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".env", "web.config", "id_rsa", "id_dsa", "id_ecdsa", "id_ed25519"
            };

        private static readonly string[] DeniedFilePrefixes =
        {
            "secrets", ".env.", "id_rsa.", "id_dsa.", "id_ecdsa.", "id_ed25519."
        };

        private static readonly string[] DeniedFileSuffixes =
        {
            ".pem", ".key", ".pfx", ".p12", ".snk", ".rdp", ".user", ".secret"
        };

        /// <summary>
        /// Returns true when the path is inside one of <paramref name="allowedRoots"/> and is not a
        /// denied directory or a sensitive/secret file. Returns false for empty/invalid paths and when
        /// no roots are configured (secure by default).
        /// </summary>
        public static bool IsAllowed(string fullPath, IReadOnlyCollection<string> allowedRoots, bool denyServiceDirectories = true, bool denySensitiveFiles = true)
        {
            return IsAllowed(fullPath, allowedRoots, null, denyServiceDirectories, denySensitiveFiles);
        }

        /// <summary>
        /// Diagnostic variant of <see cref="IsAllowed(string, IReadOnlyCollection{string}, bool, bool)"/>
        /// that reports each decision step to the supplied logger. The public overload is a thin
        /// wrapper over this with a null logger, so the enforcement behaviour is unchanged.
        /// </summary>
        internal static bool IsAllowed(
            string fullPath,
            IReadOnlyCollection<string> allowedRoots,
            IAgentLogger logger,
            bool denyServiceDirectories,
            bool denySensitiveFiles)
        {
            // logger may be null (host did not inject one); all calls below use null-conditional.

            if (string.IsNullOrWhiteSpace(fullPath))
            {
                logger?.Warn("[read-policy] deny reason=empty-or-whitespace path=" + (fullPath ?? ""));
                return false;
            }

            string full;
            try
            {
                full = Path.GetFullPath(fullPath);
            }
            catch (Exception ex)
            {
                logger?.Warn("[read-policy] deny reason=invalid-path path=" + (fullPath ?? "") + " error=" + ex.Message);
                return false;
            }

            logger?.Info("[read-policy] check path=" + fullPath + " full=" + full +
                " roots=[" + FormatRoots(allowedRoots) + "]" +
                " denyServiceDirectories=" + denyServiceDirectories +
                " denySensitiveFiles=" + denySensitiveFiles);

            // 1. Deny service/build directories anywhere along the path.
            if (denyServiceDirectories)
            {
                var segment = GetPathSegments(full).FirstOrDefault(DeniedDirectoryNames.Contains);
                if (segment != null)
                {
                    logger?.Warn("[read-policy] deny reason=service-directory segment=" + segment + " path=" + full);
                    return false;
                }
            }

            // 2. Deny sensitive/secret file names.
            if (denySensitiveFiles)
            {
                var fileName = Path.GetFileName(full);
                if (!string.IsNullOrWhiteSpace(fileName))
                {
                    var reason = GetDeniedFileNameReason(fileName);
                    if (reason != null)
                    {
                        logger?.Warn("[read-policy] deny reason=" + reason + " fileName=" + fileName + " path=" + full);
                        return false;
                    }
                }
            }

            // 3. Allow only inside one of the configured roots.
            if (allowedRoots == null || allowedRoots.Count == 0)
            {
                logger?.Warn("[read-policy] deny reason=no-roots path=" + full);
                return false;
            }

            foreach (var root in allowedRoots)
            {
                if (string.IsNullOrWhiteSpace(root))
                    continue;
                if (IsUnder(root, full))
                {
                    logger?.Info("[read-policy] allow path=" + full + " root=" + root);
                    return true;
                }
            }

            logger?.Warn("[read-policy] deny reason=outside-roots path=" + full + " roots=[" + FormatRoots(allowedRoots) + "]");
            return false;
        }

        /// <summary>
        /// True when <paramref name="path"/> equals <paramref name="root"/> or is a descendant of it,
        /// using canonical full paths and a case-insensitive comparison (Windows file system).
        /// </summary>
        public static bool IsUnder(string root, string path)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(path))
                return false;

            string rootFull;
            string pathFull;
            try
            {
                rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                pathFull = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return false;
            }

            return string.Equals(rootFull, pathFull, StringComparison.OrdinalIgnoreCase)
                || pathFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatRoots(IReadOnlyCollection<string> roots)
        {
            if (roots == null || roots.Count == 0)
                return "";
            return string.Join(" | ", roots);
        }

        /// <summary>
        /// Mode-aware read gate. In Act mode the agent has full read access (any path, including
        /// secrets); in every other mode the strict <see cref="IsAllowed"/> policy is applied.
        /// </summary>
        public static bool IsReadAllowed(string fullPath, IReadOnlyCollection<string> allowedRoots, AgentMode mode, bool denyServiceDirectories = true, bool denySensitiveFiles = true)
        {
            // Note: DefaultNativeToolHandlers calls IsAllowed directly (its handlers do not receive
            // AgentMode), so file tools enforce the policy in every mode. Use this gate from callers
            // that actually hold the mode.
            if (mode == AgentMode.Act)
                return true;
            return IsAllowed(fullPath, allowedRoots, denyServiceDirectories, denySensitiveFiles);
        }

        private static IEnumerable<string> GetPathSegments(string fullPath)
        {
            var segments = new List<string>();
            var current = fullPath;
            while (!string.IsNullOrEmpty(current))
            {
                var leaf = Path.GetFileName(current);
                if (!string.IsNullOrEmpty(leaf))
                    segments.Add(leaf);

                var parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent) || parent == current)
                    break;
                current = parent;
            }
            return segments;
        }

        private static string GetDeniedFileNameReason(string fileName)
        {
            if (DeniedExactFileNames.Contains(fileName))
                return "exact-name";

            // appsettings.json / appsettings.Development.json / appsettings.Production.json ...
            if (fileName.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase)
                && fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                return "appsettings-json";

            var prefix = DeniedFilePrefixes.FirstOrDefault(p => fileName.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            if (prefix != null)
                return "prefix:" + prefix;

            var suffix = DeniedFileSuffixes.FirstOrDefault(s => fileName.EndsWith(s, StringComparison.OrdinalIgnoreCase));
            if (suffix != null)
                return "suffix:" + suffix;

            // *credentials* anywhere in the name (e.g. my-credentials.json, credentials.txt).
            if (fileName.IndexOf("credential", StringComparison.OrdinalIgnoreCase) >= 0)
                return "credential";

            return null;
        }

        private static bool IsDeniedFileName(string fileName)
        {
            return GetDeniedFileNameReason(fileName) != null;
        }
    }
}