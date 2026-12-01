using System.IO;
using NUnit.Framework;
using Agent.Core.Services;

namespace Agent.Tests
{
    [TestFixture]
    public class WorkspaceIdentityTests
    {
        [Test]
        public void ComputeId_SamePath_IsStable()
        {
            Assert.That(
                WorkspaceIdentity.ComputeId("C:\\repos\\AgentToolkit"),
                Is.EqualTo(WorkspaceIdentity.ComputeId("C:\\repos\\AgentToolkit")));
        }

        [Test]
        public void ComputeId_DifferentPaths_ProduceDifferentIds()
        {
            Assert.That(
                WorkspaceIdentity.ComputeId("C:\\repos\\AgentToolkit"),
                Is.Not.EqualTo(WorkspaceIdentity.ComputeId("C:\\repos\\Other")));
        }

        [Test]
        public void ComputeId_IgnoresTrailingSeparators()
        {
            var withSeparator = "C:\\repos\\AgentToolkit" + Path.DirectorySeparatorChar;

            Assert.That(
                WorkspaceIdentity.ComputeId(withSeparator),
                Is.EqualTo(WorkspaceIdentity.ComputeId("C:\\repos\\AgentToolkit")));
        }

        [Test]
        public void ComputeId_IgnoresCase()
        {
            Assert.That(
                WorkspaceIdentity.ComputeId("C:\\REPOS\\AGENTTOOLKIT"),
                Is.EqualTo(WorkspaceIdentity.ComputeId("c:\\repos\\agenttoolkit")));
        }

        [Test]
        public void ComputeId_NormalizesSlashes()
        {
            var backslashes = "C:" + Path.DirectorySeparatorChar + "repos" + Path.DirectorySeparatorChar + "agent";
            var forwardSlashes = "C:" + Path.AltDirectorySeparatorChar + "repos" + Path.AltDirectorySeparatorChar + "agent";

            Assert.That(
                WorkspaceIdentity.ComputeId(forwardSlashes),
                Is.EqualTo(WorkspaceIdentity.ComputeId(backslashes)));
        }

        [Test]
        public void ComputeId_NullOrWhitespace_ReturnsEmpty()
        {
            Assert.That(WorkspaceIdentity.ComputeId(null), Is.Empty);
            Assert.That(WorkspaceIdentity.ComputeId(""), Is.Empty);
            Assert.That(WorkspaceIdentity.ComputeId("   "), Is.Empty);
        }

        [Test]
        public void ComputeId_IsLowercaseHexSha1()
        {
            var id = WorkspaceIdentity.ComputeId("C:\\repos\\AgentToolkit");

            Assert.That(id, Is.EqualTo(id.ToLowerInvariant()));
            Assert.That(id, Does.Match("^[0-9a-f]{40}$"));
        }
    }
}
