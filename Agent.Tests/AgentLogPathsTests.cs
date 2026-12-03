using System;
using System.IO;
using Agent.Core.Services;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the consolidated agent log folder: default under Documents, empty-value resolution
    /// and the diagnostics file name.
    /// </summary>
    [TestFixture]
    public class AgentLogPathsTests
    {
        private const string TestHostName = "TestHost";

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            AgentLogPaths.InitializeHostName(TestHostName);
        }

        [Test]
        public void DefaultDirectory_IsDocumentsHostAgentToolkitLogs()
        {
            var expected = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                TestHostName,
                "AgentToolkit",
                "logs");

            Assert.That(AgentLogPaths.DefaultDirectory, Is.EqualTo(expected));
        }

        [Test]
        public void ResolveDirectory_NullEmptyWhitespace_FallsBackToDefault()
        {
            var expected = AgentLogPaths.DefaultDirectory;

            Assert.That(AgentLogPaths.ResolveDirectory(null), Is.EqualTo(expected));
            Assert.That(AgentLogPaths.ResolveDirectory(""), Is.EqualTo(expected));
            Assert.That(AgentLogPaths.ResolveDirectory("   "), Is.EqualTo(expected));
        }

        [Test]
        public void ResolveDirectory_ConfiguredPath_IsUsedUnchanged()
        {
            Assert.That(AgentLogPaths.ResolveDirectory(@"C:\work\logs"), Is.EqualTo(@"C:\work\logs"));
        }

        [Test]
        public void ResolveDiagnosticsFile_AppendsAgentLog()
        {
            Assert.That(
                AgentLogPaths.ResolveDiagnosticsFile(@"C:\work\logs"),
                Is.EqualTo(Path.Combine(@"C:\work\logs", AgentLogPaths.DiagnosticsFileName)));
        }

        [Test]
        public void ResolveDiagnosticsFile_EmptyDirectory_FallsBackToDefault()
        {
            Assert.That(
                AgentLogPaths.ResolveDiagnosticsFile(""),
                Is.EqualTo(Path.Combine(AgentLogPaths.DefaultDirectory, AgentLogPaths.DiagnosticsFileName)));
        }

        [Test]
        public void InitializeHostName_IsIdempotent()
        {
            AgentLogPaths.InitializeHostName("AnotherHost");

            Assert.That(AgentLogPaths.HostName, Is.EqualTo(TestHostName),
                "The first non-empty host name must win; later values are ignored.");
        }
    }
}
