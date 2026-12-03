using System;
using System.IO;
using System.Text;
using Agent.Core.Contracts;

namespace Agent.Core.Services
{
    /// <summary>
    /// Built-in file logger for the toolkit. Writes textual diagnostics lines
    /// <c>&lt;timestamp&gt;|&lt;level&gt;|&lt;message&gt;[&lt;exception&gt;]</c> into
    /// <c>agent.log</c> inside a configurable directory. Append failures are swallowed so logging
    /// never throws into the host or chat pipeline.
    /// </summary>
    public sealed class FileAgentLogger : IAgentLogger
    {
        private readonly object _lock = new object();
        private readonly Func<DateTime> _utcNow;
        private readonly int _maxArchives;
        private readonly long _maxBytes;
        private string _directory;

        /// <summary>
        /// Creates the logger. <paramref name="directory"/> is resolved through
        /// <see cref="AgentLogPaths.ResolveDirectory"/>.
        /// </summary>
        public FileAgentLogger(string directory, int maxArchives = 0, long maxBytes = 0, Func<DateTime> utcNow = null)
        {
            _directory = AgentLogPaths.ResolveDirectory(directory);
            _maxArchives = maxArchives;
            _maxBytes = maxBytes;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        /// <summary>Effective directory the diagnostics log is written to (never null/empty after construction).</summary>
        public string Directory
        {
            get => _directory;
            set => _directory = AgentLogPaths.ResolveDirectory(value);
        }

        /// <summary>Full path of the diagnostics log file.</summary>
        public string FilePath => Path.Combine(_directory, AgentLogPaths.DiagnosticsFileName);

        public void Info(string message) => Append("INFO", message, null);

        public void Warn(string message) => Append("WARN", message, null);

        public void Error(string message) => Append("ERROR", message, null);

        public void Error(Exception exception, string message = null)
            => Append("ERROR", message ?? exception?.Message, exception);

        private void Append(string level, string message, Exception exception)
        {
            try
            {
                lock (_lock)
                {
                    if (!string.IsNullOrWhiteSpace(_directory))
                        System.IO.Directory.CreateDirectory(_directory);

                    var line = _utcNow().ToString("o") + "|" + level + "|" + (message ?? "");
                    if (exception != null)
                        line += Environment.NewLine + exception;

                    File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
                    RotateIfNeeded();
                }
            }
            catch
            {
                // Logging is best-effort: never surface file-system failures to the caller.
            }
        }

        private void RotateIfNeeded()
        {
            if (_maxBytes <= 0 || _maxArchives <= 0)
                return;

            var info = new FileInfo(FilePath);
            if (!info.Exists || info.Length <= _maxBytes)
                return;

            for (var i = _maxArchives; i >= 1; i--)
            {
                var source = i == 1 ? FilePath : FilePath + "." + (i - 1);
                var target = FilePath + "." + i;
                if (!File.Exists(source))
                    continue;

                if (File.Exists(target))
                    File.Delete(target);
                File.Move(source, target);
            }
        }
    }
}
