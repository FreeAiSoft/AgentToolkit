# AgentToolkit — API для интеграции в хосты

Этот документ описывает, как встроить AgentToolkit в хост-приложение (IDE, standalone‑окно,
консольный процесс) и какие контракты хост обязан/может предоставить. Документ описывает
**фактический публичный API**, а не план доработок. Политика версионирования и список
стабильной поверхности — в [`versioning-and-public-api.md`](versioning-and-public-api.md).

---

## 1. Обзор и модель владения

AgentToolkit отдаёт хосту готовый чат с агентским циклом, AI‑провайдером, инструментами,
MCP‑подключением, чекпоинтами и темой. Хост добавляет только специфичное для своего окружения.

| Зона ответственности | Владеет тулкит | Предоставляет хост |
|---|---|---|
| UI чата | `ChatControl`, тосты, оверлеи | контент слотов `CommitEditorHost`, `CreateRobotHost` |
| AI‑провайдер | `IAiProvider`, `AiProviderFactory` | только `SettingsData` |
| Агентский цикл | `ChatAgentSession`, `ChatHostBase`, `AgentRunner` | `IChatHostActions`, `IAgentRuntimeProvider` |
| MCP‑серверы | `McpServerManager`, транспорты, адаптеры | `mcpServers` JSON / `IReadOnlyList<McpServerConfig>` |
| Тема | `AgentThemeManager`, `IAgentThemeService` | вызовы `SetMode` / `Apply` |
| Вкладки | `TabDefinition` + `AddHostTab` + галерея иконок | `TabDefinition` + контент вкладки |
| Чекпоинты | `CheckpointService`, `CheckpointController` | `ICheckpointHostIntegration` (окружение) |

---

## 2. Пакеты и пространства имён

Поставляются два пакета:

- **`AgentToolkit`** — `Agent.Mvvm` + `Agent.Core` + `Agent.Models` (без UI, `netstandard2.0`).
- **`AgentToolkit.Wpf`** — `Agent.Toolkit.Wpf` (WPF, `net472`).

Основные пространства имён:

| Namespace | Содержимое |
|---|---|
| `Agent.Models` | `ToolkitHostFactory`, `ToolkitChatConfiguration`, `ToolkitChatContext`, `ChatAgentSession`, `SettingsRuntimeProvider`, `HostActionDefinition`, `IAgentThemeService` |
| `Agent.Core.Contracts` | `IAiProvider`, `IChatHostActions`, `IAgentRuntimeProvider` и вспомогательные контракты |
| `Agent.Core.Services` | `AiProviderFactory`, `FileAgentLogger`, `SystemFileWriter`/`SystemFileOpener` |
| `Agent.Core.AgentTools` | `IAgentTool`, `AgentToolRegistry`, `NativeToolHostDependencies` |
| `Agent.Core.Mcp` | `McpServerManager`, `McpConnectResult`, `McpServerConfig`, `McpTransportType` |
| `Agent.Core.Checkpoints` | `ICheckpointService`, `CheckpointService`, `CheckpointController`, `ICheckpointHostIntegration` |
| `Agent.Core.Models` | `TabDefinition`, `CoreTabs`, `ChatMessage`, `SettingsData`, … |
| `Agent.Toolkit.Wpf.Controls` | `AgentChatControl`, `ChatControl`, `ChatHostBase`, `AgentTabControl`, `HostActionBar`, `MaterialIconGalleryControl`, `ChatToastSlot` |
| `Agent.Toolkit.Wpf.Theming` | `AgentThemeManager`, `AgentThemeService` |

---

## 3. Точки входа

Есть три уровня встраивания: от «одной строки» до полного контроля.

### 3.1 WPF: `AgentChatControl` (рекомендуется)

Самодостаточный контрол. Собирает вкладки Chat/Settings, модели, хранилища и агентский хост
из значений по умолчанию; каждый шов переопределяется публичными свойствами.

```xml
<Window x:Class="MyHost.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:controls="clr-namespace:Agent.Toolkit.Wpf.Controls;assembly=Agent.Toolkit.Wpf"
        Background="{DynamicResource Theme.Window}">
    <Grid>
        <controls:AgentChatControl x:Name="Chat" Margin="5"/>
    </Grid>
</Window>
```

```csharp
public MainWindow()
{
    InitializeComponent();

    // Корень app-data хоста: сюда лягут SQLite settings/history.
    Chat.AppDataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyHost");

    // По умолчанию история в памяти; SQLite-хранилище переживает рестарт.
    Chat.HistoryStore = new SqliteChatHistoryStore(Chat.AppDataDirectory, logger);

    // Необязательно: переопределить встроенный файл-логгер (по умолчанию он включён).
    Chat.Logger = logger;

    // Кнопка "Open log" → путь к лог-файлу хоста.
    Chat.LogFilePathResolver = () => LogPaths.ResolveLogFile();

    // Инициализация (идемпотентна; Loaded тоже вызывает её).
    Chat.Run();
}

private void OnWindowClosing(object sender, CancelEventArgs e) => Chat?.Shutdown();
```

Публичные свойства настройки `AgentChatControl` (задаются **до** `Run()`/загрузки):

| Свойство | Тип | Что делает |
|---|---|---|
| `AppDataDirectory` | `string` | корень app-data; `null` → `%AppData%` |
| `SettingsStore` | `ISettingsStore` | переопределение хранилища настроек |
| `HistoryStore` | `IChatHistoryStore` | переопределение хранилища истории |
| `UiStateStore` | `IUiStateStore` | опциональное состояние UI на сессию |
| `WorkspaceProvider` | `IWorkspaceProvider` | скоупинг истории/логов по workspace |
| `RuntimeProvider` | `IAgentRuntimeProvider` | сборщик раннера; `null` → `SettingsRuntimeProvider` из настроек |
| `HostActions` | `IChatHostActions` | доменные действия хоста; `null` → no-op |
| `CheckpointIntegration` | `ICheckpointHostIntegration` | окружение чекпоинтов; `null` отключает |
| `ThemeService` | `IAgentThemeService` | переопределение темы; `null` → `AgentThemeManager.Service` |
| `Host` | `IChatHostSession` | полный переопределённый цикл; `null` → standalone‑хост |
| `Logger` | `IAgentLogger` | логгер; `null` → встроенный файл-логгер |
| `FolderPicker` | `IFolderPicker` | выбор папки; `null` → WPF‑браузер |
| `FileWriter` / `FileOpener` | `IFileWriter` / `IFileOpener` | файловые операции |
| `LogFilePathResolver` и др. | `Func<string>` | пути для кнопок «Open log» |
| `NativeToolDependencies` | `NativeToolHostDependencies` | окружение нативных инструментов |
| `RegisterTools` | `Action<AgentToolRegistry>` | регистрация дополнительных инструментов |

Полезные члены после инициализации: `TabControl`, `ChatPanel`, `SettingsPanel`, `Model`,
`SettingsModel`, `AddHostTab(...)`, `InsertSettingsSection(...)`, `TrySelectTab(key)`.

### 3.2 UI-free: `ToolkitHostFactory`

Для headless‑сценариев и тестов без WPF:

```csharp
var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration
{
    AppDataDirectory = appData,
    RuntimeProvider = runtimeProvider,
    HostActions = new MyHostActions(),
    CheckpointIntegration = new MyCheckpointIntegration(),
    McpServersJson = mcpJson,
    RegisterTools = registry => registry.Register(new MyTool()),
    Logger = logger
});
```

`ToolkitChatContext` содержит инициализированные `Chat`, `Settings`, `SettingsStore`,
`HistoryStore`, `RuntimeProvider`, `HostActions`, `ThemeService`, MCP-конфигурацию и т. д.

### 3.3 Низкоуровневый: `ChatHostBase` + `ChatControl`

Когда нужен полный контроль над разметкой, наследуйтесь от `ChatHostBase` (владеет циклом)
и встраивайте `ChatControl` напрямую:

```csharp
public sealed class MyHost : ChatHostBase
{
    public MyHost(ChatModel model, IAgentRuntimeProvider runtime, ICheckpointHostIntegration checkpoints)
        : base(model, runtime, checkpoints) { }

    protected override IChatHostActions HostActions => new MyHostActions();
}
```

`ChatControl` принимает `Host` (`IChatHostSession`) и `HostActions` (`IChatHostActions`).

---

## 4. Конфигурация: `ToolkitChatConfiguration`

Все свойства опциональны; `null` выбирает автономное значение по умолчанию.

```csharp
public sealed class ToolkitChatConfiguration
{
    public string AppDataDirectory { get; set; }
    public ISettingsStore SettingsStore { get; set; }
    public IChatHistoryStore HistoryStore { get; set; }
    public IUiStateStore UiStateStore { get; set; }
    public IWorkspaceProvider WorkspaceProvider { get; set; }
    public IAgentRuntimeProvider RuntimeProvider { get; set; }
    public NativeToolHostDependencies NativeToolDependencies { get; set; }
    public Action<AgentToolRegistry> RegisterTools { get; set; }
    public IChatHostActions HostActions { get; set; }
    public IAgentThemeService ThemeService { get; set; }
    public string McpServersJson { get; set; }
    public IReadOnlyList<McpServerConfig> McpServers { get; set; }
    public ICheckpointHostIntegration CheckpointIntegration { get; set; }
    public IReadOnlyList<HostActionDefinition> HostActionDefinitions { get; set; }
    public IAgentLogger Logger { get; set; }
    public IFolderPicker FolderPicker { get; set; }
    public IFileWriter FileWriter { get; set; }
    public IFileOpener FileOpener { get; set; }
    public Func<string> LogFilePathResolver { get; set; }
    public string HostName { get; set; }

    public Func<string> ConversationChatLogFilePathResolver { get; set; }
}
```

Логирование включается автоматически: если `Logger` не задан, тулкит создаёт встроенный
`FileAgentLogger`, который пишет диагностику ядра и логи WPF-контролов в `agent.log`, а
транскрипты чата — в `chat-<conversationId>.log`. Папка логов — единственная настройка
`SettingsModel.LogDirectory` (в UI: **Log folder**), по умолчанию
`%Documents%\<HostName>\AgentToolkit\logs`; `<HostName>` берётся из entry-assembly или задаётся
явно через `ToolkitChatConfiguration.HostName`. Чтобы отключить запись (headless/тесты),
передайте собственную no-op реализацию `IAgentLogger`.

---

## 5. Контракты, которые реализует хост

### 5.1 `IChatHostActions` (основной)

Единственный обязательный контракт для доменных действий, которые тулкит не может
реализовать сам (IDE/Git/Roslyn/сервисы роботов).

```csharp
public interface IChatHostActions
{
    void OpenCommitControl();                              // показать панель коммита
    void SendBuildErrors();                                // отдать ошибки сборки в чат
    void OpenCreateRobot();                                // открыть диалог создания робота
    void OnAgentToolsRebuilt();                            // уведомление о пересборке раннера
    void ResetCheckpointState();                           // сброс состояния чекпоинтов при новом чате
    Task RehydrateCheckpointAsync(string conversationId);  // восстановление метаданных чекпоинтов
    void OnConversationRemoved();                          // сброс состояния при закрытии диалога
}
```

### 5.2 `IAgentRuntimeProvider`

Хост сообщает тулкиту, как собирать `AgentRunner` (провайдер, реестр инструментов, бюджет,
права, промпты). Готовую реализацию даёт `SettingsRuntimeProvider` — для большинства хостов
достаточно её.

```csharp
public interface IAgentRuntimeProvider
{
    AgentRunner CreateRunner();
    ContextBudget Budget { get; }
    string CompactSystemPrompt { get; }
}
```

### 5.3 `ICheckpointHostIntegration`

Минимальный шов окружения для чекпоинтов. Логика (когда/что снимать и восстанавливать)
остаётся в тулките; хост даёт только пути и сохранение несохранённых документов.

```csharp
public interface ICheckpointHostIntegration
{
    string GetSolutionDirectory();          // абсолютный путь к корню workspace
    string GetStateDirectory();             // база для shadow-git репозиториев
    Task<bool> SaveAllDocumentsAsync();     // false → отклонить снапшот
}
```

### 5.4 Хранилища и сервисы (опциональные переопределения)

| Контракт | Роль |
|---|---|
| `ISettingsStore` | персистентные настройки (по умолчанию SQLite) |
| `IChatHistoryStore` | история диалогов (по умолчанию in-memory) |
| `IUiStateStore` | состояние UI на сессию |
| `IWorkspaceProvider` | скоупинг истории/логов по workspace |
| `IAgentLogger` | диагностика (по умолчанию встроенный `FileAgentLogger`) |
| `IFolderPicker` / `IFileWriter` / `IFileOpener` | файловые операции в настройках/инструментах |
| `IAgentThemeService` | переключение темы (обычно не переопределяется) |

### 5.5 Окружение нативных инструментов: `NativeToolHostDependencies`

Позволяет привязать встроенные инструменты к реальному окружению хоста:

```csharp
public sealed class NativeToolHostDependencies
{
    public string RepositoryRoot { get; set; }
    public IReadOnlyList<string> AllowedReadPaths { get; set; }
    public string SkillsPath { get; set; }
    public string MemoryBankRoot { get; set; }
    public bool DenyServiceDirectories { get; set; }
    public bool DenySensitiveFiles { get; set; }
    public IAgentLogger Logger { get; set; }
    public IFileWriter FileWriter { get; set; }
    public IGitRunner GitRunner { get; set; }
    public Func<string, CancellationToken, Task<string>> WebFetcher { get; set; }
    public Func<string, CancellationToken, Task<string>> FileDownloader { get; set; }
    public Func<string, CancellationToken, Task<string>> CommandRunner { get; set; }
    public Func<JObject, CancellationToken, Task<string>> AskQuestion { get; set; }
    public static NativeToolHostDependencies AutoDetect();
}
```

---

## 6. Действия хоста: `HostActionDefinition` и `HostActionBar`

Доменные действия описываются декларативно, визуализацию берёт на себя тулкит.

```csharp
public sealed class HostActionDefinition
{
    public HostActionDefinition(string key, string header,
        string toolTip = null, string materialIconKey = null);
    public string Key { get; }           // уникальный ключ
    public string Header { get; }        // текст кнопки
    public string ToolTip { get; }
    public string MaterialIconKey { get; } // имя MaterialIconKind
}
```

Встроенный набор ключей — `CoreHostActions`:

```csharp
CoreHostActions.CommitKey       // "Commit"      → IChatHostActions.OpenCommitControl
CoreHostActions.BuildErrorsKey  // "BuildErrors" → IChatHostActions.SendBuildErrors
CoreHostActions.CreateRobotKey  // "CreateRobot" → IChatHostActions.OpenCreateRobot

CoreHostActions.All             // IReadOnlyList<HostActionDefinition> в порядке отображения
```

WPF‑контрол `HostActionBar` рендерит `Actions` и сопоставляет клик с `IChatHostActions`.
Неизвестные ключи игнорируются. Действия, для которых хост не реализовал обработчик, не
отображаются.

---

## 7. Вкладки

Дескриптор вкладки — данные без UI; иконки задаются строковыми именами `MaterialIconKind`.

```csharp
public sealed class TabDefinition
{
    public TabDefinition(string key, string header,
        string toolTip = null, string outlineIconKey = null, string filledIconKey = null);
    public string Key { get; }
    public string Header { get; }
    public string ToolTip { get; }
    public string OutlineIconKey { get; }
    public string FilledIconKey { get; }
}
```

Встроенные вкладки — `CoreTabs.Chat` и `CoreTabs.Settings` (`CoreTabs.All`). Хост добавляет
свои только через:

```csharp
var tab = agentChatControl.AddHostTab(
    new TabDefinition("Spec", "Спецификация", toolTip: "ТЗ",
        outlineIconKey: "FileDocumentOutline", filledIconKey: "FileDocument"),
    specPanelContent);
```

Эквивалентный метод есть у `AgentTabControl.AddHostTab(TabDefinition, object)`; возвращает
созданный `TabItem`. Выбор вкладки — `TrySelectTab(key)`.

Для подбора иконок доступен `MaterialIconGalleryControl` (поиск по идентификатору,
копирование имени, события `IconSelected` / `SendToInputRequested`).

---

## 8. Тосты и контент-слоты в `ChatControl`

Тосты принадлежат тулкиту; хост только вызывает методы показа/скрытия.

```csharp
public enum ChatToastSlot
{
    VoiceError,
    OptionsWarning,
    CommitResult,
    CheckpointRestoreError,
    PromptCacheLoss,
}
```

```csharp
chatControl.ShowVoiceErrorToast(string message);
chatControl.ShowOptionsWarningToast(string message);
chatControl.ShowCommitResultToast(string message, bool success, int autoHideSeconds = 5);
chatControl.ShowCheckpointRestoreErrorToast(string message);
chatControl.ShowPromptCacheLossToast(string message, int autoHideSeconds = 10);
chatControl.HideToast(ChatToastSlot slot);
```

Тяжёлый хост-контент вставляется только в два слота:

```csharp
chatControl.CommitEditorHost.Content = myCommitEditor;   // ContentControl
chatControl.CreateRobotHost.Content = myCreateRobotPanel; // ContentControl
```

Старые toast-слоты (`VoiceErrorToastHost`, `OptionsWarningToastHost`, `CommitResultBarHost`,
`CheckpointRestoreErrorToastHost`, `PromptCacheLossToastHost`) помечены `[Obsolete]` —
используйте методы выше.

---

## 9. AI‑провайдер

Создание провайдера — **только** через фабрику:

```csharp
IAiProvider provider = AiProviderFactory.Create(settingsData);
```

`AiProviderFactory` маршрутизирует на OpenAI‑совместимый, Anthropic или офлайн‑заглушку
(если нет API-ключа) по `AiProviderId`. Конкретные типы провайдеров и их опции — внутренняя
деталь тулкита. Хост не пишет свои фабрики и не наследует провайдеры.

Основной контракт:

```csharp
public interface IAiProvider
{
    Task<ChatResponse> ChatAsync(string message, CancellationToken ct = default);
    Task<ChatResponse> ChatAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt, CancellationToken ct = default);
    Task<ChatResponse> ChatAsync(IReadOnlyList<ChatMessageData> messages, string systemPrompt,
        IReadOnlyList<ToolDefinition> tools, CancellationToken ct = default);
}
```

Опциональные возможности (проверяются через `is`): `IStreamingAiProvider`,
`ITokenUsageProvider`, `IMessageNotifier`, `IPromptNotifier`, `IChatResponseNotifier`,
`IRetryNotifier`, `IPromptReloadable`.

---

## 10. MCP‑серверы

Один общий менеджер подключения. Хост передаёт только конфигурацию.

```csharp
public static class McpServerManager
{
    public static Task<McpConnectResult> ConnectAsync(string mcpServersJson, CancellationToken ct);
    public static Task<McpConnectResult> ConnectAsync(IReadOnlyList<McpServerConfig> configs, CancellationToken ct);
}

public sealed class McpConnectResult
{
    public IReadOnlyList<McpClient> Clients { get; }
    public IReadOnlyList<IAgentTool> Tools { get; }
    public IReadOnlyList<string> Errors { get; }
}
```

```csharp
public sealed class McpServerConfig
{
    public string Name { get; set; }
    public string Command { get; set; }
    public List<string> Args { get; set; }
    public Dictionary<string, string> Env { get; set; }
    public string Url { get; set; }
    public McpTransportType Type { get; set; }   // Stdio | StreamableHttp | Sse
    public bool Disabled { get; set; }
    public int TimeoutSeconds { get; set; }
}
```

Формат `mcpServers` JSON совместим с Cline/Roo:
`{ "name": { "command", "args", "env", "url", "type", "disabled" } }`.
`ConnectAsync` пропускает `Disabled`, выбирает транспорт, делает handshake и `ListToolsAsync`,
оборачивает инструменты в `McpToolAdapter` и `McpContextTools`; ошибки собираются в `Errors`
и не выбрасываются (кроме отмены). In-process «мосты» (например, сервисы записи WF) не должны
оформляться как MCP — это обычные доменные `IAgentTool`.

---

## 11. Чекпоинты

Механика (shadow-git, снапшоты, restore, diff) — в тулките. Хост даёт окружение.

```csharp
public sealed class CheckpointController : IDisposable
{
    public CheckpointController(ICheckpointHostIntegration integration);
    public string TaskId { get; set; }

    public Task<CheckpointSaveResult> SaveCheckpointAsync(string message, bool allowEmpty, CancellationToken ct = default);
    public Task RestoreCheckpointAsync(string commitHash, CancellationToken ct = default);
    public Task<IReadOnlyList<CheckpointDiff>> GetDiffAsync(string from, string to, CancellationToken ct = default);
    public void Reset();

    public event EventHandler<CheckpointSavedEventArgs> CheckpointSaved;
    public event EventHandler<CheckpointRestoredEventArgs> CheckpointRestored;
    public event EventHandler<CheckpointRestoreRequestedEventArgs> CheckpointRestoreRequested;
    public event EventHandler<DiffOpenRequestedEventArgs> DiffOpenRequested;
}
```

`CheckpointController` кэширует `ICheckpointService` на пару `(TaskId, workspace)`, перед
снапшотом вызывает `ICheckpointHostIntegration.SaveAllDocumentsAsync()` (возврат `false`
отменяет снапшот), сам инициализирует сервис и поднимает события для UI-индикаторов.

Если нужен только низкоуровневый сервис:

```csharp
public interface ICheckpointService : IDisposable
{
    bool IsInitialized { get; }
    IReadOnlyList<Checkpoint> Checkpoints { get; }
    Task<InitResult> InitializeAsync(CancellationToken ct = default);
    Task<CheckpointSaveResult> SaveAsync(string message, bool allowEmpty, CancellationToken ct = default);
    Task RestoreAsync(string commitHash, CancellationToken ct = default);
    Task<IReadOnlyList<CheckpointDiff>> GetDiffAsync(string from, string to, CancellationToken ct = default);
    Task<IReadOnlyList<Checkpoint>> GetCheckpointsAsync(CancellationToken ct = default);
    Task DeleteAsync(CancellationToken ct = default);
}
```

```csharp
public sealed class CheckpointServiceOptions
{
    public string TaskId { get; set; }      // repo в StateDir/tasks/{TaskId}/checkpoints
    public string WorkspaceDir { get; set; }
    public string StateDir { get; set; }
    public Action<string> Log { get; set; }
}
```

---

## 12. Тема

Хост переключает тему через стабильный интерфейс, а не через статический класс напрямую.

```csharp
public interface IAgentThemeService
{
    AgentThemeMode Mode { get; }
    string Current { get; }                  // "Dark" | "Light"
    void SetMode(AgentThemeMode mode);       // Manual | Auto
    void Apply(string baseTheme);            // "Dark" | "Light"
    void Apply(bool light);
    event EventHandler ThemeChanged;
}
```

WPF-реализация — `AgentThemeService` (синглтон `AgentThemeService.Instance`); статический
фасад `AgentThemeManager` (`AgentThemeManager.Service`, `SetMode`, `Apply`, `ApplyDark`,
`ApplyLight`, `ThemeChanged`) сохранён для обратной совместимости. `Apply` действует только
в режиме `Auto`; в `Manual` вызов игнорируется.

### 12.1 Изоляция от неявных стилей хоста

Неявные стили WPF-контролов (`Button`, `TextBox`, `ComboBox`, `CheckBox`, списки, вкладки,
меню и т. д.) собраны в `Styles/ImplicitControlStyles.xaml`. Каждый контрол тулкита подключает
этот словарь — напрямую либо транзитивно через `AgentTheme.xaml`/`ChatResources.xaml`, — поэтому
неявные стили, объявленные хостом на уровне `Application.Resources`, не «протекают» в визуал
тулкита. Хосту по-прежнему достаточно подключить `AgentTheme.xaml` на уровне приложения, чтобы
получить единую тему и для своих контролов, и для контролов тулкита.

---

## 13. Агентские инструменты

Дополнительные инструменты регистрируются как `IAgentTool`:

```csharp
public interface IAgentTool
{
    string Name { get; }
    string Description { get; }
    string ParametersSchema { get; }
    bool Mutates { get; }
    AgentPermissions Permission { get; }
    bool CompletesRun { get; }
    Task<string> ExecuteAsync(JObject arguments, CancellationToken cancellationToken);
    Task<string> GetDisplayResultAsync(JObject arguments, CancellationToken cancellationToken);
}
```

Регистрация через `RegisterTools`:

```csharp
RegisterTools = registry =>
{
    registry.Register(new MyCustomTool());
    registry.Disable("some_tool"); // скрыть/запретить инструмент
}
```

`AgentToolRegistry` обеспечивает фильтрацию по режиму (`Act`/`Plan`) и правам
(`ForMode`, `TryGetExecutableTool`, `Without`).

---

## 14. Агентский цикл

Цикл полностью в тулките. Хост либо использует готовый `AgentChatControl`/`ChatHostBase`,
либо работает с UI‑свободной сессией:

```csharp
public sealed class ChatAgentSession
{
    public ChatAgentSession(ChatModel model, IAgentRuntimeProvider runtimeProvider,
        IChatHostActions hostActions, IAgentLogger logger = null,
        ICheckpointHostIntegration checkpointIntegration = null, Func<bool> checkpointsEnabled = null);

    public bool IsRunning { get; }
    public Task SendAsync(string text, IReadOnlyList<ChatAttachment> attachments);
    public void Cancel();
    public Task ResumeAsync();
    public void RebuildRuntime();
    public Task RestoreCheckpointAsync(string commitHash, CancellationToken ct = default);
}
```

Контракт для view-слоя — `IChatHostSession` (`SendChatAsync`, `CancelAgentRun`,
`ResumeAgentRunAsync`, `IsAgentRunning`, `StartNewChat`, `OpenConversation`,
`OnConversationRemoved`, `CompactNowAsync`, `RestoreCheckpointAsync`). Базовый класс
`ChatHostBase` уже реализует его поверх `ChatAgentSession`.

---

## 15. Примеры

### 15.1 Минимальный WPF‑хост

```xml
<Window ... xmlns:controls="clr-namespace:Agent.Toolkit.Wpf.Controls;assembly=Agent.Toolkit.Wpf">
    <controls:AgentChatControl x:Name="Chat"/>
</Window>
```

```csharp
Chat.AppDataDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyHost");
Chat.HistoryStore = new SqliteChatHistoryStore(Chat.AppDataDirectory, logger);
Chat.Logger = logger;
Chat.Run();
```

### 15.2 Реализация `IChatHostActions`

```csharp
public sealed class VsHostActions : IChatHostActions
{
    public void OpenCommitControl() { /* показать CommitEditorHost */ }
    public void SendBuildErrors() { /* прочитать ошибки сборки и передать в чат */ }
    public void OpenCreateRobot() { /* показать CreateRobotHost */ }
    public void OnAgentToolsRebuilt() { }
    public void ResetCheckpointState() { }
    public Task RehydrateCheckpointAsync(string conversationId) => Task.CompletedTask;
    public void OnConversationRemoved() { }
}
```

### 15.3 Реализация `ICheckpointHostIntegration`

```csharp
public sealed class VsCheckpointIntegration : ICheckpointHostIntegration
{
    public string GetSolutionDirectory() => _dte.Solution?.FullName; // путь к папке решения
    public string GetStateDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyHost", "checkpoints");
    public async Task<bool> SaveAllDocumentsAsync() { /* DTE.SaveAll(); return true; */ }
}
```

### 15.4 UI‑free (headless / тесты)

```csharp
var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration
{
    AppDataDirectory = appData,
    RuntimeProvider = runtimeProvider,
    HostActions = new MyHostActions(),
    CheckpointIntegration = new MyCheckpointIntegration(),
    RegisterTools = registry => registry.Register(new MyCustomTool()),
    Logger = logger
});

var session = new ChatAgentSession(
    context.Chat, context.RuntimeProvider, context.HostActions,
    logger, context.CheckpointIntegration, () => context.Settings.CheckpointsEnabled);

await session.SendAsync("проанализируй репозиторий", null);
```

---

## 16. Стабильность и устаревшие API

Поддерживаемая поверхность, правила добавления/удаления и работа с `PublicApiAnalyzers`
описаны в [`versioning-and-public-api.md`](versioning-and-public-api.md). Кратко:

- `Agent.Core`, `Agent.Models`, `Agent.Mvvm` — `netstandard2.0`; `Agent.Toolkit.Wpf` — `net472`.
- Добавление члена к опубликованному интерфейсу — breaking change.
- `IChatHost` (объединённый устаревший контракт) помечен `[Obsolete]`; новые хосты используют
  `IChatHostSession` + `IChatHostActions`.
- Старые toast-слоты `ChatControl` помечены `[Obsolete]`; используйте методы `Show*Toast`.
