# План исправления: агент отдаёт 2 финальных ответа

> Документ-план. Код НЕ меняется, только фиксируем причину, файлы, шаги правок и проверки.

## Что наблюдаем

После завершения хода в чате появляются два «ответных» блока вместо одного. Воспроизводится
на стенде с реальным провайдером, когда агент заканчивает работу инструментом
`submit_and_exit` (либо одновременно пишет текстовый ответ и вызывает `submit_and_exit`).

## Корневая причина (два канала одного финального ответа без дедупликации)

Финал сейчас собирается из **двух независимых источников**, и ни один слой не отвечает за то,
чтобы итоговый ответ был показан ровно один раз:

1. **Стриминговые сегменты** (`ChatAgentSession.ApplySegment`) — создают карточку
   `ResultAnswerPlan` / `ResultAnswerAct` / `AgentText` на каждый контент-сегмент
   (`ContentBegin/ContentDelta/ContentEnd`).
2. **`AgentRunResult.FinalText`** — авторитетный финальный текст, который возвращает
   `AgentRunner`. Для обычного JSON-финала он дублирует стриминговый контент, а для
   `submit_and_exit` равен результату инструмента.

Конкретные проблемные точки:

### A. `submit_and_exit` показывается как обычный тул-колл, а его результат — как `FinalText`

- `Agent.Core/AgentTools/NativeToolCatalog.cs` (~строка 90) регистрирует
  `submit_and_exit` с `completesRun: true`.
- `Agent.Core/AgentTools/AgentRunner.cs` при выполнении такого инструмента делает
  `return tool.CompletesRun ? resultText : null;` (см. `ExecuteNativeToolCallAsync` ~761
  и `ExecuteJsonToolCallAsync` ~862), т.е. возвращает `AgentRunResult.FinalText = summary`.
- Параллельно `AgentRunner` поднимает `ToolExecutionBus.Started/Executed`, а
  `Agent.Core/Services/ToolCallProgressTracker.cs` создаёт/обновляет карточку `ToolCall`
  для `submit_and_exit` (он пропускает только `spawn_agent` и `ask_question`, см.
  `IsHandledElsewhere` ~105).
- `Agent.Models/ChatAgentSession.cs` в `RunStreamedAsync` **игнорирует** возвращаемый
  `AgentRunResult` (строка `await invoker(...)` ~268), поэтому сам фреймворк `FinalText`
  не рисует. Итог зависит от хоста:
  - в автономном хосте финал виден только как карточка инструмента;
  - в RPA/VS-хосте, который дополнительно рендерит `FinalText`, тот же summary
    появляется второй раз.

Вывод: один и тот же финальный ответ имеет два канала (карточка инструмента + `FinalText`),
без единой точки «показать ровно один раз».

### B. Модель пишет текстовый ответ и в том же ходе зовёт `submit_and_exit`

В native-режиме модель может вернуть одновременно `content` (текстовый блок) и
`tool_calls` (среди них `submit_and_exit`). Тогда:

- текстовый блок становится карточкой `ResultAnswer*` через `ApplySegment`;
- `submit_and_exit` становится карточкой `ToolCall` через `ToolCallProgressTracker`.

Итого два «ответных» блока подряд.

### C. Низковероятные, но возможные усилители (проверить в логах)

- Anthropic-провайдер создаёт новый контент-сегмент на каждый `text`-блок. Если модель
  дробит финальный ответ на несколько `text`-блоков, каждый даст отдельную карточку
  (`Agent.Core/Services/AnthropicProvider.cs`, `content_block_start` → `ContentBegin`).
- Max-tokens recovery: при `finish_reason = length` обрезанный JSON финала парсится как
  final, его карточка остаётся, затем раннер делает nudge и модель выдаёт второй финал
  (`AgentRunner.IsTruncatedWithoutToolCall` / `CallWithRecoveryAsync`).

## Что должно получиться

Один терминальный ответ = одна карточка `ResultAnswerPlan` / `ResultAnswerAct`:

- обычный JSON-финал — одна карточка с `text`;
- финал через `submit_and_exit` — одна карточка с `summary`, **без** дублирующей карточки
  `ToolCall` для самого `submit_and_exit`;
- если модель и написала текст, и вызвала `submit_and_exit` — показываем один финал
  (приоритет `FinalText`/`submit_and_exit`, текстовый преамбул либо скрываем, либо не дублируем).

## План правок

> Порядок строго TDD: сначала Шаг 0 (падающий тест с эмуляцией стриминга, red),
> только потом Шаги 1–5 (минимальная реализация до green), затем рефакторинг и
> полный прогон. Production-код не правим, пока тест реально не упадёт и не
> воспроизведёт баг «два финальных ответа».

### Шаг 0. Сначала написать падающий тест с эмуляцией стриминга

Файл: `Agent.Tests/ChatAgentSessionTests.cs`.

Никаких правок production-кода до этого шага. Тест обязан упасть (red) и
продемонстрировать «два финальных ответа» на эмуляции стриминга.

Использовать существующего `FakeStreamingAiProvider` и `CreateSession(...)`, чтобы
не поднимать реальный HTTP-провайдер:

1. Сценарий `submit_and_exit`-финала:
   - зарегистрировать инструмент `submit_and_exit` с `completesRun: true` (как в
     `AgentToolsTests.RunAsync_CompletesRunTool_ReturnsItsResultAsFinal`);
   - провайдер на первом вызове отдаёт `ChatResponse` с tool-call `submit_and_exit`
     и при этом **эмулирует стриминг** через `progress.Report(...)`:
     `ContentBegin` → `ContentDelta` (JSON tool-call) → `ContentEnd`;
   - runner в native-режиме (или JsonChat) выполняет `submit_and_exit` и возвращает
     `FinalText = summary`.
   - **Ожидание (текущее, падающее):** в `model.Messages` ровно один `ResultAnswer*`
     с `summary` и нет `ToolCall`-карточки `submit_and_exit`.
   - **Факт до фикса:** присутствует `ToolCall`-карточка (и/или второй ответ) — тест
     падает и фиксирует баг.

2. Сценарий `content + submit_and_exit` (native):
   - провайдер в одном ходе эмулирует стриминг текстового `content` и параллельно
     возвращает native tool-call `submit_and_exit`;
   - **Ожидание:** одна финальная карточка, а не «текст + карточка инструмента».

3. Регрессионный сценарий обычного JSON-финала:
   - `ContentBegin/Delta/End` с `{"action":"final","text":"..."}` → ровно одна
     карточка `ResultAnswer*` (уже сейчас зелёный; держит инвариант).

4. В каждом тесте проверять именно «ровно одна карточка»: считать сообщения вида
   `ResultAnswerPlan`/`ResultAnswerAct`, а не просто `Contains` текст.

Только после того, как тест воспроизвёл дубль (падает по нужной причине), переходить
к шагам реализации. Каждый последующий шаг считается готовым, когда соответствующий
тест переходит в green.

### Шаг 1. Сделать `ChatAgentSession` единственным владельцем финальной карточки

Файл: `Agent.Models/ChatAgentSession.cs`, метод `RunStreamedAsync`.

1. Сохранить результат: `var result = await invoker(...)`.
2. После `TurnEnd`-отчёта решить, нужна ли отдельная финальная карточка:
   - если `result.FinalText` непустой И в текущем ходе не было показано ни одного
     контент-сегмента (счётчик/флаг из `ApplySegment`), добавить одну карточку
     `KindForMode(mode)` с `Text = result.FinalText`, `IsPartial = false`;
   - если контент-сегмент уже был показан, **не** добавлять второй (избегаем дубля).
3. Логировать: `[stream] finalText len=... contentSegments=...` для диагностики.

### Шаг 2. Не рисовать `submit_and_exit` как обычный тул-колл

Файл: `Agent.Core/Services/ToolCallProgressTracker.cs` (или runner).

Вариант A (минимальный): в `IsHandledElsewhere` добавить `submit_and_exit`, чтобы
`ToolCallProgressTracker` не создавал `ToolCall`-карточку. Финальный summary тогда
отрисует `ChatAgentSession` из шага 1.

Вариант B (более общий): ввести в `IAgentTool`/событие признак «терминальный инструмент»
и фильтровать по `CompletesRun`, а не по имени `submit_and_exit`.

### Шаг 3. Передать признак «финал уже показан» между слоями

Файлы: `Agent.Core/AgentTools/AgentRunner.cs`, `Agent.Models/ChatAgentSession.cs`.

1. Добавить в `AgentRunResult` поле `bool FinalRenderedByStream` (или аналогичное).
2. В `RunLoopAsync` при `action.IsFinal` / `return Result(...)` выставлять его, если
   `CallModelAsync`/стриминг уже отчитал контент-сегмент.
3. Использовать его в шаге 1, чтобы не добавлять вторую карточку.

### Шаг 4. Дедупликация текстового преамбула + `submit_and_exit`

Файл: `Agent.Core/AgentTools/AgentRunner.cs`, native-ветка `RunLoopAsync`.

- Если native-ответ содержит и `content`, и tool_calls, и среди них есть `CompletesRun`-инструмент —
  считать финалом результат этого инструмента, а `content` не превращать в отдельный
  финальный ответ (не добавлять его в видимую ленту / пометить как преамбул).
- Решение согласовать с шагом 1, чтобы суммарно осталась одна карточка.

### Шаг 5. Проверить дробители (Anthropic / max-tokens)

1. `Agent.Core/Services/AnthropicProvider.cs`: убедиться, что несколько `text`-блоков
   не порождают несколько карточек финала (либо склеивать, либо помечать только последний
   как финал).
2. `AgentRunner.CallWithRecoveryAsync` + `IsTruncatedWithoutToolCall`: при обрезанном
   финале скрывать/не показывать первую (обрезанную) карточку, чтобы после nudge не было
   «обрывок + полный финал».

## Тесты (TDD, сначала падающие)

> Первым делом выполняется Шаг 0 — падающий тест с эмуляцией стриминга. Ниже — тот же
> набор в виде реестра проверок; все production-правки идут только после red-состояния.

1. `Agent.Tests/ChatAgentSessionTests.cs`:
   - `submit_and_exit`-финал → в `model.Messages` ровно один `ResultAnswer*` с summary,
     и **нет** `ToolCall`-карточки для `submit_and_exit`.
   - обычный JSON-финал → по-прежнему одна карточка (регрессия).
   - native-ход с `content` + `submit_and_exit` → одна финальная карточка.
2. `Agent.Tests/ToolCallProgressTrackerTests.cs`:
   - `submit_and_exit` не создаёт `ToolCall`-карточку (или создаёт с признаком «final»).
3. `Agent.Tests/ToolCallingTests.cs` / `AgentToolsTests.cs`:
   - `CompletesRun`-инструмент по-прежнему останавливает цикл и возвращает `FinalText`
     (существующие тесты должны остаться зелёными).
4. Если правим Anthropic-дробление — тест на несколько `text`-блоков → одна карточка финала.

## Проверка

1. `build` (Release) — без ошибок, `read_errors` — пусто.
2. `dotnet test Agent.Tests/Agent.Tests.csproj`.
3. Ручной smoke в `Agent.ChatHost.Extended` (реальный провайдер):
   - попросить простой ответ → 1 карточка финала;
   - довести агента до `submit_and_exit` → 1 карточка финала, нет карточки инструмента
     `submit_and_exit`;
   - native-режим, задача с тулами → в конце 1 финал.
4. Смотреть логи:
   - `<repo>\logs\agent-chat-host-extended.log` — `[stream] turnEnd messages=... kinds=...`;
   - полный транскрипт `chat-<conversationId>.log` — `kind=response` и последовательность
     `ToolExecutionBus`/`FinalText`.

## Открытые вопросы

1. Показывать ли `submit_and_exit` вообще как отдельную строку прогресса/статуса
   (без карточки финала), или полностью скрывать?
2. Приоритет при `content + submit_and_exit`: всегда `submit_and_exit.summary` как финал,
   или склеивать `content + summary`?
3. `FinalText` сейчас игнорируется `ChatAgentSession` — это осознанное решение (финал
   только из стрима) или баг, который надо закрыть шагом 1?
