# План правок по 6 пунктам (без изменения кода)

> Документ-план. Здесь зафиксированы пошаговые правки, файлы и проверки.
> Production-код по этому плану пока НЕ меняется.

## Легенда

- `Agent.Toolkit.Wpf` — WPF-контролы (net472).
- `Agent.Models` — UI-free модели (`ChatModel`, `SettingsModel`, `ChatAgentSession`).
- `Agent.Core` — сервисы, DTO настроек, форматтеры, рантайм агента.
- `Agent.Tests` — тестовый проект.

Перед стартом:

1. `git status` / `git diff` — зафиксировать текущее состояние рабочей копии.
2. Собрать решение (`Release`) и убедиться, что базовая ветка компилируется.
3. Прогнать существующие тесты как baseline.

---

## 2. Тултипы в тёмной теме (белые буквы на белом фоне)

### Затрагиваемые файлы
- `Agent.Toolkit.Wpf/Styles/ChatResources.xaml` — базовый словарь стилей (мержится и `AgentTheme.xaml`, и контролами сообщений/очереди).
- `Agent.Toolkit.Wpf/Styles/AgentTheme.xaml` — содержит неявный `TextBlock`-стиль с `Foreground = Theme.Text`.
- Тест: новый guard-тест в `Agent.Tests`.

### Причина
Неявного стиля `ToolTip` нет. Неявный `TextBlock`-стиль красит текст тултипа в `Theme.Text` (белый в тёмной теме), а фон тултипа остаётся системным (светлым) → белое на белом.

### Шаги

1. Добавить в `ChatResources.xaml` неявный стиль:

   ```xml
   <Style TargetType="ToolTip">
       <Setter Property="Background" Value="{DynamicResource Theme.Control}"/>
       <Setter Property="Foreground" Value="{DynamicResource Theme.Text}"/>
       <Setter Property="BorderBrush" Value="{DynamicResource Theme.Border}"/>
       <Setter Property="BorderThickness" Value="1"/>
       <Setter Property="Padding" Value="6,4"/>
       <!-- при необходимости задать Template с ContentPresenter -->
   </Style>
   ```

2. Убедиться, что стиль попадает во все контролы:
   - `AgentTheme.xaml` уже мержит `ChatResources.xaml`;
   - контролы сообщений и `MessageQueueControl` мержат `ChatResources.xaml` напрямую.

3. Проверить `NotificationBanner.xaml` — он определяет собственные стили локально и может не подхватывать общий словарь. При необходимости добавить локальный `ToolTip`-стиль или мерж общего словаря.

4. **Тест (обязателен по ТЗ).** Добавить guard-тест, который читает `ChatResources.xaml` (и/или `AgentTheme.xaml`) и проверяет:
   - наличие `Style TargetType="ToolTip"`;
   - использование `Theme.Control` (или `Theme.Panel`) для фона;
   - использование `Theme.Text` для текста.

5. Ручная проверка в обеих темах: навести курсор на верхний блок кнопок чата, вкладки настроек, чекбоксы, элементы истории, иконки в сообщениях.

---

## 3. Контролы сообщений и контрол чата в редактируемом виде в design-time

### Затрагиваемые файлы
- `Agent.Toolkit.Wpf/Controls/Chat/*.xaml` (все message-контролы).
- `Agent.Toolkit.Wpf/Controls/ChatControl.xaml`.
- `Agent.Toolkit.Wpf/Controls/SettingsControl.xaml`.
- `Agent.Toolkit.Wpf/Controls/AgentChatControl.xaml`.
- Новый design-time класс/фабрика (например, `Agent.Toolkit.Wpf/Design/DesignTimeChatData.cs`).

### Шаги

1. В каждый XAML добавить:
   - `xmlns:d="http://schemas.microsoft.com/expression/blend/2008"`
   - `xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"`
   - `mc:Ignorable="d"`
   - `d:DesignHeight` / `d:DesignWidth`.

2. Создать design-time сэмплы `ChatMessage`:
   - `UserMessageControl` → сообщение `Kind = User`, заполненный `Text`;
   - `AgentTextMessageControl` → `Kind = AgentText`, `Text`, `Reasoning`;
   - `ToolCallMessageControl` → `Kind = ToolCall`, `Payload = ToolCallPayload` с `ToolName`/`Result`;
   - аналогично для остальных message-контролов (question, approval, checkpoint и т.д.).

3. В message-контролах задать дизайн-контекст, например:
   ```xml
   d:DataContext="{d:DesignInstance Type=corem:ChatMessage, IsDesignTimeCreatable=True}"
   ```
   Либо использовать статические сэмплы из design-time класса, если нужны заполненные значения.

4. Для `ChatControl`:
   - задать `d:DataContext` с design-time `ChatModel` (in-memory store, наполненный сэмплами);
   - убедиться, что тулбар, список сообщений, поле ввода и сплиттер видны в дизайнере.

5. Для `SettingsControl`:
   - задать `d:DataContext` с design-time `SettingsViewModel` / `SettingsModel` (in-memory store).

6. Проверка:
   - открыть каждый XAML в Visual Studio XAML Designer и убедиться, что контролы рендерятся и их можно визуально редактировать;
   - убедиться, что design-time-классы не влияют на runtime (только в `Design/`, используются только через `d:`).

---

## 4. Сплиттер контрола чата — уменьшить на 1 пиксель

### Затрагиваемый файл
- `Agent.Toolkit.Wpf/Controls/ChatControl.xaml` (около строки 212).

### Шаги

1. Найти `GridSplitter x:Name="ChatSplitter"` с `Height="4"`.
2. Изменить на `Height="3"`.
3. Визуально проверить, что сплиттер по-прежнему захватывается мышью (3 px достаточно, `Background` задан стилем `GridSplitter` в `AgentTheme.xaml`).
4. Сборка + ручной smoke.

---

## 5. Звуковой сигнал по окончании хода + настройка в Settings

### Затрагиваемые файлы
- `Agent.Core/Services/SettingsStore.cs` — DTO `SettingsData`.
- `Agent.Models/SettingsModel.cs` — модель настроек.
- `Agent.Models/ChatModel.cs` — событие завершения хода.
- `Agent.Models/ChatAgentSession.cs` — успешное завершение хода.
- `Agent.Toolkit.Wpf/Controls/ChatControl.xaml.cs` — подписка и проигрывание звука.
- `Agent.Toolkit.Wpf/Controls/SettingsControl.xaml` — чекбокс в секции Sound.
- Тесты.

### Шаги

1. В `SettingsData` (Agent.Core/Services/SettingsStore.cs) добавить:
   ```csharp
   public bool PlayCompletionSound { get; set; } = true;
   ```

2. В `SettingsModel`:
   - поле `_playCompletionSound = true` рядом с другими bool-полями;
   - в `ToSettingsData()` → `PlayCompletionSound = _playCompletionSound;`
   - в `Apply(SettingsData)` → `PlayCompletionSound = data.PlayCompletionSound;`
   - публичное свойство `PlayCompletionSound` через `SetProperty`.

3. В `ChatModel` добавить событие и метод уведомления:
   ```csharp
   public event EventHandler TurnCompleted;
   public void NotifyTurnCompleted() => TurnCompleted?.Invoke(this, EventArgs.Empty);
   ```

4. В `ChatAgentSession.RunStreamedAsync`:
   - на **успешном** пути (блок `if (version == _runVersion)` после `_model.StopStatus()`) вызвать `_model.NotifyTurnCompleted()`;
   - **не** вызывать в ветках `OperationCanceledException` и `Exception` (отмена/ошибка не должны давать сигнал).

5. В `ChatControl`:
   - в `OnDataContextChanged` подписаться на `model.TurnCompleted += OnTurnCompleted` (и отписаться от старого `ChatModel`);
   - обработчик `OnTurnCompleted`:
     - проверить `SettingsModel?.PlayCompletionSound == true`;
     - если событие пришло с фонового потока — маршалировать через `Dispatcher.BeginInvoke`;
     - проиграть `System.Media.SystemSounds.Exclamation.Play()` (или `Asterisk`), обернуть в `try/catch`.

6. В `SettingsControl.xaml` в секции Sound добавить строку-чекбокс:
   - новый `RowDefinition Height="Auto"`;
   - `CheckBox IsChecked="{Binding Settings.PlayCompletionSound, Mode=TwoWay}"`;
   - `Content="Play sound when a turn completes"`, `ToolTip="..."`.

7. **Тесты:**
   - `SettingsModel` load/save/roundtrip для `PlayCompletionSound` (default `true`, `false` сохраняется);
   - `ChatAgentSessionTests`: после успешного хода событие `TurnCompleted` поднимается; после отмены/ошибки — нет;
   - guard-тест, что `SettingsControl.xaml` содержит `PlayCompletionSound`.

---

## 6. Перенос «Ask before each tool» на вкладку настроек

### Затрагиваемые файлы
- `Agent.Toolkit.Wpf/Controls/ChatControl.xaml` — удалить чекбокс из PermissionsOverlay (около строк 384–388).
- `Agent.Toolkit.Wpf/Controls/ChatControl.xaml.cs` — убрать ссылки на `AskBeforeEachToolCheckBox` в `OnPermissionsClick` и `OnPermissionChanged`.
- `Agent.Toolkit.Wpf/Controls/SettingsControl.xaml` — добавить чекбокс в секцию General.
- Тесты.

### Шаги

1. Удалить из `ChatControl.xaml` блок:
   ```xml
   <CheckBox x:Name="AskBeforeEachToolCheckBox" Content="Ask before each tool" .../>
   ```

2. В `ChatControl.xaml.cs`:
   - в `OnPermissionsClick` убрать строку `AskBeforeEachToolCheckBox.IsChecked = ...`;
   - в `OnPermissionChanged` убрать присваивания `SettingsModel.AskBeforeEachTool` и `Settings.AskBeforeEachTool`.

3. В `SettingsControl.xaml` в секции General (свободная строка 15) добавить:
   ```xml
   <CheckBox Grid.Row="15" Grid.Column="0" Grid.ColumnSpan="2"
             IsChecked="{Binding Settings.AskBeforeEachTool, Mode=TwoWay}"
             Content="Ask before each tool"
             Margin="0,8,0,4"
             Foreground="{DynamicResource Theme.Text}"
             ToolTip="Ask for approval before the agent executes each tool call"/>
   ```

4. Решить поведение применения:
   - в текущем PermissionsOverlay изменение применялось сразу и вызывало `Host.RebuildAgentTools()`;
   - после переноса настройка будет применяться через штатный `Save settings` (`SaveSettingsCommand`), а `AgentChatControl.OnSettingsSaved` уже вызывает `RebuildRuntime()`;
   - при необходимости немедленного применения — подписаться в `SettingsControl` на `PropertyChanged` `AskBeforeEachTool` и вызывать соответствующий host-хук (согласовать).

5. **Связанный риск:** сейчас `SettingsRuntimeProvider.CreateRunner()` передаёт `approvalGate: null`, то есть `AskBeforeEachTool` нигде не читается рантаймом. Проверить и при необходимости доработать: если настройка должна реально запрашивать подтверждение, в `CreateRunner` нужно строить `ToolApprovalGate` из `data.AskBeforeEachTool`. Это отдельная задача — зафиксировать в плане, но не раздувать текущий пункт без подтверждения.

6. **Тесты:**
   - guard-тест: `AskBeforeEachToolCheckBox` отсутствует в `ChatControl.xaml` и присутствует в `SettingsControl.xaml` с привязкой к `Settings.AskBeforeEachTool`;
   - обновить существующие guard-тесты, если они ссылаются на чекбокс в PermissionsOverlay.

7. Ручной smoke: Settings → General → изменить чекбокс → Save → проверить поведение агента перед выполнением инструментов.

---

## 7. Финальная проверка (общая)

1. `build` (Release) — без ошибок.
2. `read_errors` — пусто.
3. Прогнать тесты (`dotnet test` / Test Explorer).
4. Ручной smoke в `Agent.ChatHost` и `Agent.ChatHost.Extended`:
   - копирование всего чата работает и показывает toast;
   - тултипы читаемы в тёмной и светлой темах;
   - XAML-дизайнер показывает контролы;
   - сплиттер 3 px;
   - звук в конце успешного хода + выключение через Settings;
   - «Ask before each tool» доступен на вкладке Settings и отсутствует в PermissionsOverlay.
5. При необходимости обновить `README.md` / `AgentToolkit.Wpf/README.md` / `agents.md`, если они описывают расположение настройки.

---

## Открытые вопросы для уточнения

1. Какой именно звук использовать: `SystemSounds.Exclamation`, `Asterisk`, `Beep` или кастомный `.wav`?
2. «Ask before each tool» должен применяться сразу после изменения чекбокса или только после «Save settings»?
3. Для копирования чата нужен toast-фидбек или достаточно, чтобы копирование просто работало?
4. «Ask before each tool» сейчас не подключён к рантайму (`approvalGate: null`) — чинить в рамках переноса или отдельной задачей?
