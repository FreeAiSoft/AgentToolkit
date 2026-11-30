using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Agent.ChatHost.Logging;
using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Core.Stores;
using Agent.Toolkit.Wpf.Controls;

namespace Agent.ChatHost
{
    public partial class MainWindow : Window
    {
        private readonly NLogAgentLogger _logger = new NLogAgentLogger();
        private NaudioMicrophoneRecorder _microphoneRecorder;
        private ISpeechToTextService _speechToTextService;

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

            AttachVoiceServices();
            if (Chat.SettingsModel != null)
                Chat.SettingsModel.SettingsSaved += OnSettingsSaved;
        }

        private void OnSettingsSaved(object sender, EventArgs e)
        {
            AttachVoiceServices();
        }

        private void AttachVoiceServices()
        {
            try
            {
                _microphoneRecorder?.Dispose();
                _microphoneRecorder = new NaudioMicrophoneRecorder(Chat.SettingsModel?.MicrophoneDeviceNumber ?? -1);

                var modelPath = ResolveVoskModelPath(Chat.SettingsModel?.VoskModelPath ?? "");
                if (string.IsNullOrWhiteSpace(modelPath) || !Directory.Exists(modelPath))
                {
                    _speechToTextService = new MissingVoskModelStt();
                    _logger.Warn("Vosk model not found at '" + modelPath +
                        "'. Voice input will show a configuration hint until a model is set in Settings.");
                }
                else
                {
                    _speechToTextService = new VoskSttService(modelPath, _logger.Info);
                }

                Chat.ChatPanel.AttachServices(_microphoneRecorder, _speechToTextService);

                _logger.Info("Voice input attached: Vosk STT (model=" + modelPath + ")");



            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to attach voice input.");
            }
        }

        private static string ResolveVoskModelPath(string configuredPath)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
                return configuredPath;

            var fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VoskModels",
                "vosk-model-small-ru-0.22");

            return Directory.Exists(fallback) ? fallback : "";
        }

        private sealed class MissingVoskModelStt : ISpeechToTextService
        {
            public Task<string> TranscribeAsync(byte[] pcmAudio, string language, CancellationToken cancellationToken = default)
            {
                throw new InvalidOperationException(
                    "Vosk model is not configured. Download vosk-model-small-ru-0.22 and set its folder path in Settings → Speech recognition → Vosk model directory.");
            }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (Chat?.SettingsModel != null)
                Chat.SettingsModel.SettingsSaved -= OnSettingsSaved;

            try { _microphoneRecorder?.Dispose(); } catch { }
            Chat?.Shutdown();
        }
    }
}
