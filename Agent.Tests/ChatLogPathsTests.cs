using System.IO;
using Agent.Core.Services;
using NUnit.Framework;

namespace Agent.Tests
{
    [TestFixture]
    public class ChatLogPathsTests
    {
        [Test]
        public void DefaultDirectory_IsLocalAppDataChatlogs()
        {
            Assert.That(ChatLogPaths.DefaultDirectory, Is.EqualTo(AppDataPaths.ResolveLocal(ChatLogPaths.ChatLogFolderName)));
        }

        [Test]
        public void ResolveDirectory_NullEmptyWhitespace_FallsBackToDefault()
        {
            var expected = ChatLogPaths.DefaultDirectory;

            Assert.That(ChatLogPaths.ResolveDirectory(null), Is.EqualTo(expected));
            Assert.That(ChatLogPaths.ResolveDirectory(""), Is.EqualTo(expected));
            Assert.That(ChatLogPaths.ResolveDirectory("   "), Is.EqualTo(expected));
        }

        [Test]
        public void ResolveDirectory_ConfiguredPath_IsUsedUnchanged()
        {
            Assert.That(ChatLogPaths.ResolveDirectory(@"C:\work\logs"), Is.EqualTo(@"C:\work\logs"));
        }

        [Test]
        public void ResolveFile_AppendsDefaultFileName()
        {
            Assert.That(
                ChatLogPaths.ResolveFile(@"C:\work\logs"),
                Is.EqualTo(Path.Combine(@"C:\work\logs", ChatLogPaths.DefaultFileName)));
        }

        [Test]
        public void ConversationFileName_SanitizesAndDefaults()
        {
            Assert.That(ChatLogPaths.ConversationFileName("abc123"), Is.EqualTo("chat-abc123.log"));
            Assert.That(ChatLogPaths.ConversationFileName("a/b"), Is.EqualTo("chat-a_b.log"));
            Assert.That(ChatLogPaths.ConversationFileName(""), Is.EqualTo("chat-default.log"));
            Assert.That(ChatLogPaths.ConversationFileName(null), Is.EqualTo("chat-default.log"));
            Assert.That(ChatLogPaths.ConversationFileName("   "), Is.EqualTo("chat-default.log"));
        }

        [Test]
        public void ResolveConversationFile_AppendsConversationFileName()
        {
            Assert.That(
                ChatLogPaths.ResolveConversationFile(@"C:\work\logs", "abc123"),
                Is.EqualTo(Path.Combine(@"C:\work\logs", "chat-abc123.log")));
        }

        [Test]
        public void ResolveFile_EmptyDirectory_FallsBackToDefault()
        {
            Assert.That(
                ChatLogPaths.ResolveFile(""),
                Is.EqualTo(Path.Combine(ChatLogPaths.DefaultDirectory, ChatLogPaths.DefaultFileName)));
        }
    }
}