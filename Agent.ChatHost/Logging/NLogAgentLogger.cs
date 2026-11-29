using System;
using Agent.Core.Contracts;
using NLog;

namespace Agent.ChatHost.Logging
{
    /// <summary>
    /// <see cref="IAgentLogger"/> adapter over NLog. Mirrors the extended host's adapter so the
    /// thin host also writes model/store diagnostics into the shared NLog pipeline.
    /// </summary>
    public sealed class NLogAgentLogger : IAgentLogger
    {
        private readonly Logger _logger;

        public NLogAgentLogger()
            : this(LogManager.GetLogger("Agent.ChatHost"))
        {
        }

        public NLogAgentLogger(Logger logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public void Info(string message) => _logger.Info(message);

        public void Warn(string message) => _logger.Warn(message);

        public void Error(string message) => _logger.Error(message);

        public void Error(Exception exception, string message = null)
        {
            if (exception == null)
            {
                _logger.Error(message ?? string.Empty);
                return;
            }

            if (string.IsNullOrWhiteSpace(message))
                _logger.Error(exception);
            else
                _logger.Error(exception, message);
        }
    }
}
