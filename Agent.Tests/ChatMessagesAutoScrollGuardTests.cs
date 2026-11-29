using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for chat auto-scroll. Messages appended through
    /// <c>ChatModel.AppendMessage</c> (i.e. not via <c>ChatMessagesControl.Append</c>)
    /// must still scroll the list to the bottom while the user is following the turn,
    /// and streaming message growth must keep scrolling as long as auto-scroll is armed.
    /// </summary>
    [TestFixture]
    public class ChatMessagesAutoScrollGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string CodePath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "ChatMessagesControl.xaml.cs");

        [Test]
        public void ChatMessages_SubscribesToMessagesCollectionChanged()
        {
            var code = File.ReadAllText(CodePath);

            Assert.That(code, Does.Contain("_messages.CollectionChanged += OnMessagesCollectionChanged"),
                "ChatMessagesControl must subscribe to the messages collection so host-side appends trigger auto-scroll.");
            Assert.That(code, Does.Contain("OnMessagesCollectionChanged"),
                "ChatMessagesControl must implement the collection-changed auto-scroll handler.");
        }

        [Test]
        public void ChatMessages_ScrollsToEndOnExtentGrowthWhileAutoScrolling()
        {
            var code = File.ReadAllText(CodePath);

            Assert.That(code, Does.Contain("e.ExtentHeightChange > 0 && _autoScroll"),
                "ChatMessagesControl must keep auto-scrolling while streamed message content grows.");
            Assert.That(code, Does.Contain("ChatScroll.ScrollToEnd()"),
                "ChatMessagesControl must scroll to the bottom on content growth.");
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
