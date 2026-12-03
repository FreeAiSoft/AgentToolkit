using System;
using System.IO;
using System.Collections.Generic;
using Agent.Core.AgentTools;
using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Core.Stores;

namespace Agent.Models
{
    /// <summary>
    /// UI-free assembler for the toolkit chat graph. Resolves defaults, creates and runs the
    /// <see cref="ChatModel"/> and <see cref="SettingsModel"/>, and returns the resolved seams so
    /// the WPF facade (and headless tests) can wire everything from one place.
    /// </summary>
    public static class ToolkitHostFactory
    {
        /// <summary>
        /// Default host app-data root used when the host passes none. It is the user's roaming
        /// application-data root; <see cref="ToolkitSettingsStore"/> then appends its own
        /// <c>AgentToolkit</c> folder, so settings end up in <c>%AppData%\AgentToolkit\toolkit.db</c>.
        /// </summary>
        public static string DefaultAppDataDirectory =>
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        private static IReadOnlyList<IAgentTool> BuildToolCatalog(ToolkitChatConfiguration config, NativeToolHostDependencies dependencies)
        {
            if (config.ToolCatalog != null)
                return config.ToolCatalog;

            var registry = NativeToolCatalog.BuildRegistry(dependencies: dependencies);
            config.RegisterTools?.Invoke(registry);
            return registry.All();
        }

        public static ToolkitChatContext Build(ToolkitChatConfiguration config)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            AgentLogPaths.InitializeHostName(config.HostName);

            var fileLogger = config.Logger as FileAgentLogger;
            var logger = config.Logger;
            if (logger == null)
            {
                fileLogger = new FileAgentLogger(AgentLogPaths.DefaultDirectory);
                logger = fileLogger;
            }
            var appDataDirectory = string.IsNullOrWhiteSpace(config.AppDataDirectory)
                ? DefaultAppDataDirectory
                : config.AppDataDirectory;

            var settingsStore = config.SettingsStore
                ?? new ToolkitSettingsStore(appDataDirectory, config.WorkspaceProvider, logger: logger);
            var historyStore = config.HistoryStore ?? new InMemoryChatHistoryStore();

            logger.Info("[toolkit-host] appDataDirectory=" + appDataDirectory +
                " logger=" + logger.GetType().Name +
                " historyStore=" + historyStore.GetType().Name +
                " settingsStore=" + settingsStore.GetType().Name);

            var settings = new SettingsModel(
                settingsStore,
                workspaceProvider: config.WorkspaceProvider,
                folderPicker: config.FolderPicker,
                fileWriter: config.FileWriter ?? SystemFileWriter.Instance,
                fileOpener: config.FileOpener ?? SystemFileOpener.Instance,
                logFilePathResolver: config.LogFilePathResolver,

                conversationChatLogFilePathResolver: config.ConversationChatLogFilePathResolver,
                logger: logger);
            var nativeToolDependencies = config.NativeToolDependencies ?? NativeToolHostDependencies.AutoDetect();
            if (nativeToolDependencies.Logger == null)
                nativeToolDependencies.Logger = logger;

            settings.SetToolCatalog(BuildToolCatalog(config, nativeToolDependencies));

            var chat = new ChatModel(historyStore, config.UiStateStore, workspaceProvider: config.WorkspaceProvider, logger: logger);

            settings.Run();
            chat.Run();

            if (fileLogger != null)
                fileLogger.Directory = settings.LogDirectory;

            return new ToolkitChatContext
            {
                Chat = chat,
                Logger = logger,
                Settings = settings,
                SettingsStore = settingsStore,
                HistoryStore = historyStore,
                UiStateStore = config.UiStateStore,
                RuntimeProvider = config.RuntimeProvider,
                HostActions = config.HostActions,
                ThemeService = config.ThemeService,
                McpServersJson = config.McpServersJson,
                McpServers = config.McpServers,
                CheckpointIntegration = config.CheckpointIntegration,
                HostActionDefinitions = config.HostActionDefinitions,
                NativeToolDependencies = nativeToolDependencies,
                RegisterTools = config.RegisterTools,
                AppDataDirectory = appDataDirectory
            };
        }
    }
}
