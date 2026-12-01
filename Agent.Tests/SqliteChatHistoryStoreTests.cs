using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Agent.Core.Models;
using Agent.Core.Services;
using Agent.Core.Stores;

namespace Agent.Tests
{
    [TestFixture]
    public class SqliteChatHistoryStoreTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "toolkit_history_" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_root, recursive: true); }
            catch { /* best-effort cleanup */ }
        }

        private static ChatConversation MakeConversation(
            string id,
            string title,
            DateTime updatedAtUtc,
            params ChatHistoryMessage[] messages)
        {
            return new ChatConversation
            {
                Id = id,
                Title = title,
                CreatedAtUtc = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                UpdatedAtUtc = updatedAtUtc,
                Messages = (messages ?? Array.Empty<ChatHistoryMessage>()).ToList()
            };
        }

        [Test]
        public void Save_ThenLoad_RoundTripsConversation()
        {
            var store = new SqliteChatHistoryStore(_root);
            var conversation = MakeConversation(
                "conv-1",
                "Hello",
                new DateTime(2024, 2, 1, 12, 0, 0, DateTimeKind.Utc),
                new ChatHistoryMessage
                {
                    Kind = ChatMessageKind.User,
                    Text = "Привет",
                    Reasoning = "r",
                    Mode = "Act",
                    ToolName = "read_files",
                    Options = new List<string> { "a", "b" },
                    CheckpointHash = "abc123",
                    TimestampUtc = new DateTime(2024, 2, 1, 12, 0, 1, DateTimeKind.Utc)
                },
                new ChatHistoryMessage
                {
                    Kind = ChatMessageKind.AgentText,
                    Text = "Ответ",
                    TimestampUtc = new DateTime(2024, 2, 1, 12, 0, 2, DateTimeKind.Utc)
                });

            store.SaveConversation(conversation);

            var loaded = store.LoadConversation("conv-1");

            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.Id, Is.EqualTo("conv-1"));
            Assert.That(loaded.Title, Is.EqualTo("Hello"));
            Assert.That(loaded.CreatedAtUtc, Is.EqualTo(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
            Assert.That(loaded.UpdatedAtUtc, Is.EqualTo(new DateTime(2024, 2, 1, 12, 0, 0, DateTimeKind.Utc)));
            Assert.That(loaded.Messages.Count, Is.EqualTo(2));

            var first = loaded.Messages[0];
            Assert.That(first.Kind, Is.EqualTo(ChatMessageKind.User));
            Assert.That(first.Text, Is.EqualTo("Привет"));
            Assert.That(first.Reasoning, Is.EqualTo("r"));
            Assert.That(first.Mode, Is.EqualTo("Act"));
            Assert.That(first.ToolName, Is.EqualTo("read_files"));
            Assert.That(first.Options, Is.EqualTo(new List<string> { "a", "b" }));
            Assert.That(first.CheckpointHash, Is.EqualTo("abc123"));
            Assert.That(first.TimestampUtc, Is.EqualTo(new DateTime(2024, 2, 1, 12, 0, 1, DateTimeKind.Utc)));

            Assert.That(loaded.Messages[1].Kind, Is.EqualTo(ChatMessageKind.AgentText));
            Assert.That(loaded.Messages[1].Text, Is.EqualTo("Ответ"));
        }

        [Test]
        public void ListConversations_ReturnsNewestFirst_AndHonorsLimit()
        {
            var store = new SqliteChatHistoryStore(_root);

            store.SaveConversation(MakeConversation("a", "A", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
            store.SaveConversation(MakeConversation("b", "B", new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc)));
            store.SaveConversation(MakeConversation("c", "C", new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc)));

            var all = store.ListConversations();
            Assert.That(all.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { "b", "c", "a" }));

            var limited = store.ListConversations(2);
            Assert.That(limited.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { "b", "c" }));
        }

        [Test]
        public void SetConversationImportant_UpdatesFlagWithoutTouchingMessages()
        {
            var store = new SqliteChatHistoryStore(_root);
            store.SaveConversation(MakeConversation(
                "conv-1", "Hello", new DateTime(2024, 2, 1, 12, 0, 0, DateTimeKind.Utc),
                new ChatHistoryMessage { Kind = ChatMessageKind.User, Text = "Привет" }));

            store.SetConversationImportant("conv-1", true);

            var loaded = store.LoadConversation("conv-1");
            Assert.That(loaded.IsImportant, Is.True);
            Assert.That(loaded.Messages.Count, Is.EqualTo(1));

            store.SetConversationImportant("conv-1", false);
            Assert.That(store.LoadConversation("conv-1").IsImportant, Is.False);
        }

        [Test]
        public void DeleteConversation_RemovesConversationAndMessages()
        {
            var store = new SqliteChatHistoryStore(_root);
            store.SaveConversation(MakeConversation(
                "conv-1", "Hello", new DateTime(2024, 2, 1, 12, 0, 0, DateTimeKind.Utc),
                new ChatHistoryMessage { Kind = ChatMessageKind.User, Text = "Привет" }));

            store.DeleteConversation("conv-1");

            Assert.That(store.LoadConversation("conv-1"), Is.Null);
            Assert.That(store.ListConversations(), Is.Empty);
        }

        [Test]
        public void DeleteAllConversations_RemovesEverything()
        {
            var store = new SqliteChatHistoryStore(_root);
            store.SaveConversation(MakeConversation("a", "A", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
            store.SaveConversation(MakeConversation("b", "B", new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc)));

            store.DeleteAllConversations();

            Assert.That(store.ListConversations(), Is.Empty);
        }

        [Test]
        public void LoadConversation_UnknownId_ReturnsNull()
        {
            var store = new SqliteChatHistoryStore(_root);

            Assert.That(store.LoadConversation("missing"), Is.Null);
        }

        [Test]
        public void WorkspaceId_ScopesConversationsToSeparateDatabases()
        {
            var storeA = new SqliteChatHistoryStore(_root) { WorkspaceId = "workspace-a" };
            var storeB = new SqliteChatHistoryStore(_root) { WorkspaceId = "workspace-b" };

            storeA.SaveConversation(MakeConversation("conv-a", "A", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
            storeB.SaveConversation(MakeConversation("conv-b", "B", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)));

            Assert.That(storeA.LoadConversation("conv-a"), Is.Not.Null);
            Assert.That(storeA.LoadConversation("conv-b"), Is.Null);
            Assert.That(storeB.LoadConversation("conv-b"), Is.Not.Null);
            Assert.That(storeB.LoadConversation("conv-a"), Is.Null);

            Assert.That(File.Exists(ToolkitStoragePaths.SettingsDatabase(_root, "workspace-a")), Is.True);
            Assert.That(File.Exists(ToolkitStoragePaths.SettingsDatabase(_root, "workspace-b")), Is.True);
        }

        [Test]
        public void Constructor_NullAppDataDirectory_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new SqliteChatHistoryStore(null));
        }
    }
}
