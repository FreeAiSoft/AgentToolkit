using System;
using System.Collections.Generic;
using System.IO;
using Agent.Core.Contracts;
using Agent.Models;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the log-related UI seams wired through <see cref="ToolkitHostFactory"/>: the injected
    /// folder picker, file opener, file writer and path resolvers must reach
    /// <see cref="SettingsModel"/> so the Settings "Open log" / "Open folder" / "Browse…" commands
    /// actually work in the self-contained host.
    /// </summary>
    [TestFixture]
    public class ToolkitHostFactoryLogSeamsTests
    {
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "AgentToolkitLogSeams", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_tempRoot, recursive: true); } catch { /* best effort */ }
        }

        [Test]
        public void Build_FileOpener_ForwardsToSettingsModel()
        {
            var opener = new RecordingFileOpener();
            var context = Build(opener, folderPicker: null);

            context.Settings.ChatLogDirectory = @"C:\logs";
            context.Settings.OpenChatLogFolderCommand();

            Assert.That(opener.OpenedPath, Is.EqualTo(@"C:\logs"),
                "The injected file opener must be used by settings log commands.");
        }

        [Test]
        public void Build_FolderPicker_ForwardsToSettingsModel()
        {
            var picker = new FakeFolderPicker(@"C:\picked\chatlogs");
            var context = Build(new RecordingFileOpener(), folderPicker: picker);

            context.Settings.BrowseChatLogFolderCommand();

            Assert.That(context.Settings.ChatLogDirectory, Is.EqualTo(@"C:\picked\chatlogs"),
                "The injected folder picker must be used by BrowseChatLogFolderCommand.");
        }

        [Test]
        public void Build_ConversationResolver_ForwardsToSettingsModel()
        {
            var opener = new RecordingFileOpener();
            var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration
            {
                AppDataDirectory = _tempRoot,
                FileOpener = opener,
                FileWriter = new FakeFileWriter(),
                ConversationChatLogFilePathResolver = () => @"C:\logs\chat-conv-42.log"
            });
            context.Settings.ChatLogDirectory = @"C:\logs";

            context.Settings.OpenChatLogCommand();

            Assert.That(opener.OpenedPath, Is.EqualTo(@"C:\logs\chat-conv-42.log"),
                "The injected conversation resolver must win for OpenChatLogCommand.");
        }

        [Test]
        public void Build_LogFilePathResolver_ForwardsToSettingsModel()
        {
            var opener = new RecordingFileOpener();
            var context = ToolkitHostFactory.Build(new ToolkitChatConfiguration
            {
                AppDataDirectory = _tempRoot,
                FileOpener = opener,
                FileWriter = new FakeFileWriter(),
                LogFilePathResolver = () => @"C:\logs\host.log"
            });

            context.Settings.OpenLogCommand();

            Assert.That(opener.OpenedPath, Is.EqualTo(@"C:\logs\host.log"),
                "The injected log-file resolver must be used by OpenLogCommand.");
        }

        private ToolkitChatContext Build(RecordingFileOpener opener, FakeFolderPicker folderPicker)
        {
            return ToolkitHostFactory.Build(new ToolkitChatConfiguration
            {
                AppDataDirectory = _tempRoot,
                FileOpener = opener,
                FileWriter = new FakeFileWriter(),
                FolderPicker = folderPicker
            });
        }

        private sealed class RecordingFileOpener : IFileOpener
        {
            public string OpenedPath { get; private set; }

            public void Open(string path) => OpenedPath = path;
        }

        private sealed class FakeFolderPicker : IFolderPicker
        {
            private readonly string _result;

            public FakeFolderPicker(string result) => _result = result;

            public string LastInitialDirectory { get; private set; }

            public string PickFolder(string title, string initialDirectory)
            {
                LastInitialDirectory = initialDirectory;
                return _result;
            }
        }

        private sealed class FakeFileWriter : IFileWriter
        {
            public bool FileExists(string path) => false;

            public string ReadAllText(string path) => null;

            public void WriteAllText(string path, string content) { }

            public void CreateDirectory(string path) { }

            public void CopyFile(string sourcePath, string destinationPath, bool overwrite) { }

            public bool DirectoryExists(string path) => false;

            public IReadOnlyList<string> EnumerateFiles(string path) => new string[0];

            public void DeleteDirectory(string path, bool recursive) { }
        }
    }
}