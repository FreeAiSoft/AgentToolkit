using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

// NUnit.Framework also defines a List type; alias WPF's FlowDocument list to avoid ambiguity.
using WpfList = System.Windows.Documents.List;
using NUnit.Framework;
using Agent.Toolkit.Wpf.Markdown;

namespace Agent.Toolkit.Wpf.Tests
{
    /// <summary>
    /// Exercises <see cref="FlowDocumentMarkdownRenderer"/> against the real WPF object model.
    /// Every test runs on an STA thread because WPF controls require single-threaded apartment
    /// initialization; the renderer intentionally works without an <see cref="Application"/>
    /// (theme lookups fall back to frozen brushes).
    /// </summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class FlowDocumentMarkdownRendererTests
    {
        private static RichTextBox Render(string markdown)
        {
            var element = new FlowDocumentMarkdownRenderer().Render(markdown);
            Assert.That(element, Is.InstanceOf<RichTextBox>(),
                "FlowDocumentMarkdownRenderer must host the FlowDocument in a RichTextBox.");
            return (RichTextBox)element;
        }

        [Test]
        public void Render_ReturnsReadOnlyRichTextBoxWithoutInternalScrollbars()
        {
            var box = Render("text");

            Assert.That(box.Document, Is.Not.Null);
            Assert.That(box.IsReadOnly, Is.True,
                "The renderer must not allow editing of rendered chat content.");
            Assert.That(box.IsUndoEnabled, Is.False,
                "The renderer must not keep an undo stack for transient cards.");
            Assert.That(box.VerticalScrollBarVisibility, Is.EqualTo(ScrollBarVisibility.Disabled),
                "The document must grow with the card instead of scrolling internally.");
            Assert.That(box.HorizontalScrollBarVisibility, Is.EqualTo(ScrollBarVisibility.Disabled),
                "The outer card owns horizontal overflow; the document must not scroll internally.");
        }

        [Test]
        public void Render_PlainText_ProducesSingleParagraph()
        {
            var box = Render("Hello world");

            Assert.That(box.Document.Blocks.Count, Is.EqualTo(1));
            Assert.That(box.Document.Blocks.FirstBlock, Is.InstanceOf<Paragraph>());
            Assert.That(TextOf(box.Document.Blocks.FirstBlock), Is.EqualTo("Hello world"));
        }

        [Test]
        public void Render_NullOrEmpty_ProducesEmptyDocument()
        {
            Assert.That(Render(null).Document.Blocks.Count, Is.EqualTo(0));
            Assert.That(Render(string.Empty).Document.Blocks.Count, Is.EqualTo(0));
        }

        [Test]
        public void Render_Heading_IsBold()
        {
            var box = Render("# Title");

            var paragraph = box.Document.Blocks.FirstBlock as Paragraph;
            Assert.That(paragraph, Is.Not.Null);
            Assert.That(paragraph.FontWeight, Is.EqualTo(FontWeights.Bold));
            Assert.That(TextOf(paragraph), Is.EqualTo("Title"));
        }

        [Test]
        public void Render_FencedCSharpCodeBlock_UsesCodeParagraph()
        {
            var box = Render("```csharp\nint x = 1;\n```");

            var paragraph = box.Document.Blocks.FirstBlock as Paragraph;
            Assert.That(paragraph, Is.Not.Null);
            Assert.That(paragraph.FontFamily.Source, Is.EqualTo("Consolas"),
                "Code blocks must use the monospaced code font.");
            Assert.That(TextOf(paragraph), Is.EqualTo("int x = 1;"),
                "Highlighting must preserve the raw code text.");
        }

        [Test]
        public void Render_BulletList_ProducesDiscList()
        {
            var box = Render("- a\n- b");

            var list = box.Document.Blocks.FirstBlock as WpfList;
            Assert.That(list, Is.Not.Null);
            Assert.That(list.MarkerStyle, Is.EqualTo(TextMarkerStyle.Disc));
            Assert.That(list.ListItems.Count, Is.EqualTo(2));
            Assert.That(TextOf(list.ListItems.FirstListItem.Blocks.FirstBlock), Is.EqualTo("a"));
        }

        [Test]
        public void Render_OrderedList_ProducesDecimalListWithStartIndex()
        {
            var box = Render("1. first\n2. second");

            var list = box.Document.Blocks.FirstBlock as WpfList;
            Assert.That(list, Is.Not.Null);
            Assert.That(list.MarkerStyle, Is.EqualTo(TextMarkerStyle.Decimal));
            Assert.That(list.StartIndex, Is.EqualTo(1));
            Assert.That(list.ListItems.Count, Is.EqualTo(2));
        }

        [Test]
        public void Render_TopLevelBulletList_ReservesLeftGutterForMarker()
        {
            var box = Render("- a\n- b");

            var list = box.Document.Blocks.FirstBlock as WpfList;
            Assert.That(list, Is.Not.Null);
            Assert.That(list.MarkerStyle, Is.EqualTo(TextMarkerStyle.Disc));
            Assert.That(list.Margin.Left, Is.GreaterThan(0),
                "Top-level lists must reserve horizontal space so the bullet marker is not clipped at the document's left edge.");
        }

        [Test]
        public void Render_TopLevelOrderedList_ReservesLeftGutterForMarker()
        {
            var box = Render("1. first\n2. second");

            var list = box.Document.Blocks.FirstBlock as WpfList;
            Assert.That(list, Is.Not.Null);
            Assert.That(list.MarkerStyle, Is.EqualTo(TextMarkerStyle.Decimal));
            Assert.That(list.StartIndex, Is.EqualTo(1));
            Assert.That(list.Margin.Left, Is.GreaterThan(0),
                "Top-level ordered lists must reserve horizontal space for their number marker.");
        }

        [Test]
        public void Render_NestedList_IndentsBeyondParentList()
        {
            var box = Render("- a\n  - b");

            var outer = box.Document.Blocks.FirstBlock as WpfList;
            Assert.That(outer, Is.Not.Null);

            var inner = outer.ListItems.FirstListItem.Blocks.OfType<WpfList>().FirstOrDefault();
            Assert.That(inner, Is.Not.Null,
                "A nested bullet list must be rendered as a WPF List inside the parent list item.");
            Assert.That(inner.Margin.Left, Is.GreaterThan(outer.Margin.Left),
                "Nested lists must be indented beyond their parent so their markers stay visible and distinct.");
        }


        [Test]
        public void Render_Table_ProducesWpfTableWithRowsAndColumns()
        {
            var box = Render("| A | B |\n|---|---|\n| 1 | 2 |");

            var table = box.Document.Blocks.FirstBlock as Table;
            Assert.That(table, Is.Not.Null);
            Assert.That(table.Columns.Count, Is.EqualTo(2));
            Assert.That(table.RowGroups.Count, Is.EqualTo(1));
            Assert.That(table.RowGroups[0].Rows.Count, Is.EqualTo(2));
        }

        [Test]
        public void Render_Emphasis_ProducesBoldItalicAndStrikethrough()
        {
            var box = Render("**bold** *italic* ~~strike~~");

            var inlines = InlinesOf(box.Document.Blocks.FirstBlock).ToList();

            Assert.That(inlines.OfType<Bold>().Any(), Is.True, "** must produce Bold.");
            Assert.That(inlines.OfType<Italic>().Any(), Is.True, "* must produce Italic.");
            Assert.That(inlines.OfType<Span>().Any(s => s.TextDecorations == TextDecorations.Strikethrough),
                Is.True, "~~ must produce a strikethrough Span.");
        }

        [Test]
        public void Render_Link_ProducesHyperlink()
        {
            var box = Render("[example](https://example.com)");

            var hyperlinks = InlinesOf(box.Document.Blocks.FirstBlock).OfType<Hyperlink>().ToList();
            Assert.That(hyperlinks.Count, Is.EqualTo(1));
            Assert.That(hyperlinks[0].NavigateUri.AbsoluteUri, Does.StartWith("https://example.com"));
        }

        [Test]
        public void Render_Quote_ProducesSection()
        {
            var box = Render("> quoted");

            Assert.That(box.Document.Blocks.FirstBlock, Is.InstanceOf<Section>());
        }

        [Test]
        public void Render_TaskList_ProducesCheckedMarkerAndText()
        {
            var box = Render("- [x] done");

            var block = box.Document.Blocks.FirstBlock;
            Assert.That(block, Is.InstanceOf<Paragraph>(),
                "Task lists are flattened into marker-prefixed paragraphs.");

            var runs = InlinesOf(block).OfType<Run>().Select(r => r.Text).ToList();
            Assert.That(runs.Any(t => t.Contains("☑")), Is.True, "Checked task must render a checked marker.");
            Assert.That(runs.Any(t => t.Contains("done")), Is.True, "Task text must be preserved.");
        }


        [Test]
        public void Render_TaskList_ColorsCheckedMarkerGreenAndUncheckedMarkerMuted()
        {
            var checkedBox = Render("- [x] done");
            var uncheckedBox = Render("- [ ] todo");

            var checkedMarker = MarkerRunOf(checkedBox.Document.Blocks.FirstBlock, "☑");
            var uncheckedMarker = MarkerRunOf(uncheckedBox.Document.Blocks.FirstBlock, "☐");

            Assert.That(checkedMarker, Is.Not.Null, "Checked task must expose its marker as a Run.");
            Assert.That(uncheckedMarker, Is.Not.Null, "Unchecked task must expose its marker as a Run.");

            Assert.That(ColorOf(checkedMarker), Is.EqualTo(Color.FromRgb(0x4C, 0xAF, 0x50)),
                "Checked markers must be themed green like the legacy renderer.");
            Assert.That(ColorOf(uncheckedMarker), Is.EqualTo(Color.FromRgb(0x9A, 0x9A, 0x9A)),
                "Unchecked markers must be themed muted like the legacy renderer.");
        }
        private static IEnumerable<Inline> Flatten(Inline inline)
        {

            yield return inline;
            if (inline is Span span)
            {
                foreach (var child in span.Inlines)
                {
                    foreach (var nested in Flatten(child))
                        yield return nested;
                }
            }
        }

        private static IEnumerable<Inline> InlinesOf(Block block)
        {
            var paragraph = block as Paragraph;
            if (paragraph == null)
                return Enumerable.Empty<Inline>();

            return paragraph.Inlines.Cast<Inline>().SelectMany(Flatten);
        }

        private static Run MarkerRunOf(Block block, string marker)
        {
            return InlinesOf(block).OfType<Run>().FirstOrDefault(r => r.Text.Contains(marker));
        }

        private static Color ColorOf(Run run)
        {
            return ((SolidColorBrush)run.Foreground).Color;
        }


        private static string TextOf(Block block)
        {
            return string.Concat(InlinesOf(block).OfType<Run>().Select(r => r.Text));
        }
    }
}
