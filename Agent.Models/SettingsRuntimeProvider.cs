using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Agent.Core.AgentTools;
using Agent.Core.Context;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Services;

namespace Agent.Models
{
    /// <summary>
    /// Settings-driven <see cref="IAgentRuntimeProvider"/> for standalone/smoke hosts. It builds a
    /// real <see cref="AgentRunner"/> from the current <see cref="SettingsModel"/> — provider,
    /// tool-calling protocol, permissions and context budget — so a host that does not inject a
    /// custom runtime uses the configured OpenAI-compatible/Anthropic provider instead of the
    /// deterministic offline stub provider. By default the registry is the full native tool catalog.
    /// Hosts can pass their own registry, override the native-tool dependencies or register extra tools.
    /// </summary>
    public sealed class SettingsRuntimeProvider : IAgentRuntimeProvider, IConversationTranscriptScope
    {
        private readonly SettingsModel _settings;
        private AgentToolRegistry _registry;
        private readonly NativeToolHostDependencies _dependencies;
        private readonly Action<AgentToolRegistry> _configureRegistry;
        private readonly ISolutionPathProvider _solutionPathProvider;
        private readonly Func<JObject, CancellationToken, Task<string>> _askQuestion;
        private readonly Func<AgentMode, string> _systemPromptFactory;
        private readonly string _compactSystemPrompt;
        private readonly Func<SettingsData, IAiProvider> _aiProviderFactory;
        private readonly ChatTranscriptLogger _chatLogger;
        private readonly IAgentLogger _logger;

        public SettingsRuntimeProvider(
            SettingsModel settings,
            AgentToolRegistry registry = null,
            Func<AgentMode, string> systemPromptFactory = null,
            string compactSystemPrompt = null,
            Func<SettingsData, IAiProvider> aiProviderFactory = null,
            NativeToolHostDependencies dependencies = null,
            Action<AgentToolRegistry> configureRegistry = null,
            ISolutionPathProvider solutionPathProvider = null,
            Func<JObject, CancellationToken, Task<string>> askQuestion = null,
            IAgentLogger logger = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _registry = registry;
            _dependencies = dependencies;
            _configureRegistry = configureRegistry;
            _solutionPathProvider = solutionPathProvider;
            _askQuestion = askQuestion;
            // Disabled tools are applied in CreateRunner on the effective registry.
            _systemPromptFactory = systemPromptFactory ?? BuildSystemPrompt;
            _compactSystemPrompt = string.IsNullOrWhiteSpace(compactSystemPrompt)
                ? PromptDefaults.AgentCompactSystemPrompt
                : compactSystemPrompt;
            _aiProviderFactory = aiProviderFactory ?? AiProviderFactory.Create;
            _chatLogger = new ChatTranscriptLogger(_settings.ToSettingsData().LogDirectory, logger);
            _logger = logger;
        }

        public AgentRunner CreateRunner()
        {
            var data = _settings.ToSettingsData();
            _chatLogger.Directory = data.LogDirectory;
            var aiProvider = _aiProviderFactory(data);
            _chatLogger.Attach(aiProvider);
            _logger?.Info("[chat-transcript] path=" + _chatLogger.FilePath + " attached=" + (aiProvider != null));

            var registry = BuildEffectiveRegistry(data);
            _registry = registry;
            ApplyDisabledTools();
            var promptFactory = _systemPromptFactory ?? BuildSystemPrompt;
            return new AgentRunner(
                aiProvider,
                _registry,
                promptFactory,
                BuildBudget(data),
                _compactSystemPrompt,
                ParseToolCallingMode(data.ToolCallingMode),
                BuildPermissions(data),
                approvalGate: null);
        }

        public ContextBudget Budget => BuildBudget(_settings.ToSettingsData());

        public string CompactSystemPrompt => _compactSystemPrompt;

        /// <inheritdoc cref="IConversationTranscriptScope.ConversationId" />
        public string ConversationId
        {
            get => _chatLogger.ConversationId;
            set => _chatLogger.ConversationId = value;
        }

        /// <summary>Builds the effective registry: the injected registry or the default native catalog, plus host extensions.</summary>
        private AgentToolRegistry BuildEffectiveRegistry(SettingsData data)
        {
            var registry = _registry ?? NativeToolCatalog.BuildRegistry(null, ResolveDependencies(data));
            _configureRegistry?.Invoke(registry);
            return registry;
        }

        /// <summary>Resolves the native-tool host dependencies from the explicit instance or the current settings.</summary>
        private NativeToolHostDependencies ResolveDependencies(SettingsData data)
        {
            var deps = _dependencies;
            var injected = deps != null;

            var root = _solutionPathProvider?.GetSolutionDirectory();
            if (string.IsNullOrWhiteSpace(root))
                root = RepositoryRootResolver.Resolve();

            if (deps == null)
            {
                var readPaths = new List<string>();
                if (!string.IsNullOrWhiteSpace(root))
                    readPaths.Add(root);
                if (data.AdditionalReadPaths != null)
                {
                    foreach (var path in data.AdditionalReadPaths)
                    {
                        if (!string.IsNullOrWhiteSpace(path) && !readPaths.Contains(path))
                            readPaths.Add(path);
                    }
                }

                deps = new NativeToolHostDependencies
                {
                    RepositoryRoot = root,
                    AllowedReadPaths = readPaths,
                    SkillsPath = data.SkillsPath ?? "",
                    MemoryBankRoot = root,
                    DenyServiceDirectories = data.DenyServiceDirectories,
                    DenySensitiveFiles = data.DenySensitiveFiles,
                    Logger = _logger
                };
            }
            else
            {
                if (string.IsNullOrWhiteSpace(deps.RepositoryRoot))
                    deps.RepositoryRoot = root;

                var mergedReadPaths = new List<string>();
                if (deps.AllowedReadPaths != null)
                {
                    foreach (var path in deps.AllowedReadPaths)
                    {
                        if (!string.IsNullOrWhiteSpace(path) && !mergedReadPaths.Contains(path))
                            mergedReadPaths.Add(path);
                    }
                }
                if (!string.IsNullOrWhiteSpace(root) && !mergedReadPaths.Contains(root))
                    mergedReadPaths.Add(root);
                if (data.AdditionalReadPaths != null)
                {
                    foreach (var path in data.AdditionalReadPaths)
                    {
                        if (!string.IsNullOrWhiteSpace(path) && !mergedReadPaths.Contains(path))
                            mergedReadPaths.Add(path);
                    }
                }
                deps.AllowedReadPaths = mergedReadPaths;

                if (string.IsNullOrWhiteSpace(deps.SkillsPath))
                    deps.SkillsPath = data.SkillsPath ?? "";

                if (string.IsNullOrWhiteSpace(deps.MemoryBankRoot))
                    deps.MemoryBankRoot = deps.RepositoryRoot;
            }

            if (deps.Logger == null)
                deps.Logger = _logger;

            _logger?.Info("[read-policy] dependencies resolved injected=" + injected +
                " repositoryRoot=[" + (deps.RepositoryRoot ?? "") + "]" +
                " roots=[" + FormatRoots(deps.AllowedReadPaths) + "]" +
                " additionalReadPaths=[" + FormatPaths(data.AdditionalReadPaths) + "]" +
                " skillsPath=[" + (deps.SkillsPath ?? "") + "]" +
                " denyServiceDirectories=" + deps.DenyServiceDirectories +
                " denySensitiveFiles=" + deps.DenySensitiveFiles +
                " logger=" + (deps.Logger?.GetType().Name ?? "null"));

            if (deps.AskQuestion == null)
                deps.AskQuestion = _askQuestion;

            return deps;
        }

        private static string FormatRoots(IReadOnlyList<string> roots)
        {
            if (roots == null || roots.Count == 0)
                return "";
            return string.Join(" | ", roots);
        }

        private static string FormatPaths(IEnumerable<string> paths)
        {
            if (paths == null)
                return "";
            return string.Join(" | ", paths);
        }

        /// <summary>Applies the per-tool toggles from Settings → Native tools to the active registry.</summary>
        private void ApplyDisabledTools()
        {
            var disabled = _settings.ToSettingsData().DisabledAgentTools;
            if (disabled == null)
                return;

            foreach (var name in disabled)
                _registry.Disable(name);
        }

        private string BuildSystemPrompt(AgentMode mode)
        {
            var data = _settings.ToSettingsData();
            return AgentPromptBuilder.Build(
                mode,
                _registry,
                ParseToolCallingMode(data.ToolCallingMode),
                BuildPermissions(data),
                data.UserName,
                data.AddressByName,
                ParseMemoryBankMode(data.MemoryBankMode),
                data.AdditionalReadPaths);
        }

        private static ContextBudget BuildBudget(SettingsData data)
        {
            return new ContextBudget
            {
                ContextWindowSize = data.ContextWindowSize > 0 ? data.ContextWindowSize : 409600,
                ReserveFraction = data.ReserveFraction,
                CompactThresholdFraction = data.CompactThreshold,
                KeepRecentMessages = data.KeepRecentMessages,
                ToolResultMaxChars = data.ToolResultMaxChars,
                UseToolRole = data.UseToolRole,
                MaxIterations = data.MaxIterations > 0 ? data.MaxIterations : 8,
                MaxStagnantRepeats = data.MaxStagnantRepeats,
                StagnantLoopNudge = data.StagnantLoopNudge,
                AutoCompact = data.AutoCompact
            };
        }

        private static AgentPermissions BuildPermissions(SettingsData data)
        {
            var permissions = default(AgentPermissions);
            if (data.AllowReadFiles) permissions |= AgentPermissions.ReadFiles;
            if (data.AllowEditFiles) permissions |= AgentPermissions.EditFiles;
            if (data.AllowExecuteCommand) permissions |= AgentPermissions.ExecuteCommand;
            if (data.AllowWebFetch) permissions |= AgentPermissions.WebFetch;
            if (data.AllowMcp) permissions |= AgentPermissions.Mcp;
            if (data.AllowSubagents) permissions |= AgentPermissions.Subagents;
            return permissions;
        }

        private static ToolCallingMode ParseToolCallingMode(string value)
            => string.Equals(value, "Native", StringComparison.OrdinalIgnoreCase)
                ? ToolCallingMode.Native
                : ToolCallingMode.JsonChat;

        private static MemoryBankMode ParseMemoryBankMode(string value)
        {
            if (string.Equals(value, "Tool", StringComparison.OrdinalIgnoreCase)) return MemoryBankMode.Tool;
            if (string.Equals(value, "Convention", StringComparison.OrdinalIgnoreCase)) return MemoryBankMode.Convention;
            return MemoryBankMode.Disabled;
        }
    }
}
