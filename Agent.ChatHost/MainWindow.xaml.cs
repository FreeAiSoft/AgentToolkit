using System;
using System.IO;
using System.Windows;
using Agent.ChatHost.Logging;
using Agent.Core.Stores;
using Agent.Toolkit.Wpf.Controls;

namespace Agent.ChatHost
{
    public partial class MainWindow : Window
    {
        private readonly NLogAgentLogger _logger = new NLogAgentLogger();

        public MainWindow()
        {
            InitializeComponent();

            var appDataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AgentChatHost");

            // The self-contained AgentChatControl builds the Chat/Settings tabs, the chat and
            // settings models, the SQLite settings store and the standalone agent host from
            // defaults. Here we point it at this host's app-data root and inject a persistent
            // SQLite history store plus a real logger (mirrors the extended host).
            Chat.AppDataDirectory = appDataDirectory;

            // The default history store is in-memory and is lost on restart. Use the SQLite store
            // so saved chats persist under <appData>\AgentToolkit\toolkit.db (same DB as settings).
            Chat.HistoryStore = new SqliteChatHistoryStore(appDataDirectory, _logger);

            // Route model/store diagnostics into NLog instead of the silent no-op fallback.
            Chat.Logger = _logger;

            _logger.Info("MainWindow: appDataDirectory=" + appDataDirectory + " historyStore=SqliteChatHistoryStore");

            // Build eagerly so the chat is ready even before the Window is loaded (also idempotent).
            // Point the "Log file path → Open log" button at this host's real NLog file.
            Chat.LogFilePathResolver = () => LogPaths.ResolveLogFile();

            Chat.Run();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            Chat?.Shutdown();
        }
    }
}
