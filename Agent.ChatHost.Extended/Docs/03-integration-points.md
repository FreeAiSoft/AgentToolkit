# 3. Точки интеграции

Список швов и контрактов, которые использует `Agent.ChatHost.Extended`.

## AgentChatControl (facade)

- `AppDataDirectory` — корень app-data хоста.
- `HistoryStore` — `IChatHistoryStore` (здесь SQLite).
- `Logger` — `IAgentLogger` (здесь NLog).
- `LogFilePathResolver` — путь для кнопки «Open log».
- `Run()` / `Shutdown()` — инициализация и корректное завершение.
- `SettingsModel` — модель настроек (подписка на `SettingsSaved`, параметры голоса).
- `TrySelectTab(...)` — переключение вкладки (для диагностики scrollbar).
- `ChatPanel` — панель чата: `AttachServices(...)` и `Host`.
- `Model` — модель чата (количество сообщений в perf-тесте).

## IChatHostSession (через Chat.ChatPanel.Host)

- `SendChatAsync(message, attachment)` — отправка сообщения в агентский цикл.
- `StartNewChat()` — очистка текущего чата.

## IAgentLogger

- `NLogAgentLogger : IAgentLogger` — маршрутизация Info/Warn/Error в NLog.

## IChatHistoryStore

- `SqliteChatHistoryStore` — персистентная история чатов.

## Голос

- `IMicrophoneRecorder` — `NaudioMicrophoneRecorder`.
- `ISpeechToTextService` — `VoskSttService` или `MissingVoskModelStt`.
- Подключение: `Chat.ChatPanel.AttachServices(recorder, stt)`.

## Тема

- `AgentThemeManager` (`SetMode`, `Apply`) — глобальная тема приложения.
- `MaterialIcon.KindProperty` — инициализация парсера геометрии иконок.

## Логирование

- `LoggingBootstrap.Configure()` — загрузка конфигурации NLog.
- `LogPaths.ResolveLogDirectory()` / `ResolveLogFile()` — пути логов.
- `NLogTraceListener` — перенаправление `System.Diagnostics.Trace` в NLog.

## Документация (Help)

- Папка `Docs` рядом со сборками — источник для `HelpDocumentation.ReadAll()`.
- В csproj файлы описаны как `<Content Include="Docs\**\*" ... CopyToOutputDirectory=PreserveNewest>`.
- Режим Help получает содержимое этих `.md` в системный промпт через
  `AgentPromptBuilder` (шаблон `help-support.txt`, плейсхолдер `{docs}`).
