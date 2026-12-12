# План: кастомизируемый рендеринг Markdown (Legacy + FlowDocument)

Цель: сохранить текущий рендерер (`StackPanel` + `TextBlock`) и добавить новый селектируемый
(`FlowDocument`), чтобы текст в финальных ответах можно было выделять мышью «как в браузере»
(от точки до точки) и копировать через `Ctrl+C` / контекстное меню.

## Принцип

- `MarkdownRenderer` остаётся публичным фасадом (обратная совместимость, `PublicAPI`).
- Две реализации за интерфейсом `IMarkdownRenderer`: `Legacy` и `FlowDocument`.
- Переключение через `MarkdownRenderer.RenderMode` (enum `MarkdownRenderMode`).
- Режим персистится в `UiStateData` и пробрасывается через `ChatModel` / `ChatControl`.

## Шаги

1. **[DONE]** enum `MarkdownRenderMode` (`Legacy`, `FlowDocument`) в `Agent.Core.Models` + регистрация в `PublicAPI.Unshipped.txt`.
2. Интерфейс `IMarkdownRenderer` — `FrameworkElement Render(string markdown)`.
3. `LegacyMarkdownRenderer` — перенос текущей логики `MarkdownRenderer` без изменений поведения.
4. `FlowDocumentMarkdownRenderer` — селектируемый `FlowDocument` (`RichTextBox` или `FlowDocumentScrollViewer`).
5. `MarkdownRenderer` → фасад: `RenderMode`, `RelativeLinkNavigator`, `Render(...)` делегирует активной стратегии.
6. **[DONE]** Персистентность: `UiStateData.MarkdownRenderMode` + `ChatModel` + применение в `ChatControl`.
7. **[DONE]** UI-переключатель режима + повторный рендер уже отрисованных карточек при смене.
8. **[DONE]** Регистрация новых public API в `*.Unshipped.txt` всех затронутых проектов.
9. **[DONE]** Тесты (STA) для `FlowDocumentMarkdownRenderer`; существующие тесты не трогаем.

## Ключевые риски

- **Высота**: новый контейнер не должен давать внутренний вертикальный скролл внутри карточки —
  документ должен расти по высоте вместе с содержимым.
- **Код-блоки**: начать с селектируемого моноширинного `Paragraph` (с переносом строк);
  альтернатива — `BlockUIContainer` с `NoWrap` + горизонтальная прокрутка.
- **Смена режима**: конвертер срабатывает только при изменении привязки, поэтому после
  переключения нужно пересоздать уже отрисованные карточки.

## Открытые вопросы

- Код-блоки: `NoWrap` + прокрутка (`BlockUIContainer`) против переноса строк.
- Контейнер: `RichTextBox` (встроенное контекстное меню «Копировать») против
  `FlowDocumentScrollViewer` (легче, но меню добавляем вручную через `CommandBinding`).
