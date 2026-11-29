using System;
using System.IO;
using System.Windows;
using Agent.ChatHost.Extended.Logging;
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

            _logger.Info("MainWindow: appDataDirectory=" + appDataDirectory + " historyStore=SqliteChatHistoryStore");

            // Build eagerly so the chat is ready even before the Window is loaded (also idempotent).
            // Point the "Log file path → Open log" button at this host's real NLog file.
            Chat.LogFilePathResolver = () => LogPaths.ResolveLogFile();

            Chat.Run();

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

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            Chat?.Shutdown();
        }
    }
}