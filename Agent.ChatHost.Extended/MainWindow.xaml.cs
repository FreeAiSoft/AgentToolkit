using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Agent.ChatHost.Extended.Logging;
using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Core.Stores;
using Agent.Toolkit.Wpf.Controls;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Agent.ChatHost.Extended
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
                "AgentChatHost.Extended");

            // Point the toolkit at this host's app-data root (settings/history).
            Chat.AppDataDirectory = appDataDirectory;

            // The default history store is in-memory and is lost on restart. Use the SQLite store
            // so saved chats persist under <appData>\AgentToolkit\toolkit.db (same DB as settings).
            Chat.HistoryStore = new SqliteChatHistoryStore(appDataDirectory, _logger);

            // The extended host injects a real NLog-backed logger. ChatModel, SettingsModel and
            // every store then use it instead of the silent no-op fallback.
            Chat.Logger = _logger;

            // No RuntimeProvider override here: the control defaults to the settings-driven runtime
            // (SettingsRuntimeProvider), which honors the OpenAI-compatible/Anthropic provider
            // configured on the Settings tab. An unconfigured provider still falls back to the
            // deterministic offline stub through AiProviderFactory.

            _logger.Info("MainWindow: appDataDirectory=" + appDataDirectory + " historyStore=SqliteChatHistoryStore");

            // Build eagerly so the chat is ready even before the Window is loaded (also idempotent).
            // Point the "Log file path → Open log" button at this host's real NLog file.
            Chat.LogFilePathResolver = () => LogPaths.ResolveLogFile();

            Chat.Run();

            AttachVoiceServices();
            if (Chat.SettingsModel != null)
                Chat.SettingsModel.SettingsSaved += OnSettingsSaved;

            if (IsTestSettingsScrollbarRequested())
            {
                // The flag switches to the Settings tab (which holds the scrollbar we're
                // diagnosing) and wires a one-shot post-layout probe that logs the applied styles.
                Chat.TrySelectTab("Settings");
                Loaded += OnTestSettingsScrollbarLoaded;
            }
        }

        private static bool IsTestSettingsScrollbarRequested()
        {
            return Array.Exists(
                Environment.GetCommandLineArgs(),
                arg => string.Equals(arg, "-test-settings-scrollbar", StringComparison.OrdinalIgnoreCase));
        }

        private void OnTestSettingsScrollbarLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnTestSettingsScrollbarLoaded;
            Dispatcher.BeginInvoke(new Action(LogSettingsScrollbarDiagnostics), DispatcherPriority.Loaded);
        }

        private void LogSettingsScrollbarDiagnostics()
        {
            // 1) Whether the scrollbar-width system key was actually overridden in app resources.
            var overrideValue = Application.Current.Resources[SystemParameters.VerticalScrollBarWidthKey];
            _logger.Info($"scrollbar-test: VerticalScrollBarWidthKey override = {(overrideValue ?? "null")} (expected 3)");

            // 2) Find the ScrollViewer instances inside SettingsControl via the visual tree.
            foreach (var viewer in FindVisualChildren<ScrollViewer>(Chat.SettingsPanel))
            {
                if (!viewer.IsVisible)
                    continue;

                _logger.Info($"scrollbar-test: ScrollViewer.Style = {DescribeStyle(viewer.Style)}");
                _logger.Info($"scrollbar-test: ScrollViewer.Template = {(viewer.Template == null ? "null" : "set")}");

                viewer.ApplyTemplate();
                var bar = viewer.Template?.FindName("PART_VerticalScrollBar", viewer) as ScrollBar;
                if (bar == null)
                {
                    _logger.Info("scrollbar-test: PART_VerticalScrollBar not found");
                    continue;
                }

                _logger.Info(
                    $"scrollbar-test: ScrollBar Style={DescribeStyle(bar.Style)} " +
                    $"Width={bar.Width} ActualWidth={bar.ActualWidth} " +
                    $"Visibility={bar.Visibility} Computed={viewer.ComputedVerticalScrollBarVisibility}");
            }
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null)
                yield break;

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T typed)
                    yield return typed;

                foreach (var descendant in FindVisualChildren<T>(child))
                    yield return descendant;
            }
        }

        private static string DescribeStyle(Style style)
            => style == null
                ? "null"
                : $"TargetType={style.TargetType?.Name}, BasedOn={style.BasedOn?.TargetType?.Name ?? "null"}";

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

        // Разнотипные шаблоны сообщений, чтобы нагрузка на рендер была реалистичной:
        // короткий текст, markdown-разметка, code fences (csharp/json/diff), таблица,
        // task list, длинный абзац и юникод/эмодзи.
        private static readonly string[] PerfTemplates =
        {
            "Привет! Это короткое сообщение.",
            "Проверка **жирного**, *курсива* и `inline-кода` в одной строке.",
            "Заголовки и списки:\n\n## Заголовок\n\n- первый пункт\n- второй пункт\n- третий пункт",
            "Код C#:\n\n```csharp\npublic sealed class Demo\n{\n    public int Value { get; set; }\n\n    public int Sum(int a, int b)\n    {\n        return a + b;\n    }\n}\n```",
            "JSON-фрагмент:\n\n```json\n{\n  \"name\": \"perf-bench\",\n  \"count\": 500,\n  \"enabled\": true\n}\n```",
            "Diff-фрагмент:\n\n```diff\n- var name = input.Text;\n+ var name = input.Text.Trim();\n```",
            "Таблица:\n\n| Метрика | Значение |\n| --- | ---: |\n| Сообщений | 500 |\n| Время | 12.3 с |",
            "Задачи:\n\n- [x] собрать стенд\n- [x] добавить сообщения\n- [ ] проанализировать FPS",
            "Длинный текст: " + new string('с', 400) + " продолжение абзаца с большим объёмом текста для проверки переноса строк.",
            "Эмодзи и юникод: 🚀 тест производительности — латиница/кириллица/数字."
        };

        private static string BuildPerfMessage(int index)
        {
            var template = PerfTemplates[index % PerfTemplates.Length];
            // Уникальный маркер номера, чтобы отличать сообщения и исключить повторы контента.
            return template + "\n\n---\n\n#" + (index + 1);
        }

        // Реалистичная эмуляция чата: каждая отправка проходит через Host.SendChatAsync, то есть
        // через реальный агентский цикл (Enqueue -> AgentRunner -> StubAiProvider -> карточки user/agent).
        private async void Button_Click_1(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(PerfCount.Text, out var count) || count <= 0)
                count = 250;

            var button = sender as Button;
            if (button != null)
                button.IsEnabled = false;
            PerfResult.Text = "Запуск…";

            var sw = Stopwatch.StartNew();
            try
            {
                for (var i = 0; i < count; i++)
                    await Chat.ChatPanel.Host.SendChatAsync(BuildPerfMessage(i), null);

                // Даём WPF завершить отложенную отрисовку, прежде чем фиксировать итог.
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                sw.Stop();

                PerfResult.Text =
                    "Отправок: " + count +
                    ", карточек: " + (Chat.Model?.Messages.Count ?? 0) +
                    ", время: " + sw.Elapsed.TotalSeconds.ToString("F2") + " с";
            }
            catch (Exception ex)
            {
                PerfResult.Text = "Ошибка: " + ex.Message;
            }
            finally
            {
                if (button != null)
                    button.IsEnabled = true;
            }
        }

        private void Button_Clear(object sender, RoutedEventArgs e)
        {
            Chat.ChatPanel.Host.StartNewChat();
            PerfResult.Text = "";
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            //Hello, I'm host
            _ = Chat.ChatPanel.Host.SendChatAsync("Hello, I'm host", null);
        }
    }
}