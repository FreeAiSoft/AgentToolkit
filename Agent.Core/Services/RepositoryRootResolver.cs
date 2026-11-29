using System;
using System.IO;
using System.Linq;

namespace Agent.Core.Services
{
    /// <summary>
    /// Resolves the repository/solution root used by the native tools (git, memory bank, skills,
    /// read roots). The resolver walks up from a starting directory until it finds a directory
    /// that contains a solution file (<c>*.slnx</c>/<c>*.sln</c>) or a <c>.git</c> folder, so the
    /// tools share one deterministic root instead of relying on the host's working directory.
    /// </summary>
    public static class RepositoryRootResolver
    {
        /// <summary>Solution files that mark a repository root.</summary>
        private static readonly string[] SolutionPatterns = { "*.slnx", "*.sln" };

        /// <summary>Resolves the repository root from the current application base directory.</summary>
        public static string Resolve()
        {
            return Resolve(AppDomain.CurrentDomain.BaseDirectory);
        }

        /// <summary>Resolves the repository root by walking up from <paramref name="startDirectory"/>.</summary>
        public static string Resolve(string startDirectory)
        {
            var current = startDirectory;
            while (!string.IsNullOrWhiteSpace(current))
            {
                if (IsRepositoryRoot(current))
                    return Path.GetFullPath(current);

                var parent = Path.GetDirectoryName(current);
                if (string.IsNullOrWhiteSpace(parent) || string.Equals(parent, current, StringComparison.Ordinal))
                    return null;
                current = parent;
            }
            return null;
        }

        private static bool IsRepositoryRoot(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return false;

            if (Directory.Exists(Path.Combine(directory, ".git")))
                return true;

            foreach (var pattern in SolutionPatterns)
            {
                try
                {
                    if (Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).Any())
                        return true;
                }
                catch
                {
                    // best effort: unreadable directories simply do not count as a root
                }
            }

            return false;
        }
    }
}
