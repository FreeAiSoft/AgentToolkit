using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Navigation;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Agent.Core.Services;
using Agent.Toolkit.Wpf.Controls;

// Both Markdig and WPF define Block/Inline/Table/TableRow/TableCell. The Markdig aliases let us
// keep the parser model unqualified; WPF document types are used through the Wpf* aliases below.
using MdBlock = Markdig.Syntax.Block;
using MdInline = Markdig.Syntax.Inlines.Inline;
using MdContainerInline = Markdig.Syntax.Inlines.ContainerInline;
using MdLeafBlock = Markdig.Syntax.LeafBlock;
using MdParagraphBlock = Markdig.Syntax.ParagraphBlock;
using MdHeadingBlock = Markdig.Syntax.HeadingBlock;
using MdFencedCodeBlock = Markdig.Syntax.FencedCodeBlock;
using MdCodeBlock = Markdig.Syntax.CodeBlock;
using MdQuoteBlock = Markdig.Syntax.QuoteBlock;
using MdListBlock = Markdig.Syntax.ListBlock;
using MdListItemBlock = Markdig.Syntax.ListItemBlock;
using MdThematicBreakBlock = Markdig.Syntax.ThematicBreakBlock;
using MdHtmlBlock = Markdig.Syntax.HtmlBlock;
using MdLinkReferenceDefinitionGroup = Markdig.Syntax.LinkReferenceDefinitionGroup;
using MdTable = Markdig.Extensions.Tables.Table;
using MdTableRow = Markdig.Extensions.Tables.TableRow;
using MdTableCell = Markdig.Extensions.Tables.TableCell;
using MdLiteralInline = Markdig.Syntax.Inlines.LiteralInline;
using MdCodeInline = Markdig.Syntax.Inlines.CodeInline;
using MdLineBreakInline = Markdig.Syntax.Inlines.LineBreakInline;
using MdEmphasisInline = Markdig.Syntax.Inlines.EmphasisInline;
using MdLinkInline = Markdig.Syntax.Inlines.LinkInline;
using MdAutolinkInline = Markdig.Syntax.Inlines.AutolinkInline;
using MdHtmlInline = Markdig.Syntax.Inlines.HtmlInline;
using MdHtmlEntityInline = Markdig.Syntax.Inlines.HtmlEntityInline;
using MdTaskList = Markdig.Extensions.TaskLists.TaskList;

using WpfBlock = System.Windows.Documents.Block;
using WpfInline = System.Windows.Documents.Inline;
using WpfInlineCollection = System.Windows.Documents.InlineCollection;
using WpfParagraph = System.Windows.Documents.Paragraph;
using WpfRun = System.Windows.Documents.Run;
using WpfBold = System.Windows.Documents.Bold;
using WpfItalic = System.Windows.Documents.Italic;
using WpfSpan = System.Windows.Documents.Span;
using WpfHyperlink = System.Windows.Documents.Hyperlink;
using WpfLineBreak = System.Windows.Documents.LineBreak;
using WpfList = System.Windows.Documents.List;
using WpfListItem = System.Windows.Documents.ListItem;
using WpfSection = System.Windows.Documents.Section;
using WpfTable = System.Windows.Documents.Table;
using WpfTableRowGroup = System.Windows.Documents.TableRowGroup;
using WpfTableRow = System.Windows.Documents.TableRow;
using WpfTableCell = System.Windows.Documents.TableCell;
using WpfBlockUIContainer = System.Windows.Documents.BlockUIContainer;
using WpfFlowDocument = System.Windows.Documents.FlowDocument;

namespace Agent.Toolkit.Wpf.Markdown
{
    /// <summary>
    /// Selectable Markdown renderer. Produces a read-only <see cref="RichTextBox"/> backed by a
    /// <see cref="FlowDocument"/>, so final-answer text can be selected with the mouse "like in a
    /// browser" and copied with Ctrl+C or the themed context menu.
    /// </summary>
    public sealed class FlowDocumentMarkdownRenderer : IMarkdownRenderer
    {
        private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
            .UsePipeTables()
            .UseTaskLists()
            .UseAutoLinks()
            .UseEmphasisExtras()
            .UseListExtras()
            .Build();

        private static readonly HashSet<string> CSharpLanguages =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "csharp", "cs", "c#" };

        private static readonly FontFamily CodeFont = new FontFamily("Consolas");

        /// <summary>
        /// Horizontal gutter reserved to the left of a rendered list so the WPF marker (bullet or
        /// number) stays visible. WPF's <see cref="WpfList"/> draws the marker hanging to the left
        /// of the list's content edge, so a top-level list (depth 0) would otherwise have its
        /// marker clipped at the RichTextBox's left edge. Each nesting level adds one gutter.
        /// </summary>
        private const double ListMarkerGutter = 16;

        private static Brush TextBrush => Resolve("Theme.Text", "#F1F1F1");
        private static Brush MutedBrush => Resolve("Theme.TextSecondary", "#9A9A9A");
        private static Brush LinkBrush => Resolve("Theme.Link", "#569CD6");
        private static Brush CodeBackground => Resolve("Theme.CodeBackground", "#1E1E1E");
        private static Brush CodeInlineBackground => Resolve("Theme.Control", "#333337");
        private static Brush CodeInlineForeground => Resolve("Theme.CodeForeground", "#DCDCDC");
        private static Brush BorderBrush => Resolve("Theme.Border", "#3F3F46");
        private static Brush QuoteBorderBrush => Resolve("Theme.CardModeSwitchBorder", "#4A6B9A");
        private static Brush QuoteBackground => Resolve("Theme.CardModeSwitchBackground", "#1E2733");
        private static Brush TableHeaderBackground => Resolve("Theme.Control", "#333337");
        private static Brush TableEvenBackground => Resolve("Theme.TableEvenBackground", "#2A2A2E");
        private static Brush TableOddBackground => Resolve("Theme.Panel", "#252526");
        private static Brush CheckedBrush => Resolve("Theme.ModeAct", "#4CAF50");

        private static Brush KeywordBrush => Resolve("Theme.SyntaxKeyword", "#569CD6");
        private static Brush StringBrush => Resolve("Theme.SyntaxString", "#D69D85");
        private static Brush CommentBrush => Resolve("Theme.SyntaxComment", "#6A9955");
        private static Brush NumberBrush => Resolve("Theme.SyntaxNumber", "#B5CEA8");
        private static Brush PlainBrush => Resolve("Theme.CodeForeground", "#DCDCDC");

        /// <summary>Relative link navigator mirrored from <see cref="MarkdownRenderer"/>.</summary>
        internal Func<string, bool>? RelativeLinkNavigator { get; set; }

        /// <inheritdoc />
        public FrameworkElement Render(string markdown)
        {
            var flowDocument = new WpfFlowDocument
            {
                PagePadding = new Thickness(0),
                Foreground = TextBrush
            };

            var markdownDocument = Markdig.Markdown.Parse(markdown ?? string.Empty, Pipeline);
            foreach (var block in markdownDocument)
            {
                foreach (var rendered in RenderBlock(block, 0))
                    flowDocument.Blocks.Add(rendered);
            }

            return new RichTextBox
            {
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = TextBrush,
                Padding = new Thickness(0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                IsUndoEnabled = false,
                Document = flowDocument
            };
        }

        private IReadOnlyList<WpfBlock> RenderBlock(MdBlock block, int depth)
        {
            switch (block)
            {
                case MdHeadingBlock heading:
                    return new WpfBlock[] { RenderHeading(heading) };

                case MdParagraphBlock paragraph:
                    return new WpfBlock[] { CreateParagraph(paragraph.Inline) };

                case MdFencedCodeBlock fenced:
                    return new WpfBlock[] { RenderCodeBlock(fenced, fenced.Info) };

                case MdCodeBlock code:
                    return new WpfBlock[] { RenderCodeBlock(code, string.Empty) };

                case MdQuoteBlock quote:
                    return RenderQuote(quote, depth);

                case MdListBlock list:
                    return RenderList(list, depth);

                case MdThematicBreakBlock _:
                    return new WpfBlock[]
                    {
                        new WpfBlockUIContainer
                        {
                            Child = new Border
                            {
                                Height = 1,
                                Background = BorderBrush,
                                Margin = new Thickness(0, 8, 0, 8)
                            }
                        }
                    };

                case MdTable table:
                    return RenderTable(table);

                case MdHtmlBlock _:
                case MdLinkReferenceDefinitionGroup _:
                    return Array.Empty<WpfBlock>();

                case MdLeafBlock leaf when leaf.Inline != null:
                    return new WpfBlock[] { CreateParagraph(leaf.Inline) };

                default:
                    return Array.Empty<WpfBlock>();
            }
        }

        private WpfParagraph RenderHeading(MdHeadingBlock heading)
        {
            var paragraph = CreateParagraph(heading.Inline);
            paragraph.FontWeight = FontWeights.Bold;
            paragraph.Margin = new Thickness(0, heading.Level == 1 ? 8 : 10, 0, 4);
            return paragraph;
        }

        private WpfBlock RenderCodeBlock(MdCodeBlock code, string info)
        {
            string language = FirstWord(info);
            string text = MarkdownCodeBlockText.GetText(code);
            text = text.TrimEnd('\r', '\n');

            if (string.Equals(language, "mermaid", StringComparison.OrdinalIgnoreCase))
            {
                var container = new WpfBlockUIContainer { Child = new MermaidDiagramControl(text) };
                return container;
            }

            IReadOnlyList<CodeToken> tokens = IsCSharp(language)
                ? CSharpHighlighter.Highlight(text)
                : new[] { new CodeToken(CodeTokenKind.Plain, text) };

            var paragraph = new WpfParagraph
            {
                FontFamily = CodeFont,
                Background = CodeBackground,
                Foreground = CodeInlineForeground,
                Margin = new Thickness(0, 4, 0, 4),
                Padding = new Thickness(8, 6, 8, 6)
            };

            foreach (var token in tokens)
                AppendToken(paragraph, token);

            return paragraph;
        }

        private IReadOnlyList<WpfBlock> RenderQuote(MdQuoteBlock quote, int depth)
        {
            var section = new WpfSection
            {
                BorderBrush = QuoteBorderBrush,
                BorderThickness = new Thickness(3, 0, 0, 0),
                Background = QuoteBackground,
                Padding = new Thickness(8, 4, 4, 4),
                Margin = new Thickness(depth * 12, 4, 0, 4)
            };

            foreach (var child in quote)
            {
                foreach (var rendered in RenderBlock(child, depth + 1))
                    section.Blocks.Add(rendered);
            }

            return new WpfBlock[] { section };
        }

        private IReadOnlyList<WpfBlock> RenderList(MdListBlock list, int depth)
        {
            if (IsTaskList(list))
                return RenderTaskList(list, depth);

            var wpfList = new WpfList
            {
                MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                Margin = new Thickness(ListMarkerGutter + depth * ListMarkerGutter, 2, 0, 2),
                Padding = new Thickness(0)
            };

            if (list.IsOrdered)
                wpfList.StartIndex = ParseOrderedStart(list);

            foreach (var child in list)
            {
                if (child is MdListItemBlock item)
                    wpfList.ListItems.Add(BuildListItem(item, depth));
            }

            return new WpfBlock[] { wpfList };
        }

        private IReadOnlyList<WpfBlock> RenderTaskList(MdListBlock list, int depth)
        {
            var blocks = new List<WpfBlock>();

            foreach (var child in list)
            {
                if (!(child is MdListItemBlock item))
                    continue;

                TaskList task = FindTaskList(item);
                string marker = task != null && task.Checked ? "☑ " : "☐ ";

                bool first = true;
                foreach (var childBlock in item)
                {
                    if (first && childBlock is MdParagraphBlock paragraph)
                    {
                        var p = new WpfParagraph
                        {
                            Margin = new Thickness(depth * 16, 2, 0, 2)
                        };
                        p.Inlines.Add(new WpfRun(marker)
                        {
                            FontWeight = FontWeights.SemiBold,
                            Foreground = task != null ? (task.Checked ? CheckedBrush : MutedBrush) : TextBrush
                        });
                        if (paragraph.Inline != null)
                            AppendInlines(paragraph.Inline, p.Inlines);
                        blocks.Add(p);
                    }
                    else
                    {
                        foreach (var rendered in RenderBlock(childBlock, depth + 1))
                        {
                            if (rendered is WpfParagraph wp)
                                wp.Margin = new Thickness(depth * 16 + 20, 2, 0, 2);
                            else if (rendered is WpfList nestedList)
                                nestedList.Margin = new Thickness(depth * 16 + 20, 2, 0, 2);
                            else if (rendered is WpfSection nestedSection)
                                nestedSection.Margin = new Thickness(depth * 16 + 20, 2, 0, 2);

                            blocks.Add(rendered);
                        }
                    }

                    first = false;
                }
            }

            return blocks;
        }

        private WpfListItem BuildListItem(MdListItemBlock item, int depth)
        {
            var listItem = new WpfListItem();
            foreach (var child in item)
            {
                foreach (var rendered in RenderBlock(child, depth + 1))
                    listItem.Blocks.Add(rendered);
            }
            return listItem;
        }

        private IReadOnlyList<WpfBlock> RenderTable(MdTable table)
        {
            var rows = new List<MdTableRow>();
            foreach (var child in table)
            {
                if (child is MdTableRow row)
                    rows.Add(row);
            }

            if (rows.Count == 0)
                return Array.Empty<WpfBlock>();

            int columnCount = 0;
            foreach (var row in rows)
                columnCount = Math.Max(columnCount, CountCells(row));

            if (columnCount == 0)
                return Array.Empty<WpfBlock>();

            var wpfTable = new WpfTable
            {
                CellSpacing = 0,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 4, 0, 4)
            };

            var rowGroup = new WpfTableRowGroup();
            wpfTable.RowGroups.Add(rowGroup);

            for (int c = 0; c < columnCount; c++)
                wpfTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });

            for (int r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                var wpfRow = new WpfTableRow();
                rowGroup.Rows.Add(wpfRow);

                var cells = new List<MdTableCell>();
                foreach (var child in row)
                {
                    if (child is MdTableCell cell)
                        cells.Add(cell);
                }

                for (int c = 0; c < columnCount; c++)
                {
                    var cell = c < cells.Count ? cells[c] : null;
                    var wpfCell = new WpfTableCell
                    {
                        Background = row.IsHeader
                            ? TableHeaderBackground
                            : (r % 2 == 0 ? TableEvenBackground : TableOddBackground),
                        BorderBrush = BorderBrush,
                        BorderThickness = new Thickness(0, 0, c == columnCount - 1 ? 0 : 1, r == rows.Count - 1 ? 0 : 1),
                        Padding = new Thickness(6, 3, 6, 3)
                    };

                    if (cell != null)
                    {
                        foreach (var child in cell)
                        {
                            foreach (var rendered in RenderBlock(child, 0))
                                wpfCell.Blocks.Add(rendered);
                        }
                    }

                    wpfRow.Cells.Add(wpfCell);
                }
            }

            return new WpfBlock[] { wpfTable };
        }

        private WpfParagraph CreateParagraph(MdContainerInline inline)
        {
            var paragraph = new WpfParagraph
            {
                Foreground = TextBrush,
                Margin = new Thickness(0)
            };

            if (inline != null)
                AppendInlines(inline, paragraph.Inlines);

            return paragraph;
        }

        private void AppendInlines(MdContainerInline inline, WpfInlineCollection target)
        {
            if (inline == null)
                return;

            foreach (var child in inline)
                AppendInline(child, target);
        }

        private void AppendInline(MdInline inline, WpfInlineCollection target)
        {
            switch (inline)
            {
                case MdLiteralInline literal:
                    target.Add(new WpfRun(literal.Content.ToString()));
                    break;

                case MdCodeInline code:
                    target.Add(new WpfRun(code.Content)
                    {
                        FontFamily = CodeFont,
                        Background = CodeInlineBackground,
                        Foreground = CodeInlineForeground
                    });
                    break;

                case MdLineBreakInline breakInline:
                    if (breakInline.IsHard)
                        target.Add(new WpfLineBreak());
                    else
                        target.Add(new WpfRun(" "));
                    break;

                case MdEmphasisInline emphasis:
                    target.Add(BuildEmphasis(emphasis));
                    break;

                case MdLinkInline link:
                    AppendLink(link, target);
                    break;

                case MdAutolinkInline autolink:
                    AppendAutolink(autolink, target);
                    break;

                case MdHtmlInline html:
                    target.Add(new WpfRun(html.Tag) { Foreground = MutedBrush });
                    break;

                case MdHtmlEntityInline entity:
                    target.Add(new WpfRun(entity.Transcoded.ToString()));
                    break;

                case MdTaskList _:
                    break;

                case MdContainerInline container:
                    var span = new WpfSpan();
                    foreach (var child in container)
                        AppendInline(child, span.Inlines);
                    target.Add(span);
                    break;

                default:
                    target.Add(new WpfRun(inline.ToString()));
                    break;
            }
        }

        private WpfSpan BuildEmphasis(MdEmphasisInline emphasis)
        {
            WpfSpan span;
            if (emphasis.DelimiterChar == '~')
                span = new WpfSpan { TextDecorations = TextDecorations.Strikethrough };
            else if (emphasis.DelimiterCount >= 2)
                span = new WpfBold();
            else
                span = new WpfItalic();

            foreach (var child in emphasis)
                AppendInline(child, span.Inlines);

            return span;
        }

        private void AppendLink(MdLinkInline link, WpfInlineCollection target)
        {
            if (link.IsImage)
            {
                target.Add(new WpfRun(link.Label ?? "image") { FontStyle = FontStyles.Italic, Foreground = MutedBrush });
                return;
            }

            var url = link.Url ?? string.Empty;
            if (!TryCreateNavigableUri(url, out var uri))
            {
                var navigator = RelativeLinkNavigator;
                if (!string.IsNullOrWhiteSpace(url) && navigator != null)
                {
                    Uri relativeUri;
                    try
                    {
                        relativeUri = new Uri(url, UriKind.RelativeOrAbsolute);
                    }
                    catch
                    {
                        relativeUri = null;
                    }

                    if (relativeUri != null)
                    {
                        var relative = new WpfHyperlink
                        {
                            NavigateUri = relativeUri,
                            Foreground = LinkBrush,
                            TextDecorations = TextDecorations.Underline,
                            ToolTip = string.IsNullOrWhiteSpace(link.Title) ? url : link.Title
                        };
                        foreach (var child in link)
                            AppendInline(child, relative.Inlines);
                        relative.RequestNavigate += (s, e) =>
                        {
                            e.Handled = true;
                            navigator(url);
                        };
                        target.Add(relative);
                        return;
                    }
                }

                var span = new WpfSpan();
                foreach (var child in link)
                    AppendInline(child, span.Inlines);
                target.Add(span);
                return;
            }

            var hyperlink = new WpfHyperlink
            {
                NavigateUri = uri,
                Foreground = LinkBrush,
                TextDecorations = TextDecorations.Underline,
                ToolTip = string.IsNullOrWhiteSpace(link.Title) ? url : link.Title
            };
            hyperlink.RequestNavigate += OnRequestNavigate;

            foreach (var child in link)
                AppendInline(child, hyperlink.Inlines);

            target.Add(hyperlink);
        }

        private void AppendAutolink(MdAutolinkInline autolink, WpfInlineCollection target)
        {
            string href = autolink.IsEmail ? "mailto:" + autolink.Url : autolink.Url;
            if (!TryCreateNavigableUri(href, out var uri))
            {
                target.Add(new WpfRun(autolink.Url));
                return;
            }

            var hyperlink = new WpfHyperlink
            {
                NavigateUri = uri,
                Foreground = LinkBrush,
                TextDecorations = TextDecorations.Underline
            };
            hyperlink.Inlines.Add(new WpfRun(autolink.Url));
            hyperlink.RequestNavigate += OnRequestNavigate;
            target.Add(hyperlink);
        }

        private void AppendToken(WpfParagraph paragraph, CodeToken token)
        {
            Brush brush = BrushFor(token.Kind);
            string text = token.Text;

            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c != '\n' && c != '\r')
                    continue;

                FlushRun(paragraph, text, start, i, brush);
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                paragraph.Inlines.Add(new WpfLineBreak());
                start = i + 1;
            }

            FlushRun(paragraph, text, start, text.Length, brush);
        }

        private static void FlushRun(WpfParagraph paragraph, string text, int start, int end, Brush brush)
        {
            if (end <= start)
                return;

            paragraph.Inlines.Add(new WpfRun(text.Substring(start, end - start)) { Foreground = brush });
        }

        private static Brush BrushFor(CodeTokenKind kind)
        {
            switch (kind)
            {
                case CodeTokenKind.Keyword: return KeywordBrush;
                case CodeTokenKind.String: return StringBrush;
                case CodeTokenKind.Comment: return CommentBrush;
                case CodeTokenKind.Number: return NumberBrush;
                default: return PlainBrush;
            }
        }

        private static bool TryCreateNavigableUri(string value, out Uri uri)
        {
            uri = null;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            if (!Uri.TryCreate(value, UriKind.Absolute, out var absolute))
                return false;

            if (absolute.Scheme != Uri.UriSchemeHttp &&
                absolute.Scheme != Uri.UriSchemeHttps &&
                absolute.Scheme != Uri.UriSchemeMailto)
                return false;

            uri = absolute;
            return true;
        }

        private static void OnRequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            e.Handled = true;
            if (e.Uri == null)
                return;

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri)
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                // Best-effort only; never crash the chat window because a link failed to open.
            }
        }

        private static TaskList FindTaskList(MdListItemBlock item)
        {
            foreach (var child in item)
            {
                if (!(child is MdParagraphBlock paragraph) || paragraph.Inline == null)
                    continue;

                foreach (var inline in paragraph.Inline)
                {
                    if (inline is TaskList taskList)
                        return taskList;

                    if (inline is MdLiteralInline literal && !string.IsNullOrWhiteSpace(literal.Content.ToString()))
                        return null;
                }
            }

            return null;
        }

        private static bool IsTaskList(MdListBlock list)
        {
            foreach (var child in list)
            {
                if (child is MdListItemBlock item && FindTaskList(item) != null)
                    return true;
            }
            return false;
        }

        private static int ParseOrderedStart(MdListBlock list)
        {
            if (!list.IsOrdered)
                return 0;

            if (int.TryParse(list.OrderedStart, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                return parsed;

            return 1;
        }

        private static int CountCells(MdTableRow row)
        {
            int count = 0;
            foreach (var child in row)
            {
                if (child is MdTableCell)
                    count++;
            }
            return count;
        }

        private static string FirstWord(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string trimmed = value.Trim();
            int space = trimmed.IndexOfAny(new[] { ' ', '\t' });
            return space < 0 ? trimmed : trimmed.Substring(0, space);
        }

        private static bool IsCSharp(string language)
        {
            return CSharpLanguages.Contains(language);
        }

        private static SolidColorBrush Freeze(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        private static Brush Resolve(string key, string fallbackHex)
        {
            var brush = Application.Current?.TryFindResource(key) as Brush;
            if (brush != null)
                return brush;
            return Freeze(fallbackHex);
        }
    }
}
