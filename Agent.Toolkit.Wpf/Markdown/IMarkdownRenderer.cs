using System.Windows;

namespace Agent.Toolkit.Wpf.Markdown
{
    /// <summary>
    /// Renders a Markdown string into a WPF <see cref="FrameworkElement"/>. Implementations choose
    /// the visual strategy (legacy StackPanel/TextBlock blocks or a selectable FlowDocument) while
    /// <see cref="MarkdownRenderer"/> stays the public facade for callers.
    /// </summary>
    public interface IMarkdownRenderer
    {
        /// <summary>Renders <paramref name="markdown"/> into a WPF visual tree.</summary>
        FrameworkElement Render(string markdown);
    }
}
