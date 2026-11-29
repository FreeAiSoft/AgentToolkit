using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the PublicApiAnalyzers infrastructure: the four toolkit assemblies reference the
    /// analyzer package, each has a non-empty shipped baseline plus an unshipped file, and the
    /// nullable-disabled assemblies suppress the RS0037 nullability-tracking recommendation.
    /// </summary>
    [TestFixture]
    public class PublicApiAnalyzersGuardTests
    {
        private static readonly string[] ToolkitProjects =
        {
            "Agent.Core", "Agent.Models", "Agent.Mvvm", "Agent.Toolkit.Wpf"
        };

        private static string RepoRoot => FindRepoRoot();

        [Test]
        public void AllToolkitProjects_ReferencePublicApiAnalyzers()
        {
            foreach (var project in ToolkitProjects)
            {
                var path = Path.Combine(RepoRoot, project, project + ".csproj");
                var code = File.ReadAllText(path);

                Assert.That(code, Does.Contain("Microsoft.CodeAnalysis.PublicApiAnalyzers"),
                    project + " must reference the PublicApiAnalyzers package.");
            }
        }

        [Test]
        public void AllToolkitProjects_HavePublicApiFiles()
        {
            foreach (var project in ToolkitProjects)
            {
                var shipped = Path.Combine(RepoRoot, project, "PublicAPI.Shipped.txt");
                var unshipped = Path.Combine(RepoRoot, project, "PublicAPI.Unshipped.txt");

                Assert.That(File.Exists(shipped), Is.True,
                    project + " must have a PublicAPI.Shipped.txt baseline.");
                Assert.That(File.Exists(unshipped), Is.True,
                    project + " must have a PublicAPI.Unshipped.txt file.");
                Assert.That(File.ReadAllText(shipped).Trim().Length, Is.GreaterThan(0),
                    project + " PublicAPI.Shipped.txt must contain the baseline.");
            }
        }

        [Test]
        public void DirectoryBuildProps_SuppressesRs0037()
        {
            var code = File.ReadAllText(Path.Combine(RepoRoot, "Directory.Build.props"));

            Assert.That(code, Does.Contain("RS0037"),
                "Directory.Build.props must suppress RS0037 for the nullable-disabled assemblies.");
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

