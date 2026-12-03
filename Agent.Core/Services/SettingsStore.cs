using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Agent.Core.Providers;
using Agent.Core.Contracts;
using Agent.Core.Services;

namespace Agent.Core.Services
{
    /// <summary>Extension settings persisted locally as JSON.</summary>
    public class SettingsData
    {
        public string BaseUrl { get; set; } = "https://api.openai.com/v1";
        public string ApiKey { get; set; } = "";
        public string Model { get; set; } = "gpt-4o-mini";

        /// <summary>Selected AI provider id (see <see cref="Agent.Core.Providers.AiProviderId"/>). Empty defaults to OpenAI.</summary>
        public string ProviderId { get; set; } = "";

        /// <summary>Azure OpenAI API version (query parameter <c>api-version</c>).</summary>
        public string AzureApiVersion { get; set; } = "";

        /// <summary>Azure OpenAI deployment name; empty falls back to <see cref="Model"/>.</summary>
        public string AzureDeploymentName { get; set; } = "";

        /// <summary>Sampling temperature sent to the model (0..1).</summary>
        public double Temperature { get; set; } = 0.2;

        /// <summary>Reasoning/thinking effort (Cline-style): "" (default), none, minimal, low, medium, high, xhigh, max.</summary>
        public string ReasoningEffort { get; set; } = "";
        /// <summary>Directory containing skills (each skill is a subdirectory with a SKILL.md).</summary>
        public string SkillsPath { get; set; } = "";

        public int ContextWindowSize { get; set; } = 409600;

        /// <summary>HTTP request timeout in seconds (per provider request).</summary>
        public int TimeoutSeconds { get; set; } = 300;

        /// <summary>Total budget for retrying a failing provider request, in minutes.</summary>
        public int RetryTimeoutMinutes { get; set; } = 30;

        /// <summary>Initial delay between retries, in seconds (doubles each attempt).</summary>
        public int RetryBaseDelaySeconds { get; set; } = 1;

        /// <summary>Maximum delay between retries, in seconds.</summary>
        public int RetryMaxDelaySeconds { get; set; } = 30;

        /// <summary>Do not retry 4xx client errors (400/401/403/404/422); fail fast and surface a readable error.</summary>
        public bool NoRetryOn4xx { get; set; } = true;

        /// <summary>Price per 1M uncached input (cache-miss) tokens, in USD.</summary>
        public double InputPricePerMillion { get; set; } = 0.27;

        /// <summary>Price per 1M cache-hit input tokens, in USD.</summary>
        public double CacheHitPricePerMillion { get; set; } = 0.07;

        /// <summary>Tolerable cache-hit drop between requests, in percent (0..100); 0 = any loss, 100 = none.</summary>
        public double CacheLossDropRatioPercent { get; set; } = 0;

        /// <summary>Price per 1M output tokens, in USD.</summary>
        public double OutputPricePerMillion { get; set; } = 1.10;

        // ---- Proxy (host-provided HTTP proxy for provider requests) ----
        /// <summary>Route provider requests through a configured HTTP proxy.</summary>
        public bool ProxyEnabled { get; set; } = false;

        /// <summary>Proxy host name or IP address (without scheme).</summary>
        public string ProxyHost { get; set; } = "";

        /// <summary>Proxy TCP port.</summary>
        public int ProxyPort { get; set; } = 8080;

        /// <summary>Optional proxy authentication user name.</summary>
        public string ProxyUsername { get; set; } = "";

        /// <summary>Optional proxy authentication password.</summary>
        public string ProxyPassword { get; set; } = "";

        // ---- Theme (host-provided accent theming) ----
        /// <summary>Base theme name: "Dark" or "Light".</summary>
        public string BaseTheme { get; set; } = "Dark";

        /// <summary>Theme ownership mode: "Manual" (toolkit combo owns the theme) or "Auto" (host owns it).</summary>
        public string ThemeMode { get; set; } = "Manual";

        /// <summary>Primary accent color as "#RRGGBB".</summary>
        public string PrimaryHex { get; set; } = "#6750A4";

        /// <summary>Secondary accent color as "#RRGGBB".</summary>
        public string SecondaryHex { get; set; } = "#625B71";

        /// <summary>Automatically summarize the conversation when approaching the context limit.</summary>
        public bool AutoCompact { get; set; } = true;

        /// <summary>Fraction of the context window that triggers compaction (0..1).</summary>
        public double CompactThreshold { get; set; } = 0.85;

        /// <summary>Fraction of the context window reserved for the model's reply (0..1).</summary>
        public double ReserveFraction { get; set; } = 0.12;

        /// <summary>How many most-recent messages are never summarized/truncated.</summary>
        public int KeepRecentMessages { get; set; } = 6;

        /// <summary>Maximum characters of a tool result fed back into the conversation.</summary>
        public int ToolResultMaxChars { get; set; } = 12000;

        /// <summary>Use the "tool" role for tool results; false falls back to "user".</summary>
        public bool UseToolRole { get; set; } = true;

        /// <summary>Show the hidden "Controls" gallery tab.</summary>
        public bool ShowControls { get; set; } = false;

        /// <summary>How the agent calls tools: "Native" (function calling) or "JsonChat" (JSON over chat).</summary>
        public string ToolCallingMode { get; set; } = "JsonChat";

        /// <summary>How the agent uses the project memory bank: "Disabled", "Tool" or "Convention".</summary>
        public string MemoryBankMode { get; set; } = "Disabled";

        /// <summary>Maximum number of agent-loop iterations per run.</summary>
        public int MaxIterations { get; set; } = 8;

        /// <summary>
        /// Maximum number of consecutive identical tool calls (same name + same arguments) before
        /// the stagnant-loop guard stops the run. 0 disables the guard.
        /// </summary>
        public int MaxStagnantRepeats { get; set; } = 3;

        /// <summary>
        /// When true, the first time the stagnant-loop threshold is hit the model gets a one-time
        /// nudge to change its approach instead of being stopped immediately.
        /// </summary>
        public bool StagnantLoopNudge { get; set; } = true;

        // ---- Agent permissions: category-level gates for the agent tools. ----
        /// <summary>Allow tools that read files/specs/KB/logs.</summary>
        public bool AllowReadFiles { get; set; } = true;

        /// <summary>Allow tools that write/edit files and generate robots.</summary>
        public bool AllowEditFiles { get; set; } = true;

        /// <summary>Allow arbitrary shell/PowerShell command execution.</summary>
        public bool AllowExecuteCommand { get; set; } = false;

        /// <summary>Allow fetching/downloading web resources.</summary>
        public bool AllowWebFetch { get; set; } = false;

        /// <summary>Allow MCP-provided tools.</summary>
        public bool AllowMcp { get; set; } = false;

        /// <summary>Ask the user to approve each tool call before the agent executes it.</summary>
        public bool AskBeforeEachTool { get; set; } = false;

        /// <summary>JSON configuration of MCP servers (the "mcpServers" shape), e.g. Playwright MCP.</summary>
        public string McpServersJson { get; set; } = "";

        /// <summary>Allow the agent to spawn sub-agents (spawn_agent tool).</summary>
        public bool AllowSubagents { get; set; } = false;

        /// <summary>Maximum agent-loop iterations for a single sub-agent.</summary>
        public int SubagentMaxIterations { get; set; } = 4;

        /// <summary>Maximum nesting depth of sub-agents (sub-agent spawning sub-agents).</summary>
        public int SubagentMaxDepth { get; set; } = 2;

        /// <summary>How to address the user (e.g. a first name). Used only when <see cref="AddressByName"/> is true.</summary>
        public string UserName { get; set; } = "";

        /// <summary>Whether the agent should address the user by <see cref="UserName"/> in its replies.</summary>
        public bool AddressByName { get; set; } = false;

        /// <summary>Full path to the log file; empty uses the default location next to the extension.</summary>
        public string LogFilePath { get; set; } = "";

        /// <summary>Full path to the chat log file; empty uses the default location next to the extension.</summary>
        public string ChatLogFilePath { get; set; } = "";
        /// <summary>Full path to the directory where the core chat transcript logger writes; empty uses the default local app-data folder.</summary>
        public string ChatLogDirectory { get; set; } = "";

        /// <summary>Folder that receives both the diagnostics log and the chat transcript.</summary>
        public string LogDirectory { get; set; } = "";

        public bool ShouldSerializeLogFilePath() => !string.IsNullOrEmpty(LogFilePath);

        public bool ShouldSerializeChatLogFilePath() => !string.IsNullOrEmpty(ChatLogFilePath);

        public bool ShouldSerializeChatLogDirectory() => !string.IsNullOrEmpty(ChatLogDirectory);

        /// <summary>Speech recognition provider: "Auto", "OpenAiWhisper" or "Vosk".</summary>
        public string SpeechToTextProvider { get; set; } = "Auto";

        /// <summary>Whisper model used for speech-to-text (default "whisper-1").</summary>
        public string SpeechToTextModel { get; set; } = "whisper-1";

        /// <summary>Language code for speech recognition (e.g. "ru").</summary>
        public string SpeechToTextLanguage { get; set; } = "ru";

        /// <summary>Directory containing the Vosk model (offline fallback).</summary>
        public string VoskModelPath { get; set; } = "";

        /// <summary>Automatically send recognized speech instead of inserting it into the input box.</summary>
        public bool SpeechAutoSend { get; set; } = false;


        /// <summary>Play a system sound when an agent turn completes successfully.</summary>
        public bool PlayCompletionSound { get; set; } = true;

        /// <summary>Which system sound to play when an agent turn completes successfully.</summary>
        public string CompletionSound { get; set; } = "Asterisk";


        /// <summary>Input device number for voice capture: -1 = system default, 0..n-1 = a NAudio WaveInEvent device.</summary>
        public int MicrophoneDeviceNumber { get; set; } = -1;

        /// <summary>Automatically send runtime exceptions that break the debugger to the agent chat.</summary>
        public bool AutoCaptureRuntimeExceptions { get; set; } = false;

        /// <summary>Automatically snapshot workspace files into a shadow git repository per iteration (checkpoints).</summary>
        public bool CheckpointsEnabled { get; set; } = true;

        /// <summary>Enable the Roslyn C# semantic tools (code_outline, find_symbol_usages, get_inheritance, get_diagnostics).</summary>
        public bool RoslynSemanticsEnabled { get; set; } = true;

        /// <summary>Summarize dotnet build/test output in run_commands instead of returning raw console text.</summary>
        public bool FilterBuildTestOutput { get; set; } = true;

        /// <summary>Additional directories the agent may read in Plan mode (beyond solution/KB/robots/skills).</summary>
        public List<string> AdditionalReadPaths { get; set; } = new List<string>();

        /// <summary>Names of the RPA-domain agent tools the user has disabled in Settings → RPA (empty = all enabled).</summary>
        public List<string> DisabledAgentTools { get; set; } = new List<string>();

        /// <summary>Deny reading service/build directories (bin, obj, .git, .vs, node_modules, packages, TestResults, .idea, .vscode, __pycache__) in non-Act modes.</summary>
        public bool DenyServiceDirectories { get; set; } = true;

        /// <summary>Deny reading sensitive/secret files (.env, web.config, SSH keys, certificates, appsettings*.json, *credentials*) in non-Act modes.</summary>
        public bool DenySensitiveFiles { get; set; } = true;

        /// <summary>
        /// Normalizes the settings in place: clamps out-of-range numbers and resets invalid enum
        /// strings to their defaults. Pure and independent of any store.
        /// </summary>
        public static void Normalize(SettingsData settings)
        {
            if (settings == null) return;
            settings.ProviderId = AiProviderId.Normalize(settings.ProviderId);
            if (settings.ContextWindowSize <= 0)
                settings.ContextWindowSize = 409600;
            if (double.IsNaN(settings.Temperature) || settings.Temperature < 0.0 || settings.Temperature > 1.0)
                settings.Temperature = 0.2;
            settings.ReasoningEffort = ReasoningEffortMap.Normalize(settings.ReasoningEffort);
            if (settings.TimeoutSeconds <= 0)
                settings.TimeoutSeconds = 300;
            if (settings.RetryTimeoutMinutes <= 0)
                settings.RetryTimeoutMinutes = 30;
            if (settings.RetryBaseDelaySeconds <= 0)
                settings.RetryBaseDelaySeconds = 1;
            if (settings.RetryMaxDelaySeconds <= 0)
                settings.RetryMaxDelaySeconds = 30;
            if (settings.InputPricePerMillion < 0)
                settings.InputPricePerMillion = 0.27;
            if (settings.CacheHitPricePerMillion < 0)
                settings.CacheHitPricePerMillion = 0.07;
            if (settings.OutputPricePerMillion < 0)
                settings.OutputPricePerMillion = 1.10;
            if (settings.CompactThreshold <= 0 || settings.CompactThreshold > 1)
                settings.CompactThreshold = 0.85;
            if (settings.ReserveFraction < 0 || settings.ReserveFraction > 0.5)
                settings.ReserveFraction = 0.12;
            if (settings.KeepRecentMessages <= 0)
                settings.KeepRecentMessages = 6;
            if (settings.ToolResultMaxChars <= 0)
                settings.ToolResultMaxChars = 12000;
            if (settings.MaxIterations <= 0)
                settings.MaxIterations = 8;
            if (settings.MaxStagnantRepeats < 0)
                settings.MaxStagnantRepeats = 3;
            if (settings.SubagentMaxIterations <= 0)
                settings.SubagentMaxIterations = 4;
            if (settings.SubagentMaxDepth < 1)
                settings.SubagentMaxDepth = 2;
            if (settings.SubagentMaxDepth > 5)
                settings.SubagentMaxDepth = 5;
            if (string.IsNullOrWhiteSpace(settings.ToolCallingMode) ||
                (!string.Equals(settings.ToolCallingMode, "Native", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.ToolCallingMode, "JsonChat", StringComparison.OrdinalIgnoreCase)))
                settings.ToolCallingMode = "JsonChat";
            if (string.IsNullOrWhiteSpace(settings.MemoryBankMode) ||
                (!string.Equals(settings.MemoryBankMode, "Disabled", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.MemoryBankMode, "Tool", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.MemoryBankMode, "Convention", StringComparison.OrdinalIgnoreCase)))
                settings.MemoryBankMode = "Disabled";
            if (string.IsNullOrWhiteSpace(settings.SpeechToTextProvider) ||
                (!string.Equals(settings.SpeechToTextProvider, "Auto", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.SpeechToTextProvider, "OpenAiWhisper", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.SpeechToTextProvider, "Vosk", StringComparison.OrdinalIgnoreCase)))
                settings.SpeechToTextProvider = "Auto";
            if (string.IsNullOrWhiteSpace(settings.SpeechToTextModel))
                settings.SpeechToTextModel = "whisper-1";
            if (string.IsNullOrWhiteSpace(settings.SpeechToTextLanguage))
                settings.SpeechToTextLanguage = "ru";
            if (string.IsNullOrWhiteSpace(settings.CompletionSound) ||
                (!string.Equals(settings.CompletionSound, "None", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.CompletionSound, "Asterisk", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.CompletionSound, "Beep", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.CompletionSound, "Exclamation", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.CompletionSound, "Question", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.CompletionSound, "Hand", StringComparison.OrdinalIgnoreCase)))
                settings.CompletionSound = "Asterisk";
            if (settings.MicrophoneDeviceNumber < -1)
                settings.MicrophoneDeviceNumber = -1;

            if (settings.ProxyPort <= 0 || settings.ProxyPort > 65535)
                settings.ProxyPort = 8080;
            if (string.IsNullOrWhiteSpace(settings.BaseTheme) ||
                (!string.Equals(settings.BaseTheme, "Dark", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.BaseTheme, "Light", StringComparison.OrdinalIgnoreCase)))
                settings.BaseTheme = "Dark";
            if (string.IsNullOrWhiteSpace(settings.ThemeMode) ||
                (!string.Equals(settings.ThemeMode, "Manual", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(settings.ThemeMode, "Auto", StringComparison.OrdinalIgnoreCase)))
                settings.ThemeMode = "Manual";
            if (!IsHexColor(settings.PrimaryHex))
                settings.PrimaryHex = "#6750A4";
            if (!IsHexColor(settings.SecondaryHex))
                settings.SecondaryHex = "#625B71";

            if (settings.AdditionalReadPaths == null)
            {
                settings.AdditionalReadPaths = new List<string>();
            }
            else
            {
                var cleaned = new List<string>();
                foreach (var path in settings.AdditionalReadPaths)
                {
                    var trimmed = path?.Trim();
                    if (!string.IsNullOrWhiteSpace(trimmed))
                        cleaned.Add(trimmed);
                }
                settings.AdditionalReadPaths = cleaned;
            }

            if (settings.DisabledAgentTools == null)
            {
                settings.DisabledAgentTools = new List<string>();
            }
            else
            {
                var cleanedTools = new List<string>();
                foreach (var name in settings.DisabledAgentTools)
                {
                    var trimmed = name?.Trim();
                    if (!string.IsNullOrWhiteSpace(trimmed))
                        cleanedTools.Add(trimmed);
                }
                settings.DisabledAgentTools = cleanedTools;
            }
        }

        private static bool IsHexColor(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;
            var s = value.Trim();
            if (!s.StartsWith("#", StringComparison.Ordinal))
                return false;
            if (s.Length != 7)
                return false;
            for (var i = 1; i < s.Length; i++)
            {
                var c = s[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                    return false;
            }
            return true;
        }
    }

    /// <summary>Loads/saves settings at %AppData%\AgentChat\&lt;version&gt;\settings.json.</summary>
    public static class SettingsStore
    {
        public static string SettingsDirectory => AppDataPaths.Resolve();

        public static string SettingsFile => Path.Combine(SettingsDirectory, "settings.json");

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

        public static SettingsData Load(IAgentLogger logger = null)
        {
            try
            {
                if (File.Exists(SettingsFile))
                {
                    var json = File.ReadAllText(SettingsFile);
                    var settings = JsonConvert.DeserializeObject<SettingsData>(json) ?? new SettingsData();
                    SettingsData.Normalize(settings);
                    if (logger != null)
                        logger.Info("SettingsStore.Load: loaded " + DescribeProvider(settings));
                    return settings;
                }
            }
            catch
            {
                if (logger != null)
                    logger.Error("SettingsStore.Load failed; falling back to defaults.");
            }
            if (logger != null)
                logger.Info("SettingsStore.Load: file not found, returning defaults.");
            var defaults = new SettingsData();
            SettingsData.Normalize(defaults);
            return defaults;
        }

        public static void Save(SettingsData settings, IAgentLogger logger = null)
        {
            if (settings == null) return;
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                File.WriteAllText(SettingsFile, JsonConvert.SerializeObject(settings, Formatting.Indented));
                if (logger != null)
                    logger.Info("SettingsStore.Save: saved to " + SettingsFile + ", " + DescribeProvider(settings));
            }
            catch
            {
                if (logger != null)
                    logger.Error("SettingsStore.Save failed.");
            }
        }
    }
}
