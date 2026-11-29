using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Agent.Core.Models;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// Lightweight UI wrapper for a queued <see cref="PendingMessage"/>. It keeps the
    /// expand/collapse state out of the UI-free core model while forwarding the properties the
    /// queue row binds to.
    /// </summary>
    public sealed class QueueItemViewModel : INotifyPropertyChanged
    {
        private readonly PendingMessage _message;
        private bool _isExpanded;

        public QueueItemViewModel(PendingMessage message)
        {
            _message = message ?? throw new ArgumentNullException(nameof(message));
            _message.PropertyChanged += OnMessagePropertyChanged;
        }

        public PendingMessage Message => _message;

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value)
                    return;

                _isExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsCollapsed));
            }
        }

        public bool IsCollapsed => !IsExpanded;

        public string Text => _message.Text;

        public string FirstLine => _message.FirstLine;

        public bool HasMoreLines => _message.HasMoreLines;

        public string AttachmentSummary => _message.AttachmentSummary;

        public bool HasAttachments => _message.HasAttachments;

        public bool CanSteer => _message.CanSteer;

        public PendingDelivery Delivery => _message.Delivery;

        public bool IsSteered => _message.IsSteered;

        public string DeliveryToolTip => _message.DeliveryToolTip;

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Stops forwarding property changes; call when the wrapper is discarded.</summary>
        public void Detach()
        {
            _message.PropertyChanged -= OnMessagePropertyChanged;
        }

        private void OnMessagePropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(PendingMessage.Text):
                    OnPropertyChanged(nameof(Text));
                    OnPropertyChanged(nameof(FirstLine));
                    OnPropertyChanged(nameof(HasMoreLines));
                    OnPropertyChanged(nameof(CanSteer));
                    break;

                case nameof(PendingMessage.Delivery):
                    OnPropertyChanged(nameof(Delivery));
                    OnPropertyChanged(nameof(IsSteered));
                    OnPropertyChanged(nameof(DeliveryToolTip));
                    break;

                case nameof(PendingMessage.Attachments):
                    OnPropertyChanged(nameof(AttachmentSummary));
                    OnPropertyChanged(nameof(HasAttachments));
                    OnPropertyChanged(nameof(CanSteer));
                    break;
            }
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
