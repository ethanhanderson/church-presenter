using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Contract tests for <see cref="MacroDeferredEffects"/> on a manual <see cref="TimeProvider"/> (C802).</summary>
[TestClass]
public sealed class MacroDeferredEffectsTests
{
    [TestMethod]
    public void Schedule_runs_the_effect_once_after_the_delay()
    {
        ManualTimeProvider time = new();
        MacroDeferredEffects effects = new(time);
        int runs = 0;

        effects.Schedule("prop:a", TimeSpan.FromSeconds(5), _ => { runs++; return Task.CompletedTask; });
        time.Advance(TimeSpan.FromSeconds(4));
        Assert.AreEqual(0, runs);

        time.Advance(TimeSpan.FromSeconds(1));
        time.Advance(TimeSpan.FromSeconds(30));
        Assert.AreEqual(1, runs);
        Assert.IsFalse(effects.Cancel("prop:a"), "A fired effect is no longer pending.");
    }

    [TestMethod]
    public void Schedule_with_the_same_key_replaces_the_pending_effect()
    {
        ManualTimeProvider time = new();
        MacroDeferredEffects effects = new(time);
        List<string> ran = [];

        effects.Schedule("prop:a", TimeSpan.FromSeconds(5), _ => { ran.Add("first"); return Task.CompletedTask; });
        effects.Schedule("prop:a", TimeSpan.FromSeconds(10), _ => { ran.Add("second"); return Task.CompletedTask; });
        time.Advance(TimeSpan.FromSeconds(20));

        Assert.AreSequenceEqual(new[] { "second" }, ran);
    }

    [TestMethod]
    public void Cancel_stops_one_key_and_CancelAll_stops_the_rest()
    {
        ManualTimeProvider time = new();
        MacroDeferredEffects effects = new(time);
        int runs = 0;
        Func<CancellationToken, Task> effect = _ => { runs++; return Task.CompletedTask; };
        effects.Schedule("a", TimeSpan.FromSeconds(1), effect);
        effects.Schedule("b", TimeSpan.FromSeconds(1), effect);
        effects.Schedule("c", TimeSpan.FromSeconds(1), effect);

        Assert.IsTrue(effects.Cancel("a"));
        Assert.IsFalse(effects.Cancel("a"));
        Assert.IsFalse(effects.Cancel("missing"));
        Assert.AreEqual(2, effects.CancelAll());
        Assert.AreEqual(0, effects.CancelAll());
        time.Advance(TimeSpan.FromSeconds(10));

        Assert.AreEqual(0, runs);
    }

    [TestMethod]
    public async Task A_throwing_effect_is_dropped_and_Schedule_never_throws()
    {
        ManualTimeProvider time = new();
        MacroDeferredEffects effects = new(time);
        TaskCompletionSource second = new(TaskCreationOptions.RunContinuationsAsynchronously);

        effects.Schedule("bad", TimeSpan.FromSeconds(1), _ => throw new InvalidOperationException("boom"));
        effects.Schedule("bad-async", TimeSpan.FromSeconds(1), async _ =>
        {
            await Task.Yield();
            throw new InvalidOperationException("boom");
        });
        effects.Schedule("good", TimeSpan.FromSeconds(1), _ => { second.SetResult(); return Task.CompletedTask; });
        effects.Schedule("negative", TimeSpan.FromSeconds(-3), _ => Task.CompletedTask);
        effects.Schedule(null!, TimeSpan.FromSeconds(1), _ => Task.CompletedTask);
        effects.Schedule("null-effect", TimeSpan.FromSeconds(1), null!);
        time.Advance(TimeSpan.FromSeconds(2));

        await second.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public void The_effect_receives_a_token_that_is_not_cancelled_while_it_runs()
    {
        ManualTimeProvider time = new();
        MacroDeferredEffects effects = new(time);
        bool? cancelled = null;

        effects.Schedule("a", TimeSpan.FromSeconds(1), token => { cancelled = token.IsCancellationRequested; return Task.CompletedTask; });
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.AreEqual(false, cancelled);
    }

    [TestMethod]
    public void Cancel_replace_and_CancelAll_cancel_the_token_of_a_running_effect()
    {
        ManualTimeProvider time = new();
        MacroDeferredEffects effects = new(time);
        Dictionary<string, CancellationToken> tokens = [];
        Func<string, Func<CancellationToken, Task>> running = name => token =>
        {
            tokens[name] = token;
            return Task.Delay(Timeout.Infinite, token);
        };

        effects.Schedule("cancel", TimeSpan.FromSeconds(1), running("cancel"));
        effects.Schedule("replace", TimeSpan.FromSeconds(1), running("replace"));
        effects.Schedule("all-1", TimeSpan.FromSeconds(1), running("all-1"));
        effects.Schedule("all-2", TimeSpan.FromSeconds(1), running("all-2"));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.AreEqual(4, tokens.Count);
        Assert.IsTrue(tokens.Values.All(token => !token.IsCancellationRequested));

        Assert.IsTrue(effects.Cancel("cancel"), "A running effect is still held.");
        Assert.IsTrue(tokens["cancel"].IsCancellationRequested);

        effects.Schedule("replace", TimeSpan.FromSeconds(5), _ => Task.CompletedTask);
        Assert.IsTrue(tokens["replace"].IsCancellationRequested);

        Assert.AreEqual(3, effects.CancelAll());
        Assert.IsTrue(tokens["all-1"].IsCancellationRequested);
        Assert.IsTrue(tokens["all-2"].IsCancellationRequested);
        Assert.AreEqual(0, effects.CancelAll());
    }

    [TestMethod]
    public void A_negative_or_infinite_delay_schedules_nothing_and_a_zero_delay_fires_at_once()
    {
        ManualTimeProvider time = new();
        MacroDeferredEffects effects = new(time);
        int runs = 0;
        Func<CancellationToken, Task> effect = _ => { runs++; return Task.CompletedTask; };

        effects.Schedule("neg", TimeSpan.FromSeconds(-1), effect);
        effects.Schedule("inf", Timeout.InfiniteTimeSpan, effect);
        Assert.AreEqual(0, effects.CancelAll());

        effects.Schedule("zero", TimeSpan.Zero, effect);
        time.Advance(TimeSpan.Zero);
        Assert.AreEqual(1, runs);
    }

    [TestMethod]
    public async Task Parallel_schedule_cancel_and_fire_end_with_no_pending_entries_and_no_exception()
    {
        MacroDeferredEffects effects = new(TimeProvider.System);
        int completed = 0;

        Parallel.For(0, 2000, i =>
        {
            string key = "k" + (i % 7);
            switch (i % 3)
            {
                case 0:
                    effects.Schedule(key, TimeSpan.FromMilliseconds(i % 3), async token =>
                    {
                        await Task.Delay(1, CancellationToken.None);
                        token.ThrowIfCancellationRequested();
                        Interlocked.Increment(ref completed);
                    });
                    break;
                case 1:
                    _ = effects.Cancel(key);
                    break;
                default:
                    effects.Schedule(key, TimeSpan.Zero, _ => Task.CompletedTask);
                    break;
            }
        });

        await Task.Delay(300);
        _ = effects.CancelAll();
        await Task.Delay(100);
        Assert.AreEqual(0, effects.CancelAll());
    }

    [TestMethod]
    public void A_time_provider_that_throws_leaves_no_entry_and_Schedule_does_not_throw()
    {
        MacroDeferredEffects effects = new(new ThrowingTimeProvider());

        effects.Schedule("a", TimeSpan.FromSeconds(1), _ => Task.CompletedTask);

        Assert.AreEqual(0, effects.CancelAll());
    }

    private sealed class ThrowingTimeProvider : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            throw new InvalidOperationException("no timers");
    }
}

/// <summary>A <see cref="TimeProvider"/> whose timers fire only when a test calls <see cref="Advance"/>.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>The number of timers that are neither fired nor disposed.</summary>
    public int PendingTimers
    {
        get
        {
            lock (_timers)
                return _timers.Count(timer => !timer.Disposed && !timer.Fired);
        }
    }

    /// <summary>Completes when at least <paramref name="count"/> timers are pending. Fails the test after five seconds.</summary>
    public async Task WaitForPendingTimersAsync(int count)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (PendingTimers < count)
        {
            Assert.IsTrue(DateTime.UtcNow < deadline, $"fewer than {count} timers became pending");
            await Task.Yield();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ManualTimer timer = new(callback, state, _now + dueTime);
        lock (_timers)
            _timers.Add(timer);

        return timer;
    }

    public void Advance(TimeSpan by)
    {
        _now += by;
        ManualTimer[] due;
        lock (_timers)
            due = _timers.Where(timer => !timer.Disposed && !timer.Fired && timer.DueAt <= _now).ToArray();

        foreach (ManualTimer timer in due)
            timer.Fire();
    }

    private sealed class ManualTimer(TimerCallback callback, object? state, DateTimeOffset dueAt) : ITimer
    {
        public DateTimeOffset DueAt { get; } = dueAt;

        public bool Disposed { get; private set; }

        public bool Fired { get; private set; }

        public void Fire()
        {
            Fired = true;
            callback(state);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
