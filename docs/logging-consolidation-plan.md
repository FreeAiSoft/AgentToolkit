# План консолидации логирования (одна папка логов + встроенный логгер)

## Цель

Сейчас у тулкита три независимых потока логирования, и пользователя сбивают с толку
три настройки в расширении (`LogFilePath`, `ChatLogFilePath`, `ChatLogDirectory`).
Нужно:

1. Все три потока логирования писал сам тулкит встроенным файловым логгером — так же,
   как сейчас `ChatTranscriptLogger` напрямую пишет транскрипт через `File.AppendAllText`.
2. Одна настройка пути к папке логов — `LogDirectory`. По умолчанию берём папку в
   «Документах» текущего пользователя.

## Текущее состояние (до изменений)

| Поток | Кто инициирует | Механизм записи в файл | Кто реально пишет файл |
|---|---|---|---|
| Диагностика ядра | `IAgentLogger.Info/Warn/Error` | реализация хоста (NLog `File target`) | NLog |
| Транскрипт чата | события провайдера | `File.AppendAllText` в `ChatTranscriptLogger` | Agent.Core |
| Логи WPF-контролов | `System.Diagnostics.Trace` | `NLogTraceListener` → NLog `File target` | NLog |

По умолчанию (логгер не внедрён) ядро использует `null` и никуда не пишет,
а WPF-контролы пишут в `Trace` (окно Output, но не в файл).

## Целевое поведение

- **Все три потока** — диагностика ядра, транскрипт чата, логи WPF-контролов — пишет
  **сам тулкит** напрямую в файлы, без обязательного NLog/`Trace` от хоста.
- **Одна настройка** `LogDirectory` — папка логов.
- **Дефолт папки:** `%Documents%\<ИмяХоста>\AgentToolkit\logs`, где `<ИмяХоста>`
  определяется из entry-assembly, fallback `AgentToolkit`; хост может явно задать имя
  через новый параметр.

Внутри папки два вида файлов:

- `agent.log` — текстовая диагностика (ядро + WPF-контролы);
- `chat-<id>.log` / `chat.log` — JSON-lines транскрипт (как сейчас).

---

## Новые файлы

### 1. `Agent.Core/Services/FileAgentLogger.cs`

- Реализация `IAgentLogger`.
- Пишет строки `<timestamp>|<level>|<message>[<exception>]` в `agent.log`.
- `lock` + `File.AppendAllText`, **никогда не бросает** в вызывающий код.
- Свойства `Directory` (изменяемое) и `FilePath`.
- Простая ротация по размеру (максимум N архивов) — как опция; минимум — один файл.

### 2. `Agent.Core/Services/AgentLogPaths.cs`

- `DefaultDirectory => Documents\<HostName>\AgentToolkit\logs`.
- `ResolveDirectory(configured)` — пустая строка → `DefaultDirectory`.
- `DiagnosticsFileName = "agent.log"`, `ResolveDiagnosticsFile(dir)`.
- `HostName` + `InitializeHostName(string)` (идемпотентно, по образцу
  `AppDataPaths.InitializeScope`).

---

## Изменяемые файлы

### Agent.Core

3. **`Services/ChatLogPaths.cs`**
   - `DefaultDirectory` начинает делегировать в `AgentLogPaths.DefaultDirectory`
     (транскрипт кладётся в ту же папку). Публичное API сохраняем.

4. **`Services/SettingsStore.cs`** (`SettingsData`)
   - Добавить `LogDirectory`.
   - `ChatLogDirectory` / `LogFilePath` / `ChatLogFilePath` остаются только как поля
     чтения старых JSON (миграция), в новые сохранения не пишутся.

5. **`Services/WorkspaceLogSettings.cs`**
   - Заменить `LogFilePath` + `ChatLogFilePath` на одно `LogDirectory`.

6. **`Stores/JsonWorkspaceLogSettingsStore.cs`**
   - При чтении мигрировать старые поля (`LogFilePath` / `ChatLogFilePath` → каталог →
     `LogDirectory`).

7. **`Contracts/StorageContracts.cs`**
   - Актуализировать комментарий `IWorkspaceLogSettingsStore`.

8. **`PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt`**
   - Новые символы: `FileAgentLogger`, `AgentLogPaths`, `SettingsData.LogDirectory`,
     `WorkspaceLogSettings.LogDirectory`.

### Agent.Models

9. **`SettingsModel.cs`**
   - Новое свойство **`LogDirectory`** (единственная наблюдаемая настройка).
   - `ChatLogDirectory` → `[Obsolete]`-алиас на `LogDirectory`.
   - `LogFilePath` / `ChatLogFilePath` → `[Obsolete]`-алиасы (не сохраняются).
   - Миграция в `Apply()`:
     `LogDirectory = FirstNonEmpty(ChatLogDirectory, каталог из ChatLogFilePath или LogFilePath)`.
   - `ToSettingsData()` / `SaveSettingsCommand()` — писать только `LogDirectory`;
     workspace-scope — `WorkspaceLogSettings.LogDirectory`.
   - Команды: `BrowseLogFolderCommand` (новая), `OpenLogFolderCommand` (новая);
     старые → `[Obsolete]`-обёртки.
   - `OpenLogCommand` — открывает диагностический `agent.log`.
   - `OpenChatLogCommand` — открывает транскрипт беседы, иначе папку `LogDirectory`
     (fallback на `ChatLogFilePath` удалить).

10. **`SettingsRuntimeProvider.cs`**
    - `new ChatTranscriptLogger(data.LogDirectory, logger)`.
    - `_chatLogger.Directory = data.LogDirectory`.

11. **`ToolkitChatConfiguration.cs`**
    - Убрать `ChatLogFilePathResolver`.
    - Добавить опциональный `HostName`.

12. **`ToolkitHostFactory.cs`**
    - Дефолтный логгер: если `config.Logger == null` → создать
      `FileAgentLogger(AgentLogPaths.DefaultDirectory)`.
    - Установить `HostName` из `config.HostName` до резолва дефолта.
    - После `settings.Run()` перенаправить `fileLogger.Directory = settings.LogDirectory`.
    - Тот же логгер пробрасывается в `SettingsModel`, `ChatModel`, хранилища,
      `SettingsRuntimeProvider`, `NativeToolHostDependencies`.

13. **`PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt`**.

### Agent.Toolkit.Wpf

14. **`Diagnostics/WpfLog.cs`**
    - Вместо `Trace` писать через `IAgentLogger`.
    - Добавить `WpfLog.SetLogger(IAgentLogger)` (internal).
    - `ChatDebug` смаппить в `Info`.

15. **`Controls/AgentChatControl.xaml.cs`**
    - Убрать `ChatLogFilePathResolver`.
    - `ResolveConversationChatLogFile` использовать `settings?.LogDirectory`.
    - После `EnsureInitialized` вызвать `WpfLog.SetLogger(результирующий логгер)`.

16. **`Controls/ChatControl.xaml.cs`**
    - Убедиться, что `WpfLog`-вызовы идут через установленный sink (точечные правки).

17. **`Controls/SettingsControl.xaml`**
    - Одна строка **«Log folder»**: `LogDirectoryBox` + `Browse…` + `Open folder`.
    - Удалить `LogFilePathBox` и `ChatLogFilePathBox`.

18. **`PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt`**.

### Тесты (TDD — сначала red)

19. Новые:
    - **`Agent.Tests/FileAgentLoggerTests.cs`** — пишет файл, формат строки, не бросает
      при ошибке, перенаправление `Directory`.
    - **`Agent.Tests/AgentLogPathsTests.cs`** — дефолт в `Documents\<HostName>\AgentToolkit\logs`,
      `ResolveDirectory` при пустом значении, `ResolveDiagnosticsFile`.
    - **Миграция** legacy-значений в `LogDirectory`; `SettingsData` / `WorkspaceLogSettings`
      больше не сохраняют `ChatLogFilePath` / `LogFilePath`.

20. Обновить:
    - `SettingsModelChatLogDirectoryTests` → `LogDirectory`.
    - `SettingsModelChatLogOpenTests` — убрать fallback на `ChatLogFilePath`.
    - `SettingsRuntimeProviderTests` (`ChatLogDirectory` → `LogDirectory`).
    - `ToolkitHostFactoryLogSeamsTests`.
    - guard-тесты: `LogSeamsGuardTests`, `AgentChatControlGuardTests`,
      `SettingsChatLogFolderBindingGuardTests`, `SettingsChatLogOpenFolderGuardTests`.

### Документация

21. `agents.md`, `README.md`, `docs/host-integration-api.md`, `AgentToolkit.Wpf/README.md`
    — описать одну настройку «Log folder» / `LogDirectory`, дефолт в Документах,
    встроенный файл-логгер.

### Демо-хосты (рекомендуется для сквозной проверки)

22. `Agent.ChatHost/MainWindow.xaml.cs`, `Agent.ChatHost.Extended/MainWindow.xaml.cs`
    — не внедрять `NLogAgentLogger` (чтобы показать встроенный логгер по умолчанию).
    `NLog.config` / `NLogAgentLogger` оставить как пример для продвинутых хостов.

---

## Важные допущения

- **Обратная совместимость:** legacy-члены помечаем `[Obsolete]`, а не удаляем сразу,
  чтобы не ломать потребителей пакета; реальное удаление — следующим релизом.
- **Дефолт включается автоматически** (встроенный файл-логгер), но хост может
  переопределить через `config.Logger` (например, собственную no-op реализацию для
  headless/тестов или свой NLog).
- **В unit-тестах** везде, где не нужна реальная запись, используем заглушку `IAgentLogger`
  или временные каталоги.

---

## Порядок работ

1. Красные тесты (новые + обновлённые guard/binding/миграция).
2. `Agent.Core` — `AgentLogPaths`, `FileAgentLogger`, `SettingsData.LogDirectory`,
   `WorkspaceLogSettings`, `ChatLogPaths` дефолт.
3. `Agent.Models` — `SettingsModel.LogDirectory` + команды + миграция,
   `SettingsRuntimeProvider`, `ToolkitChatConfiguration`, `ToolkitHostFactory`.
4. `Agent.Toolkit.Wpf` — `WpfLog` → `IAgentLogger`, `AgentChatControl`,
   `SettingsControl.xaml`.
5. PublicAPI + документация.
6. `dotnet test Agent.Tests/Agent.Tests.csproj` — всё зелёное.
