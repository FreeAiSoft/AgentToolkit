# 2. Что расширяет хост

Поверх базового `AgentChatControl` хост **`Agent.ChatHost.Extended`** добавляет свои сервисы.

## Логирование NLog

- Реализован `IAgentLogger` как `NLogAgentLogger` — логи моделей и хранилищ идут в
  NLog-пайплайн, а не в «тихий» no-op.
- `LoggingBootstrap` загружает `NLog.config`, а `LogPaths` разрешает каталог логов:
  - при запуске из репозитория — `<repo-root>\logs\agent-chat-host-extended.log`;
  - иначе — `%LocalAppData%\AgentChatHost.Extended\logs\...`.
- Логи доступны агенту в режиме Plan через `read_files` / `analyze_logs` (корень
  решения входит в read-scope).

## Персистентная история

- Вместо in-memory истории по умолчанию подключается `SqliteChatHistoryStore` —
  чаты сохраняются между запусками.

## Голосовой ввод

- Микрофон через `NaudioMicrophoneRecorder`.
- Офлайн-распознавание через `VoskSttService` (модель Vosk настраивается в Settings).
- Если модель не найдена, `MissingVoskModelStt` сообщает подсказку о настройке.
- При сохранении настроек (`SettingsSaved`) голосовые сервисы пересоздаются.

## Тема

- Хост владеет темой: `AgentThemeManager.SetMode(AgentThemeMode.Auto)` и
  `AgentThemeManager.Apply("Light")` (светлая палитра).

## Тестовый UI и диагностика

- Панель «Add messages» / «Clear» генерирует поток сообщений через реальный
  агентский цикл (`Host.SendChatAsync`) для оценки производительности рендера.
- Кнопка «Hello, I'm host» отправляет сообщение от имени хоста.
- Флаг запуска `-test-settings-scrollbar` включает диагностику полос прокрутки
  в Settings и пишет результат в лог.

## Документация для режима Help

- Хост поставляет папку `Docs` с `.md`-файлами, которые копируются рядом со сборками.
- В режиме Help эта документация автоматически подгружается в системный промпт
  через `HelpDocumentation.ReadAll()`.
