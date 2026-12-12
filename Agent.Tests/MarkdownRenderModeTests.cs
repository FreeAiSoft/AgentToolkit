using System;
using System.IO;
using NUnit.Framework;
using Newtonsoft.Json;
using Agent.Core.Models;
using Agent.Core.Stores;
using Agent.Models;
using Agent.Tests.Fakes;

namespace Agent.Tests
{
    /// <summary>
    /// Covers the selectable Markdown render mode. The net8 test project cannot reference the
    /// net472 WPF assembly directly, so the renderer contracts are pinned against the source
    /// files (the same approach used by the other WPF guard tests) while the persisted model
    /// state is exercised through the real <see cref="UiStateData"/> / <see cref="ChatModel"/>.
    /// </summary>
    [TestFixture]
    public class MarkdownRenderModeTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string FlowDocumentRendererPath =>
            Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Markdown", "FlowDocumentMarkdownRenderer.cs");

        private static string FacadePath =>
            Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Markdown", "MarkdownRenderer.cs");

        private static string ChatControlXamlPath =>
            Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatControl.xaml");

        private static string ChatControlCodePath =>
            Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatControl.xaml.cs");

        private static string ChatMessagesCodePath =>
            Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatMessagesControl.xaml.cs");

        [Test]
        public void UiState_RoundTripsMarkdownRenderMode()
        {
            var state = new UiStateData { MarkdownRenderMode = MarkdownRenderMode.FlowDocument };

            var json = JsonConvert.SerializeObject(state);
            var restored = JsonConvert.DeserializeObject<UiStateData>(json);

            Assert.That(restored.MarkdownRenderMode, Is.EqualTo(MarkdownRenderMode.FlowDocument));
        }

        [Test]
        public void ChatModel_PersistsMarkdownRenderMode()
        {
            var store = new InMemoryUiStateStore();
            var model = new ChatModel(new FakeChatHistoryStore(), store);

            model.MarkdownRenderMode = MarkdownRenderMode.FlowDocument;
            model.PersistUiState(MainTab.Chat);

            Assert.That(store.Load().MarkdownRenderMode, Is.EqualTo(MarkdownRenderMode.FlowDocument));
        }

        [Test]
        public void FlowDocumentRenderer_UsesSelectableRichTextBox()
        {
            var code = File.ReadAllText(FlowDocumentRendererPath);

            Assert.That(code, Does.Contain("public sealed class FlowDocumentMarkdownRenderer : IMarkdownRenderer"),
                "FlowDocumentMarkdownRenderer must implement the shared renderer contract.");
            Assert.That(code, Does.Contain("new RichTextBox"),
                "The FlowDocument renderer must host the document in a RichTextBox for native selection and copy.");
            Assert.That(code, Does.Contain("IsReadOnly = true"),
                "The FlowDocument renderer must be read-only.");
        }

        [Test]
        public void FlowDocumentRenderer_DisablesInternalVerticalScroll()
        {
            var code = File.ReadAllText(FlowDocumentRendererPath);

            Assert.That(code, Does.Contain("VerticalScrollBarVisibility = ScrollBarVisibility.Disabled"),
                "The FlowDocument renderer must not introduce an internal vertical scrollbar inside a message card.");
        }

        [Test]
        public void MarkdownRendererFacade_DelegatesToActiveStrategy()
        {
            var code = File.ReadAllText(FacadePath);

            Assert.That(code, Does.Contain("MarkdownRenderMode RenderMode"),
                "MarkdownRenderer must expose the selectable render mode.");
            Assert.That(code, Does.Contain("LegacyRenderer"),
                "MarkdownRenderer must delegate to the legacy renderer.");
            Assert.That(code, Does.Contain("FlowDocumentRenderer"),
                "MarkdownRenderer must delegate to the FlowDocument renderer.");
        }

        [Test]
        public void ChatControl_ExposesRenderModeToggle()
        {
            var xaml = File.ReadAllText(ChatControlXamlPath);

            Assert.That(xaml, Does.Contain("RenderModeToggle"),
                "ChatControl must expose a segmented toggle for the render mode.");
            Assert.That(xaml, Does.Contain("{Binding MarkdownRenderMode"),
                "The render-mode toggle must bind to ChatModel.MarkdownRenderMode.");
        }

        [Test]
        public void ChatControl_RerendersCardsOnModeChange()
        {
            var code = File.ReadAllText(ChatControlCodePath);

            Assert.That(code, Does.Contain("reRender: true"),
                "ChatControl must re-render already drawn cards when the render mode changes.");
            Assert.That(code, Does.Contain("ChatMessages.RefreshCards()"),
                "Re-rendering must rebuild the message cards so the Markdown converter re-runs.");
        }

        [Test]
        public void ChatMessagesControl_RebuildsCardsToReRunMarkdownConverter()
        {
            var code = File.ReadAllText(ChatMessagesCodePath);

            Assert.That(code, Does.Contain("public void RefreshCards()"),
                "ChatMessagesControl must expose a card-rebuild entry point.");
            Assert.That(code, Does.Contain("ChatList.ItemsSource = null"),
                "Rebuilding cards must detach the item source to force container regeneration.");
            Assert.That(code, Does.Contain("ChatList.ItemsSource = _view"),
                "Rebuilding cards must re-attach the collection view so the converter re-runs.");
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "Agent.Toolkit.Wpf")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "Agent.Tests")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate the AgentShared repository root.");
        }
    }
}
