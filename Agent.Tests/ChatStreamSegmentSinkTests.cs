using System;
using System.Collections.Generic;
using Agent.Core.Services;
using NUnit.Framework;

namespace Agent.Tests
{
    [TestFixture]
    public class ChatStreamSegmentSinkTests
    {
        private static ChatStreamSegmentEventArgs Text(ChatStreamSegmentKind kind, string id, string text)
            => new ChatStreamSegmentEventArgs
            {
                Kind = kind,
                Event = ChatStreamSegmentEventKind.Text,
                SegmentId = id,
                Text = text
            };

        private static ChatStreamSegmentEventArgs Closed(ChatStreamSegmentKind kind, string id, string text)
            => new ChatStreamSegmentEventArgs
            {
                Kind = kind,
                Event = ChatStreamSegmentEventKind.Closed,
                SegmentId = id,
                Text = text
            };

        [Test]
        public void Text_CoalescesToLatestPerSegment()
        {
            var applied = new List<ChatStreamSegmentEventArgs>();
            using (var sink = new ChatStreamSegmentSink(applied.Add, TimeSpan.FromSeconds(10)))
            {
                sink.Push(Text(ChatStreamSegmentKind.Content, "c1", "a"));
                sink.Push(Text(ChatStreamSegmentKind.Content, "c1", "ab"));
                sink.Push(Text(ChatStreamSegmentKind.Content, "c1", "abc"));
                sink.Flush();
            }

            Assert.That(applied.Count, Is.EqualTo(1));
            Assert.That(applied[0].Text, Is.EqualTo("abc"));
        }

        [Test]
        public void Boundary_FlushesPendingTextFirst()
        {
            var applied = new List<ChatStreamSegmentEventArgs>();
            using (var sink = new ChatStreamSegmentSink(applied.Add, TimeSpan.FromSeconds(10)))
            {
                sink.Push(Text(ChatStreamSegmentKind.Content, "c1", "a"));
                sink.Push(Text(ChatStreamSegmentKind.Content, "c1", "ab"));
                sink.Push(Closed(ChatStreamSegmentKind.Content, "c1", "ab"));
            }

            Assert.That(applied.Count, Is.EqualTo(2));
            Assert.That(applied[0].Event, Is.EqualTo(ChatStreamSegmentEventKind.Text));
            Assert.That(applied[0].Text, Is.EqualTo("ab"));
            Assert.That(applied[1].Event, Is.EqualTo(ChatStreamSegmentEventKind.Closed));
            Assert.That(applied[1].Text, Is.EqualTo("ab"));
        }

        [Test]
        public void DifferentSegments_KeepLatestEach()
        {
            var applied = new List<ChatStreamSegmentEventArgs>();
            using (var sink = new ChatStreamSegmentSink(applied.Add, TimeSpan.FromSeconds(10)))
            {
                sink.Push(Text(ChatStreamSegmentKind.Reasoning, "r1", "t1"));
                sink.Push(Text(ChatStreamSegmentKind.Reasoning, "r1", "t12"));
                sink.Push(Text(ChatStreamSegmentKind.Content, "c1", "a"));
                sink.Flush();
            }

            Assert.That(applied.Count, Is.EqualTo(2));
            Assert.That(applied[0].Kind, Is.EqualTo(ChatStreamSegmentKind.Reasoning));
            Assert.That(applied[0].Text, Is.EqualTo("t12"));
            Assert.That(applied[1].Kind, Is.EqualTo(ChatStreamSegmentKind.Content));
            Assert.That(applied[1].Text, Is.EqualTo("a"));
        }

        [Test]
        public void Dispose_ClearsPendingText_ButBoundaryStillApplies()
        {
            var applied = new List<ChatStreamSegmentEventArgs>();
            var sink = new ChatStreamSegmentSink(applied.Add, TimeSpan.FromSeconds(10));

            sink.Push(Text(ChatStreamSegmentKind.Content, "c1", "a"));
            sink.Dispose();
            sink.Push(Closed(ChatStreamSegmentKind.Content, "c1", "final"));

            Assert.That(applied.Count, Is.EqualTo(1));
            Assert.That(applied[0].Event, Is.EqualTo(ChatStreamSegmentEventKind.Closed));
            Assert.That(applied[0].Text, Is.EqualTo("final"));
        }
    }
}
