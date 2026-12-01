using NUnit.Framework;
using Agent.Core.Services;

namespace Agent.Tests
{
    [TestFixture]
    public class WorkspaceResolverTests
    {
        [Test]
        public void Resolve_SolutionOpen_WinsOverFolder()
        {
            var info = WorkspaceResolver.Resolve(true, "C:\\sln\\MyApp.sln", "C:\\folder\\MyFolder");

            Assert.That(info, Is.Not.Null);
            Assert.That(info.Name, Is.EqualTo("MyApp"));
            Assert.That(info.Path, Is.EqualTo("C:\\sln"));
        }

        [Test]
        public void Resolve_SolutionOpen_EmptyPath_FallsBackToFolder()
        {
            var info = WorkspaceResolver.Resolve(true, "  ", "C:\\folder\\MyFolder");

            Assert.That(info, Is.Not.Null);
            Assert.That(info.Name, Is.EqualTo("MyFolder"));
            Assert.That(info.Path, Is.EqualTo("C:\\folder\\MyFolder"));
        }

        [Test]
        public void Resolve_NothingOpen_ReturnsNull()
        {
            Assert.That(WorkspaceResolver.Resolve(false, null, null), Is.Null);
            Assert.That(WorkspaceResolver.Resolve(false, "", "   "), Is.Null);
        }

        [Test]
        public void Resolve_Folder_TrimsTrailingSeparators()
        {
            var info = WorkspaceResolver.Resolve(false, null, "C:\\folder\\MyFolder\\");

            Assert.That(info, Is.Not.Null);
            Assert.That(info.Name, Is.EqualTo("MyFolder"));
            Assert.That(info.Path, Is.EqualTo("C:\\folder\\MyFolder"));
        }

        [Test]
        public void Resolve_Folder_UsesFolderNameAndId()
        {
            var info = WorkspaceResolver.Resolve(false, null, "C:\\folder\\MyFolder");

            Assert.That(info.Name, Is.EqualTo("MyFolder"));
            Assert.That(info.Id, Is.EqualTo(WorkspaceIdentity.ComputeId("C:\\folder\\MyFolder")));
        }

        [Test]
        public void Resolve_Solution_UsesSolutionNameAndDirectoryId()
        {
            var info = WorkspaceResolver.Resolve(true, "C:\\sln\\MyApp.sln", null);

            Assert.That(info.Name, Is.EqualTo("MyApp"));
            Assert.That(info.Id, Is.EqualTo(WorkspaceIdentity.ComputeId("C:\\sln")));
        }
    }
}
