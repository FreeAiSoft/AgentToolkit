using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Agent.Core.AgentTools;
using Agent.Core.Contracts;
using Agent.Core.Providers;
using Agent.Core.Services;
using Agent.Mvvm;

namespace Agent.Models
{
    /// <summary>
    /// Settings tab model: owns the editable extension settings and the save scenario.
    /// <para>
    /// The model is UI-free by contract (<c>documentation/13-model-layer.md</c>): it is constructed
    /// and asserted without a view model and without a view. Persistence is injected through
    /// <see cref="ISettingsStore"/>. Every editable value is an observable property so the XAML
    /// binds TwoWay and the code-behind no longer pushes/pulls control values.
    /// </para>
    /// </summary>
    public sealed class SettingsModel : BaseModel
    {
        private readonly ISettingsStore _store;
        private readonly IAgentLogger _logger;

        private string _baseUrl = "https://api.openai.com/v1";
        private string _apiKey = "";
        private string _model = "gpt-4o-mini";
        private string _providerId = "";
        private string _azureApiVersion = "";
        private string _azureDeploymentName = "";
        private double _temperature = 0.2;
        private string _reasoningEffort = "";
        private string _skillsPath = "";
        private int _contextWindowSize = 409600;
        private int _timeoutSeconds = 300;
        private int _retryTimeoutMinutes = 30;
        private int _retryBaseDelaySeconds = 1;
        private int _retryMaxDelaySeconds = 30;
        private bool _noRetryOn4xx = true;
        private double _inputPricePerMillion = 0.27;
        private double _cacheHitPricePerMillion = 0.07;
        private double _cacheLossDropRatioPercent = 0;
        private double _outputPricePerMillion = 1.10;
        private bool _autoCompact = true;
        private double _compactThreshold = 0.85;
        private double _reserveFraction = 0.12;
        private int _keepRecentMessages = 6;
        private int _toolResultMaxChars = 12000;
        private bool _useToolRole = true;
        private bool _showControls = false;
        private string _toolCallingMode = "JsonChat";
        private string _memoryBankMode = "Disabled";
        private int _maxIterations = 8;
        private int _maxStagnantRepeats = 3;
        private bool _stagnantLoopNudge = true;
        private bool _allowReadFiles = true;
        private bool _allowEditFiles = true;
        private bool _allowExecuteCommand = false;
        private bool _allowWebFetch = false;
        private bool _allowMcp = false;
        private bool _askBeforeEachTool = false;
        private string _mcpServersJson = "";
        private bool _allowSubagents = false;
        private int _subagentMaxIterations = 4;
        private int _subagentMaxDepth = 2;
        private string _userName = "";
        private bool _addressByName = false;
        private string _logDirectory = "";


        private string _speechToTextProvider = "Auto";
        private string _speechToTextModel = "whisper-1";
        private string _speechToTextLanguage = "ru";
        private string _voskModelPath = "";
        private bool _speechAutoSend = false;
        private bool _playCompletionSound = true;
        private string _completionSound = "Asterisk";
        private int _microphoneDeviceNumber = -1;
        private bool _autoCaptureRuntimeExceptions = false;
        private bool _checkpointsEnabled = true;
        private bool _roslynSemanticsEnabled = true;
        private bool _filterBuildTestOutput = true;
        private bool _proxyEnabled = false;
        private string _proxyHost = "";
        private int _proxyPort = 8080;
        private string _proxyUsername = "";
        private string _proxyPassword = "";
        private string _baseTheme = "Dark";
        private string _themeMode = "Manual";
        private string _primaryHex = "#6750A4";
        private string _secondaryHex = "#625B71";

        private readonly IWorkspaceLogSettingsStore _workspaceLogStore;
        private readonly IWorkspaceProvider _workspaceProvider;
        private readonly ISecretsStore _secretsStore;
        private readonly Func<IAiProvider> _aiProvider;
        private readonly IFolderPicker _folderPicker;
        private readonly ISolutionPathProvider _solutionPathProvider;
        private readonly IFileWriter _fileWriter;
        private readonly IFileOpener _fileOpener;
        private readonly Func<string> _logFilePathResolver;

        private readonly Func<string> _conversationChatLogFilePathResolver;

        private readonly ObservableCollection<string> _additionalReadPaths = new ObservableCollection<string>();
        private readonly List<AgentToolToggleGroup> _nativeToolGroups = new List<AgentToolToggleGroup>();
        private readonly List<string> _disabledAgentTools = new List<string>();
        private IReadOnlyList<IAgentTool> _toolCatalog;
        private string _selectedReadPath;
        private bool _denyServiceDirectories = true;
        private bool _denySensitiveFiles = true;

        // Global fallback values of the log paths, kept so Save can write them back unchanged when
        // the effective (UI) values are workspace-scoped instead.
        private string _globalLogDirectory = "";


        /// <summary>Raised after the settings were normalized and persisted.</summary>
        public event EventHandler SettingsSaved;

        public SettingsModel(
            ISettingsStore settingsStore,
            IWorkspaceLogSettingsStore workspaceLogStore = null,
            IWorkspaceProvider workspaceProvider = null,
            ISecretsStore secretsStore = null,
            Func<IAiProvider> aiProvider = null,
            IFolderPicker folderPicker = null,
            ISolutionPathProvider solutionPathProvider = null,
            IFileWriter fileWriter = null,
            IFileOpener fileOpener = null,
            Func<string> logFilePathResolver = null,

            Func<string> conversationChatLogFilePathResolver = null,
            IAgentLogger logger = null)
        {
            _store = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
            _logger = logger ?? NoOpLogger.Instance;
            _workspaceLogStore = workspaceLogStore;
            _workspaceProvider = workspaceProvider;
            _secretsStore = secretsStore;
            _aiProvider = aiProvider;
            _folderPicker = folderPicker;
            _solutionPathProvider = solutionPathProvider;
            _fileWriter = fileWriter;
            _fileOpener = fileOpener;
            _logFilePathResolver = logFilePathResolver;

            _conversationChatLogFilePathResolver = conversationChatLogFilePathResolver;

            RebuildNativeToolGroups();
        }

        /// <summary>Loads persisted settings into the observable properties.</summary>
        public override void Run() => Load();

        /// <summary>Reads the persisted settings and applies them to the observable properties.</summary>
        public void Load()
        {
            var data = _store.Load();
            Apply(data);

            _globalLogDirectory = LogDirectory;
            _logger.Info("SettingsModel.Load: applied " + DescribeProvider(data));


            ApplyWorkspaceLogSettings();

            // The API key lives in the secrets store, not in the settings JSON. Fall back to the
            // legacy JSON value so an existing key is migrated transparently on the first save.
            var secret = _secretsStore?.LoadApiKey();
            ApiKey = !string.IsNullOrEmpty(secret) ? secret : (data?.ApiKey ?? "");
        }

        /// <summary>Builds a <see cref="SettingsData"/> snapshot from the current property values.</summary>
        public SettingsData ToSettingsData()
        {
            return new SettingsData
            {
                BaseUrl = _baseUrl,
                ApiKey = _apiKey,
                Model = _model,
                ProviderId = _providerId,
                AzureApiVersion = _azureApiVersion,
                AzureDeploymentName = _azureDeploymentName,
                Temperature = _temperature,
                ReasoningEffort = _reasoningEffort,
                SkillsPath = _skillsPath,
                ContextWindowSize = _contextWindowSize,
                TimeoutSeconds = _timeoutSeconds,
                RetryTimeoutMinutes = _retryTimeoutMinutes,
                RetryBaseDelaySeconds = _retryBaseDelaySeconds,
                RetryMaxDelaySeconds = _retryMaxDelaySeconds,
                NoRetryOn4xx = _noRetryOn4xx,
                InputPricePerMillion = _inputPricePerMillion,
                CacheHitPricePerMillion = _cacheHitPricePerMillion,
                CacheLossDropRatioPercent = _cacheLossDropRatioPercent,
                OutputPricePerMillion = _outputPricePerMillion,
                AutoCompact = _autoCompact,
                CompactThreshold = _compactThreshold,
                ReserveFraction = _reserveFraction,
                KeepRecentMessages = _keepRecentMessages,
                ToolResultMaxChars = _toolResultMaxChars,
                UseToolRole = _useToolRole,
                ShowControls = _showControls,
                ToolCallingMode = _toolCallingMode,
                MemoryBankMode = _memoryBankMode,
                MaxIterations = _maxIterations,
                MaxStagnantRepeats = _maxStagnantRepeats,
                StagnantLoopNudge = _stagnantLoopNudge,
                AllowReadFiles = _allowReadFiles,
                AllowEditFiles = _allowEditFiles,
                AllowExecuteCommand = _allowExecuteCommand,
                AllowWebFetch = _allowWebFetch,
                AllowMcp = _allowMcp,
                AskBeforeEachTool = _askBeforeEachTool,
                McpServersJson = _mcpServersJson,
                AllowSubagents = _allowSubagents,
                SubagentMaxIterations = _subagentMaxIterations,
                SubagentMaxDepth = _subagentMaxDepth,
                UserName = _userName,
                AddressByName = _addressByName,
                LogDirectory = _logDirectory,

                SpeechToTextProvider = _speechToTextProvider,

                SpeechToTextModel = _speechToTextModel,
                SpeechToTextLanguage = _speechToTextLanguage,
                VoskModelPath = _voskModelPath,
                SpeechAutoSend = _speechAutoSend,
                PlayCompletionSound = _playCompletionSound,
                CompletionSound = _completionSound,
                MicrophoneDeviceNumber = _microphoneDeviceNumber,
                AutoCaptureRuntimeExceptions = _autoCaptureRuntimeExceptions,
                CheckpointsEnabled = _checkpointsEnabled,
                RoslynSemanticsEnabled = _roslynSemanticsEnabled,
                FilterBuildTestOutput = _filterBuildTestOutput,
                ProxyEnabled = _proxyEnabled,
                ProxyHost = _proxyHost,
                ProxyPort = _proxyPort,
                ProxyUsername = _proxyUsername,
                ProxyPassword = _proxyPassword,
                BaseTheme = _baseTheme,
                ThemeMode = _themeMode,
                PrimaryHex = _primaryHex,
                SecondaryHex = _secondaryHex,
                AdditionalReadPaths = new List<string>(_additionalReadPaths),
                DisabledAgentTools = BuildDisabledNativeTools(),
                DenyServiceDirectories = _denyServiceDirectories,
                DenySensitiveFiles = _denySensitiveFiles
            };
        }

        /// <summary>Validates, persists and raises <see cref="SettingsSaved"/>.</summary>
        public void SaveSettingsCommand()
        {
            var data = ToSettingsData();
            _logger.Info("SettingsModel.SaveSettingsCommand: provider snapshot " + DescribeProvider(data));
            SettingsData.Normalize(data);
            Apply(data);

            // Split persistence: log paths go to the workspace scope (when a workspace is open),
            // the API key goes to the secrets store, everything else stays global.
            var workspace = _workspaceProvider?.GetCurrentWorkspace();
            if (workspace != null && _workspaceLogStore != null)
            {
                _workspaceLogStore.Save(new WorkspaceLogSettings
                {
                    LogDirectory = LogDirectory

                });

                // Preserve the global fallback values instead of duplicating the workspace ones.
                data.LogDirectory = _globalLogDirectory;

            }

            if (_secretsStore != null)
            {
                // The API key goes to the secrets store and stays out of the settings payload.
                data.ApiKey = "";
                if (string.IsNullOrEmpty(_apiKey))
                    _secretsStore.ClearApiKey();
                else
                    _secretsStore.SaveApiKey(_apiKey);
            }
            // When no secrets store is injected, keep the key in data so the plain/legacy store
            // (settings.json or SQLite) persists it and Load() can fall back to data.ApiKey.

            _store.Save(data);
            _logger.Info("SettingsModel.SaveSettingsCommand: persisted " + DescribeProvider(data));
            SettingsSaved?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Re-applies the workspace-scoped log settings after the open solution changed. The host
        /// calls this on <see cref="IWorkspaceProvider.WorkspaceChanged"/> so the effective log paths
        /// follow the newly opened/closed workspace.
        /// </summary>
        public void ReloadWorkspaceScope() => ApplyWorkspaceLogSettings();

        /// <summary>
        /// Composes the effective log paths: workspace values (when set) win over the global
        /// fallback; the global fallback wins over the default "next to the extension".
        /// </summary>
        private void ApplyWorkspaceLogSettings()
        {
            var workspaceLogs = LoadWorkspaceLogSettings();

            LogDirectory = FirstNonEmpty(workspaceLogs.LogDirectory, _globalLogDirectory);

        }

        private WorkspaceLogSettings LoadWorkspaceLogSettings()
        {
            if (_workspaceProvider?.GetCurrentWorkspace() == null || _workspaceLogStore == null)
                return new WorkspaceLogSettings();

            try
            {
                return _workspaceLogStore.Load() ?? new WorkspaceLogSettings();
            }
            catch
            {
                return new WorkspaceLogSettings();
            }
        }

        private static string FirstNonEmpty(string first, string second)
            => string.IsNullOrEmpty(first) ? (second ?? "") : first;

        private static string DirectoryOf(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return "";
            return Path.GetDirectoryName(filePath) ?? "";
        }


        private void Apply(SettingsData data)
        {
            if (data == null)
                return;

            ProviderId = AiProviderId.Normalize(data.ProviderId);
            BaseUrl = data.BaseUrl;
            ApiKey = data.ApiKey;
            Model = data.Model;
            AzureApiVersion = data.AzureApiVersion;
            AzureDeploymentName = data.AzureDeploymentName;
            Temperature = data.Temperature;
            ReasoningEffort = data.ReasoningEffort;
            SkillsPath = data.SkillsPath;
            ContextWindowSize = data.ContextWindowSize;
            TimeoutSeconds = data.TimeoutSeconds;
            RetryTimeoutMinutes = data.RetryTimeoutMinutes;
            RetryBaseDelaySeconds = data.RetryBaseDelaySeconds;
            RetryMaxDelaySeconds = data.RetryMaxDelaySeconds;
            NoRetryOn4xx = data.NoRetryOn4xx;
            InputPricePerMillion = data.InputPricePerMillion;
            CacheHitPricePerMillion = data.CacheHitPricePerMillion;
            CacheLossDropRatioPercent = data.CacheLossDropRatioPercent;
            OutputPricePerMillion = data.OutputPricePerMillion;
            AutoCompact = data.AutoCompact;
            CompactThreshold = data.CompactThreshold;
            ReserveFraction = data.ReserveFraction;
            KeepRecentMessages = data.KeepRecentMessages;
            ToolResultMaxChars = data.ToolResultMaxChars;
            UseToolRole = data.UseToolRole;
            ShowControls = data.ShowControls;
            ToolCallingMode = data.ToolCallingMode;
            MemoryBankMode = data.MemoryBankMode;
            MaxIterations = data.MaxIterations;
            MaxStagnantRepeats = data.MaxStagnantRepeats;
            StagnantLoopNudge = data.StagnantLoopNudge;
            AllowReadFiles = data.AllowReadFiles;
            AllowEditFiles = data.AllowEditFiles;
            AllowExecuteCommand = data.AllowExecuteCommand;
            AllowWebFetch = data.AllowWebFetch;
            AllowMcp = data.AllowMcp;
            AskBeforeEachTool = data.AskBeforeEachTool;
            McpServersJson = data.McpServersJson ?? "";
            AllowSubagents = data.AllowSubagents;
            SubagentMaxIterations = data.SubagentMaxIterations;
            SubagentMaxDepth = data.SubagentMaxDepth;
            UserName = data.UserName;
            AddressByName = data.AddressByName;
            LogDirectory = FirstNonEmpty(
                data.LogDirectory,
                FirstNonEmpty(
                    data.ChatLogDirectory,
                    FirstNonEmpty(DirectoryOf(data.ChatLogFilePath), DirectoryOf(data.LogFilePath))));


            SpeechToTextProvider = data.SpeechToTextProvider;
            SpeechToTextModel = data.SpeechToTextModel;
            SpeechToTextLanguage = data.SpeechToTextLanguage;
            VoskModelPath = data.VoskModelPath;
            SpeechAutoSend = data.SpeechAutoSend;
            PlayCompletionSound = data.PlayCompletionSound;
            CompletionSound = data.CompletionSound;
            MicrophoneDeviceNumber = data.MicrophoneDeviceNumber;
            AutoCaptureRuntimeExceptions = data.AutoCaptureRuntimeExceptions;
            CheckpointsEnabled = data.CheckpointsEnabled;
            RoslynSemanticsEnabled = data.RoslynSemanticsEnabled;
            FilterBuildTestOutput = data.FilterBuildTestOutput;
            ProxyEnabled = data.ProxyEnabled;
            ProxyHost = data.ProxyHost;
            ProxyPort = data.ProxyPort;
            ProxyUsername = data.ProxyUsername;
            ProxyPassword = data.ProxyPassword;
            BaseTheme = data.BaseTheme;
            ThemeMode = data.ThemeMode ?? "Manual";
            PrimaryHex = data.PrimaryHex;
            SecondaryHex = data.SecondaryHex;
            _additionalReadPaths.Clear();
            if (data.AdditionalReadPaths != null)
            {
                foreach (var path in data.AdditionalReadPaths)
                {
                    if (!string.IsNullOrWhiteSpace(path))
                        _additionalReadPaths.Add(path.Trim());
                }
            }

            DenyServiceDirectories = data.DenyServiceDirectories;
            DenySensitiveFiles = data.DenySensitiveFiles;

            ApplyDisabledNativeTools(data.DisabledAgentTools);
        }

        







        #region Native tool toggles

        /// <summary>Groups of the native tools the user can enable/disable on the Native tools settings tab.</summary>
        public IReadOnlyList<AgentToolToggleGroup> NativeToolGroups => _nativeToolGroups;

        /// <summary>
        /// Replaces the tool catalog shown on the Native tools tab with the live tools from the
        /// registry (native + host-registered + MCP). The host factory calls this on startup; hosts
        /// with a custom runtime can call it again to refresh dynamically connected tools.
        /// </summary>
        public void SetToolCatalog(IEnumerable<IAgentTool> tools)
        {
            _toolCatalog = tools?.Where(t => t != null).ToList();
            RebuildNativeToolGroups();
            ApplyDisabled(_nativeToolGroups, _disabledAgentTools);
        }

        private void RebuildNativeToolGroups()
        {
            _nativeToolGroups.Clear();
            var tools = _toolCatalog;
            if (tools == null || tools.Count == 0)
            {
                foreach (var entry in NativeToolCatalog.All)
                    AddToolToggle(entry.Name, entry.Group, entry.Description, entry.Mutates, isAvailable: true);
            }
            else
            {
                foreach (var tool in tools)
                    AddToolToggle(tool.Name, ToolMetadata.CategoryOf(tool), tool.Description, tool.Mutates, ToolMetadata.IsAvailable(tool));
            }
        }

        private void AddToolToggle(string name, string category, string description, bool mutates, bool isAvailable)
        {
            if (string.IsNullOrWhiteSpace(category))
                return;

            var group = _nativeToolGroups.FirstOrDefault(g => string.Equals(g.Name, category, StringComparison.Ordinal));
            if (group == null)
            {
                group = new AgentToolToggleGroup(category);
                _nativeToolGroups.Add(group);
            }

            group.Items.Add(new AgentToolToggleItem(name, category, description, mutates, isEnabled: true, isAvailable: isAvailable));
        }


        private void ApplyDisabledNativeTools(IReadOnlyCollection<string> disabledNames)
        {
            _disabledAgentTools.Clear();
            if (disabledNames != null)
            {
                foreach (var name in disabledNames)
                {
                    if (!string.IsNullOrWhiteSpace(name))
                        _disabledAgentTools.Add(name);
                }
            }

            ApplyDisabled(_nativeToolGroups, _disabledAgentTools);
        }

        private static void ApplyDisabled(IEnumerable<AgentToolToggleGroup> groups, IReadOnlyCollection<string> disabledNames)
        {
            foreach (var group in groups)
            {
                foreach (var item in group.Items)
                {
                    item.IsEnabled = disabledNames == null || !disabledNames.Contains(item.Name);
                }
            }
        }

        private List<string> BuildDisabledNativeTools()
        {
            var disabled = new List<string>();
            CollectDisabled(_nativeToolGroups, disabled);
            return disabled;
        }

        private static void CollectDisabled(IEnumerable<AgentToolToggleGroup> groups, List<string> disabled)
        {
            foreach (var group in groups)
            {
                foreach (var item in group.Items)
                {
                    if (!item.IsEnabled)
                        disabled.Add(item.Name);
                }
            }
        }

        #endregion Native tool toggles

        #region Read scope commands

        /// <summary>Command target: pick a folder and add it to the Plan-mode read scope.</summary>
        public void AddReadPathCommand()
        {
            var initial = _solutionPathProvider?.GetSolutionDirectory() ?? "";
            var folder = _folderPicker?.PickFolder("Select a folder the agent may read in Plan mode", initial);
            if (string.IsNullOrWhiteSpace(folder))
                return;

            var trimmed = folder.Trim();
            foreach (var existing in _additionalReadPaths)
            {
                if (string.Equals(existing, trimmed, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            _additionalReadPaths.Add(trimmed);
            SelectedReadPath = trimmed;
        }

        /// <summary>Command target: remove the selected folder from the Plan-mode read scope.</summary>
        public void RemoveReadPathCommand()
        {
            if (string.IsNullOrWhiteSpace(SelectedReadPath))
                return;

            _additionalReadPaths.Remove(SelectedReadPath);
            SelectedReadPath = null;
        }

        #endregion Read scope commands

        /// <summary>Formatted temperature for the slider caption (single decimal).</summary>
        public string TemperatureText => _temperature.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        #region File/prompt utility commands

        /// <summary>Command target: re-read the prompt templates from disk (when the provider supports it).</summary>
        public void RefreshPromptsFromDiskCommand()
        {
            var ai = _aiProvider?.Invoke();
            if (ai is IPromptReloadable reloadable)
            {
                reloadable.ReloadPromptsFromDisk();
                NotifyMessage(new Notify
                {
                    Message = "Prompts reloaded from disk: " + PromptPaths.ResolvePromptsDirectory(),
                    NotifyLevel = NotifyLevel.Success
                });
            }
            else
            {
                NotifyMessage(new Notify
                {
                    Message = "Prompts reload is unavailable for the current provider (stub/offline).",
                    NotifyLevel = NotifyLevel.Warning
                });
            }
        }

        /// <summary>Command target: copy the shipped user documentation to a chosen folder.</summary>
        public void ExportDocumentationCommand()
            => ExportDirectory(HelpDocumentation.ResolveDocsDirectory(), "Docs", "Documentation");

        /// <summary>Command target: copy the shipped prompt templates to a chosen folder.</summary>
        public void ExportPromptsCommand()
            => ExportDirectory(PromptPaths.ResolvePromptsDirectory(), "Prompts", "Prompts");

        /// <summary>Command target: open the extension log file in an external editor.</summary>
        public void OpenLogCommand()
            => OpenLogFile(ResolveLogFilePath(_logFilePathResolver, AgentLogPaths.ResolveDiagnosticsFile(LogDirectory)), "Log file path is not available.", "log");

        /// <summary>Command target: open the chat log file in an external editor.</summary>
        public void OpenChatLogCommand()
        {
            var conversationFile = ResolveLogFilePath(_conversationChatLogFilePathResolver, null);
            if (!string.IsNullOrWhiteSpace(conversationFile))
            {
                OpenLogFile(conversationFile, "Chat log file path is not available.", "chat log");
                return;
            }

            OpenLogFolderCommand();
        }

        /// <summary>Command target: open the folder that holds the consolidated logs.</summary>
        public void OpenLogFolderCommand()
            => OpenFolder(AgentLogPaths.ResolveDirectory(LogDirectory), "Log folder is not available.");

        [Obsolete("Use OpenLogFolderCommand instead.")]
        public void OpenChatLogFolderCommand() => OpenLogFolderCommand();


        /// <summary>Command target: pick a folder for the consolidated logs.</summary>
        public void BrowseLogFolderCommand()
        {
            var initial = AgentLogPaths.ResolveDirectory(LogDirectory);
            var folder = _folderPicker?.PickFolder("Select a folder for the logs", initial);
            if (string.IsNullOrWhiteSpace(folder))
                return;

            LogDirectory = folder.Trim();
        }

        [Obsolete("Use BrowseLogFolderCommand instead.")]
        public void BrowseChatLogFolderCommand() => BrowseLogFolderCommand();
        #endregion

        #region File/prompt utility helpers

        private string ResolveLogFilePath(Func<string> resolver, string effective)
        {
            if (resolver != null)
                return resolver() ?? "";
            return effective ?? "";
        }

        private void ExportDirectory(string sourceDir, string targetSubFolder, string label)
        {
            if (string.IsNullOrWhiteSpace(sourceDir) || !DirectoryExists(sourceDir))
            {
                NotifyMessage(new Notify { Message = label + " directory not found.", NotifyLevel = NotifyLevel.Warning });
                return;
            }

            if (_folderPicker == null)
                return;

            var initial = _solutionPathProvider?.GetSolutionDirectory() ?? "";
            var targetRoot = _folderPicker.PickFolder("Select a folder to export " + label + " to", initial);
            if (string.IsNullOrWhiteSpace(targetRoot))
                return;

            try
            {
                var targetDir = Path.Combine(targetRoot, targetSubFolder);
                CopyDirectory(sourceDir, targetDir);
                NotifyMessage(new Notify { Message = label + " exported to " + targetDir, NotifyLevel = NotifyLevel.Success });
            }
            catch (Exception ex)
            {
                NotifyMessage(new Notify { Message = "Failed to export " + label + ": " + ex.Message, NotifyLevel = NotifyLevel.Error });
            }
        }

        private bool DirectoryExists(string path)
            => _fileWriter != null ? _fileWriter.DirectoryExists(path) : Directory.Exists(path);

        private void CopyDirectory(string sourceDir, string targetDir)
        {
            if (_fileWriter == null)
                return;

            _fileWriter.CreateDirectory(targetDir);

            foreach (var file in _fileWriter.EnumerateFiles(sourceDir))
            {
                var relative = file.Substring(sourceDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var dest = Path.Combine(targetDir, relative);
                var destDir = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(destDir))
                    _fileWriter.CreateDirectory(destDir);
                _fileWriter.CopyFile(file, dest, overwrite: true);
            }
        }

        private void OpenLogFile(string logFile, string unavailableMessage, string logKind)
        {
            if (string.IsNullOrWhiteSpace(logFile))
            {
                NotifyMessage(new Notify { Message = unavailableMessage, NotifyLevel = NotifyLevel.Warning });
                return;
            }

            try
            {
                if (_fileWriter != null)
                {
                    var dir = Path.GetDirectoryName(logFile);
                    if (!string.IsNullOrEmpty(dir))
                        _fileWriter.CreateDirectory(dir);
                    if (!_fileWriter.FileExists(logFile))
                        _fileWriter.WriteAllText(logFile, "");
                }

                _fileOpener?.Open(logFile);
            }
            catch (Exception ex)
            {
                NotifyMessage(new Notify { Message = "Failed to open " + logKind + ": " + ex.Message, NotifyLevel = NotifyLevel.Error });
            }
        }

        private void OpenFolder(string folder, string unavailableMessage)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                NotifyMessage(new Notify { Message = unavailableMessage, NotifyLevel = NotifyLevel.Warning });
                return;
            }

            try
            {
                if (_fileWriter != null)
                    _fileWriter.CreateDirectory(folder);

                _fileOpener?.Open(folder);
            }
            catch (Exception ex)
            {
                NotifyMessage(new Notify { Message = "Failed to open chat log folder: " + ex.Message, NotifyLevel = NotifyLevel.Error });
            }
        }


        #endregion

        private static string DescribeProvider(SettingsData settings)
        {
            if (settings == null)
                return "<null>";

            return "ProviderId=" + (settings.ProviderId ?? "") +
                   ", BaseUrl=" + (settings.BaseUrl ?? "") +
                   ", Model=" + (settings.Model ?? "") +
                   ", AzureApiVersion=" + (settings.AzureApiVersion ?? "") +
                   ", AzureDeploymentName=" + (settings.AzureDeploymentName ?? "") +
                   ", Temperature=" + settings.Temperature.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                   ", ReasoningEffort=" + (settings.ReasoningEffort ?? "") +
                   ", HasApiKey=" + !string.IsNullOrEmpty(settings.ApiKey);
        }

        private sealed class NoOpLogger : IAgentLogger
        {
            public static readonly NoOpLogger Instance = new NoOpLogger();

            public void Info(string message) { }
            public void Warn(string message) { }
            public void Error(string message) { }
            public void Error(Exception exception, string message = null) { }
        }

        #region Properties

        public string BaseUrl { get => _baseUrl; set => SetProperty(ref _baseUrl, value); }

        public string ApiKey { get => _apiKey; set => SetProperty(ref _apiKey, value); }

        public string Model { get => _model; set => SetProperty(ref _model, value); }

        /// <summary>Selected AI provider id (normalized). Changing it applies the provider's default base URL / model.</summary>
        public string ProviderId
        {
            get => _providerId;
            set
            {
                var normalized = AiProviderId.Normalize(value);
                if (AiProviderCatalog.Find(normalized) == null)
                    normalized = AiProviderId.OpenAi;
                if (SetProperty(ref _providerId, normalized))
                {
                    OnPropertyChanged(nameof(ProviderDisplayName));
                    OnPropertyChanged(nameof(ProviderIndex));
                    OnPropertyChanged(nameof(IsApiKeyVisible));
                    OnPropertyChanged(nameof(AvailableModels));
                    OnPropertyChanged(nameof(IsModelPickerVisible));

                    OnPropertyChanged(nameof(IsAzureVisible));
                    ApplyProviderDefaults();
                }
            }
        }

        /// <summary>Display name of the selected provider (from the catalog).</summary>
        public string ProviderDisplayName
        {
            get
            {
                var spec = AiProviderCatalog.Find(_providerId);
                return spec != null ? spec.DisplayName : _providerId;
            }
        }

        /// <summary>Zero-based index of the selected provider within <see cref="AiProviderCatalog.All"/>.</summary>
        public int ProviderIndex
        {
            get
            {
                var all = AiProviderCatalog.All;
                for (var i = 0; i < all.Count; i++)
                {
                    if (string.Equals(all[i].Id, _providerId, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
                return 0;
            }
            set
            {
                var all = AiProviderCatalog.All;
                if (all.Count == 0) return;
                var index = value < 0 ? 0 : (value >= all.Count ? all.Count - 1 : value);
                ProviderId = all[index].Id;
            }
        }

        /// <summary>Applies the selected provider's default base URL, model and context window.</summary>
        public void ApplyProviderDefaults()
        {
            var spec = AiProviderCatalog.Find(_providerId);
            if (spec == null) return;
            if (!string.IsNullOrWhiteSpace(spec.DefaultBaseUrl)) BaseUrl = spec.DefaultBaseUrl;
            if (!string.IsNullOrWhiteSpace(spec.DefaultModel)) Model = spec.DefaultModel;
            if (spec.ContextWindowSize > 0) ContextWindowSize = spec.ContextWindowSize;

            // Back-fill Azure-specific defaults only when the user has not already typed a value.
            if (spec.HasSetting(AiProviderSettingFlags.AzureApiVersion) && string.IsNullOrWhiteSpace(_azureApiVersion))
                AzureApiVersion = spec.DefaultAzureApiVersion;
        }

        /// <summary>Azure OpenAI API version (query parameter <c>api-version</c>).</summary>
        public string AzureApiVersion { get => _azureApiVersion; set => SetProperty(ref _azureApiVersion, value); }

        /// <summary>Azure OpenAI deployment name; empty falls back to <see cref="Model"/>.</summary>
        public string AzureDeploymentName { get => _azureDeploymentName; set => SetProperty(ref _azureDeploymentName, value); }

        /// <summary>True when the selected provider requires an API key (drives the API key row visibility).</summary>
        public bool IsApiKeyVisible
        {
            get
            {
                var spec = AiProviderCatalog.Find(_providerId);
                return spec != null && spec.HasSetting(AiProviderSettingFlags.ApiKey);
            }
        }

        /// <summary>True when the selected provider exposes Azure-specific fields.</summary>
        public bool IsAzureVisible
        {
            get
            {
                var spec = AiProviderCatalog.Find(_providerId);
                return spec != null &&
                       (spec.HasSetting(AiProviderSettingFlags.AzureApiVersion) ||
                        spec.HasSetting(AiProviderSettingFlags.AzureDeploymentName));
            }
        }
        /// <summary>Models the selected provider offers for the picker; empty for free-form providers.</summary>
        public IReadOnlyList<AiModelInfo> AvailableModels
        {
            get
            {
                var spec = AiProviderCatalog.Find(_providerId);
                return spec?.Models ?? Array.Empty<AiModelInfo>();
            }
        }

        /// <summary>True when the selected provider exposes a model picker (non-empty <see cref="AvailableModels"/>).</summary>
        public bool IsModelPickerVisible => AvailableModels.Count > 0;



        public double Temperature
        {
            get => _temperature;
            set
            {
                if (SetProperty(ref _temperature, value))
                    OnPropertyChanged(nameof(TemperatureText));
            }
        }

        public string ReasoningEffort
        {
            get => _reasoningEffort;
            set
            {
                if (SetProperty(ref _reasoningEffort, value))
                    OnPropertyChanged(nameof(ReasoningEffortIndex));
            }
        }

        public string SkillsPath { get => _skillsPath; set => SetProperty(ref _skillsPath, value); }

        /// <summary>Additional directories the agent may read in Plan mode.</summary>
        public ObservableCollection<string> AdditionalReadPaths => _additionalReadPaths;

        /// <summary>Currently selected additional read directory (for the Remove command).</summary>
        public string SelectedReadPath { get => _selectedReadPath; set => SetProperty(ref _selectedReadPath, value); }

        /// <summary>Deny reading service/build directories in non-Act modes.</summary>
        public bool DenyServiceDirectories { get => _denyServiceDirectories; set => SetProperty(ref _denyServiceDirectories, value); }

        /// <summary>Deny reading sensitive/secret files in non-Act modes.</summary>
        public bool DenySensitiveFiles { get => _denySensitiveFiles; set => SetProperty(ref _denySensitiveFiles, value); }

        public int ContextWindowSize { get => _contextWindowSize; set => SetProperty(ref _contextWindowSize, value); }

        public int TimeoutSeconds { get => _timeoutSeconds; set => SetProperty(ref _timeoutSeconds, value); }

        public int RetryTimeoutMinutes { get => _retryTimeoutMinutes; set => SetProperty(ref _retryTimeoutMinutes, value); }

        public int RetryBaseDelaySeconds { get => _retryBaseDelaySeconds; set => SetProperty(ref _retryBaseDelaySeconds, value); }

        public int RetryMaxDelaySeconds { get => _retryMaxDelaySeconds; set => SetProperty(ref _retryMaxDelaySeconds, value); }

        public bool NoRetryOn4xx { get => _noRetryOn4xx; set => SetProperty(ref _noRetryOn4xx, value); }

        public double InputPricePerMillion { get => _inputPricePerMillion; set => SetProperty(ref _inputPricePerMillion, value); }

        public double CacheHitPricePerMillion { get => _cacheHitPricePerMillion; set => SetProperty(ref _cacheHitPricePerMillion, value); }

        /// <summary>Tolerable cache-hit drop between requests, in percent (0..100); 0 = any loss, 100 = none.</summary>
        public double CacheLossDropRatioPercent { get => _cacheLossDropRatioPercent; set => SetProperty(ref _cacheLossDropRatioPercent, value); }

        public double OutputPricePerMillion { get => _outputPricePerMillion; set => SetProperty(ref _outputPricePerMillion, value); }

        public bool AutoCompact { get => _autoCompact; set => SetProperty(ref _autoCompact, value); }

        public double CompactThreshold { get => _compactThreshold; set => SetProperty(ref _compactThreshold, value); }

        public double ReserveFraction { get => _reserveFraction; set => SetProperty(ref _reserveFraction, value); }

        public int KeepRecentMessages { get => _keepRecentMessages; set => SetProperty(ref _keepRecentMessages, value); }

        public int ToolResultMaxChars { get => _toolResultMaxChars; set => SetProperty(ref _toolResultMaxChars, value); }

        public bool UseToolRole { get => _useToolRole; set => SetProperty(ref _useToolRole, value); }

        public bool ShowControls { get => _showControls; set => SetProperty(ref _showControls, value); }

        public string ToolCallingMode
        {
            get => _toolCallingMode;
            set
            {
                if (SetProperty(ref _toolCallingMode, value))
                    OnPropertyChanged(nameof(ToolCallingModeIndex));
            }
        }

        public string MemoryBankMode
        {
            get => _memoryBankMode;
            set
            {
                if (SetProperty(ref _memoryBankMode, value))
                    OnPropertyChanged(nameof(MemoryBankModeIndex));
            }
        }

        public int MaxIterations { get => _maxIterations; set => SetProperty(ref _maxIterations, value); }

        public int MaxStagnantRepeats { get => _maxStagnantRepeats; set => SetProperty(ref _maxStagnantRepeats, value); }

        public bool StagnantLoopNudge { get => _stagnantLoopNudge; set => SetProperty(ref _stagnantLoopNudge, value); }

        public bool AllowReadFiles { get => _allowReadFiles; set => SetProperty(ref _allowReadFiles, value); }

        public bool AllowEditFiles { get => _allowEditFiles; set => SetProperty(ref _allowEditFiles, value); }

        public bool AllowExecuteCommand { get => _allowExecuteCommand; set => SetProperty(ref _allowExecuteCommand, value); }

        public bool AllowWebFetch { get => _allowWebFetch; set => SetProperty(ref _allowWebFetch, value); }

        public bool AllowMcp { get => _allowMcp; set => SetProperty(ref _allowMcp, value); }

        public bool AskBeforeEachTool { get => _askBeforeEachTool; set => SetProperty(ref _askBeforeEachTool, value); }

        public string McpServersJson { get => _mcpServersJson; set => SetProperty(ref _mcpServersJson, value); }

        public bool AllowSubagents { get => _allowSubagents; set => SetProperty(ref _allowSubagents, value); }

        public int SubagentMaxIterations { get => _subagentMaxIterations; set => SetProperty(ref _subagentMaxIterations, value); }

        public int SubagentMaxDepth { get => _subagentMaxDepth; set => SetProperty(ref _subagentMaxDepth, value); }

        public string UserName { get => _userName; set => SetProperty(ref _userName, value); }

        public bool AddressByName { get => _addressByName; set => SetProperty(ref _addressByName, value); }

        public string LogDirectory { get => _logDirectory; set => SetProperty(ref _logDirectory, value); }

        [Obsolete("Use LogDirectory instead.")]
        public string LogFilePath
        {
            get => string.IsNullOrWhiteSpace(LogDirectory) ? "" : AgentLogPaths.ResolveDiagnosticsFile(LogDirectory);
            set => LogDirectory = string.IsNullOrWhiteSpace(value) ? "" : DirectoryOf(value);
        }

        [Obsolete("Use LogDirectory instead.")]
        public string ChatLogFilePath
        {
            get => string.IsNullOrWhiteSpace(LogDirectory) ? "" : ChatLogPaths.ResolveFile(LogDirectory);
            set => LogDirectory = string.IsNullOrWhiteSpace(value) ? "" : DirectoryOf(value);
        }

        [Obsolete("Use LogDirectory instead.")]
        public string ChatLogDirectory { get => LogDirectory; set => LogDirectory = value; }





        public string SpeechToTextProvider
        {
            get => _speechToTextProvider;
            set
            {
                if (SetProperty(ref _speechToTextProvider, value))
                    OnPropertyChanged(nameof(SpeechToTextProviderIndex));
            }
        }

        public string SpeechToTextModel { get => _speechToTextModel; set => SetProperty(ref _speechToTextModel, value); }

        public string SpeechToTextLanguage { get => _speechToTextLanguage; set => SetProperty(ref _speechToTextLanguage, value); }

        public string VoskModelPath { get => _voskModelPath; set => SetProperty(ref _voskModelPath, value); }

        public bool SpeechAutoSend { get => _speechAutoSend; set => SetProperty(ref _speechAutoSend, value); }

        /// <summary>Play a system sound when an agent turn completes successfully.</summary>
        public bool PlayCompletionSound { get => _playCompletionSound; set => SetProperty(ref _playCompletionSound, value); }


        /// <summary>Available completion-sound identifiers, in <see cref="CompletionSoundIndex"/> order.</summary>
        public static readonly IReadOnlyList<string> CompletionSoundOptions =
            new[] { "None", "Asterisk", "Beep", "Exclamation", "Question", "Hand" };

        /// <summary>Which system sound to play when an agent turn completes (see <see cref="CompletionSoundOptions"/>).</summary>
        public string CompletionSound
        {
            get => _completionSound;
            set
            {
                var normalized = NormalizeCompletionSound(value);
                if (SetProperty(ref _completionSound, normalized))
                    OnPropertyChanged(nameof(CompletionSoundIndex));
            }
        }

        /// <summary>Zero-based index of <see cref="CompletionSound"/> within <see cref="CompletionSoundOptions"/>.</summary>
        public int CompletionSoundIndex
        {
            get
            {
                for (var i = 0; i < CompletionSoundOptions.Count; i++)
                {
                    if (string.Equals(CompletionSoundOptions[i], _completionSound, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
                return 1;
            }
            set => CompletionSound = value >= 0 && value < CompletionSoundOptions.Count
                ? CompletionSoundOptions[value]
                : "Asterisk";
        }

        private static string NormalizeCompletionSound(string value)
        {
            if (value == null)
                return "Asterisk";

            foreach (var option in CompletionSoundOptions)
            {
                if (string.Equals(option, value, StringComparison.OrdinalIgnoreCase))
                    return option;
            }
            return "Asterisk";
        }
        /// <summary>Input device number for voice capture: -1 = system default, 0..n-1 = a NAudio WaveInEvent device.</summary>
        public int MicrophoneDeviceNumber { get => _microphoneDeviceNumber; set => SetProperty(ref _microphoneDeviceNumber, value); }

        public bool AutoCaptureRuntimeExceptions { get => _autoCaptureRuntimeExceptions; set => SetProperty(ref _autoCaptureRuntimeExceptions, value); }

        public bool CheckpointsEnabled { get => _checkpointsEnabled; set => SetProperty(ref _checkpointsEnabled, value); }

        /// <summary>Enable the Roslyn C# semantic navigation tools.</summary>
        public bool RoslynSemanticsEnabled { get => _roslynSemanticsEnabled; set => SetProperty(ref _roslynSemanticsEnabled, value); }

        /// <summary>Summarize dotnet build/test output in run_commands instead of returning raw console text.</summary>
        public bool FilterBuildTestOutput { get => _filterBuildTestOutput; set => SetProperty(ref _filterBuildTestOutput, value); }

        public bool ProxyEnabled { get => _proxyEnabled; set => SetProperty(ref _proxyEnabled, value); }

        public string ProxyHost { get => _proxyHost; set => SetProperty(ref _proxyHost, value); }

        public int ProxyPort { get => _proxyPort; set => SetProperty(ref _proxyPort, value); }

        public string ProxyUsername { get => _proxyUsername; set => SetProperty(ref _proxyUsername, value); }

        public string ProxyPassword { get => _proxyPassword; set => SetProperty(ref _proxyPassword, value); }

        public string BaseTheme
        {
            get => _baseTheme;
            set
            {
                if (SetProperty(ref _baseTheme, value))
                    OnPropertyChanged(nameof(ThemeIndex));
            }
        }

        public string PrimaryHex { get => _primaryHex; set => SetProperty(ref _primaryHex, value); }

        public string SecondaryHex { get => _secondaryHex; set => SetProperty(ref _secondaryHex, value); }

        /// <summary>Combo index of <see cref="BaseTheme"/>: 0 = Dark, 1 = Light.</summary>
        public int ThemeIndex
        {
            get => string.Equals(_baseTheme, "Light", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            set => BaseTheme = value == 1 ? "Light" : "Dark";
        }

        /// <summary>Who owns the theme: "Manual" (toolkit combo) or "Auto" (host application).</summary>
        public string ThemeMode
        {
            get => _themeMode;
            set
            {
                if (SetProperty(ref _themeMode, value))
                    OnPropertyChanged(nameof(ThemeModeIndex));
            }
        }

        /// <summary>Combo index of <see cref="ThemeMode"/>: 0 = Manual, 1 = Auto.</summary>
        public int ThemeModeIndex
        {
            get => string.Equals(_themeMode, "Auto", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            set => ThemeMode = value == 1 ? "Auto" : "Manual";
        }

        /// <summary>Combo index of <see cref="ToolCallingMode"/>: 0 = JsonChat, 1 = Native.</summary>
        public int ToolCallingModeIndex
        {
            get => string.Equals(_toolCallingMode, "Native", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            set => ToolCallingMode = value == 1 ? "Native" : "JsonChat";
        }

        /// <summary>Combo index of <see cref="MemoryBankMode"/>: 0 = Disabled, 1 = Tool, 2 = Convention.</summary>
        public int MemoryBankModeIndex
        {
            get
            {
                if (string.Equals(_memoryBankMode, "Tool", StringComparison.OrdinalIgnoreCase)) return 1;
                if (string.Equals(_memoryBankMode, "Convention", StringComparison.OrdinalIgnoreCase)) return 2;
                return 0;
            }
            set => MemoryBankMode = MemoryBankIndexToMode(value);
        }

        /// <summary>Combo index of <see cref="ReasoningEffort"/>: 0 = Default, 1..7 = none..max.</summary>
        public int ReasoningEffortIndex
        {
            get
            {
                if (string.IsNullOrEmpty(_reasoningEffort)) return 0;
                if (string.Equals(_reasoningEffort, "none", StringComparison.OrdinalIgnoreCase)) return 1;
                if (string.Equals(_reasoningEffort, "minimal", StringComparison.OrdinalIgnoreCase)) return 2;
                if (string.Equals(_reasoningEffort, "low", StringComparison.OrdinalIgnoreCase)) return 3;
                if (string.Equals(_reasoningEffort, "medium", StringComparison.OrdinalIgnoreCase)) return 4;
                if (string.Equals(_reasoningEffort, "high", StringComparison.OrdinalIgnoreCase)) return 5;
                if (string.Equals(_reasoningEffort, "xhigh", StringComparison.OrdinalIgnoreCase)) return 6;
                if (string.Equals(_reasoningEffort, "max", StringComparison.OrdinalIgnoreCase)) return 7;
                return 0;
            }
            set => ReasoningEffort = ReasoningEffortIndexToName(value);
        }

        /// <summary>Combo index of <see cref="SpeechToTextProvider"/>: 0 = Auto, 1 = OpenAiWhisper, 2 = Vosk.</summary>
        public int SpeechToTextProviderIndex
        {
            get
            {
                if (string.Equals(_speechToTextProvider, "OpenAiWhisper", StringComparison.OrdinalIgnoreCase)) return 1;
                if (string.Equals(_speechToTextProvider, "Vosk", StringComparison.OrdinalIgnoreCase)) return 2;
                return 0;
            }
            set => SpeechToTextProvider = SpeechToTextProviderIndexToName(value);
        }

        private static string MemoryBankIndexToMode(int index)
        {
            if (index == 2) return "Convention";
            if (index == 1) return "Tool";
            return "Disabled";
        }

        private static string ReasoningEffortIndexToName(int index)
        {
            switch (index)
            {
                case 1: return "none";
                case 2: return "minimal";
                case 3: return "low";
                case 4: return "medium";
                case 5: return "high";
                case 6: return "xhigh";
                case 7: return "max";
                default: return "";
            }
        }

        private static string SpeechToTextProviderIndexToName(int index)
        {
            switch (index)
            {
                case 1: return "OpenAiWhisper";
                case 2: return "Vosk";
                default: return "Auto";
            }
        }

        #endregion Properties
    }
}
