using System;
using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Models;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the core log directory setting: it must round-trip through the settings store and be
    /// changeable through the folder-picker command.
    /// </summary>
    [TestFixture]
    public class SettingsModelLogDirectoryTests
    {
        [Test]
        public void Load_AppliesLogDirectory()
        {
            var store = new CapturingSettingsStore(new SettingsData { LogDirectory = @"C:\work\logs" });
            var model = new SettingsModel(store);

            model.Run();

            Assert.That(model.LogDirectory, Is.EqualTo(@"C:\work\logs"));
        }

        [Test]
        public void Save_RoundTripsLogDirectory()
        {
            var store = new CapturingSettingsStore(new SettingsData());
            var model = new SettingsModel(store);
            model.Run();

            model.LogDirectory = @"D:\logs";
            model.SaveSettingsCommand();

            Assert.That(store.Data.LogDirectory, Is.EqualTo(@"D:\logs"));
        }

        [Test]
        public void BrowseLogFolderCommand_SetsDirectory()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData()), folderPicker: new FakeFolderPicker(@"C:\picked\logs"));
            model.Run();

            model.BrowseLogFolderCommand();

            Assert.That(model.LogDirectory, Is.EqualTo(@"C:\picked\logs"));
        }

        [Test]
        public void BrowseLogFolderCommand_Cancelled_KeepsExistingValue()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData { LogDirectory = @"C:\before" }), folderPicker: new FakeFolderPicker(null));
            model.Run();

            model.BrowseLogFolderCommand();

            Assert.That(model.LogDirectory, Is.EqualTo(@"C:\before"));
        }

        [Test]
        public void BrowseLogFolderCommand_WhenEmpty_OpensDefaultFolder()
        {
            var picker = new FakeFolderPicker(@"C:\picked\logs");
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData()), folderPicker: picker);
            model.Run();

            model.BrowseLogFolderCommand();

            Assert.That(picker.LastInitialDirectory, Is.EqualTo(AgentLogPaths.DefaultDirectory),
                "When nothing is configured, the folder picker must start from the default log folder.");
        }

        [Test]
        public void BrowseLogFolderCommand_WhenSet_OpensConfiguredFolder()
        {
            var picker = new FakeFolderPicker(@"C:\picked\logs");
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData { LogDirectory = @"C:\work\logs" }), folderPicker: picker);
            model.Run();

            model.BrowseLogFolderCommand();

            Assert.That(picker.LastInitialDirectory, Is.EqualTo(@"C:\work\logs"),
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
