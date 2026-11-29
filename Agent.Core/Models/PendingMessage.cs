using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Agent.Core.Models
{
    /// <summary>Delivery mode of a queued message (mirrors Cline's "queue" / "steer").</summary>
    public enum PendingDelivery
    {
        /// <summary>Normal FIFO order.</summary>
        Queue,

        /// <summary>Process before every queued item (jump the queue).</summary>
        Steer
    }

    /// <summary>
    /// A user message buffered while the agent is still running. UI-free: the queue control
    /// renders it via bindings (<see cref="Preview"/>, <see cref="DeliveryToolTip"/>), and the
    /// delivery icon is resolved by a view converter from <see cref="Delivery"/>.
    /// </summary>
    public sealed class PendingMessage : INotifyPropertyChanged
    {
        private string _text = "";
        private PendingDelivery _delivery = PendingDelivery.Queue;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Id { get; } = Guid.NewGuid().ToString("N");

        /// <summary>Editable message text.</summary>
        public string Text
        {
            get => _text;
            set
            {
                if (_text != value)
                {
                    _text = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(Preview));
                    OnPropertyChanged(nameof(FirstLine));
                    OnPropertyChanged(nameof(HasMoreLines));
                }
            }
        }

        /// <summary>Attachments captured at send time (data objects; safe to keep while queued).</summary>
        public IReadOnlyList<ChatAttachment> Attachments { get; set; } = new List<ChatAttachment>();

        /// <summary>Delivery mode; the queue pump prefers Steer items.</summary>
        public PendingDelivery Delivery
        {
            get => _delivery;
            set
            {
                if (_delivery != value)
                {
                    _delivery = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DeliveryToolTip));
                    OnPropertyChanged(nameof(IsSteered));
                }
            }
        }

        /// <summary>True when the queued message is steered (jumps the queue).</summary>
        public bool IsSteered => Delivery == PendingDelivery.Steer;

        public string Preview => string.IsNullOrWhiteSpace(Text)
            ? "(attachments only)"
            : Text.Replace('\r', ' ').Replace('\n', ' ').Trim();

        /// <summary>First non-empty line of <see cref="Text"/>, trimmed; empty when there is no text.</summary>
        public string FirstLine
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Text))
                    return "";

                foreach (var line in Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length > 0)
                        return trimmed;
                }

                return "";
            }
        }

        /// <summary>True when <see cref="Text"/> contains a line break and can be expanded.</summary>
        public bool HasMoreLines => Text.IndexOf('\r') >= 0 || Text.IndexOf('\n') >= 0;

        public bool HasAttachments => Attachments != null && Attachments.Count > 0;

        /// <summary>True when the queued message can be steered into the agent (v1: text-only, no attachments).</summary>
        public bool CanSteer => !HasAttachments && !string.IsNullOrWhiteSpace(Text);

        public string AttachmentSummary => HasAttachments ? "📎 " + Attachments.Count : "";

        public string DeliveryToolTip => Delivery == PendingDelivery.Steer
            ? "Steer: process next (jump the queue)"
            : "Queue: normal FIFO order";

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
