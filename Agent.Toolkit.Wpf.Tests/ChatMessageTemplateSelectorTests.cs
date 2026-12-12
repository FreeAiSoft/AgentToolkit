using System.Threading;
using NUnit.Framework;
using Agent.Core.Models;
using Agent.Toolkit.Wpf.Controls.Chat;

namespace Agent.Toolkit.Wpf.Tests
{
    /// <summary>
    /// Pins the chat template mapping for Help-mode final answers: they must render through the
    /// markdown-rendering <see cref="ResultAnswerHelpControl"/>, not the raw-text
    /// <see cref="AgentTextMessageControl"/> that renders reasoning/preamble cards.
    /// </summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class ChatMessageTemplateSelectorTests
    {
        [Test]
        public void SelectTemplate_HelpFinalAnswer_MapsToMarkdownRenderingControl()
        {
            var selector = new ChatMessageTemplateSelector();
            var message = new ChatMessage
            {
                Kind = ChatMessageKind.ResultAnswerHelp,
                Mode = "Help",
                Text = "## Title"
            };

            var template = selector.SelectTemplate(message, null);

            Assert.That(template, Is.Not.Null);
            Assert.That(template.VisualTree, Is.Not.Null);
            Assert.That(template.VisualTree.Type, Is.EqualTo(typeof(ResultAnswerHelpControl)),
                "Help-mode final answers must render markdown via ResultAnswerHelpControl.");
        }

        [Test]
        public void SelectTemplate_AgentText_StillMapsToRawTextControl()
        {
            var selector = new ChatMessageTemplateSelector();
            var message = new ChatMessage { Kind = ChatMessageKind.AgentText };

            var template = selector.SelectTemplate(message, null);

            Assert.That(template.VisualTree.Type, Is.EqualTo(typeof(AgentTextMessageControl)),
                "Reasoning/preamble cards must keep using the raw-text control.");
        }
    }
}
