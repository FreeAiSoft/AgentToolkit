using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Agent.Core.AgentTools;
using Agent.Core.Contracts;
using Agent.Core.Services;

namespace Agent.Tests
{
    [TestFixture]
    public class ReadPolicyLoggingTests
    {
        private sealed class CapturingLogger : IAgentLogger
        {
            public readonly List<string> Infos = new List<string>();
            public readonly List<string> Warns = new List<string>();
            public readonly List<string> Errors = new List<string>();

            public void Info(string message) => Infos.Add(message);
            public void Warn(string message) => Warns.Add(message);
            public void Error(string message) => Errors.Add(message);
            public void Error(Exception exception, string message = null) => Errors.Add(message ?? exception?.Message ?? "");
        }

        [Test]
        public void IsAllowed_ServiceDirectory_LogsReason()
        {
            var root = TempRoot();
            try
            {
                var logger = new CapturingLogger();
                var allowed = ReadPathPolicy.IsAllowed(Path.Combine(root, "bin", "file.cs"), new[] { root }, logger, denyServiceDirectories: true, denySensitiveFiles: true);

                Assert.That(allowed, Is.False);
                Assert.That(logger.Warns.Any(w => w.Contains("reason=service-directory") && w.Contains("segment=bin")), Is.True);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public void IsAllowed_SensitiveFile_LogsReason()
        {
            var root = TempRoot();
            try
            {
                var logger = new CapturingLogger();
                var allowed = ReadPathPolicy.IsAllowed(Path.Combine(root, ".env"), new[] { root }, logger, denyServiceDirectories: true, denySensitiveFiles: true);

                Assert.That(allowed, Is.False);
                Assert.That(logger.Warns.Any(w => w.Contains("reason=exact-name") && w.Contains("fileName=.env")), Is.True);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public void IsAllowed_NoRoots_LogsReason()
        {
            var logger = new CapturingLogger();
            var allowed = ReadPathPolicy.IsAllowed(@"C:\some\file.txt", new string[0], logger, denyServiceDirectories: true, denySensitiveFiles: true);

            Assert.That(allowed, Is.False);
            Assert.That(logger.Warns.Any(w => w.Contains("reason=no-roots")), Is.True);
        }

        [Test]
        public void IsAllowed_InsideRoot_LogsAllow()
        {
            var root = TempRoot();
            try
            {
                var logger = new CapturingLogger();
                var allowed = ReadPathPolicy.IsAllowed(Path.Combine(root, "src", "file.txt"), new[] { root }, logger, denyServiceDirectories: true, denySensitiveFiles: true);

                Assert.That(allowed, Is.True);
                Assert.That(logger.Infos.Any(i => i.Contains("allow path=")), Is.True);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public async Task ReadFiles_DeniedPath_LogsToolAndResult()
        {
            var root = TempRoot();
            try
            {
                var outside = Path.Combine(Path.GetTempPath(), "agent-readpolicy-outside-" + Guid.NewGuid().ToString("N"), "file.txt");
                var logger = new CapturingLogger();
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root },
                    Logger = logger
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.ReadFiles(new JObject { ["paths"] = new JArray { outside } }, CancellationToken.None);

                Assert.That(result, Does.Contain("Access denied by read policy: " + outside));
                Assert.That(logger.Infos.Any(i => i.Contains("read_files") && i.Contains("result=deny")), Is.True);
                Assert.That(logger.Warns.Any(w => w.Contains("reason=outside-roots")), Is.True);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        private static string TempRoot()
        {
            var root = Path.Combine(Path.GetTempPath(), "agent-readpolicy-log-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }
    }
}
