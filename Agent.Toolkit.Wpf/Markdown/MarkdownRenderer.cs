using System;
using System.Windows;
using Agent.Core.Models;

namespace Agent.Toolkit.Wpf.Markdown
{
    /// <summary>
    /// Public facade for the chat's Markdown renderers. Keeps the original static API
    /// (<see cref="Render"/> and <see cref="RelativeLinkNavigator"/>) while delegating to a
    /// selectable strategy: <see cref="LegacyMarkdownRenderer"/> (the original StackPanel of
    /// TextBlocks) or <see cref="FlowDocumentMarkdownRenderer"/> (mouse-selectable FlowDocument).
    /// </summary>
    public static class MarkdownRenderer
    {
        private static readonly LegacyMarkdownRenderer LegacyRenderer = new LegacyMarkdownRenderer();
        private static readonly FlowDocumentMarkdownRenderer FlowDocumentRenderer = new FlowDocumentMarkdownRenderer();

        private static MarkdownRenderMode _renderMode = MarkdownRenderMode.Legacy;
        private static Func<string, bool>? _relativeLinkNavigator;

        /// <summary>
        /// Active rendering strategy. Defaults to <see cref="MarkdownRenderMode.Legacy"/> for
        /// backward compatibility. Switch to <see cref="MarkdownRenderMode.FlowDocument"/> for
        /// mouse text selection and Ctrl+C in final answer cards and the documentation viewer.
        /// </summary>
        public static MarkdownRenderMode RenderMode
        {
            get => _renderMode;
            set => _renderMode = value;
        }

        /// <summary>
        /// Optional handler invoked when the user clicks a relative (non-http/https/mailto)
        /// markdown link. Set it before calling <see cref="Render"/>; the rendered hyperlinks
        /// capture the delegate, so it can be cleared immediately afterwards. Used by the
        /// built-in documentation viewer to navigate between shipped .md files.
        /// </summary>
        public static Func<string, bool>? RelativeLinkNavigator
        {
            get => _relativeLinkNavigator;
            set
            {
                _relativeLinkNavigator = value;
                LegacyRenderer.RelativeLinkNavigator = value;
                FlowDocumentRenderer.RelativeLinkNavigator = value;
            }
        }

        /// <summary>Renders Markdown with the active strategy (<see cref="RenderMode"/>).</summary>
        public static FrameworkElement Render(string markdown)
        {
            return ActiveRenderer.Render(markdown ?? string.Empty);
        }

        private static IMarkdownRenderer ActiveRenderer =>
            RenderMode == MarkdownRenderMode.FlowDocument
                ? (IMarkdownRenderer)FlowDocumentRenderer
                : LegacyRenderer;
    }
}
