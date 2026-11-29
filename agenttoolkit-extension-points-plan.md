# План доработки AgentToolkit: точки расширения и модель владения

> Область документа — **только правки проекта AgentToolkit**.
> Интеграция в конкретные приложения (AI-RPA, RPAWriter2) сюда не входит;
> здесь фиксируется, что тулкит обязан предоставлять сам и какие швы получает хост.

## 0. Принцип владения (финальный)

| Аспект | Владелец | Тулкит предоставляет | Хост предоставляет |
|---|---|---|---|
| UI чата | AgentToolkit | весь чат, статусы, оверлеи, **методы показа тостов** | **только контент слотов** `CommitEditorHost`, `CreateRobotHost` |
| AI-провайдер | AgentToolkit (строго) | `IAiProvider`, провайдеры, `AiProviderFactory` | **ничего** (только `SettingsData`) |
| Агентский цикл | AgentToolkit | `AgentRunner`, `ChatAgentSession`, `ChatHostBase`, `SettingsRuntimeProvider`, **контролы доменных действий** | `IChatHostActions` (обработчики) |
| MCP-серверы | AgentToolkit | `McpClient`, транспорты, адаптеры, **общий `McpServerManager`** | `mcpServers` JSON / `IReadOnlyList<McpServerConfig>` |
| Тема | AgentToolkit (палитры) | `AgentThemeManager` + **`IAgentThemeService`** | вызовы `SetMode` / `Apply` |
| Новые вкладки | AgentToolkit (контейнер) | `TabDefinition` + `AddHostTab` + **галерея иконок Material** | `TabDefinition` + контент |
| Чекпоинты | AgentToolkit | `CheckpointService`, **`CheckpointController`** | **`ICheckpointHostIntegration`** (только окружение) |

---

## 1. UI чата

### 1.1 Текущее состояние
`ChatControl` уже владеет всей механикой чата. Хосты вставляют свои `NotificationBanner`
в `...ToastHost`-слоты и сами управляют `Visibility`/`Message`/`Kind`.

### 1.2 Целевое состояние
Хост **не создаёт** и **не управляет** тостами. Тулкит публикует методы показа тостов,
а хост вызывает только их. Хост вставляет контент только в два слота:

- `CommitEditorHost` — контент редактора коммита;
- `CreateRobotHost` — контент диалога создания робота.

### 1.3 Правки

1. Ввести перечисление слотов тостов (в `Agent.Toolkit.Wpf.Controls`):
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

2. Добавить на `ChatControl` методы (единое поведение `close` / `send-to-chat` / автоскрытие):
   ```csharp
   void ShowVoiceErrorToast(string message);
   void ShowOptionsWarningToast(string message);
   void ShowCommitResultToast(string message, bool success, int autoHideSeconds = 5);
   void ShowCheckpointRestoreErrorToast(string message);
   void ShowPromptCacheLossToast(string message, int autoHideSeconds = 10);
   void HideToast(ChatToastSlot slot);
   ```

3. Оставить `CommitEditorHost` / `CreateRobotHost` как `ContentControl`-слоты для тяжёлого
   хост-контента. Тосты больше не являются слотом для инъекции.

4. `send-to-chat` из тоста выполняется самим тулкитом через `IChatHost.SendChatAsync`
   (или через `ChatControl` input), без хост-кода.

### 1.4 Результат
Хост получает декларативный контракт: «покажи тост» вместо «собери и покажи баннер сам».

---

## 2. AI-провайдер (строго тулкит)

### 2.1 Целевое состояние
Провайдер создаёт **только** AgentToolkit. Хостам запрещено:

- писать свои фабрики провайдера;
- наследовать `OpenAiCompatibleProvider`;
- создавать `OpenAiOptions` / `HttpClient` вручную.

### 2.2 Правки

1. Закрепить `Agent.Core.Services.AiProviderFactory.Create(SettingsData)` как
   **единственную** точку создания провайдера. Документировать это как стабильный API.

2. Доменные RPA-операции (анализ ТЗ, генерация робота, декомпозиция задач и т.п.)
   **не должны** расширять провайдер. Их место — сервис-слой домена, который принимает
   готовый `IAiProvider` и использует общий `ChatAsync`.

   > Это правка контракта, а не реализация RPA-домена: тулкит гарантирует, что `IAiProvider`
   > остаётся универсальным и не обрастает доменными методами.

3. Убрать из публичной поверхности тулкита всё, что поощряет «провайдер-наследник»
   как точку расширения домена. Расширение домена идёт через сервисы поверх `IAiProvider`.

### 2.3 Результат
`IAiProvider` + `AiProviderFactory` — замкнутая обязанность тулкита; хост передаёт
только настройки.

---

## 3. Агентский цикл

### 3.1 Целевое состояние
Цикл полностью в тулките. Хост реализует только `IChatHostActions`.
Для отображения доменных действий тулкит предоставляет **общий контрол / набор контролов**.

### 3.2 Правки

1. Разделить `IChatHost`:
   - цикл (`SendChatAsync`, `CancelAgentRun`, `ResumeAgentRunAsync`, `IsAgentRunning`,
     `CompactNowAsync`) остаётся в `ChatHostBase`/`ChatAgentSession`;
   - хост реализует только `IChatHostActions`:
     ```csharp
     public interface IChatHostActions
     {
         void OpenCommitControl();
         void SendBuildErrors();
         void OpenCreateRobot();
         void ResetCheckpointState();
         Task RehydrateCheckpointAsync(string conversationId);
         void OnConversationRemoved();
         void OnAgentToolsRebuilt();      // уведомление, а не сборка
     }
     ```

2. Добавить UI-свободный дескриптор доменного действия (в `Agent.Models` или `Agent.Core.Models`):
   ```csharp
   public sealed class HostActionDefinition
   {
       string Key;                 // "Commit", "CreateRobot", "BuildErrors", ...
       string Header;
       string ToolTip;
       string MaterialIconKey;     // имя MaterialIconKind
   }
   ```

3. Добавить WPF-контрол `HostActionBar` (или `HostActionsControl`):
   - рендерит набор `HostActionDefinition` как иконки/кнопки Material;
   - клик сопоставляет `Key` с обработчиком `IChatHostActions`;
   - скрывает недоступные действия (если хост не реализовал действие).

4. Тяжёлый контент (`CommitEditorHost`, `CreateRobotHost`) остаётся в контент-слотах,
   но запуск этих действий идёт через `HostActionBar` + `IChatHostActions`.

### 3.3 Результат
Хост описывает доменные действия декларативно (`HostActionDefinition` + обработчик),
а визуализацию действий даёт тулкит.

---

## 4. MCP-серверы

### 4.1 Целевое состояние
Подключение MCP-серверов — обязанность тулкита. Хост передаёт только конфигурацию.

### 4.2 Правки

1. Перенести логику подключения в `Agent.Core.Mcp` и оформить как общий
   `McpServerManager` (или `McpServerConnector`):
   ```csharp
   public static class McpServerManager
   {
       Task<McpConnectResult> ConnectAsync(string mcpServersJson, CancellationToken ct);
       Task<McpConnectResult> ConnectAsync(IReadOnlyList<McpServerConfig> configs, CancellationToken ct);
   }

   public sealed class McpConnectResult
   {
       IReadOnlyList<McpClient> Clients;
       IReadOnlyList<IAgentTool> Tools;
       IReadOnlyList<string> Errors;
   }
   ```

2. Внутри `ConnectAsync`:
   - `McpServerSettings.Parse` (если JSON);
   - пропуск `Disabled`;
   - выбор транспорта (`Stdio` / `Sse` / `StreamableHttp`);
   - `McpClient.InitializeAsync` → `ListToolsAsync`;
   - `McpToolAdapter` + `McpContextTools` → `IReadOnlyList<IAgentTool>`;
   - ошибки на каждый сервер собираются и **не бросаются**.

3. In-process «мосты» (например, способы написания WF) **не являются MCP-серверами**.
   Такие инструменты оформляются как обычные доменные `IAgentTool`, а не через MCP.

### 4.3 Результат
Один общий менеджер MCP в тулките; хосты не дублируют `parse → connect → adapters`.

---

## 5. Тема

### 5.1 Целевое состояние
Палитры и применение темы — в тулките. Хост получает **интерфейс** для переключения.

### 5.2 Правки

1. Ввести UI-свободный контракт в `Agent.Models`:
   ```csharp
   public interface IAgentThemeService
   {
       AgentThemeMode Mode { get; }
       string Current { get; }
       void SetMode(AgentThemeMode mode);
       void Apply(string baseTheme);   // "Dark" | "Light"
       void Apply(bool light);
       event EventHandler ThemeChanged;
   }
   ```

2. `AgentThemeManager` реализует `IAgentThemeService` и остаётся статическим фасадом
   для обратной совместимости.

3. Логика `Manual`/`Auto` остаётся в `ThemeModeState` (уже покрыта тестами headless).

4. `IAgentThemeService` добавить в `ToolkitChatConfiguration` / `ToolkitChatContext`,
   чтобы хост мог инжектировать сервис и тестировать без WPF.

### 5.3 Результат
Хост переключает тему через стабильный интерфейс, а не через статический класс напрямую.

---

## 6. Новые вкладки

### 6.1 Целевое состояние
Хост донавешивает вкладки через `TabDefinition` + контент. Имя иконки Material
зафиксировано как строковое имя `MaterialIconKind`. Тулкит предоставляет галерею иконок.

### 6.2 Контракт вкладки (зафиксировать)

`TabDefinition` уже несёт нужные поля; фиксируем их как стабильный API:

```csharp
public sealed class TabDefinition
{
    string Key;              // уникальный ключ, например "Spec"
    string Header;           // заголовок вкладки
    string ToolTip;          // опционально
    string OutlineIconKey;   // имя MaterialIconKind (outline)
    string FilledIconKey;    // имя MaterialIconKind (filled)
}
```

`AgentTabControl.AddHostTab(TabDefinition, object content)` и
`AgentChatControl.AddHostTab(TabDefinition, object content)` — единственный способ
добавить вкладку. Хост не трогает внутренности `AgentTabControl`.

### 6.3 Галерея иконок Material

В RPAWriter2 уже есть готовая галерея (`ControlsGalleryControl`, вкладка SVG:
поиск по `MaterialIconKind`, `VirtualizingWrapPanel`, копирование идентификатора,
отправка в чат). Перенести её в тулкит как **общий переиспользуемый контрол**:

1. Скопировать `VirtualizingWrapPanel` в `Agent.Toolkit.Wpf`.
2. Добавить `MaterialIconGalleryControl`:
   - перечисляет `MaterialIconKind` (пакет `Material.Icons` уже подключён в `Agent.Toolkit.Wpf`);
   - поиск по идентификатору;
   - копирование имени иконки;
   - событие `IconSelected` (для выбора иконки вкладки);
   - опционально `SendToInputRequested` (для интеграции с чатом).
3. Вынести галерею в отдельный контрол, а не привязывать к «Controls»-вкладке хоста.

### 6.4 Результат
Вкладки: `TabDefinition` (с Material-именами иконок) + галерея `MaterialIconGalleryControl`
для выбора иконок — всё в тулките.

---

## 7. Чекпоинты

### 7.1 Разъяснение: что уже в тулките, а что нет

Логика чекпоинтов **уже является обязанностью тулкита**:

- `Agent.Core.Checkpoints.CheckpointService` — изолированное shadow-git хранилище,
  снапшоты (`SaveAsync`), восстановление (`RestoreAsync`), диффы (`GetDiffAsync`),
  последовательность чекпоинтов (`GetCheckpointsAsync`), удаление (`DeleteAsync`).

Хост сейчас вынужден сам:
- знать, где находится рабочая папка (solution/repo) — **WorkspaceDir**;
- знать, где хранить служебное shadow-git хранилище — **StateDir**;
- перед снапшотом сохранять несохранённые документы IDE — **SaveAllDocumentsAsync**;
- инициализировать/кэшировать `CheckpointService` на задачу + workspace.

То есть механика (git, снапшот, restore, diff) — тулкит; окружение (пути + сохранение
документов) — хост.

### 7.2 Что даёт `ICheckpointHostIntegration`

Это **не расширение логики чекпоинтов**, а минимальный шов окружения, который позволяет
тулкиту самому запускать/обслуживать `CheckpointService`:

```csharp
public interface ICheckpointHostIntegration
{
    string GetSolutionDirectory();      // или GetWorkspaceDirectory
    string GetStateDirectory();         // где хранить shadow-git (или вычисляется тулкитом)
    Task<bool> SaveAllDocumentsAsync(); // перед снапшотом (IDE-specific)
}
```

На логику чекпоинтов это **не влияет**: `SaveAsync`/`RestoreAsync`/`GetDiffAsync` остаются
теми же. Меняется только то, кто вызывает их в нужный момент и откуда берёт пути.

### 7.3 Правки

1. Добавить `ICheckpointHostIntegration` в `Agent.Core.Checkpoints`.

2. Добавить `CheckpointController` в тулкит (UI-свободный, в `Agent.Core.Checkpoints`
   или `Agent.Models`):
   - владеет жизненным циклом `CheckpointService` на `(taskId, workspace)`;
   - `SaveCheckpointAsync(message, allowEmpty, ct)`:
     - берёт пути из `ICheckpointHostIntegration`;
     - вызывает `SaveAllDocumentsAsync` (если реализовано);
     - инициализирует сервис при необходимости и делает снапшот;
   - `RestoreCheckpointAsync(commitHash, ct)`;
   - `GetDiffAsync(from, to, ct)`;
   - события `CheckpointSaved`, `CheckpointRestored`, `CheckpointRestoreRequested`,
     `DiffOpenRequested` (для UI-индикаторов).

3. Интеграция с агентским циклом: тулкит сам решает, когда делать чекпоинт
   (например, после мутирующего инструмента), и сам формирует UI-индикатор.
   Хост к этому моменту подключает только `ICheckpointHostIntegration`.

### 7.4 Результат
Чекпоинты полностью в тулките. Хост даёт «где workspace/state» и «как сохранить документы»,
а решение «когда/что снапшотить/восстановить» принимает тулкит.

---

## 8. Стабильный публичный API

1. Подключить `Microsoft.CodeAnalysis.PublicApiAnalyzers` во все 4 сборки тулкита.
2. Сгенерировать baseline (`PublicAPI.Shipped.txt`) по текущему состоянию, затем
   изменения публичной поверхности фиксируются явно в `PublicAPI.Unshipped.txt`.
3. Стабильной поверхностью считать:
   - `Agent.Core.Contracts.*` (`IAiProvider`, `IAgentRuntimeProvider`, `IChatHostActions`, ...);
   - `Agent.Core.AgentTools.IAgentTool` / `AgentToolRegistry` / `AgentToolCatalogEntry`;
   - `Agent.Core.Mcp.*` (`McpServerManager`, `McpServerConfig`, `McpClient`, `McpToolAdapter`);
   - `Agent.Core.Checkpoints.ICheckpointService` / `CheckpointService` / `ICheckpointHostIntegration`;
   - `Agent.Models.ToolkitHostFactory` / `ToolkitChatConfiguration` / `ToolkitChatContext` / `IAgentThemeService`;
   - `Agent.Toolkit.Wpf.Controls.ChatControl` / `SettingsControl` / `AgentTabControl` / `HostActionBar` / `MaterialIconGalleryControl`.
4. Ввести политику: deprecate → сохранить → удалить только в major.

---

## 9. Сводка новых/изменённых артефактов тулкита

| Артефакт | Тип | Сборка |
|---|---|---|
| `ChatToastSlot` + методы тостов на `ChatControl` | изменение | Agent.Toolkit.Wpf |
| `AiProviderFactory` как единственная точка создания провайдера | контракт | Agent.Core |
| `IChatHostActions` (разделение с `IChatHost`) | изменение | Agent.Core.Contracts |
| `HostActionDefinition` + `HostActionBar` | новый контрол | Agent.Models / Agent.Toolkit.Wpf |
| `McpServerManager` + `McpConnectResult` | новый | Agent.Core.Mcp |
| `IAgentThemeService` | новый | Agent.Models |
| `MaterialIconGalleryControl` + `VirtualizingWrapPanel` | перенос из RPAWriter2 | Agent.Toolkit.Wpf |
| `ICheckpointHostIntegration` + `CheckpointController` | новый | Agent.Core.Checkpoints / Agent.Models |
| `PublicApiAnalyzers` + baseline | инфраструктура | все сборки |

---

## 10. Порядок работ

| Приоритет | Задача | Сборки |
|---|---|---|
| P0 | Разделить `IChatHost`/`IChatHostActions`; цикл в `ChatHostBase` | Agent.Toolkit.Wpf, Agent.Core.Contracts |
| P0 | Методы тостов на `ChatControl` | Agent.Toolkit.Wpf |
| P0 | Общий `McpServerManager` | Agent.Core.Mcp |
| P0 | `AiProviderFactory` как единственная точка создания провайдера | Agent.Core |
| P1 | `HostActionDefinition` + `HostActionBar` | Agent.Models, Agent.Toolkit.Wpf |
| P1 | `IAgentThemeService` | Agent.Models, Agent.Toolkit.Wpf |
| P1 | Перенос галереи иконок `MaterialIconGalleryControl` + `VirtualizingWrapPanel` | Agent.Toolkit.Wpf |
| P1 | `ICheckpointHostIntegration` + `CheckpointController` | Agent.Core.Checkpoints, Agent.Models |
| P2 | Расширить `ToolkitChatConfiguration`/`ToolkitChatContext` (MCP, тема, чекпоинты, действия) | Agent.Models |
| P2 | `PublicApiAnalyzers` + baseline | все сборки |
| P3 | Документация breaking-change policy и стабильной поверхности | README/docs |

---

## 11. Риски

1. **Разделение `IChatHost`** — контракт сейчас реализуют оба хоста напрямую; в тулките
   сначала довести `ChatHostBase` до полного покрытия цикла, затем объявить старый `IChatHost`
   legacy (deprecate, удалить в major).
2. **Тосты** — при переходе от слотов к методам сохранить `send-to-chat`/`close`/автоскрытие.
3. **Галерея иконок** — `ControlsGalleryControl` в RPAWriter2 связан с хост-темой и
   `SendToInputRequested`; при переносе отделить «галерею иконок» от «галереи сообщений/палитры».
4. **Чекпоинты** — `CheckpointController` не должен менять сигнатуры `CheckpointService`;
   только добавляет слой владения жизненным циклом.
5. **`AgentThemeManager` статический** — `IAgentThemeService` вводить без потери режимов
   `Manual`/`Auto`.
6. **PublicApiAnalyzers** — baseline делать по текущему состоянию, иначе шум на тысячи членов.
