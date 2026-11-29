using System;
using System.IO;
using NUnit.Framework;

namespace Agent.Tests
{
    /// <summary>
    /// Regression guard for the DeepSeek model picker. The shared <c>SettingsControl</c> must
    /// replace the free-text Model field with an editable ComboBox bound to
    /// <c>SettingsModel.AvailableModels</c> while keeping the TwoWay binding to
    /// <c>SettingsModel.Model</c>.
    /// </summary>
    [TestFixture]
    public class SettingsModelComboBindingGuardTests
    {
        private static string XamlPath => Path.Combine(FindRepoRoot(), "Agent.Toolkit.Wpf", "Controls", "SettingsControl.xaml");

        [Test]
        public void SettingsControl_Xaml_BindsModelCombo()
        {
            var xaml = File.ReadAllText(XamlPath);

            Assert.That(xaml, Does.Contain("x:Name=\"ModelCombo\""),
                "SettingsControl.xaml must host a ModelCombo instead of the free-text ModelBox.");
            Assert.That(xaml, Does.Contain("Style=\"{StaticResource EditableComboBoxStyle}\""),
                "The model combo must use EditableComboBoxStyle so the editable text box is rendered.");
            Assert.That(xaml, Does.Contain("IsEditable=\"True\""),
                "The model combo must stay editable so arbitrary model ids remain possible.");
            Assert.That(xaml, Does.Contain("ItemsSource=\"{Binding Settings.AvailableModels}\""),
                "The model combo must list SettingsModel.AvailableModels.");
            Assert.That(xaml, Does.Contain("DisplayMemberPath=\"Id\""),
                "The model combo must display AiModelInfo.Id.");
            Assert.That(xaml, Does.Contain("Text=\"{Binding Settings.Model, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\""),
                "The model combo must bind TwoWay to SettingsModel.Model.");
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
