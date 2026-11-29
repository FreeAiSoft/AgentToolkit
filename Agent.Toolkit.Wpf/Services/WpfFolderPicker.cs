using System;
using System.Windows.Forms;
using Agent.Core.Contracts;

namespace Agent.Toolkit.Wpf.Services
{
    /// <summary>
    /// WPF-compatible <see cref="IFolderPicker"/> backed by the WinForms folder browser.
    /// Used as the default folder picker for settings commands that ask the user to choose a
    /// directory (for example, the chat transcript log folder).
    /// </summary>
    public sealed class WpfFolderPicker : IFolderPicker
    {
        public static readonly WpfFolderPicker Instance = new WpfFolderPicker();

        public string PickFolder(string title, string initialDirectory)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = string.IsNullOrWhiteSpace(title) ? "Select a folder" : title;
                dialog.SelectedPath = string.IsNullOrWhiteSpace(initialDirectory) ? "" : initialDirectory;
                dialog.ShowNewFolderButton = true;
                return dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null;
            }
        }
    }
}