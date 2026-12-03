using System;
using System.IO;
using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Core.Stores;
using Agent.Models;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the migration from the legacy log-path settings to the single <c>LogDirectory</c>:
    /// the model derives the directory from the legacy values on load and, on save, persists only
    /// <c>LogDirectory</c>. The workspace store migrates legacy JSON file paths to the directory.
    /// </summary>
    [TestFixture]
    public class LogDirectoryMigrationTests
    {
        [Test]
        public void SettingsModel_MigratesLegacyChatLogDirectory()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ChatLogDirectory = @"C:\work\logs"
            }));
            model.Run();

            Assert.That(model.LogDirectory, Is.EqualTo(@"C:\work\logs"));
        }

        [Test]
        public void SettingsModel_MigratesLegacyChatLogFilePathDirectory()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ChatLogFilePath = @"C:\work\logs\chat.log"
            }));
            model.Run();

            Assert.That(model.LogDirectory, Is.EqualTo(@"C:\work\logs"));
        }

        [Test]
        public void SettingsModel_MigratesLegacyLogFilePathDirectory()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                LogFilePath = @"C:\work\logs\agent.log"
            }));
            model.Run();

            Assert.That(model.LogDirectory, Is.EqualTo(@"C:\work\logs"));
        }

        [Test]
        public void SettingsModel_PrefersChatLogDirectoryOverLegacyFiles()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData
            {
                ChatLogDirectory = @"C:\preferred",
                ChatLogFilePath = @"C:\other\chat.log",
                LogFilePath = @"C:\other\agent.log"
            }));
            model.Run();

            Assert.That(model.LogDirectory, Is.EqualTo(@"C:\preferred"));
        }

        [Test]
        public void Save_WritesOnlyLogDirectory()
        {
            var store = new CapturingSettingsStore(new SettingsData { ChatLogDirectory = @"C:\work\logs" });
            var model = new SettingsModel(store);
            model.Run();
            model.LogDirectory = @"D:\logs";

            model.SaveSettingsCommand();

            Assert.That(store.Data.LogDirectory, Is.EqualTo(@"D:\logs"));
            Assert.That(store.Data.ChatLogDirectory, Is.Empty);
            Assert.That(store.Data.ChatLogFilePath, Is.Empty);
            Assert.That(store.Data.LogFilePath, Is.Empty);
        }

        [Test]
        public void JsonWorkspaceLogSettingsStore_MigratesChatLogFilePathToDirectory()
        {
            var file = WriteWorkspaceJson("{\"ChatLogFilePath\":\"C:\\\\logs\\\\chat.log\"}");

            var settings = new JsonWorkspaceLogSettingsStore(file).Load();

            Assert.That(settings.LogDirectory, Is.EqualTo(@"C:\logs"));
        }

        [Test]
        public void JsonWorkspaceLogSettingsStore_MigratesLogFilePathWhenChatLogMissing()
        {
            var file = WriteWorkspaceJson("{\"LogFilePath\":\"C:\\\\logs\\\\agent.log\"}");

            var settings = new JsonWorkspaceLogSettingsStore(file).Load();

            Assert.That(settings.LogDirectory, Is.EqualTo(@"C:\logs"));
        }

        [Test]
        public void JsonWorkspaceLogSettingsStore_Save_WritesLogDirectoryOnly()
        {
            var file = WriteWorkspaceJson(null);
            var store = new JsonWorkspaceLogSettingsStore(file);

            store.Save(new WorkspaceLogSettings { LogDirectory = @"C:\logs" });

            var json = File.ReadAllText(file);
            Assert.That(json, Does.Contain("LogDirectory"));
            Assert.That(json, Does.Not.Contain("ChatLogFilePath"));
            Assert.That(json, Does.Not.Contain("LogFilePath"));
        }

        private static string WriteWorkspaceJson(string content)
        {
            var directory = Path.Combine(Path.GetTempPath(), "LogDirectoryMigrationTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var file = Path.Combine(directory, "settings.json");
            if (content != null)
                File.WriteAllText(file, content);
            return file;
        }

        private sealed class CapturingSettingsStore : ISettingsStore
        {
            public CapturingSettingsStore(SettingsData data) => Data = data ?? new SettingsData();

            public SettingsData Data { get; private set; }

            public SettingsData Load() => Data;

            public void Save(SettingsData settings) => Data = settings;
        }
    }
}
