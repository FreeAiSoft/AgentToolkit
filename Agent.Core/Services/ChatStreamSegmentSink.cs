using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Agent.Core.Services
{
    /// <summary>
    /// Coalesces streamed segment events so the UI thread is not hammered with one update per
    /// provider chunk. <see cref="ChatStreamSegmentEventKind.Text"/> events carry the accumulated
    /// text of their segment, so only the latest Text per segment is kept; boundary events
    /// (Opened/Closed) flush immediately to preserve ordering. Pending Text events are also
    /// flushed on a periodic timer so live streaming still updates at a bounded rate.
    /// </summary>
    public sealed class ChatStreamSegmentSink : IDisposable
    {
        private readonly Action<ChatStreamSegmentEventArgs> _handler;
        private readonly TimeSpan _interval;
        private readonly SynchronizationContext _context;
        private readonly object _lock = new object();
        private readonly Dictionary<string, ChatStreamSegmentEventArgs> _pending =
            new Dictionary<string, ChatStreamSegmentEventArgs>();
        private Timer _timer;
        private bool _flushPosted;
        private bool _disposed;

        public ChatStreamSegmentSink(Action<ChatStreamSegmentEventArgs> handler, TimeSpan interval)
        {
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
            _interval = interval;
            _context = SynchronizationContext.Current;
        }

        public void Push(ChatStreamSegmentEventArgs e)
        {
            if (e == null)
                return;

            if (e.Event == ChatStreamSegmentEventKind.Text)
            {
                lock (_lock)
                {
                    if (_disposed)
                        return;

                    _pending[Key(e)] = e;
                    if (_timer == null)
                        _timer = new Timer(_ => ScheduleFlush(), null, _interval, _interval);
                }
                return;
            }

            // Boundary events always apply: they carry authoritative final state (Closed sets the
            // full text), so they must survive even after Dispose cleared coalesced Text events.
            FlushPending();
            _handler(e);
        }

        /// <summary>Applies any pending Text events immediately on the current thread.</summary>
        public void Flush()
        {
            FlushPending();
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                _timer?.Dispose();
                _timer = null;
                _pending.Clear();
            }
        }

        private void ScheduleFlush()
        {
            if (_disposed)
                return;

            if (_context == null)
            {
                FlushPending();
                return;
            }

            lock (_lock)
            {
                if (_disposed || _flushPosted)
                    return;
                _flushPosted = true;
            }

            _context.Post(_ =>
            {
                _flushPosted = false;
                FlushPending();
            }, null);
        }

        private void FlushPending()
        {
            List<ChatStreamSegmentEventArgs> items;
            lock (_lock)
            {
                if (_pending.Count == 0)
                {
                    _timer?.Dispose();
                    _timer = null;
                    return;
                }

                items = _pending.Values.ToList();
                _pending.Clear();
                _timer?.Dispose();
                _timer = null;
            }

            foreach (var e in items)
                _handler(e);
        }

        private static string Key(ChatStreamSegmentEventArgs e)
            => e.Kind + ":" + (e.SegmentId ?? "");
    }
}
