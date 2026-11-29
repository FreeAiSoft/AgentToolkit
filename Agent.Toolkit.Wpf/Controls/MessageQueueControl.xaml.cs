using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Agent.Core.Models;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// Renders the shared pending-message queue and lets the user inspect, edit, reorder,
    /// prioritize ("steer"), delete and clear queued messages. All mutations are applied to the
    /// shared collection owned by the host, so the host's queue pump always sees the up-to-date state.
    /// The control manages its own visibility: it collapses when the queue is empty.
    /// </summary>
    public partial class MessageQueueControl : UserControl
    {
        private ObservableCollection<PendingMessage> _messages = new ObservableCollection<PendingMessage>();
        private readonly ObservableCollection<QueueItemViewModel> _items = new ObservableCollection<QueueItemViewModel>();
        private readonly object _syncRoot = new object();

        public MessageQueueControl()
        {
            InitializeComponent();
            QueueList.ItemsSource = _items;
            AttachCollection(_messages);
        }

        /// <summary>The shared queue collection owned by the host.</summary>
        public ObservableCollection<PendingMessage> Messages
        {
            get => _messages;
            set
            {
                if (!ReferenceEquals(_messages, value))
                    AttachCollection(value ?? new ObservableCollection<PendingMessage>());
            }
        }

        /// <summary>Raised after any queue mutation (for host logging; optional).</summary>
        public event EventHandler? Changed;

        /// <summary>Raised when the user asks to force-send a queued message to the agent out of turn.</summary>
        public event Action<PendingMessage>? SteerRequested;

        private void AttachCollection(ObservableCollection<PendingMessage> collection)
        {
            _messages.CollectionChanged -= OnCollectionChanged;

            _messages = collection ?? new ObservableCollection<PendingMessage>();
            BindingOperations.EnableCollectionSynchronization(_messages, _syncRoot);
            RebuildItems();
            _messages.CollectionChanged += OnCollectionChanged;
            Reindex();
            UpdateVisibility();
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnCollectionChanged(sender, e)));
                return;
            }

            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (e.NewItems != null)
                    {
                        for (int i = 0; i < e.NewItems.Count; i++)
                            _items.Insert(e.NewStartingIndex + i, new QueueItemViewModel((PendingMessage)e.NewItems[i]));
                    }
                    break;

                case NotifyCollectionChangedAction.Remove:
                    if (e.OldItems != null)
                    {
                        for (int i = 0; i < e.OldItems.Count; i++)
                        {
                            var removed = _items[e.OldStartingIndex];
                            removed.Detach();
                            _items.RemoveAt(e.OldStartingIndex);
                        }
                    }
                    break;

                case NotifyCollectionChangedAction.Replace:
                    if (e.NewItems != null)
                    {
                        for (int i = 0; i < e.NewItems.Count; i++)
                        {
                            var index = e.NewStartingIndex + i;
                            _items[index].Detach();
                            _items[index] = new QueueItemViewModel((PendingMessage)e.NewItems[i]);
                        }
                    }
                    break;

                case NotifyCollectionChangedAction.Move:
                    _items.Move(e.OldStartingIndex, e.NewStartingIndex);
                    break;

                case NotifyCollectionChangedAction.Reset:
                    RebuildItems();
                    break;
            }

            Reindex();
            UpdateVisibility();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void RebuildItems()
        {
            foreach (var item in _items)
                item.Detach();
            _items.Clear();

            foreach (var message in _messages)
                _items.Add(new QueueItemViewModel(message));
        }

        private void Reindex()
        {
            QueuedLabel.Text = "Queued messages (" + _messages.Count + ")";
        }

        private void UpdateVisibility()
        {
            Visibility = _messages.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static PendingMessage? ItemOf(object sender) =>
            (sender as FrameworkElement)?.DataContext is QueueItemViewModel item ? item.Message : null;

        private void OnMoveUp(object sender, RoutedEventArgs e)
        {
            var item = ItemOf(sender);
            if (item == null) return;
            int index = _messages.IndexOf(item);
            if (index <= 0) return;
            _messages.Move(index, index - 1);
        }

        private void OnMoveDown(object sender, RoutedEventArgs e)
        {
            var item = ItemOf(sender);
            if (item == null) return;
            int index = _messages.IndexOf(item);
            if (index < 0 || index >= _messages.Count - 1) return;
            _messages.Move(index, index + 1);
        }

        private void OnDelete(object sender, RoutedEventArgs e)
        {
            var item = ItemOf(sender);
            if (item != null)
                _messages.Remove(item);
        }

        private void OnSteer(object sender, RoutedEventArgs e)
        {
            var item = ItemOf(sender);
            if (item == null) return;
            if (item.Delivery == PendingDelivery.Steer)
            {
                item.Delivery = PendingDelivery.Queue;
            }
            else
            {
                item.Delivery = PendingDelivery.Steer;
                SteerRequested?.Invoke(item);
            }
        }

        private void OnExpandToggle(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is QueueItemViewModel item)
                item.IsExpanded = !item.IsExpanded;
        }

        private void OnClearAll(object sender, RoutedEventArgs e)
        {
            _messages.Clear();
        }
    }
}
