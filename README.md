# AgentShared

AgentToolkit is a standalone project: shared agent libraries and WPF controls
for building agent applications.

Shared surface (UI-free, netstandard2.0):

- `Agent.Mvvm` - MVVM base (`BaseModel`, `BaseViewModel`, `IView`, `RelayCommand`, `ViewMode`, `NotifyLevel`)
- `Agent.Core` - agent core (tool framework, checkpoints, context, contracts, data models `ChatMessage`/`ChatPayloads`/..., prompt library, provider, markdown, memory bank)
- `Agent.Models` - shared product models (`ChatModel`, `SettingsModel`) and the `ContextUsageBinder` host helper
- `Agent.Toolkit.Wpf` - shared WPF chat + settings UI (`ChatControl`, `SettingsControl`,
  `ChatMessagesControl`, `MessageQueueControl`, `SegmentedToggle`, `TopOverflowWrapPanel`,
  converters, `AgentTheme`), net472

The three UI-free assemblies ship as a single NuGet package: **`AgentToolkit`**.
The WPF assembly ships as a separate package: **`AgentToolkit.Wpf`**.

Per-project (NOT shared): hosts, thin WPF view models, host services,
project-specific tool catalogs (registered into the shared `AgentToolRegistry`).

## Chat & settings UI (`ChatControl` / `SettingsControl`)

`Agent.Toolkit.Wpf` provides the generic agent-chat and settings UI shared by the hosts.

- `ChatControl` owns the whole chat view (toolbar, history, message list, input box with
  attachments/mic/clear, Permissions/Docs overlays, pinned message, Cancel/Resume status, mode
  toggle, pending-message queue) and all its generic view logic. It is fed with a `ChatModel`
  as `DataContext`, an `IChatHost` host contract, a `SettingsData`, and an injected
  `IMicrophoneRecorder` / `ISpeechToTextService` via `AttachServices`.
- `IChatHost` is the host seam — the chat view delegates every RPA/VS/Git-specific operation to
  the host: `SendChatAsync`, `CancelAgentRun`, `ResumeAgentRunAsync`, `IsAgentRunning`,
  `OpenCommitControl`, `SendBuildErrors`, `OpenCreateRobot`, `RebuildAgentTools`, `StartNewChat`,
  `OpenConversation`, `OnConversationRemoved`, `ShowDocsIndex`, `CompactNowAsync`,
  `RequestMemoryUpdate`.
- Host chrome is injected into six named `ContentControl` slots: `VoiceErrorToastHost`,
  `OptionsWarningToastHost`, `CommitResultBarHost`, `CheckpointRestoreErrorToastHost`,
  `CommitEditorHost`, `CreateRobotHost` (plus `DocsTitleTextControl` / `DocsContentControl` for
  the Docs overlay).
- `SettingsControl` owns the generic settings view and exposes `InsertHostSection(int, SettingsSection)`
  plus `HostBannerSlot` / `HostToolbarSlot` for host-specific settings sections.

All logging is consolidated into a single **Log folder** (`SettingsModel.LogDirectory`,
default `%Documents%\<HostName>\AgentToolkit\logs`). The toolkit's built-in file logger writes
`agent.log` (core diagnostics + WPF control logs) and per-conversation transcripts
`chat-<conversationId>.log`. In Settings use **Open folder** to open the folder; the host can
override the default logger via `config.Logger` (for example `NoOpLogger.Instance` or NLog).


## Drop-in host (`AgentChatControl`)

For hosts that only need the whole chat (Chat + Settings tabs) without wiring models,
stores and the agent host by hand, `Agent.Toolkit.Wpf` ships a self-contained facade:

```xml
<controls:AgentChatControl x:Name="Chat"/>
```

It builds the `AgentTabControl` with the `Chat`/`Settings` tabs, an in-memory history store,
a SQLite settings store under `%AppData%\AgentToolkit\toolkit.db` and a standalone stub agent
host. Every seam is overridable (`AppDataDirectory`, `SettingsStore`, `HistoryStore`,
`WorkspaceProvider`, `RuntimeProvider`, `HostActions`, `Host`, `Logger`), and host content is
added through `AddHostTab(...)` and `InsertSettingsSection(...)`.

## Stable public API & breaking changes

The public surface is versioned and locked by `Microsoft.CodeAnalysis.PublicApiAnalyzers`
(`PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt` in each toolkit project).

- **Additive only in minor/patch.** New types/members are allowed; existing members keep their
  signature and behavior.
- **Deprecate → keep → remove only in major.** Obsolete APIs are marked `[Obsolete]`, kept
  functional through the current major, and deleted only in the next major release.

The stable surface includes the core contracts (`IAiProvider`, `IAgentRuntimeProvider`,
`IChatHostActions`, `IAgentTool`, `AgentToolRegistry`, `McpServerManager`, `ICheckpointService`),
the `Agent.Models` host factory/seams (`ToolkitHostFactory`, `ToolkitChatConfiguration`,
`ToolkitChatContext`, `IAgentThemeService`) and the shared WPF controls (`ChatControl`,
`SettingsControl`, `AgentTabControl`, `AgentChatControl`, `HostActionBar`,
`MaterialIconGalleryControl`). The legacy `IChatHost` contract is `[Obsolete]`.

Full policy and the complete list: [`docs/versioning-and-public-api.md`](docs/versioning-and-public-api.md).

## Publishing

The current version is **`1.26.0`**, declared in [`Directory.Build.props`](Directory.Build.props).

```
.\pack.ps1
```

builds the four assemblies and packs them into two packages in `feed\`:

- `AgentToolkit` (bundles `Agent.Mvvm` + `Agent.Core` + `Agent.Models`)
- `AgentToolkit.Wpf` (bundles `Agent.Toolkit.Wpf`)

The GitHub Actions workflow `.github\workflows\build.yml` builds the same packages and pushes
them to nuget.org (requires the `NUGET_API_KEY` secret).

Local consumers add the `feed\` folder as a NuGet package source and reference `AgentToolkit`:

```xml
<add key="AgentShared" value="C:\Users\Maxxx\source\repos\AgentShared\feed" />
```