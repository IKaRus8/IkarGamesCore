using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class SchedulerExampleTests
    {
        [Test]
        public void RunsDeadlineAndDelayOnceAfterAdvancingTheUtcClock()
        {
            var utc = new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var scheduler = new Scheduler(() => utc);
            var calls = new List<string>();
            scheduler.ScheduleAt(utc.AddSeconds(8), () => calls.Add("deadline"));
            scheduler.ScheduleAfter(TimeSpan.FromSeconds(3), () => calls.Add("delay"));

            scheduler.RunDue();
            Assert.That(calls, Is.Empty);

            utc = utc.AddSeconds(3);
            scheduler.RunDue();
            scheduler.RunDue();
            Assert.That(calls, Is.EqualTo(new[] { "delay" }));

            utc = utc.AddSeconds(5);
            scheduler.RunDue();
            scheduler.RunDue();
            Assert.That(calls, Is.EqualTo(new[] { "delay", "deadline" }));
        }

        [Test]
        public void OwnerCancellationRemovesPendingWorkBeforeItIsDue()
        {
            var utc = new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var scheduler = new Scheduler(() => utc);
            using var owner = new CancellationTokenSource();
            var calls = new List<string>();
            scheduler.ScheduleAfter(TimeSpan.FromMinutes(1), () => calls.Add("owner"), owner.Token);
            scheduler.ScheduleAfter(TimeSpan.FromMinutes(1), () => calls.Add("independent"));

            owner.Cancel();
            scheduler.ScheduleAt(utc, () => calls.Add("canceled before scheduling"), owner.Token);
            Assert.That(scheduler.PendingCount, Is.EqualTo(1));

            utc = utc.AddMinutes(1);
            scheduler.RunDue();
            Assert.That(calls, Is.EqualTo(new[] { "independent" }));
        }

        [Test]
        public void ReentrantRunCannotRepeatAnExecutingCallback()
        {
            var utc = new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var scheduler = new Scheduler(() => utc);
            var calls = new List<string>();
            scheduler.ScheduleAt(utc, () =>
            {
                calls.Add("outer");
                scheduler.ScheduleAt(utc, () => calls.Add("added"));
                scheduler.RunDue();
            });
            scheduler.ScheduleAt(utc, () => calls.Add("queued"));

            scheduler.RunDue();
            scheduler.RunDue();

            Assert.That(calls, Is.EqualTo(new[] { "outer", "queued", "added" }));
            Assert.That(scheduler.PendingCount, Is.Zero);
        }

        [Test]
        public void FailedCallbackStaysRemovedAndRemainingWorkCanRun()
        {
            var utc = new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var scheduler = new Scheduler(() => utc);
            var calls = new List<string>();
            scheduler.ScheduleAt(utc, () => throw new InvalidOperationException("Callback failed."));
            scheduler.ScheduleAt(utc, () => calls.Add("remaining"));

            Assert.Throws<InvalidOperationException>(scheduler.RunDue);
            scheduler.RunDue();

            Assert.That(calls, Is.EqualTo(new[] { "remaining" }));
            Assert.That(scheduler.PendingCount, Is.Zero);
        }

        private sealed class Scheduler
        {
            private readonly Func<DateTimeOffset> _utcNow;
            private readonly List<Work> _pending = new();

            public Scheduler(Func<DateTimeOffset> utcNow) => _utcNow = utcNow;

            public int PendingCount
            {
                get
                {
                    lock (_pending)
                        return _pending.Count;
                }
            }

            public void ScheduleAfter(TimeSpan delay, Action callback, CancellationToken cancellationToken = default) =>
                ScheduleAt(_utcNow() + delay, callback, cancellationToken);

            public void ScheduleAt(DateTimeOffset deadline, Action callback, CancellationToken cancellationToken = default)
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                var work = new Work(deadline.ToUniversalTime(), callback, cancellationToken);
                lock (_pending)
                {
                    _pending.Add(work);
                    work.Registration = cancellationToken.Register(() => Remove(work));
                }
            }

            public void RunDue()
            {
                var now = _utcNow();
                Work[] due;
                lock (_pending)
                    due = _pending.Where(work => work.Deadline <= now).OrderBy(work => work.Deadline).ToArray();

                foreach (var work in due)
                {
                    if (!Remove(work))
                        continue;

                    work.Registration.Dispose();
                    if (!work.Token.IsCancellationRequested)
                        work.Callback();
                }
            }

            private bool Remove(Work work)
            {
                lock (_pending)
                    return _pending.Remove(work);
            }

            private sealed class Work
            {
                public readonly DateTimeOffset Deadline;
                public readonly Action Callback;
                public readonly CancellationToken Token;
                public CancellationTokenRegistration Registration;

                public Work(DateTimeOffset deadline, Action callback, CancellationToken token)
                {
                    Deadline = deadline;
                    Callback = callback;
                    Token = token;
                }
            }
        }
    }
}
