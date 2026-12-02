using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Text-based guards for the log-seam wiring that cannot be asserted by referencing the
    /// net472 WPF assembly. Locks the surface of the host factory, configuration and the default
    /// WPF folder picker so the Settings log buttons stay functional.
    /// </summary>
    [TestFixture]
    public class LogSeamsGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        [Test]
        public void ToolkitHostFactory_WiresDefaultFileServices()
        {
            var code = File.ReadAllText(Path.Combine(RepoRoot, "Agent.Models", "ToolkitHostFactory.cs"));

            Assert.That(code, Does.Contain("fileWriter: config.FileWriter ?? SystemFileWriter.Instance"),
                "ToolkitHostFactory must default the file writer to SystemFileWriter.");
            Assert.That(code, Does.Contain("fileOpener: config.FileOpener ?? SystemFileOpener.Instance"),
                "ToolkitHostFactory must default the file opener to SystemFileOpener.");
        }

        [Test]
        public void ToolkitChatConfiguration_ExposesLogSeams()
        {
            var code = File.ReadAllText(Path.Combine(RepoRoot, "Agent.Models", "ToolkitChatConfiguration.cs"));

            Assert.That(code, Does.Contain("public IFolderPicker FolderPicker { get; set; }"));
            Assert.That(code, Does.Contain("public IFileWriter FileWriter { get; set; }"));
            Assert.That(code, Does.Contain("public IFileOpener FileOpener { get; set; }"));
            Assert.That(code, Does.Contain("public Func<string> LogFilePathResolver { get; set; }"));
            Assert.That(code, Does.Contain("public Func<string> ChatLogFilePathResolver { get; set; }"));
            Assert.That(code, Does.Contain("public Func<string> ConversationChatLogFilePathResolver { get; set; }"));
        }

        [Test]
        public void WpfFolderPicker_ImplementsIFolderPicker()
        {
            var code = File.ReadAllText(Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Services", "WpfFolderPicker.cs"));

            Assert.That(code, Does.Contain(": IFolderPicker"),
                "WpfFolderPicker must implement IFolderPicker.");
            Assert.That(code, Does.Contain("IFileOpenDialog"),
                "WpfFolderPicker must use the modern IFileOpenDialog folder picker.");
            Assert.That(code, Does.Contain("FOS_PICKFOLDERS"),
                "WpfFolderPicker must set FOS_PICKFOLDERS.");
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