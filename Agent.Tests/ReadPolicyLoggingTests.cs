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
                Assert.That(result, Does.Contain("outside the allowed roots"));
                Assert.That(logger.Infos.Any(i => i.Contains("read_files") && i.Contains("result=deny")), Is.True);
                Assert.That(logger.Warns.Any(w => w.Contains("reason=outside-roots")), Is.True);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }


        [Test]
        public async Task ReadFiles_ServiceDirectory_ReportsReason()
        {
            var root = TempRoot();
            try
            {
                var denied = Path.Combine(root, "bin", "file.cs");
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root }
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.ReadFiles(new JObject { ["paths"] = new JArray { denied } }, CancellationToken.None);

                Assert.That(result, Does.Contain("Access denied by read policy: " + denied));
                Assert.That(result, Does.Contain("denied service/build directory \"bin\""));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public async Task ReadFiles_SensitiveFile_ReportsReason()
        {
            var root = TempRoot();
            try
            {
                var denied = Path.Combine(root, ".env");
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root }
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.ReadFiles(new JObject { ["paths"] = new JArray { denied } }, CancellationToken.None);

                Assert.That(result, Does.Contain("Access denied by read policy: " + denied));
                Assert.That(result, Does.Contain("file name \".env\" is denied"));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public async Task ReadFiles_NoRoots_ReportsReason()
        {
            var root = TempRoot();
            try
            {
                var path = Path.Combine(root, "file.txt");
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = Array.Empty<string>()
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.ReadFiles(new JObject { ["paths"] = new JArray { path } }, CancellationToken.None);

                Assert.That(result, Does.Contain("Access denied by read policy: " + path));
                Assert.That(result, Does.Contain("no allowed read roots are configured"));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public void Evaluate_ReturnsReasonForEveryDenial()
        {
            var root = TempRoot();
            try
            {
                Assert.That(ReadPathPolicy.Evaluate(null, new[] { root }, null, true, true).ReasonCode, Is.EqualTo("empty-or-whitespace"));
                Assert.That(ReadPathPolicy.Evaluate(Path.Combine(root, "bin", "x.cs"), new[] { root }, null, true, true).ReasonCode, Is.EqualTo("service-directory"));
                Assert.That(ReadPathPolicy.Evaluate(Path.Combine(root, ".env"), new[] { root }, null, true, true).ReasonCode, Is.EqualTo("exact-name"));
                Assert.That(ReadPathPolicy.Evaluate(Path.Combine(root, "file.txt"), Array.Empty<string>(), null, true, true).ReasonCode, Is.EqualTo("no-roots"));
                Assert.That(ReadPathPolicy.Evaluate(Path.Combine(Path.GetTempPath(), "elsewhere", "file.txt"), new[] { root }, null, true, true).ReasonCode, Is.EqualTo("outside-roots"));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public void NativeToolHostDependencies_Logger_DefaultsToNull()
        {
            var deps = new NativeToolHostDependencies();
            Assert.That(deps.Logger, Is.Null);
        }

        [Test]
        public async Task ReadFiles_NullLogger_DoesNotThrow()
        {
            var root = TempRoot();
            try
            {
                var outside = Path.Combine(Path.GetTempPath(), "agent-readpolicy-nulllogger-" + Guid.NewGuid().ToString("N"), "file.txt");
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root },
                    Logger = null
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.ReadFiles(new JObject { ["paths"] = new JArray { outside } }, CancellationToken.None);

                Assert.That(result, Does.Contain("Access denied by read policy: " + outside));
                Assert.That(result, Does.Contain("outside the allowed roots"));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public async Task ReadFiles_MissingPaths_LogsArgumentsBeforeRejecting()
        {
            var root = TempRoot();
            try
            {
                var logger = new CapturingLogger();
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root },
                    Logger = logger
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.ReadFiles(new JObject(), CancellationToken.None);

                Assert.That(result, Does.Contain("missing or empty"));
                Assert.That(logger.Infos.Any(i => i.Contains("read_files paths=[]")), Is.True);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public async Task ListFiles_DeniedPath_LogsAccessDeniedMarker()
        {
            var root = TempRoot();
            try
            {
                var outside = Path.Combine(Path.GetTempPath(), "agent-listpolicy-outside-" + Guid.NewGuid().ToString("N"));
                var logger = new CapturingLogger();
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root },
                    Logger = logger
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.ListFiles(new JObject { ["path"] = outside, ["recursive"] = false }, CancellationToken.None);

                Assert.That(result, Does.Contain("Access denied by read policy: " + outside));
                Assert.That(result, Does.Contain("outside the allowed roots"));
                Assert.That(logger.Infos.Any(i => i.Contains("list_files path=" + outside)), Is.True);
                Assert.That(logger.Warns.Any(w => w.Contains("ACCESS-DENIED") && w.Contains("list_files")), Is.True);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public async Task Editor_DeniedPath_LogsAccessDeniedMarker()
        {
            var root = TempRoot();
            try
            {
                var outside = Path.Combine(Path.GetTempPath(), "agent-editorpolicy-outside-" + Guid.NewGuid().ToString("N"), "file.txt");
                var logger = new CapturingLogger();
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root },
                    Logger = logger
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.Editor(new JObject { ["path"] = outside, ["new_text"] = "x" }, CancellationToken.None);

                Assert.That(result, Does.Contain("Access denied by write policy: " + outside));
                Assert.That(result, Does.Contain("outside the allowed roots"));
                Assert.That(logger.Infos.Any(i => i.Contains("editor path=" + outside)), Is.True);
                Assert.That(logger.Warns.Any(w => w.Contains("ACCESS-DENIED") && w.Contains("editor")), Is.True);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public async Task DownloadFile_DeniedPath_LogsAccessDeniedMarker()
        {
            var root = TempRoot();
            try
            {
                var outside = Path.Combine(Path.GetTempPath(), "agent-downloadpolicy-outside-" + Guid.NewGuid().ToString("N"), "file.txt");
                var logger = new CapturingLogger();
                var deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = new[] { root },
                    Logger = logger
                };

                var handlers = DefaultNativeToolHandlers.Create(deps);
                var result = await handlers.DownloadFile(new JObject { ["url"] = "https://example.com/file.txt", ["path"] = outside }, CancellationToken.None);

                Assert.That(result, Does.Contain("Access denied by write policy: " + outside));
                Assert.That(result, Does.Contain("outside the allowed roots"));
                Assert.That(logger.Infos.Any(i => i.Contains("download_file path=" + outside)), Is.True);
                Assert.That(logger.Warns.Any(w => w.Contains("ACCESS-DENIED") && w.Contains("download_file")), Is.True);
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
