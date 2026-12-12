using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Agent.Toolkit.Wpf.Controls.Chat;
using Agent.Core.Models;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// Reusable chat message list: renders a collection of <see cref="ChatMessage"/> entries
    /// (user/agent text, tool calls, questions, sub-agents, code blocks) with auto-scroll,
    /// per-message copy and question answering. The host drives it through <see cref="Messages"/>
    /// and the <see cref="CopyMessageRequested"/>/<see cref="QuestionAnswered"/>/<see cref="QuestionSkipped"/>
    /// events, so the control stays free of agent/domain logic.
    /// </summary>
    public partial class ChatMessagesControl : UserControl
    {
        /// <summary>Answer text stored when the user explicitly skips a question.</summary>
        public const string SkipAnswerText = "User skipped the question.";

        private const double AutoScrollThreshold = 1.0;

        private ObservableCollection<ChatMessage> _messages = new ObservableCollection<ChatMessage>();
        private ICollectionView? _view;
        private bool _autoScroll = true;
        private readonly object _syncRoot = new object();

        public ChatMessagesControl()
        {
            InitializeComponent();
            AttachView(_messages);
            AddHandler(ChatMessageCard.CopyRequestedEvent, new RoutedEventHandler(OnCopyRequested));
            AddHandler(ChatMessageCard.QuestionAnsweredEvent, new RoutedEventHandler(OnQuestionAnswered));
            AddHandler(ChatMessageCard.QuestionSkippedEvent, new RoutedEventHandler(OnQuestionSkipped));
            AddHandler(ChatMessageCard.ApprovalDecidedEvent, new RoutedEventHandler(OnApprovalDecided));
            AddHandler(ChatMessageCard.CheckpointRestoreRequestedEvent, new RoutedEventHandler(OnCheckpointRestoreRequested));
            AddHandler(ChatMessageCard.DiffOpenRequestedEvent, new RoutedEventHandler(OnDiffOpenRequested));
        }

        /// <summary>
        /// Dependency property controlling whether each message shows its timestamp.
        /// Defaults to true, so timestamps are shown unless explicitly disabled in XAML.
        /// </summary>
        public static readonly DependencyProperty ShowTimestampProperty =
            DependencyProperty.Register(
                nameof(ShowTimestamp),
                typeof(bool),
                typeof(ChatMessagesControl),
                new PropertyMetadata(true));

        /// <summary>Gets or sets whether each message shows its timestamp.</summary>
        public bool ShowTimestamp
        {
            get => (bool)GetValue(ShowTimestampProperty);
            set => SetValue(ShowTimestampProperty, value);
        }

        /// <summary>The message collection rendered by this control. Assign an existing collection to share it.</summary>
        public ObservableCollection<ChatMessage> Messages
        {
            get => _messages;
            set
            {
                if (ReferenceEquals(_messages, value)) return;
                AttachView(value ?? new ObservableCollection<ChatMessage>());
            }
        }

        /// <summary>Optional predicate used to hide messages from the list (e.g. the pinned header message).</summary>
        public Func<ChatMessage, bool>? Filter { get; set; }

        /// <summary>Raised when the user clicks the copy button of a message; the host formats and copies it.</summary>
        public event EventHandler<ChatMessage>? CopyMessageRequested;

        /// <summary>Raised after the user picked a question answer; <see cref="QuestionPayload.Answer"/> is already set.</summary>
        public event EventHandler<ChatMessage>? QuestionAnswered;

        /// <summary>Raised after the user skipped a question; <see cref="QuestionPayload.Answer"/>/IsSkipped are already set.</summary>
        public event EventHandler<ChatMessage>? QuestionSkipped;

        /// <summary>Raised after the user approved or rejected a pending tool call; <see cref="ApprovalPayload.Decision"/> is already set.</summary>
        public event EventHandler<ChatMessage>? ApprovalDecided;

        /// <summary>Raised when the user clicks the Restore button of a checkpoint indicator.</summary>
        public event EventHandler<ChatMessage>? CheckpointRestoreRequested;

        /// <summary>Raised when the user clicks the diff button of a checkpoint indicator.</summary>
        public event EventHandler<ChatMessage>? DiffOpenRequested;

        /// <summary>Appends a message and, when auto-scroll is enabled, scrolls to the end.</summary>
        public void Append(ChatMessage message)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => Append(message)));
                return;
            }
            _messages.Add(message);
            if (_autoScroll)
                ChatScroll.ScrollToEnd();
        }

        /// <summary>Removes a message from the list.</summary>
        public void Remove(ChatMessage message) => _messages.Remove(message);

        /// <summary>Clears the list.</summary>
        public void Clear() => _messages.Clear();

        /// <summary>Scrolls the list to the bottom and re-arms auto-scroll.</summary>
        public void ScrollToEnd()
        {
            _autoScroll = true;
            ChatScroll.ScrollToEnd();
        }

        /// <summary>Re-applies <see cref="Filter"/> to the visible list.</summary>
        public void RefreshFilter() => _view?.Refresh();

        /// <summary>
        /// Rebuilds the visible message containers so the item templates and their converters
        /// (notably the Markdown renderer) run again. Used when the host switches the Markdown
        /// render mode and already-drawn cards must re-render in the new style. Unlike
        /// <see cref="RefreshFilter"/>, this actually regenerates the card visuals: a plain
        /// <see cref="ICollectionView.Refresh"/> only re-applies sorting/filtering and does not
        /// re-run binding converters on existing containers.
        /// </summary>
        public void RefreshCards()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(RefreshCards));
                return;
            }

            if (_view == null)
                return;

            bool scrollToEnd = _autoScroll;
            double offset = ChatScroll.VerticalOffset;

            // Detaching and re-attaching the same collection view forces the ItemsControl to
            // regenerate every container, which re-applies the item templates and re-runs the
            // Markdown binding converters.
            ChatList.ItemsSource = null;
            ChatList.ItemsSource = _view;

            // Restore the reading position once the rebuilt containers have been measured.
            Action restore = () =>
            {
                if (scrollToEnd)
                    ScrollToEnd();
                else
                    ChatScroll.ScrollToVerticalOffset(offset);
            };
            Dispatcher.BeginInvoke(restore, System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void AttachView(ObservableCollection<ChatMessage> messages)
        {
            if (_messages != null)
                _messages.CollectionChanged -= OnMessagesCollectionChanged;

            _messages = messages ?? new ObservableCollection<ChatMessage>();
            BindingOperations.EnableCollectionSynchronization(_messages, _syncRoot);
            _view = CollectionViewSource.GetDefaultView(_messages);
            _view.Filter = FilterPredicate;
            ChatList.ItemsSource = _view;

            _messages.CollectionChanged += OnMessagesCollectionChanged;
        }

        private void OnMessagesCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Add || !_autoScroll)
                return;

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => ChatScroll.ScrollToEnd()));
                return;
            }

            ChatScroll.ScrollToEnd();
        }

        private bool FilterPredicate(object item)
        {
            if (Filter == null) return true;
            return item is ChatMessage message && Filter(message);
        }

        private void OnChatScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            bool atBottom = ChatScroll.VerticalOffset >= ChatScroll.ScrollableHeight - AutoScrollThreshold;
            if (atBottom)
            {
                _autoScroll = true;
            }
            else if (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0)
            {
                _autoScroll = false;
            }
            if (e.ExtentHeightChange > 0 && _autoScroll)
            {
                ChatScroll.ScrollToEnd();
            }
        }

        /// <summary>
        /// Forwards the mouse wheel from the code block's horizontal-only ScrollViewer to its parent,
        /// so hovering over a code block still scrolls the message list vertically.
        /// </summary>
        private void OnCodeScrollPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled)
                return;

            e.Handled = true;

            var parent = (sender as FrameworkElement)?.Parent as UIElement;
            if (parent == null)
                return;

            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = MouseWheelEvent,
                Source = parent
            });
        }

        private void OnCopyRequested(object sender, RoutedEventArgs e)
        {
            if (e is ChatMessageRoutedEventArgs args && args.Message != null)
                CopyMessageRequested?.Invoke(this, args.Message);
        }

        private void OnQuestionAnswered(object sender, RoutedEventArgs e)
        {
            if (e is ChatMessageRoutedEventArgs args && args.Message != null)
                QuestionAnswered?.Invoke(this, args.Message);
        }

        private void OnQuestionSkipped(object sender, RoutedEventArgs e)
        {
            if (e is ChatMessageRoutedEventArgs args && args.Message != null)
                QuestionSkipped?.Invoke(this, args.Message);
        }

        private void OnApprovalDecided(object sender, RoutedEventArgs e)
        {
            if (e is ChatMessageRoutedEventArgs args && args.Message != null)
                ApprovalDecided?.Invoke(this, args.Message);
        }

        private void OnCheckpointRestoreRequested(object sender, RoutedEventArgs e)
        {
            if (e is ChatMessageRoutedEventArgs args && args.Message != null)
                CheckpointRestoreRequested?.Invoke(this, args.Message);
        }

        private void OnDiffOpenRequested(object sender, RoutedEventArgs e)
        {
            if (e is ChatMessageRoutedEventArgs args && args.Message != null)
                DiffOpenRequested?.Invoke(this, args.Message);
        }
    }
}
