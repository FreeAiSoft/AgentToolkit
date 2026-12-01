using System;
using System.IO;
using NUnit.Framework;
using Agent.Core.Services;

namespace Agent.Tests
{
    [TestFixture]
    public class RepositoryRootResolverTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "toolkit_root_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_root, recursive: true); }
            catch { /* best-effort cleanup */ }
        }

        [Test]
        public void Resolve_FindsGitFolder()
        {
            Directory.CreateDirectory(Path.Combine(_root, ".git"));
            var nested = Path.Combine(_root, "src", "project");
            Directory.CreateDirectory(nested);

            Assert.That(RepositoryRootResolver.Resolve(nested), Is.EqualTo(Path.GetFullPath(_root)));
        }

        [Test]
        public void Resolve_FindsSlnxFile()
        {
            File.WriteAllText(Path.Combine(_root, "App.slnx"), "");
            var nested = Path.Combine(_root, "src");
            Directory.CreateDirectory(nested);

            Assert.That(RepositoryRootResolver.Resolve(nested), Is.EqualTo(Path.GetFullPath(_root)));
        }

        [Test]
        public void Resolve_FindsSlnFile()
        {
            File.WriteAllText(Path.Combine(_root, "App.sln"), "");
            var nested = Path.Combine(_root, "src");
            Directory.CreateDirectory(nested);

            Assert.That(RepositoryRootResolver.Resolve(nested), Is.EqualTo(Path.GetFullPath(_root)));
        }

        [Test]
        public void Resolve_StartDirectoryItself_ReturnsItself()
        {
            Directory.CreateDirectory(Path.Combine(_root, ".git"));

            Assert.That(RepositoryRootResolver.Resolve(_root), Is.EqualTo(Path.GetFullPath(_root)));
        }

        [Test]
        public void Resolve_NoRoot_ReturnsNull()
        {
            var nested = Path.Combine(_root, "src");
            Directory.CreateDirectory(nested);

            Assert.That(RepositoryRootResolver.Resolve(nested), Is.Null);
        }
    }
}
