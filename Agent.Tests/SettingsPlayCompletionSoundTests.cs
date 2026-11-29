using Agent.Core.Contracts;
using Agent.Core.Services;
using Agent.Models;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Locks the completion-sound setting: it must default to enabled, round-trip through the
    /// settings store, and be changeable through <see cref="SettingsModel"/>.
    /// </summary>
    [TestFixture]
    public class SettingsPlayCompletionSoundTests
    {
        [Test]
        public void NewSettingsData_DefaultsPlayCompletionSoundToTrue()
        {
            var data = new SettingsData();

            Assert.That(data.PlayCompletionSound, Is.True);
        }

        [Test]
        public void NewSettingsModel_DefaultsPlayCompletionSoundToTrue()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData()));

            model.Run();

            Assert.That(model.PlayCompletionSound, Is.True);
        }

        [Test]
        public void Load_AppliesPlayCompletionSound()
        {
            var store = new CapturingSettingsStore(new SettingsData { PlayCompletionSound = false });
            var model = new SettingsModel(store);

            model.Run();

            Assert.That(model.PlayCompletionSound, Is.False);
        }

        [Test]
        public void Save_RoundTripsPlayCompletionSoundFalse()
        {
            var store = new CapturingSettingsStore(new SettingsData());
            var model = new SettingsModel(store);
            model.Run();

            model.PlayCompletionSound = false;
            model.SaveSettingsCommand();

            Assert.That(store.Data.PlayCompletionSound, Is.False);
        }

        [Test]
        public void NewSettingsData_DefaultsCompletionSoundToAsterisk()
        {
            var data = new SettingsData();

            Assert.That(data.CompletionSound, Is.EqualTo("Asterisk"));
        }

        [Test]
        public void NewSettingsModel_DefaultsCompletionSoundToAsterisk()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData()));

            model.Run();

            Assert.That(model.CompletionSound, Is.EqualTo("Asterisk"));
            Assert.That(model.CompletionSoundIndex, Is.EqualTo(1));
        }

        [Test]
        public void Load_AppliesCompletionSound()
        {
            var store = new CapturingSettingsStore(new SettingsData { CompletionSound = "Exclamation" });
            var model = new SettingsModel(store);

            model.Run();

            Assert.That(model.CompletionSound, Is.EqualTo("Exclamation"));
        }

        [Test]
        public void Save_RoundTripsCompletionSound()
        {
            var store = new CapturingSettingsStore(new SettingsData());
            var model = new SettingsModel(store);
            model.Run();

            model.CompletionSound = "Hand";
            model.SaveSettingsCommand();

            Assert.That(store.Data.CompletionSound, Is.EqualTo("Hand"));
        }

        [Test]
        public void CompletionSoundIndex_MapsOptions()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData()));

            model.CompletionSoundIndex = 0;
            Assert.That(model.CompletionSound, Is.EqualTo("None"));

            model.CompletionSoundIndex = 5;
            Assert.That(model.CompletionSound, Is.EqualTo("Hand"));

            model.CompletionSoundIndex = 1;
            Assert.That(model.CompletionSound, Is.EqualTo("Asterisk"));
        }

        [Test]
        public void CompletionSound_NormalizesInvalidValueToAsterisk()
        {
            var model = new SettingsModel(new CapturingSettingsStore(new SettingsData()));

            model.CompletionSound = "telegram-pop";

            Assert.That(model.CompletionSound, Is.EqualTo("Asterisk"));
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
