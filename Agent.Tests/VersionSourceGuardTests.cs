using System;
using System.IO;
using System.Linq;
using Agent.Versioning;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// §9.4 — regression guard for the 1.24.1.20 → 1.65.1.1 failure: the release version comes
    /// only from Directory.Build.props, and every trace of the legacy feed-derived versioning
    /// (PackToolkitToFeed, PackTool, VersionBumper, AgentSkipReleasePack) is gone from the code.
    /// </summary>
    [TestFixture]
    public class VersionSourceGuardTests
    {
        private static readonly string[] ScriptAndWorkflowExtensions = { ".csproj", ".ps1", ".yml", ".yaml" };
        private static readonly string[] ProductionCodeExtensions = { ".cs", ".csproj", ".ps1" };
        private static readonly string[] ExcludedDirectoryNames =
            { ".git", "bin", "obj", "feed", "artifacts", "docs", "packages" };

        private static string RepoRoot => FindRepoRoot();

        [Test]
        public void VersionComesOnlyFromDirectoryBuildProps()
        {
            var props = File.ReadAllText(Path.Combine(RepoRoot, "Directory.Build.props"));
            var version = DirectoryBuildPropsVersion.ReadFromText(props);

            Assert.That(version, Is.EqualTo("1.25.0"),
                "The canonical version must be 1.25.0 in Directory.Build.props.");
            Assert.That(TagValidator.IsValidTagFormat("v" + version), Is.True,
                "The version must map to a valid vMAJOR.MINOR.PATCH tag.");
        }

        [Test]
        public void NoPackToolkitToFeedTarget()
        {
            var code = File.ReadAllText(Path.Combine(RepoRoot, "Agent.Core", "Agent.Core.csproj"));

            Assert.That(code, Does.Not.Contain("PackToolkitToFeed"),
                "Agent.Core.csproj must not contain the legacy PackToolkitToFeed post-build target.");
        }

        [Test]
        public void NoAgentSkipReleasePackReferences()
        {
            foreach (var file in EnumerateFiles(RepoRoot, ScriptAndWorkflowExtensions, ExcludedDirectoryNames))
            {
                Assert.That(File.ReadAllText(file), Does.Not.Contain("AgentSkipReleasePack"),
                    file + " must not reference AgentSkipReleasePack.");
            }
        }

        [Test]
        public void NoFeedDerivedVersionBump()
        {
            var excluded = ExcludedDirectoryNames.Concat(new[] { "Agent.Tests" }).ToArray();

            foreach (var file in EnumerateFiles(RepoRoot, ProductionCodeExtensions, excluded))
            {
                var text = File.ReadAllText(file);

                Assert.That(text, Does.Not.Contain("VersionBumper"),
                    file + " must not contain VersionBumper.");
                Assert.That(text, Does.Not.Contain("ComputeNextFromFeed"),
                    file + " must not contain ComputeNextFromFeed.");
            }
        }

        [Test]
        public void PackTool_IsNotInSolution()
        {
            var slnx = File.ReadAllText(Path.Combine(RepoRoot, "AgentToolkit.slnx"));

            Assert.That(slnx, Does.Not.Contain("PackTool.csproj"),
                "AgentToolkit.slnx must not reference the legacy PackTool project.");
        }

        private static string[] EnumerateFiles(string root, string[] extensions, string[] excludedDirectoryNames)
        {
            return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(path =>
                {
                    var relative = path.Substring(root.Length)
                        .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    var segments = relative.Split(
                        new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                        StringSplitOptions.RemoveEmptyEntries);

                    return !segments.Any(segment =>
                               excludedDirectoryNames.Contains(segment, StringComparer.OrdinalIgnoreCase)) &&
                           extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
                })
                .ToArray();
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "Agent.Toolkit.Wpf")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "Agent.Tests")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate the AgentToolkit repository root.");
        }
    }
}
