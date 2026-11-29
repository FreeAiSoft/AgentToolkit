using System;
using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Models;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the core chat transcript directory setting: it must round-trip through the settings
    /// store and be changeable through the folder-picker command.
    /// </summary>
    [TestFixture]
    public class SettingsModelChatLogDirectoryTests
    {
        [Test]
        public void Load_AppliesChatLogDirectory()
        {
            var store = new CapturingSettingsStore(new SettingsData { ChatLogDirectory = @"C:\work\chatlogs" });
            var model = new SettingsModel(store);

            model.Run();

            Assert.That(model.ChatLogDirectory, Is.EqualTo(@"C:\work\chatlogs"));
        }

        [Test]
        public void Save_RoundTripsChatLogDirectory()
        {
            var store = new CapturingSettingsStore(new SettingsData());
            var model = new SettingsModel(store);
            model.Run();

            model.ChatLogDirectory = @"D:\logs\chat";
            model.SaveSettingsCommand();

            Assert.That(store.Data.ChatLogDirectory, Is.EqualTo(@"D:\logs\chat"));
        }

        [Test]
        public void BrowseChatLogFolderCommand_SetsDirectory()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData()), folderPicker: new FakeFolderPicker(@"C:\picked\chatlogs"));
            model.Run();

            model.BrowseChatLogFolderCommand();

            Assert.That(model.ChatLogDirectory, Is.EqualTo(@"C:\picked\chatlogs"));
        }

        [Test]
        public void BrowseChatLogFolderCommand_Cancelled_KeepsExistingValue()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData { ChatLogDirectory = @"C:\before" }), folderPicker: new FakeFolderPicker(null));
            model.Run();

            model.BrowseChatLogFolderCommand();

            Assert.That(model.ChatLogDirectory, Is.EqualTo(@"C:\before"));
        }

        [Test]
        public void BrowseChatLogFolderCommand_WhenEmpty_OpensDefaultFolder()
        {
            var picker = new FakeFolderPicker(@"C:\picked\chatlogs");
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData()), folderPicker: picker);
            model.Run();

            model.BrowseChatLogFolderCommand();

            Assert.That(picker.LastInitialDirectory, Is.EqualTo(ChatLogPaths.DefaultDirectory),
                "When nothing is configured, the folder picker must start from the default chat-log folder.");
        }

        [Test]
        public void BrowseChatLogFolderCommand_WhenSet_OpensConfiguredFolder()
        {
            var picker = new FakeFolderPicker(@"C:\picked\chatlogs");
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData { ChatLogDirectory = @"C:\work\chatlogs" }), folderPicker: picker);
            model.Run();

            model.BrowseChatLogFolderCommand();

            Assert.That(picker.LastInitialDirectory, Is.EqualTo(@"C:\work\chatlogs"),
                "When a folder is configured, the folder picker must start from it.");
        }


        private sealed class CapturingSettingsStore : ISettingsStore
        {
            public CapturingSettingsStore(SettingsData data) => Data = data ?? new SettingsData();

            public SettingsData Data { get; private set; }

            public SettingsData Load() => Data;

            public void Save(SettingsData settings) => Data = settings;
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
    }
}
