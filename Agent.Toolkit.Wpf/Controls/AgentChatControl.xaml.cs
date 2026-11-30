using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using System.Windows;
using System.Windows.Controls;
using Agent.Core.Context;
using Agent.Core.AgentTools;
using Agent.Core.Checkpoints;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Services;
using Agent.Models;
using Agent.Toolkit.Wpf.Services;
using Agent.Toolkit.Wpf.Theming;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// Self-contained, extensible agent chat host. Wires the shared Chat/Settings tabs, models,
    /// store and agent host from defaults, so a WPF host can embed the full chat with a single
    /// <c>&lt;controls:AgentChatControl/&gt;</c>. Every seam can be overridden through the public
    /// configuration properties, and host-specific content is added through
    /// <see cref="AddHostTab"/> and <see cref="InsertSettingsSection"/>.
    /// </summary>
    public partial class AgentChatControl : UserControl
    {
        private bool _initialized;
        private ToolkitChatContext _context;
        private IChatHostSession _host;

        public AgentChatControl()
        {
            InitializeComponent();
            AgentThemeManager.EnsureInitialized();
            Loaded += OnLoaded;
        }

        // ---- configuration (set before the control is loaded) ----

        /// <summary>Host's app-data root; null selects the user's <c>%AppData%</c> root.</summary>
        public string AppDataDirectory { get; set; }

        /// <summary>Settings store override; null selects the SQLite default store.</summary>
        public ISettingsStore SettingsStore { get; set; }

        /// <summary>History store override; null selects the in-memory store.</summary>
        public IChatHistoryStore HistoryStore { get; set; }

        /// <summary>Optional per-session UI-state store.</summary>
        public IUiStateStore UiStateStore { get; set; }

        /// <summary>Optional workspace provider used to scope history/log settings.</summary>
        public IWorkspaceProvider WorkspaceProvider { get; set; }

        /// <summary>Agent runtime override; null selects the stub runtime.</summary>
        public IAgentRuntimeProvider RuntimeProvider { get; set; }

        /// <summary>Host-specific actions override; null selects the no-op actions.</summary>
        public IChatHostActions HostActions { get; set; }

        /// <summary>Host-provided checkpoint environment (workspace/state paths and save-all documents); null disables toolkit-owned checkpoints.</summary>
        public ICheckpointHostIntegration CheckpointIntegration { get; set; }

        /// <summary>Theme service override; null selects the shared <see cref="AgentThemeManager"/> facade.</summary>
        public IAgentThemeService ThemeService { get; set; }

        /// <summary>Full <see cref="IChatHostSession"/> override; null builds a standalone host.</summary>
        public IChatHostSession Host { get; set; }

        /// <summary>Optional logger; null selects the no-op logger.</summary>
        public IAgentLogger Logger { get; set; }

        /// <summary>Optional folder picker; null selects the WPF folder browser default.</summary>
        public IFolderPicker FolderPicker { get; set; }

        /// <summary>Optional file writer; null selects <c>SystemFileWriter</c> in the host factory.</summary>
        public IFileWriter FileWriter { get; set; }

        /// <summary>Optional file opener; null selects <c>SystemFileOpener</c> in the host factory.</summary>
        public IFileOpener FileOpener { get; set; }

        /// <summary>Resolver for the host extension log file (Log file path → Open log).</summary>
        public Func<string> LogFilePathResolver { get; set; }

        /// <summary>Resolver for the legacy single chat log file (Chat log file path → Open log).</summary>
        public Func<string> ChatLogFilePathResolver { get; set; }

        /// <summary>Resolver for the active conversation's transcript file; null selects the default.</summary>
        public Func<string> ConversationChatLogFilePathResolver { get; set; }

        /// <summary>Optional native-tool host dependencies; null auto-detects from the host/settings.</summary>
        public NativeToolHostDependencies NativeToolDependencies { get; set; }

        /// <summary>Optional callback that registers additional tools into the default registry.</summary>
        public Action<AgentToolRegistry> RegisterTools { get; set; }

        /// <summary>Optional explicit tool catalog shown on the Native tools settings tab; null derives it from the native catalog plus <see cref="RegisterTools"/>.</summary>
        public IReadOnlyList<IAgentTool> ToolCatalog { get; set; }

        // ---- accessors to the built graph ----

        public AgentTabControl TabControl => Tabs;
        public ChatControl ChatPanel => Tabs.ChatPanel;
        public SettingsControl SettingsPanel => Tabs.SettingsPanel;
        public ChatModel Model => _context?.Chat;
        public SettingsModel SettingsModel => _context?.Settings;

        // ---- extensions ----

        public TabItem AddHostTab(TabDefinition definition, object content) => Tabs.AddHostTab(definition, content);

        public void InsertSettingsSection(int index, SettingsControl.SettingsSection section) => SettingsPanel.InsertHostSection(index, section);

        public void InsertMicrophoneSection(int index) => SettingsPanel.InsertMicrophoneSection(index);

        public bool TrySelectTab(string key) => Tabs.TrySelectTab(key);

#pragma warning disable CS0618
        public event EventHandler<string> VoiceError
        {
            add { ChatPanel.VoiceError += value; }
            remove { ChatPanel.VoiceError -= value; }
        }

        public event EventHandler<PromptCacheLossInfo> PromptCacheLost
        {
            add { ChatPanel.PromptCacheLost += value; }
            remove { ChatPanel.PromptCacheLost -= value; }
        }
#pragma warning restore CS0618

        /// <summary>Builds the chat/settings graph. Idempotent; also runs automatically on Loaded.</summary>
        public void Run() => EnsureInitialized();

        /// <summary>Flushes the active conversation before the host window closes.</summary>
        public void Shutdown() => _context?.Chat?.Closing();

        private void OnLoaded(object sender, RoutedEventArgs e) => EnsureInitialized();

        private void OnSettingsSaved(object sender, EventArgs e)
        {
            // The standalone host reads the provider/protocol/permissions from SettingsModel; rebuild
            // the runner after a save so a newly configured provider is used on the next message.
            (_host as ChatHostBase)?.RebuildRuntime();
        }

        private string ResolveConversationChatLogFile()
        {
            var chat = _context?.Chat;
            var settings = _context?.Settings;
            var id = chat?.ActiveConversationId ?? "";
            if (string.IsNullOrWhiteSpace(id))
                return null;

            return ChatLogPaths.ResolveConversationFile(settings?.ChatLogDirectory ?? "", id);
        }



        private async Task<string> AskQuestionAsync(JObject args, CancellationToken ct)
        {
            var question = args?["question"]?.Value<string>() ?? "";
            var options = new List<string>();
            if (args?["options"] is JArray array)
            {
                foreach (var item in array)
                {
                    var value = item?.Value<string>();
                    if (!string.IsNullOrWhiteSpace(value))
                        options.Add(value);
                }
            }

            if (string.IsNullOrWhiteSpace(question) || options.Count == 0)
                return "ask_question: both \"question\" and non-empty \"options\" are required.";

            var chat = _context?.Chat;
            if (chat == null)
                return "ask_question is unavailable: chat model is not initialized.";

            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var payload = new QuestionPayload { Question = question, Options = options };

            Action addQuestion = () =>
            {
                PropertyChangedEventHandler handler = null;
                handler = (s, e) =>
                {
                    if (e.PropertyName == nameof(QuestionPayload.Answer) && !string.IsNullOrEmpty(payload.Answer))
                    {
                        payload.PropertyChanged -= handler;
                        tcs.TrySetResult(payload.Answer);
                    }
                };

                payload.PropertyChanged += handler;
                chat.Messages.Add(new ChatMessage { Kind = ChatMessageKind.Question, Payload = payload });

                if (!string.IsNullOrEmpty(payload.Answer))
                {
                    payload.PropertyChanged -= handler;
                    tcs.TrySetResult(payload.Answer);
                }
            };

            if (Dispatcher.CheckAccess())
                addQuestion();
            else
                Dispatcher.BeginInvoke(addQuestion);

            using (ct.Register(() => tcs.TrySetCanceled(ct)))
            {
                return await tcs.Task.ConfigureAwait(false);
            }
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;

            _context = ToolkitHostFactory.Build(new ToolkitChatConfiguration
            {
                AppDataDirectory = AppDataDirectory,
                SettingsStore = SettingsStore,
                HistoryStore = HistoryStore,
                UiStateStore = UiStateStore,
                WorkspaceProvider = WorkspaceProvider,
                RuntimeProvider = RuntimeProvider,
                NativeToolDependencies = NativeToolDependencies,
                RegisterTools = RegisterTools,
                ToolCatalog = ToolCatalog,
                HostActions = HostActions,
                CheckpointIntegration = CheckpointIntegration,
                ThemeService = ThemeService ?? AgentThemeManager.Service,
                Logger = Logger,
                FileOpener = FileOpener,
                FileWriter = FileWriter,
                FolderPicker = FolderPicker ?? WpfFolderPicker.Instance,
                LogFilePathResolver = LogFilePathResolver,
                ChatLogFilePathResolver = ChatLogFilePathResolver,
                ConversationChatLogFilePathResolver = ConversationChatLogFilePathResolver ?? ResolveConversationChatLogFile
            });

            _host = Host ?? new StandaloneChatHost(
                _context.Chat,
                Logger,
                _context.HostActions ?? NullHostActions.Instance,
                RuntimeProvider ?? new SettingsRuntimeProvider(
                    _context.Settings,
                    dependencies: _context.NativeToolDependencies,
                    configureRegistry: _context.RegisterTools,
                    askQuestion: AskQuestionAsync,
                    logger: Logger),
                _context.CheckpointIntegration,
                () => _context.Settings != null && _context.Settings.CheckpointsEnabled);
            _context.Settings.SettingsSaved += OnSettingsSaved;


            ChatPanel.DataContext = _context.Chat;
            ChatPanel.Host = _host;
            ChatPanel.HostActions = _context.HostActions ?? NullHostActions.Instance;
            ChatPanel.SettingsModel = _context.Settings;
            ChatPanel.AppDataDirectory = _context.AppDataDirectory;
            ChatPanel.Logger = Logger;

            SettingsPanel.DataContext = new SettingsViewModel(_context.Settings);

            ChatPanel.EnsureChatReadyToReceive();
            Tabs.TrySelectTab(CoreTabs.Chat.Key);
        }
    }
}
