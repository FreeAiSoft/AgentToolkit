# Versioning and public API policy

AgentToolkit ships two NuGet packages:

- `AgentToolkit` — `Agent.Mvvm` + `Agent.Core` + `Agent.Models` (UI-free, netstandard2.0)
- `AgentToolkit.Wpf` — `Agent.Toolkit.Wpf` (WPF, net472)

Packages follow [Semantic Versioning](https://semver.org/): `MAJOR.MINOR.PATCH`.
The current version is set in `Directory.Build.props` (`1.25.0`).

## Breaking-change policy

1. **Additive only in minor/patch.** Within a major version only additive changes are allowed:
   new types, new members, new overloads, new optional constructor parameters with defaults.
   Existing members keep their signature and behavior.
2. **Deprecate first.** When an API must change, introduce the replacement, keep the old API
   working, and mark it `[Obsolete("Use X instead.")]` with an XML-doc note pointing to the
   replacement.
3. **Keep through the major.** An `[Obsolete]` API remains functional for the rest of the
   current major version and is listed in the release notes as deprecated.
4. **Remove only in major.** Obsolete APIs are deleted only in the next major release. A removal
   is an explicit breaking change and is announced in the release notes.

### What counts as breaking

`Agent.Core`, `Agent.Models` and `Agent.Mvvm` target `netstandard2.0`, and
`Agent.Toolkit.Wpf` targets `net472`, so C# default interface members are not available.
Adding any member to a published interface is therefore a breaking change.

Breaking changes include, but are not limited to:

- removing or renaming a public type or member,
- changing a signature, return type or parameter type,
- adding a member to a published interface,
- changing enum member values or removing enum members,
- changing the meaning of a parameter, return value or event,
- tightening the behavior of a stable contract (for example throwing where it previously did not).

## Stable public surface

The following is the supported surface. Anything not listed here is an implementation detail
and may change without a major-version bump.

### `Agent.Mvvm`

Namespace `Agent.Mvvm`: `BaseModel`, `BaseViewModel`, `BaseEntity`, `IView`, `RelayCommand`,
`ViewMode`, `NotifyLevel`.

### `Agent.Core`

- `Agent.Core.Contracts.*` — `IAiProvider`, `IStreamingAiProvider`, `ITokenUsageProvider`,
  `IMessageNotifier`, `IPromptNotifier`, `IChatResponseNotifier`, `IRetryNotifier`,
  `IPromptReloadable`, `IBuildFeedbackService`, `ITokenEstimator`, `IContextCondenser`,
  `IAgentRuntimeProvider`, `IConversationTranscriptScope`, `IChatHostActions`.
- `Agent.Core.Services.AiProviderFactory` — the single supported entry point for creating an
  `IAiProvider` from `SettingsData`.
- `Agent.Core.AgentTools.*` — `IAgentTool`, `AgentToolRegistry`, `AgentToolCatalogEntry`.
- `Agent.Core.Mcp.*` — `McpServerManager`, `McpConnectResult`, `McpServerConfig`, `McpClient`,
  `McpToolAdapter`, `McpTransportType`.
- `Agent.Core.Checkpoints.*` — `ICheckpointService`, `CheckpointService`, `CheckpointServiceOptions`,
  `ICheckpointHostIntegration`, `CheckpointController`.
- `Agent.Core.Models` — `TabDefinition`, `TabDefinitionCollection`, `CoreTabs` and the shared
  data models (`ChatMessage`, `ChatPayloads`, `SettingsData`, ...).

### `Agent.Models`

Namespace `Agent.Models`: `ToolkitHostFactory`, `ToolkitChatConfiguration`, `ToolkitChatContext`,
`IAgentThemeService`, `ChatModel`, `SettingsModel`, `SettingsRuntimeProvider`, `ChatAgentSession`,
`HostActionDefinition`, `CoreHostActions`, `AgentToolToggleItem`, `AgentToolToggleGroup`,
`ThemeModeState`, `AgentThemeMode`.

### `Agent.Toolkit.Wpf`

- `Agent.Toolkit.Wpf.Controls` — `ChatControl`, `SettingsControl`, `AgentTabControl`,
  `AgentChatControl`, `HostActionBar`, `MaterialIconGalleryControl`, `ChatHostBase`.
- `Agent.Toolkit.Wpf.Theming` — `AgentThemeManager` (static facade), `AgentThemeService`
  (implements `IAgentThemeService`).

## Legacy and non-stable surface

- `Agent.Toolkit.Wpf.Controls.IChatHost` — legacy combined host contract. New hosts implement
  `Agent.Core.Contracts.IChatHostActions` and let `ChatHostBase` own the agent cycle;
  `IChatHostSession` is the remaining cycle seam. `IChatHost` is `[Obsolete]` and will be removed
  in the next major version.
- Concrete provider types (`OpenAiCompatibleProvider`, `AnthropicProvider`, `StubAiProvider`) and
  their option types are toolkit implementation details; hosts must go through `AiProviderFactory`.
- The legacy toast host slots on `ChatControl` (`VoiceErrorToastHost`, `OptionsWarningToastHost`,
  `CommitResultBarHost`, `CheckpointRestoreErrorToastHost`, `PromptCacheLossToastHost`) are
  `[Obsolete]`; hosts call the toast methods (`ShowVoiceErrorToast`, `ShowOptionsWarningToast`,
  `ShowCommitResultToast`, `ShowCheckpointRestoreErrorToast`, `ShowPromptCacheLossToast`) instead.

## PublicApiAnalyzers workflow

All four assemblies reference `Microsoft.CodeAnalysis.PublicApiAnalyzers`. Each project contains:

- `PublicAPI.Shipped.txt` — the released baseline,
- `PublicAPI.Unshipped.txt` — pending, not-yet-shipped additions.

Rules:

1. **Additive change** — add the new member line to `PublicAPI.Unshipped.txt`. The analyzer
   fails the build until the file is updated.
2. **Removal** — delete the member line from `PublicAPI.Shipped.txt` and document it as a breaking
   change; this is only allowed in a major version.
3. **Release** — move accumulated entries from `PublicAPI.Unshipped.txt` into
   `PublicAPI.Shipped.txt`.

`Directory.Build.props` suppresses `RS0037` for the nullable-disabled assemblies; `Agent.Models`
enables nullability tracking through its own `#nullable enable` header.

## Host integration quick reference

| Concern | Toolkit owns | Host supplies |
|---|---|---|
| Chat UI | `ChatControl` + toast methods | `CommitEditorHost` / `CreateRobotHost` content |
| Agent cycle | `ChatHostBase` / `ChatAgentSession` | `IChatHostActions` |
| AI provider | `IAiProvider` + `AiProviderFactory` | `SettingsData` only |
| MCP servers | `McpServerManager` | `mcpServers` JSON / `IReadOnlyList<McpServerConfig>` |
| Theme | `AgentThemeManager` + `IAgentThemeService` | `SetMode` / `Apply` calls |
| Tabs | `TabDefinition` + `AddHostTab` + `MaterialIconGalleryControl` | `TabDefinition` + content |
| Checkpoints | `CheckpointService` + `CheckpointController` | `ICheckpointHostIntegration` |
