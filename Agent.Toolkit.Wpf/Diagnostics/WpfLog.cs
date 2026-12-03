using System;
using Agent.Core.Contracts;
using Agent.Core.Services;

namespace Agent.Toolkit.Wpf.Diagnostics
{
    /// <summary>
    /// Minimal logger for the shared WPF controls. The controls must not depend on a host logging
    /// framework, so they write through an injected <see cref="IAgentLogger"/>; the host can route
    /// these messages to any sink (the built-in file logger, NLog, etc.).
    /// </summary>
    internal static class WpfLog
    {
        private static IAgentLogger _logger = NoOpLogger.Instance;

        public static void SetLogger(IAgentLogger logger) => _logger = logger ?? NoOpLogger.Instance;

        public static void ChatDebug(string message) => _logger.Info(message);

        public static void Info(string message) => _logger.Info(message);

        public static void Warn(string message) => _logger.Warn(message);

        public static void Error(string message) => _logger.Error(message);

        public static void Error(Exception exception, string message = null) => _logger.Error(exception, message);
    }
}
