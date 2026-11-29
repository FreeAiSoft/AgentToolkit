using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Agent.Toolkit.Wpf.Theming;
using Material.Icons;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// Searchable gallery of every <see cref="MaterialIconKind"/> value rendered as a virtualized
    /// wrapping grid. Hosts use it to pick a Material icon key (for example for a
    /// <c>TabDefinition</c>), copy the identifier to the clipboard or forward it to the chat input
    /// through <see cref="SendToInputRequested"/>. The gallery is theme-neutral and relies on the
    /// shared <c>Theme.*</c> palette registered by <see cref="AgentThemeManager"/>.
    /// </summary>
    public partial class MaterialIconGalleryControl : UserControl
    {
        private readonly ICollectionView _iconsView;

        public MaterialIconGalleryControl()
        {
            InitializeComponent();
            AgentThemeManager.EnsureInitialized();

            _iconsView = CollectionViewSource.GetDefaultView(CreateIconSamples());
            _iconsView.Filter = FilterIcon;
            IconsList.ItemsSource = _iconsView;
        }

        /// <summary>Raised when the host selects an icon via the per-card "select" button.</summary>
        public event EventHandler<MaterialIconKind> IconSelected;

        /// <summary>Raised when the user asks to append an icon identifier to the chat input.</summary>
        public event EventHandler<string> SendToInputRequested;

        private bool FilterIcon(object item)
        {
            var query = (SearchBox?.Text ?? string.Empty).Trim();
            if (query.Length == 0)
                return true;

            return item is MaterialIconSample sample &&
                   sample.Identifier.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            _iconsView?.Refresh();
        }

        private void OnSelectIcon(object sender, RoutedEventArgs e)
        {
            var sample = (sender as FrameworkElement)?.DataContext as MaterialIconSample;
            if (sample == null)
                return;

            IconSelected?.Invoke(this, sample.Kind);
        }

        private void OnCopyIconIdentifier(object sender, RoutedEventArgs e)
        {
            var sample = (sender as FrameworkElement)?.DataContext as MaterialIconSample;
            if (sample == null)
                return;

            try { Clipboard.SetText(sample.Identifier); }
            catch { /* clipboard busy — ignore */ }
        }

        private void OnSendIconIdentifier(object sender, RoutedEventArgs e)
        {
            var sample = (sender as FrameworkElement)?.DataContext as MaterialIconSample;
            if (sample != null)
                SendToInputRequested?.Invoke(this, sample.Identifier);
        }

        private static List<MaterialIconSample> CreateIconSamples()
        {
            var samples = new List<MaterialIconSample>();
            foreach (MaterialIconKind kind in Enum.GetValues(typeof(MaterialIconKind)))
                samples.Add(new MaterialIconSample { Kind = kind });
            return samples;
        }
    }

    /// <summary>Binding item for one icon in the <see cref="MaterialIconGalleryControl"/>.</summary>
    public sealed class MaterialIconSample
    {
        public MaterialIconKind Kind { get; set; }

        public string Identifier => Kind.ToString();
    }
}
