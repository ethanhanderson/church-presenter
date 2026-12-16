using System.Collections.Concurrent;
using System.Threading.Channels;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The MIDI input consumer (C809): port message, resolver, then a Midi macro start. Enforces I171 and the flow rule of I161.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class ControlInputServiceTests
{
    // A ceiling for a broken test only; every wait completes on a signal from a fake, never on elapsed time.
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
    private static readonly AsyncLocal<string?> CallerFlow = new();

    private static ControlSettings PadSettings(params string[] inputs) => new()
    {
        MidiInputDeviceIds = inputs,
        MidiBindings =
        [
            new MidiMacroBinding(null, null, MidiInputKind.NoteOn, 60, "intro"),
            new MidiMacroBinding(null, null, MidiInputKind.NoteOn, 61, "outro"),
            new MidiMacroBinding(null, null, MidiInputKind.ControlChange, 7, "fader"),
        ],
    };

    private static MidiInputMessage Note(int number, int velocity = 100) => new("pad", MidiInputKind.NoteOn, 1, number, velocity);

    private static MidiInputMessage Fader(int value) => new("pad", MidiInputKind.ControlChange, 1, 7, value);

    private static ControlInputService Create(FakePorts ports, FakeSettings settings, SignallingEngine engine, IControlInputResolver? resolver = null) =>
        new(resolver ?? new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty)), ports, settings, engine);

    [TestMethod]
    public async Task A_bound_note_starts_its_macro_with_the_Midi_trigger_and_detail()
    {
        var ports = new FakePorts();
        var engine = new SignallingEngine();
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("pad")), engine);

        await service.StartAsync();
        ports.Raise(Note(60, 0));
        ports.Raise(Note(60, 90));
        MacroRunRequest request = await engine.NextAsync();
        ports.Raise(Note(61));

        Assert.AreEqual(new MacroRunRequest("intro", MacroTriggerKind.Midi, "NoteOn:1:60"), request);
        Assert.AreEqual("outro", (await engine.NextAsync()).MacroId, "velocity 0 started nothing in between");
        CollectionAssert.AreEqual(new[] { "pad" }, ports.Opened.Single().ToArray());
    }

    [TestMethod]
    public async Task A_burst_of_control_changes_starts_only_its_edges()
    {
        var ports = new FakePorts();
        var engine = new SignallingEngine();
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("pad")), engine);

        await service.StartAsync();
        foreach (int value in new[] { 10, 30, 70, 90, 127, 100, 40, 20, 64, 127 })
            ports.Raise(Fader(value));

        ports.Raise(Note(61));

        Assert.AreEqual("fader", (await engine.NextAsync()).MacroId);
        Assert.AreEqual("fader", (await engine.NextAsync()).MacroId);
        Assert.AreEqual("outro", (await engine.NextAsync()).MacroId, "exactly two edges in ten values");
    }

    [TestMethod]
    public async Task I171_a_removed_device_starts_its_control_change_state_again_from_zero()
    {
        var ports = new FakePorts();
        var engine = new SignallingEngine();
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("pad")), engine);

        await service.StartAsync();
        ports.Raise(Fader(100));
        Assert.AreEqual("fader", (await engine.NextAsync()).MacroId);
        ports.Raise(Fader(100));
        ports.RaiseRemoved("PAD");
        ports.Raise(Fader(100));
        ports.Raise(Note(61));

        Assert.AreEqual("fader", (await engine.NextAsync()).MacroId, "the held value fired again after the removal");
        Assert.AreEqual("outro", (await engine.NextAsync()).MacroId);
    }

    [TestMethod]
    public async Task I171_a_device_the_settings_stop_listening_to_starts_again_from_zero()
    {
        var ports = new FakePorts();
        var engine = new SignallingEngine();
        var settings = new FakeSettings(PadSettings("pad"));
        using ControlInputService service = Create(ports, settings, engine);

        await service.StartAsync();
        ports.Raise(Fader(100));
        Assert.AreEqual("fader", (await engine.NextAsync()).MacroId);
        settings.Raise(PadSettings("keys"));
        await ports.WaitForOpenAsync("keys");
        ports.Raise(Fader(100));

        Assert.AreEqual("fader", (await engine.NextAsync()).MacroId);
    }

    [TestMethod]
    public async Task A_second_start_does_nothing_and_a_settings_change_reopens_the_inputs()
    {
        var ports = new FakePorts();
        var settings = new FakeSettings(PadSettings("pad"));
        using ControlInputService service = Create(ports, settings, new SignallingEngine());

        await service.StartAsync();
        await service.StartAsync();
        settings.Raise(PadSettings("pad", "keys"));
        await ports.WaitForOpenAsync("pad,keys");

        Assert.HasCount(2, ports.Opened, "one open at start, one for the change; the second start opened nothing");
    }

    [TestMethod]
    public async Task Settings_changes_open_one_at_a_time_and_the_latest_wins()
    {
        var ports = new FakePorts();
        var settings = new FakeSettings(PadSettings("pad"));
        using ControlInputService service = Create(ports, settings, new SignallingEngine());
        await service.StartAsync();

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ports.Gate = gate.Task;
        settings.Raise(PadSettings("a"));
        await ports.WaitForOpenAsync("a");
        settings.Raise(PadSettings("b"));
        settings.Raise(PadSettings("c"));
        Assert.AreEqual(1, ports.MaxConcurrentOpens);
        gate.SetResult();
        await ports.WaitForOpenAsync("c");

        string[] opened = ports.Opened.Select(ids => string.Join(",", ids)).ToArray();
        CollectionAssert.AreEqual(new[] { "pad", "a", "c" }, opened, "b was replaced before it opened");
        Assert.AreEqual(1, ports.MaxConcurrentOpens);
    }

    [TestMethod]
    public async Task I161_the_macro_start_does_not_inherit_the_callers_execution_context()
    {
        var ports = new FakePorts();
        var engine = new SignallingEngine();
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("pad")), engine);

        CallerFlow.Value = "caller";
        await service.StartAsync();
        ports.Raise(Note(60));
        await engine.NextAsync();

        Assert.IsNull(engine.FlowSeenAtStart.Single(), "the start ran with flow suppressed");
    }

    [TestMethod]
    public async Task A_message_that_fails_to_resolve_does_not_stop_later_messages()
    {
        var ports = new FakePorts();
        var engine = new SignallingEngine();
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("pad")), engine, new ThrowOnceResolver(new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty))));

        await service.StartAsync();
        ports.Raise(Note(60));
        ports.Raise(Note(61));

        Assert.AreEqual("outro", (await engine.NextAsync()).MacroId);
    }

    [TestMethod]
    public async Task A_port_that_cannot_open_inputs_does_not_fail_the_start()
    {
        var ports = new FakePorts { FailOpen = true };
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("gone")), new SignallingEngine());

        await service.StartAsync();

        Assert.HasCount(1, ports.Opened);
    }

    [TestMethod]
    public async Task A_dispose_during_the_settings_load_subscribes_to_nothing()
    {
        var ports = new FakePorts();
        var load = new TaskCompletionSource<ControlSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        var settings = new FakeSettings(PadSettings("pad")) { PendingLoad = load.Task };
        ControlInputService service = Create(ports, settings, new SignallingEngine());

        Task start = service.StartAsync();
        service.Dispose();
        load.SetResult(PadSettings("pad"));
        await start.WaitAsync(Wait);

        Assert.AreEqual(0, ports.Subscribers);
        Assert.AreEqual(0, settings.Subscribers);
        Assert.IsEmpty(ports.Opened);
    }

    [TestMethod]
    public async Task C819_an_absent_stored_input_is_replaced_by_a_present_input_with_the_same_name_and_resolves_as_the_stored_id()
    {
        var ports = new FakePorts { Devices = [("new-id", "Pad", true)] };
        var engine = new SignallingEngine();
        ControlSettings settings = new()
        {
            MidiInputDeviceIds = ["old-id"],
            MidiInputDeviceNames = new Dictionary<string, string> { ["old-id"] = "Pad" },
            MidiBindings = [new MidiMacroBinding("old-id", 1, MidiInputKind.NoteOn, 60, "intro")],
        };
        using ControlInputService service = Create(ports, new FakeSettings(settings), engine);

        await service.StartAsync();
        ports.Raise(new MidiInputMessage("new-id", MidiInputKind.NoteOn, 1, 60, 100));

        Assert.AreEqual("intro", (await engine.NextAsync()).MacroId, "the binding on the stored id matched the stand-in");
        CollectionAssert.AreEqual(new[] { "new-id" }, ports.Opened.Single().ToArray());
    }

    [TestMethod]
    public async Task C819_a_device_change_reopens_the_inputs_with_the_new_device_list()
    {
        var ports = new FakePorts();
        using ControlInputService service = Create(ports, new FakeSettings(new ControlSettings
        {
            MidiInputDeviceIds = ["old-id"],
            MidiInputDeviceNames = new Dictionary<string, string> { ["old-id"] = "Pad" },
        }), new SignallingEngine());

        await service.StartAsync();
        Task reopened = ports.WaitForOpenAsync("new-id");
        ports.Devices = [("new-id", "Pad", true)];
        ports.RaiseDevicesChanged();
        await reopened;

        CollectionAssert.AreEqual(new[] { "old-id" }, ports.Opened.First().ToArray(), "absent and unmatched at start: passed through");
    }

    [TestMethod]
    public async Task Learn_captures_the_first_learnable_message_with_its_device_name_and_starts_no_macro()
    {
        var ports = new FakePorts { Devices = [("pad", "Pad Controller", true)] };
        var engine = new SignallingEngine();
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("pad")), engine);
        await service.StartAsync();

        using MidiLearnSession learn = service.BeginLearn();
        ports.Raise(Note(60, 0));
        ports.Raise(Note(60, 100));
        MidiLearnResult result = await learn.Result.WaitAsync(Wait);
        ports.Raise(Note(61));

        Assert.AreEqual(new MidiLearnResult(Note(60, 100), "Pad Controller"), result, "a note off does not end learn");
        Assert.IsFalse(learn.IsActive);
        Assert.AreEqual("outro", (await engine.NextAsync()).MacroId, "the learned note started nothing; after learn, input fires again");
    }

    [TestMethod]
    public async Task Learn_still_tracks_the_control_change_edge_state_while_it_suppresses_starts()
    {
        var ports = new FakePorts();
        var engine = new SignallingEngine();
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("pad")), engine);
        await service.StartAsync();

        using (MidiLearnSession learn = service.BeginLearn())
        {
            ports.Raise(Fader(100));
            await learn.Result.WaitAsync(Wait);
        }

        ports.Raise(Fader(120));
        ports.Raise(Note(61));

        Assert.AreEqual("outro", (await engine.NextAsync()).MacroId, "120 after 100 is not an edge");
    }

    [TestMethod]
    public async Task Disposing_learn_cancels_its_result_and_a_new_learn_replaces_the_old_one()
    {
        var ports = new FakePorts();
        using ControlInputService service = Create(ports, new FakeSettings(PadSettings("pad")), new SignallingEngine());
        await service.StartAsync();

        MidiLearnSession first = service.BeginLearn();
        using MidiLearnSession second = service.BeginLearn();
        second.Dispose();
        MidiLearnSession afterDispose = service.BeginLearn();
        service.Dispose();

        await Assert.ThrowsAsync<TaskCanceledException>(() => first.Result);
        await Assert.ThrowsAsync<TaskCanceledException>(() => second.Result);
        await Assert.ThrowsAsync<TaskCanceledException>(() => afterDispose.Result);
        Assert.IsFalse(service.BeginLearn().IsActive, "a learn after Dispose ends at once");
    }

    private sealed class FakePorts : IMidiPortService    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _openedSignals = new(StringComparer.Ordinal);
        private EventHandler<MidiInputMessage>? _messageReceived;
        private EventHandler<string>? _deviceRemoved;
        private EventHandler? _devicesChanged;
        private int _concurrentOpens;
        private int _maxConcurrentOpens;

        public bool FailOpen { get; init; }

        public Task Gate { get; set; } = Task.CompletedTask;

        public ConcurrentQueue<IReadOnlyList<string>> Opened { get; } = new();

        public int MaxConcurrentOpens => Volatile.Read(ref _maxConcurrentOpens);

        public int Subscribers =>
            (_messageReceived?.GetInvocationList().Length ?? 0)
            + (_deviceRemoved?.GetInvocationList().Length ?? 0)
            + (_devicesChanged?.GetInvocationList().Length ?? 0);

        public event EventHandler<MidiInputMessage>? MessageReceived
        {
            add => _messageReceived += value;
            remove => _messageReceived -= value;
        }

        public event EventHandler<string>? DeviceRemoved
        {
            add => _deviceRemoved += value;
            remove => _deviceRemoved -= value;
        }

        public event EventHandler<string>? DeviceAdded
        {
            add { }
            remove { }
        }

        public event EventHandler? DevicesChanged
        {
            add => _devicesChanged += value;
            remove => _devicesChanged -= value;
        }

        public IReadOnlyList<(string DeviceId, string Name, bool IsInput)> Devices { get; set; } = [];

        public void RaiseDevicesChanged() => _devicesChanged?.Invoke(this, EventArgs.Empty);

        public void Raise(MidiInputMessage message) => _messageReceived?.Invoke(this, message);

        public void RaiseRemoved(string deviceId) => _deviceRemoved?.Invoke(this, deviceId);

        public Task WaitForOpenAsync(string ids) => Signal(ids).Task.WaitAsync(Wait);

        public async Task OpenInputsAsync(IReadOnlyList<string> deviceIds, CancellationToken cancellationToken = default)
        {
            int now = Interlocked.Increment(ref _concurrentOpens);
            InterlockedMax(now);
            Opened.Enqueue(deviceIds);
            Signal(string.Join(",", deviceIds)).TrySetResult();
            try
            {
                await Gate.ConfigureAwait(false);
                if (FailOpen)
                    throw new InvalidOperationException("no MIDI");
            }
            finally
            {
                Interlocked.Decrement(ref _concurrentOpens);
            }
        }

        public Task<bool> SendAsync(string deviceId, MidiMessageType message, int channel, int data1, int data2, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        private TaskCompletionSource Signal(string ids) => _openedSignals.GetOrAdd(ids, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        private void InterlockedMax(int value)
        {
            int seen;
            while (value > (seen = Volatile.Read(ref _maxConcurrentOpens)) && Interlocked.CompareExchange(ref _maxConcurrentOpens, value, seen) != seen)
            {
            }
        }
    }

    private sealed class FakeSettings(ControlSettings initial) : IControlSettingsStore
    {
        private EventHandler<ControlSettings>? _changed;

        public ControlSettings Current { get; private set; } = initial;

        public Task<ControlSettings>? PendingLoad { get; init; }

        public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

        public event EventHandler<ControlSettings>? Changed
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public void Raise(ControlSettings settings)
        {
            Current = settings;
            _changed?.Invoke(this, settings);
        }

        public Task<ControlSettings> LoadAsync(CancellationToken cancellationToken = default) => PendingLoad ?? Task.FromResult(Current);

        public Task SaveAsync(ControlSettings settings, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string> GetOrCreateApiTokenAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string> RegenerateApiTokenAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class ThrowOnceResolver(IControlInputResolver inner) : IControlInputResolver
    {
        private int _calls;

        public ControlInputTarget? ResolveMidi(MidiIndexMap map, int note, int intensity) => inner.ResolveMidi(map, note, intensity);

        public ControlInputTarget? ResolveMidiMessage(MidiInputMessage message, ControlSettings settings) =>
            Interlocked.Increment(ref _calls) == 1 ? throw new InvalidOperationException("bad map") : inner.ResolveMidiMessage(message, settings);

        public ControlInputTarget? ResolveDmx(DmxChannelMap map, int channel, byte value) => inner.ResolveDmx(map, channel, value);

        public ControlInputTarget? ResolveStreamDeckKey(string actionId, bool keyDown) => null;

        public void ResetDevice(string deviceId) => inner.ResetDevice(deviceId);
    }

    private sealed class SignallingEngine : IMacroAutomationService
    {
        private readonly Channel<MacroRunRequest> _started = Channel.CreateUnbounded<MacroRunRequest>();

        public ConcurrentQueue<string?> FlowSeenAtStart { get; } = new();

        public IReadOnlyList<MacroRunStatus> ActiveRuns => [];

        public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged { add { } remove { } }

        public Task<MacroRunRequest> NextAsync() => _started.Reader.ReadAsync().AsTask().WaitAsync(Wait);

        public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default)
        {
            FlowSeenAtStart.Enqueue(CallerFlow.Value);
            _started.Writer.TryWrite(request);
            return new MacroRunHandle(Guid.NewGuid(), "c", Task.FromResult(new MacroRunResult(Guid.NewGuid(), request.MacroId, "c", MacroRunOutcome.Completed, [])));
        }

        public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) => Start(request, cancellationToken).Completion;

        public bool Cancel(Guid runId) => false;

        public int CancelAll(string? macroId = null) => 0;
    }
}
