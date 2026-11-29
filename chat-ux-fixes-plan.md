# План правок по 5 пунктам (без изменения кода)

> Документ-план. Здесь зафиксированы пошаговые правки, файлы и проверки.
> Production-код по этому плану пока НЕ меняется.

## Легенда

- `Agent.Toolkit.Wpf` — WPF-контролы (net472).
- `Agent.Models` — UI-free модели (`ChatModel`, `SettingsModel`, `ChatAgentSession`).
- `Agent.Core` — сервисы, DTO настроек, провайдеры, модели сообщений.
- `Agent.Tests` — тестовый проект (net8.0, NUnit).

Перед стартом:

1. `git status` / `git diff` — зафиксировать текущее состояние рабочей копии.
2. Собрать решение (`Release`) и убедиться, что базовая ветка компилируется.
3. Прогнать существующие тесты как baseline.

---

## 1. Очередь сообщений: только первая строка + шеврон разворачивания

### Затрагиваемые файлы
- `Agent.Toolkit.Wpf/Controls/MessageQueueControl.xaml` — разметка строки очереди.
- `Agent.Toolkit.Wpf/Controls/MessageQueueControl.xaml.cs` — обработка шеврона (если состояние хранится в code-behind).
- `Agent.Core/Models/PendingMessage.cs` — вычисляемые свойства `FirstLine` / `HasMoreLines`.
- `Agent.Tests` — тесты на `PendingMessage` + guard-тест на XAML.

### Текущее состояние
В `MessageQueueControl.xaml` каждый элемент очереди — это `TextBox` с
`TextWrapping="NoWrap"`, привязанный к полному `Text`. То есть текст показывается
одной строкой и просто уходит/обрезается за край; шеврона разворачивания нет.

### Шаги

1. В `PendingMessage` (Agent.Core) добавить два UI-free вычисляемых свойства:
   - `FirstLine` — первая непустая строка текста до первого `\r`/`\n`;
     для однострочного текста возвращает сам текст (trim).
   - `HasMoreLines` — `true`, если `Text` содержит `\r` или `\n`
     (то есть есть что разворачивать).
   Оба свойства должны вызывать `OnPropertyChanged` при изменении `Text`
   (рядом с уже существующим `OnPropertyChanged(nameof(Preview))`).

2. Определить, где хранить признак «развёрнуто» для каждого элемента:
   - Вариант A (быстрее, но UI-состояние в ядре): добавить `IsExpanded` в `PendingMessage`
     через `SetProperty`-подобный INPC.
   - Вариант B (рекомендуемый, чище по слоям): ввести в `MessageQueueControl` лёгкую
     обёртку `QueueItemViewModel` (оборачивает `PendingMessage`, хранит `IsExpanded`,
     пробрасывает `Text`, `FirstLine`, `HasMoreLines`, `AttachmentSummary`, `CanSteer`,
     `Delivery`, `DeliveryToolTip`), а `QueueList.ItemsSource` переключить на коллекцию
     обёрток. `PendingMessage` при этом остаётся полностью UI-free.
   В плане фиксируем Вариант B как основной, Вариант A — как допустимый fallback.

3. В `MessageQueueControl.xaml` переработать `DataTemplate` элемента:
   - **Свёрнутое состояние** (по умолчанию):
     - `TextBlock` с `Text="{Binding FirstLine}"`, `TextWrapping="NoWrap"`,
       `TextTrimming="CharacterEllipsis"`, `VerticalAlignment="Center"`;
     - видимость `FirstLineTextBlock` управляется `Visibility` по `HasMoreLines`/`IsExpanded`.
   - **Шеврон**:
     - кнопка с иконкой `MaterialIconKind.ChevronDown`/`ChevronRight` (или `Path`-глиф,
       как у `PinnedExpandGlyph` в `ChatControl.xaml`);
     - видима только когда `HasMoreLines == true`;
     - клик переключает `IsExpanded` (через обёртку или code-behind);
     - глиф поворачивается при развороте (RotateTransform или смена иконки).
   - **Развёрнутое состояние**:
     - редактируемый `TextBox` с полным `Text`, `TextWrapping="Wrap"`,
       `AcceptsReturn="True"`, при необходимости `MaxHeight` + внутренний скролл;
     - сохранить TwoWay-привязку `Text` (очередь остаётся редактируемой).

4. Сохранить существующие колонки (steer, вложения, вверх/вниз, удалить) без изменений.

5. Убедиться, что шеврон не конфликтует с `OnSteer`/`OnMoveUp`/`OnMoveDown`/`OnDelete`
   (у каждой кнопки свой `Click` и `ToolTip`).

6. **Тесты:**
   - `PendingMessageTests`: `FirstLine`/`HasMoreLines` для однострочного текста,
     многострочного, пустого, только-whitespace, текста с `\r\n`.
   - guard-тест: `MessageQueueControl.xaml` содержит привязку к `FirstLine`,
     шеврон-кнопку и разворачиваемую область; если выбран Вариант B — тест на
     `QueueItemViewModel`.

---

## 2. Выбор модели нейросети для DeepSeek в настройках API

### Затрагиваемые файлы
- `Agent.Core/Providers/AiProviderCatalog.cs` — статический список моделей DeepSeek.
- `Agent.Core/Providers/AiProviderSpec.cs` — (опционально) коллекция `Models`.
- `Agent.Core/Providers/AiModelInfo.cs` — уже есть, переиспользуется.
- `Agent.Models/SettingsModel.cs` — `AvailableModels` / `IsModelPickerVisible` + нотификации.
- `Agent.Toolkit.Wpf/Controls/SettingsControl.xaml` — замена/дополнение поля Model.
- `Agent.Toolkit.Wpf/Controls/SettingsControl.xaml.cs` — при необходимости инициализация.
- `Agent.Tests` — тесты.

### Текущее состояние
В `SettingsControl.xaml` поле **Model** — обычный `TextBox` (`ModelBox`, строка Grid.Row=3),
свободный ввод. В каталоге `AiProviderCatalog` для DeepSeek задан только
`DefaultModel = "deepseek-chat"`. Списка моделей для выбора нет
(`OllamaModelSource` существует, но в Settings UI списки моделей сейчас не подключаются).

### Шаги

1. Завести статический список моделей DeepSeek:
   - `deepseek-flash`;
   - `deepseek-v4-pro`.
   Способ: добавить в `AiProviderSpec` свойство `IReadOnlyList<AiModelInfo> Models`
   (пустое по умолчанию), заполнить для `AiProviderId.DeepSeek` в `AiProviderCatalog`.
   При желании тем же механизмом заполнить модели для других провайдеров позже.

2. В `SettingsModel` добавить:
   - `AvailableModels` — вычисляется из `AiProviderCatalog.Find(ProviderId)?.Models`;
     если пусто — `null`/пустой список.
   - `IsModelPickerVisible` — `true`, когда `AvailableModels` не пуст
     (например, только DeepSeek).
   - В setter `ProviderId` (и в `ApplyProviderDefaults`) добавить
     `OnPropertyChanged(nameof(AvailableModels))` и
     `OnPropertyChanged(nameof(IsModelPickerVisible))`, чтобы ComboBox перерисовывался
     при смене провайдера.

3. В `SettingsControl.xaml` заменить `ModelBox` (TextBox) на editable ComboBox:
   ```xml
   <ComboBox x:Name="ModelCombo"
             IsEditable="True"
             ItemsSource="{Binding Settings.AvailableModels}"
             DisplayMemberPath="Id"
             Text="{Binding Settings.Model, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}"
             ... />
   ```
   - `IsEditable="True"` сохраняет возможность вписать произвольную модель.
   - Для провайдеров без списка `ItemsSource` пуст → ComboBox ведёт себя как поле ввода.
   - Альтернатива: оставить `TextBox` для всех, а ComboBox показывать только когда
     `IsModelPickerVisible == true` (через `BoolToVis`). Рекомендуется один editable
     ComboBox — меньше дублирования.

4. Проверить, что `ApplyProviderDefaults()` при выборе DeepSeek подставляет
   модель по умолчанию (`deepseek-flash`), а выпадающий список даёт выбрать
   `deepseek-v4-pro`.

5. **Тесты:**
   - `AiProviderCatalog`: у DeepSeek есть `Models` с `deepseek-flash` и `deepseek-v4-pro`.
   - `SettingsModel`: `IsModelPickerVisible == true` для DeepSeek, `false` для OpenAI;
     `AvailableModels` возвращает список DeepSeek; смена `ProviderId` поднимает
     `PropertyChanged` для `AvailableModels`/`IsModelPickerVisible`.
   - guard-тест: `SettingsControl.xaml` содержит `ModelCombo` с привязкой к
     `Settings.Model` и `Settings.AvailableModels`.

---

## 3. Отдельный лог-файл на каждую беседу

### Затрагиваемые файлы
- `Agent.Core/Services/ChatTranscriptLogger.cs` — уже пишет per-conversation файл.
- `Agent.Core/Services/ChatLogPaths.cs` — уже считает `chat-<conversationId>.log`.
- `Agent.Models/SettingsRuntimeProvider.cs` — уже пробрасывает `ConversationId`.
- `Agent.Models/ChatAgentSession.cs` — уже вызывает `SetTranscriptConversation()`.
- `Agent.Models/SettingsModel.cs` — `OpenChatLogCommand` (нужно доработать).
- `Agent.Toolkit.Wpf/Controls/SettingsControl.xaml` — кнопка/путь лога.
- `agents.md` / `README.md` — документация путей.

### Текущее состояние (частично уже сделано)
Механизм написан:
- `ChatTranscriptLogger` пишет JSON-lines, имя файла зависит от `ConversationId`:
  `chat-<conversationId>.log`; при пустом id — общий `chat.log`.
- `SettingsRuntimeProvider` реализует `IConversationTranscriptScope` и пробрасывает
  `ConversationId` в `ChatTranscriptLogger`.
- `ChatAgentSession.RunStreamedAsync()` вызывает `SetTranscriptConversation()` перед ходом.

Почему «не видно результат»:
- кнопка **Open log** в Settings открывает `ChatLogFilePath` — это единый файл
  (`chat.log`), а не per-conversation файл;
- фактический per-conversation файл лежит в
  `%LocalAppData%\AgentChat\chatlogs\chat-<id>.log` (в VSIX — под `<version>`),
  и в UI этот путь/папка не показываются;
- нет кнопки «открыть папку логов».

### Шаги

1. **Диагностика (без правок):**
   - в логе приложения проверить `[history-new]` / `[history-ensure]` — что
     `ActiveConversationId` заполнен до вызова `SetTranscriptConversation()`;
   - проверить, что `AiProviderFactory.Create(data)` возвращает провайдера,
     реализующего `IMessageNotifier` / `IPromptNotifier` / `IChatResponseNotifier`
     (`OpenAiCompatibleProvider` и `AnthropicProvider` — да);
   - проверить фактический каталог: `%LocalAppData%\AgentChat\chatlogs\`.

2. Доработать `OpenChatLogCommand` в `SettingsModel`:
   - открывать фактический per-conversation файл, если известен активный
     `ConversationId` (передать резолвер по аналогии с `_chatLogFilePathResolver`);
   - иначе — открывать папку `ChatLogDirectory` или fallback на текущий `ChatLogFilePath`.

3. Добавить в Settings (секция с `Chat log folder` / `Chat log file`) кнопку
   **Open folder**, открывающую `ChatLogDirectory` в проводнике (или показывающую
   фактический путь текущего файла беседы read-only).

4. Обновить подсказки/документацию:
   - `agents.md` уже описывает `chat-<conversationId>.log` — проверить актуальность;
   - при необходимости добавить в `README.md`/`AgentToolkit.Wpf/README.md` заметку
     «каждая беседа — отдельный `chat-<id>.log` в папке Chat log folder».

5. **Тесты:**
   - уже есть: `ChatLogPathsTests` (`ConversationFileName`/`ResolveConversationFile`),
     `ChatTranscriptLoggerTests` (`ConversationId_WritesToSeparateFile`),
     `SettingsRuntimeProviderTests` (`ConversationId_ForwardsToChatTranscriptScope`).
   - добавить: тест/guard на то, что `OpenChatLogCommand` использует per-conversation
     резолвер (если вводим резолвер), и guard на наличие кнопки «Open folder» в
     `SettingsControl.xaml`.

---

## 4. Автопрокрутка к последнему сообщению во время хода + отключение при прокрутке вверх

### Затрагиваемые файлы
- `Agent.Toolkit.Wpf/Controls/ChatMessagesControl.xaml.cs` — подписка на изменения.
- `Agent.Toolkit.Wpf/Controls/ChatMessagesControl.xaml` — без изменений (или мелкие).
- `Agent.Tests` — guard-тесты (и, при необходимости, вынесенная тестируемая логика).

### Текущее состояние
В `ChatMessagesControl.xaml.cs` уже есть:
- `_autoScroll` и `AutoScrollThreshold = 1.0`;
- `Append()` → `ChatScroll.ScrollToEnd()` если `_autoScroll`;
- `OnChatScrollChanged` сбрасывает `_autoScroll` при ручной прокрутке вверх.

Проблема: во время хода сообщения добавляются не через `ChatMessagesControl.Append`,
а через `ChatModel.AppendMessage` → `ObservableCollection<ChatMessage>.Add`.
Контрол привязан к `model.Messages`, но **не подписан** на `CollectionChanged`
этой коллекции, поэтому автопрокрутка при добавлении/росте сообщения не срабатывает.

### Шаги

1. В `ChatMessagesControl.AttachView` подписаться на `_messages.CollectionChanged`
   (и отписаться от старой коллекции при смене `Messages`):
   - при `Add` и `_autoScroll == true` → `ChatScroll.ScrollToEnd()` через Dispatcher.

2. Покрыть рост высоты текущего стримингового сообщения:
   - в `OnChatScrollChanged` при `e.ExtentHeightChange > 0 && _autoScroll` вызывать
     `ChatScroll.ScrollToEnd()`;
   - это скроллит и при добавлении новых элементов, и при росте `Text`/`Reasoning`
     последнего сообщения.

3. Уточнить логику `_autoScroll`:
   - если `VerticalOffset >= ScrollableHeight - 1.0` → `_autoScroll = true`;
   - если пользователь прокрутил чуть вверх (не у низа) и при этом нет изменения
     extent/viewport → `_autoScroll = false`;
   - при `ExtentHeightChange > 0` **не** сбрасывать `_autoScroll` в false
     (иначе добавление контента отключит автопрокрутку, пока пользователь у низа);
     вместо этого, если `_autoScroll == true`, — доскроллить вниз.

4. Проверить, что существующий `ScrollToEnd()` (в `OnHistoryCardClick`, при открытии
   беседы) по-прежнему «перевооружает» `_autoScroll = true`.

5. **Тесты:**
   - guard-тест: `ChatMessagesControl.xaml.cs` подписывается на `CollectionChanged`
     и вызывает `ScrollToEnd` (по содержимому кода);
   - при выносе логики `_autoScroll` в отдельный класс — unit-тесты на
     `ShouldKeepAutoScroll(...)`/порог отключения.

---

## 5. Стиль всех прокруток — 10 пикселей

### Затрагиваемые файлы
- `Agent.Toolkit.Wpf/Styles/DarkScrollBars.xaml` — уже есть (10 px).
- `Agent.Toolkit.Wpf/Styles/AgentTheme.xaml` — уже мержит `DarkScrollBars.xaml`.
- `Agent.Toolkit.Wpf/Styles/ChatResources.xaml` — уже мержит `DarkScrollBars.xaml`.
- Хост-приложения (`Agent.ChatHost`, `Agent.ChatHost.Extended`) — при необходимости.
- `Agent.Tests` — guard-тест.

### Текущее состояние
`DarkScrollBars.xaml` уже задаёт:
- `SystemParameters.VerticalScrollBarWidthKey = 10`;
- `SystemParameters.HorizontalScrollBarHeightKey = 10`;
- неявный `ScrollBar`-стиль с `Width/Height = 10` и тонким thumb.

Словарь мержится и в `AgentTheme.xaml`, и в `ChatResources.xaml`, поэтому большинство
toolkit-контролов уже получают 10 px. Задача сводится к проверке охвата и закрытию
пробелов (в первую очередь — host-контролы и встроенные скроллбары ComboBox/ListBox).

### Шаги

1. Проверить охват:
   - все toolkit-контролы с `ScrollViewer`/`ListBox`/`TextBox` мержат `AgentTheme.xaml`
     или `ChatResources.xaml` (список по `search_codebase` уже покрывает основные);
   - локальные скроллбары: `ChatMessagesControl.xaml` имеет `CodeScrollBarStyle`
     (горизонтальный код-скролл, уже 10 px) — проверить, что он не «толще»;
   - `MarkdownRenderer.cs` создаёт `ScrollViewer` в коде — проверить, что он
     подхватывает неявный стиль (ресурсы дерева).

2. Хост-приложения:
   - проверить `Agent.ChatHost/App.xaml` и `Agent.ChatHost.Extended/App.xaml` — мержат ли
     они `AgentTheme.xaml`/`ChatResources.xaml`; если нет, добавить мерж
     `DarkScrollBars.xaml` (или `AgentTheme.xaml`) в ресурсы приложения, чтобы
     host-специфичные `ListBox`/`ComboBox`/`DataGrid` тоже были 10 px.

3. Проверить `ComboBox` popup и `ListBox`:
   - внутренние скроллбары используют неявный стиль, если словарь в дереве ресурсов;
   - при необходимости протестировать вручную выпадающие списки в Settings.

4. **Тест:**
   - guard-тест, читающий `DarkScrollBars.xaml`, проверяющий:
     - `SystemParameters.VerticalScrollBarWidthKey = 10`;
     - `SystemParameters.HorizontalScrollBarHeightKey = 10`;
     - неявный `ScrollBar`-стиль задаёт `Width=10` (Vertical) и `Height=10` (Horizontal).

---

## 6. Итоговая проверка (общая)

1. `build` (Release) — без ошибок.
2. `read_errors` — пусто.
3. Прогнать тесты (`dotnet test Agent.Tests/Agent.Tests.csproj` / Test Explorer).
4. Ручной smoke в `Agent.ChatHost` и `Agent.ChatHost.Extended`:
   - очередь: первая строка видна, шеврон появляется для многострочных сообщений,
     разворачивание показывает весь текст, редактирование сохраняется;
   - Settings → API → провайдер DeepSeek → выпадающий список моделей
     (`deepseek-flash` / `deepseek-v4-pro`), значение сохраняется после Save;
   - лог: начать беседу → отправить сообщение → убедиться, что в
     `%LocalAppData%\AgentChat\chatlogs\` появился `chat-<id>.log`, и кнопка
     Open log / Open folder открывает нужное место;
   - чат: во время хода список прокручивается к последнему сообщению; прокрутка чуть
     вверх останавливает автопрокрутку; возврат вниз — снова включает;
   - все скроллбары (чат, настройки, история, выпадающие списки) — 10 px.
5. При необходимости обновить `README.md` / `AgentToolkit.Wpf/README.md` / `agents.md`.

---

## Открытые вопросы для уточнения

1. **Очередь:** свёрнутое состояние — только чтение (TextBlock) или редактируемое?
   Где хранить `IsExpanded` (обёртка `QueueItemViewModel` vs свойство в `PendingMessage`)?
2. **DeepSeek:** использовать две модели — `deepseek-flash` и `deepseek-v4-pro`.
   Оставить ли свободный ввод произвольной модели?
3. **Логи:** кнопка Open log должна открывать файл активной беседы или папку с логами?
   Показывать ли фактический путь текущего `chat-<id>.log` в UI?
4. **Прокрутки:** горизонтальный код-скролл в `ChatMessagesControl` считать отдельным
   случаем или он уже удовлетворяет требованию 10 px?
