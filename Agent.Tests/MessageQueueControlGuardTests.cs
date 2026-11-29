using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the pending-message queue row: the collapsed row shows only the
    /// first line plus an expand chevron for multi-line messages, and the expanded area reveals
    /// the full text. The wrapper (Option B) keeps the expand state out of Agent.Core.
    /// </summary>
    [TestFixture]
    public class MessageQueueControlGuardTests
    {
        private static string RepoRoot => FindRepoRoot();

        private static string XamlPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "MessageQueueControl.xaml");
        private static string CodePath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "MessageQueueControl.xaml.cs");
        private static string ViewModelPath => Path.Combine(RepoRoot, "Agent.Toolkit.Wpf", "Controls", "QueueItemViewModel.cs");

        [Test]
        public void Xaml_ShowsFirstLineAndExpandChevron()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("FirstLine"));
            Assert.That(xaml, Does.Contain("ExpandChevron"));
            Assert.That(xaml, Does.Contain("OnExpandToggle"));
            Assert.That(xaml, Does.Contain("HasMoreLines"));
            Assert.That(xaml, Does.Contain("ExpandedText"));
        }

        [Test]
        public void Code_UsesQueueItemViewModelWrappers()
        {
            var code = File.ReadAllText(CodePath);

            Assert.That(code, Does.Contain("QueueItemViewModel"));
            Assert.That(code, Does.Contain("QueueList.ItemsSource = _items"));
            Assert.That(code, Does.Contain("RebuildItems"));
        }

        [Test]
        public void ViewModel_ForwardsExpandedStateAndFirstLine()
        {
            var viewModel = File.ReadAllText(ViewModelPath);

            Assert.That(viewModel, Does.Contain("IsExpanded"));
            Assert.That(viewModel, Does.Contain("FirstLine"));
            Assert.That(viewModel, Does.Contain("HasMoreLines"));
            Assert.That(viewModel, Does.Contain("OnMessagePropertyChanged"));
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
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
