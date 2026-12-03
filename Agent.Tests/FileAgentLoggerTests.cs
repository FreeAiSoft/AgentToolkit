using System;
using System.IO;
using Agent.Core.Services;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the built-in file logger: it must write a timestamped, level-prefixed diagnostics
    /// line into <c>agent.log</c>, follow directory changes and never throw into the caller.
    /// </summary>
    [TestFixture]
    public class FileAgentLoggerTests
    {
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "FileAgentLoggerTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_tempRoot, recursive: true); }
            catch { /* best-effort cleanup */ }
        }

        [Test]
        public void Info_WritesAgentLogWithTimestampLevelMessage()
        {
            var directory = Path.Combine(_tempRoot, "logs");
            var logger = new FileAgentLogger(directory);

            logger.Info("hello");

            var file = Path.Combine(directory, AgentLogPaths.DiagnosticsFileName);
            Assert.That(File.Exists(file), Is.True, "FileAgentLogger must create agent.log in its directory.");
            Assert.That(File.ReadAllText(file), Does.Contain("|INFO|hello"),
                "The diagnostics line must carry the INFO level and the message.");
        }

        [Test]
        public void WarnAndError_WriteTheirLevels()
        {
            var directory = Path.Combine(_tempRoot, "logs");
            var logger = new FileAgentLogger(directory);

            logger.Warn("warn");
            logger.Error("error");

            var text = File.ReadAllText(Path.Combine(directory, AgentLogPaths.DiagnosticsFileName));
            Assert.That(text, Does.Contain("|WARN|warn"));
            Assert.That(text, Does.Contain("|ERROR|error"));
        }

        [Test]
        public void Error_WithException_WritesExceptionText()
        {
            var directory = Path.Combine(_tempRoot, "logs");
            var logger = new FileAgentLogger(directory);

            logger.Error(new InvalidOperationException("boom"));

            var text = File.ReadAllText(Path.Combine(directory, AgentLogPaths.DiagnosticsFileName));
            Assert.That(text, Does.Contain("boom"),
                "The exception text must be appended to the diagnostics line.");
        }

        [Test]
        public void DirectoryChange_WritesToNewFolder()
        {
            var first = Path.Combine(_tempRoot, "first");
            var second = Path.Combine(_tempRoot, "second");
            var logger = new FileAgentLogger(first);
            logger.Info("before");

            logger.Directory = second;
            logger.Info("after");

            var secondFile = Path.Combine(second, AgentLogPaths.DiagnosticsFileName);
            Assert.That(File.Exists(secondFile), Is.True,
                "After changing Directory, subsequent writes must go to the new folder.");
            Assert.That(File.ReadAllText(secondFile), Does.Contain("after"));
        }

        [Test]
        public void Append_InvalidDirectory_DoesNotThrow()
        {
            var logger = new FileAgentLogger("\0invalid");

            Assert.DoesNotThrow(() => logger.Info("x"),
                "FileAgentLogger must swallow filesystem failures instead of throwing into the host.");
        }
    }
}
