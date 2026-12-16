using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros.Handlers;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros.Handlers;

/// <summary>The midiOut handler contract (C809).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MidiOutMacroHandlerTests
{
    [TestMethod]
    public async Task An_absent_device_fails_the_step_with_DeviceAbsent_and_a_present_one_sends_once()
    {
        var ports = new FakeMidiPorts { Present = false };
        var handler = new MidiOutMacroHandler(ports, new FakeSettings());

        MacroStepResult absent = await handler.ExecuteAsync(new MidiOutAction("synth", MidiMessageType.NoteOn, 1, 60, 100) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());
        ports.Present = true;
        MacroStepResult sent = await handler.ExecuteAsync(new MidiOutAction("synth", MidiMessageType.ProgramChange, 16, 5, 99) { Id = "a2" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.DeviceAbsent, absent.Error);
        Assert.AreEqual(MacroStepOutcome.Succeeded, sent.Outcome);
        Assert.AreEqual("synth:ProgramChange:16:5:0", ports.Sent[^1], "ProgramChange sends Data2 as 0");
    }

    [TestMethod]
    public async Task A_note_on_sends_its_values_unchanged()
    {
        var ports = new FakeMidiPorts();

        MacroStepResult result = await new MidiOutMacroHandler(ports, new FakeSettings()).ExecuteAsync(new MidiOutAction("synth", MidiMessageType.NoteOn, 10, 36, 127) { Id = "a" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        CollectionAssert.AreEqual(new[] { "synth:NoteOn:10:36:127" }, ports.Sent);
    }

    [TestMethod]
    [DataRow(0, 60, 100, DisplayName = "channel 0")]
    [DataRow(17, 60, 100, DisplayName = "channel 17")]
    [DataRow(1, 128, 100, DisplayName = "data1 128")]
    [DataRow(1, 60, -1, DisplayName = "data2 -1")]
    public void An_out_of_range_value_is_InvalidParameter(int channel, int data1, int data2) =>
        Assert.AreEqual(MacroValidationError.InvalidParameter, new MidiOutMacroHandler(new FakeMidiPorts(), new FakeSettings()).ValidateShape(new MidiOutAction("synth", MidiMessageType.NoteOn, channel, data1, data2) { Id = "a" }).Error);

    [TestMethod]
    public void Program_change_does_not_check_data2_an_empty_device_is_invalid_and_no_device_is_valid()
    {
        var handler = new MidiOutMacroHandler(new FakeMidiPorts(), new FakeSettings());

        Assert.IsTrue(handler.ValidateShape(new MidiOutAction("synth", MidiMessageType.ProgramChange, 1, 5, 999) { Id = "a" }).IsValid);
        MacroValidationResult empty = handler.ValidateShape(new MidiOutAction("", MidiMessageType.NoteOn, 1, 60, 100) { Id = "a" });
        Assert.AreEqual(MacroValidationError.InvalidParameter, empty.Error);
        Assert.AreEqual("deviceId", empty.Path);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new MidiOutAction(" ", MidiMessageType.NoteOn, 1, 60, 100) { Id = "a" }).Error);
        Assert.IsTrue(handler.ValidateShape(new MidiOutAction(null, MidiMessageType.NoteOn, 1, 60, 100) { Id = "a" }).IsValid, "absent means the default output");
    }

    [TestMethod]
    public async Task No_device_sends_to_the_default_output_and_falls_back_to_its_name_when_its_id_is_absent()
    {
        var ports = new FakeMidiPorts { Devices = [("synth-new", "Synth", false), ("synth-new-in", "Synth", true)] };
        var settings = new FakeSettings { Current = new ControlSettings { MidiOutDefaultDeviceId = "synth-old", MidiOutDefaultDeviceName = "synth" } };
        var action = new MidiOutAction(null, MidiMessageType.NoteOn, 1, 60, 100) { Id = "a" };

        MacroStepResult byName = await new MidiOutMacroHandler(ports, settings).ExecuteAsync(action, HandlerRun.Context(), new NullRunScope());
        ports.Devices = [("synth-old", "Synth", false)];
        MacroStepResult byId = await new MidiOutMacroHandler(ports, settings).ExecuteAsync(action, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Succeeded, byName.Outcome);
        Assert.AreEqual(MacroStepOutcome.Succeeded, byId.Outcome);
        CollectionAssert.AreEqual(new[] { "synth-new:NoteOn:1:60:100", "synth-old:NoteOn:1:60:100" }, ports.Sent, "outputs only; a present stored id wins");
    }

    [TestMethod]
    public async Task No_device_waits_for_the_port_first_listing_before_it_matches_the_default_output()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ports = new FakeMidiPorts { Devices = [], Ready = ready.Task };
        var settings = new FakeSettings { Current = new ControlSettings { MidiOutDefaultDeviceId = "synth-old", MidiOutDefaultDeviceName = "Synth" } };

        Task<MacroStepResult> pending = new MidiOutMacroHandler(ports, settings).ExecuteAsync(
            new MidiOutAction(null, MidiMessageType.NoteOn, 1, 60, 100) { Id = "a" }, HandlerRun.Context(), new NullRunScope());
        Assert.IsFalse(pending.IsCompleted, "the handler waits while the port has not listed its devices");
        ports.Devices = [("synth-new", "Synth", false)];
        ready.SetResult();
        MacroStepResult result = await pending;

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        CollectionAssert.AreEqual(new[] { "synth-new:NoteOn:1:60:100" }, ports.Sent);
    }

    [TestMethod]
    public async Task No_device_and_no_default_output_fails_with_DeviceAbsent_and_sends_nothing()
    {
        var ports = new FakeMidiPorts();

        MacroStepResult result = await new MidiOutMacroHandler(ports, new FakeSettings()).ExecuteAsync(
            new MidiOutAction(null, MidiMessageType.NoteOn, 1, 60, 100) { Id = "a" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.DeviceAbsent, result.Error);
        Assert.IsEmpty(ports.Sent);
    }

    [TestMethod]
    [DataRow(0, DisplayName = "channel 0")]
    [DataRow(17, DisplayName = "channel 17")]
    public async Task An_invalid_channel_fails_the_step_with_InvalidParameter_and_sends_nothing(int channel)
    {
        var ports = new FakeMidiPorts();

        MacroStepResult result = await new MidiOutMacroHandler(ports, new FakeSettings()).ExecuteAsync(new MidiOutAction("synth", MidiMessageType.NoteOn, channel, 60, 100) { Id = "a" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.InvalidParameter, result.Error);
        Assert.IsEmpty(ports.Sent);
    }

    [TestMethod]
    public async Task A_cancelled_run_is_Cancelled_and_sends_nothing()
    {
        var ports = new FakeMidiPorts();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        MacroStepResult result = await new MidiOutMacroHandler(ports, new FakeSettings()).ExecuteAsync(new MidiOutAction("synth", MidiMessageType.NoteOn, 1, 60, 100) { Id = "a" }, HandlerRun.Context(cancelled.Token), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Outcome);
        Assert.IsEmpty(ports.Sent);
    }

    [TestMethod]
    public async Task A_port_exception_is_DispatchFailed_and_does_not_throw()
    {
        var ports = new FakeMidiPorts { Throw = true };

        MacroStepResult result = await new MidiOutMacroHandler(ports, new FakeSettings()).ExecuteAsync(new MidiOutAction("synth", MidiMessageType.ControlChange, 1, 7, 64) { Id = "a" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.DispatchFailed, result.Error);
    }

    private sealed class FakeSettings : IControlSettingsStore
    {
        public ControlSettings Current { get; set; } = ControlSettings.Default;

        public event EventHandler<ControlSettings>? Changed
        {
            add { }
            remove { }
        }

        public Task<ControlSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(ControlSettings settings, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string> GetOrCreateApiTokenAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string> RegenerateApiTokenAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeMidiPorts : IMidiPortService
    {
        public bool Present { get; set; } = true;

        public bool Throw { get; init; }

        public List<string> Sent { get; } = [];

        public event EventHandler<MidiInputMessage>? MessageReceived
        {
            add { }
            remove { }
        }

        public event EventHandler<string>? DeviceRemoved
        {
            add { }
            remove { }
        }

        public event EventHandler<string>? DeviceAdded
        {
            add { }
            remove { }
        }

        public event EventHandler? DevicesChanged
        {
            add { }
            remove { }
        }

        public IReadOnlyList<(string DeviceId, string Name, bool IsInput)> Devices { get; set; } = [("synth", "Synth", false)];

        public Task Ready { get; set; } = Task.CompletedTask;

        public Task WhenReadyAsync(CancellationToken cancellationToken = default) => Ready.WaitAsync(cancellationToken);

        public Task OpenInputsAsync(IReadOnlyList<string> deviceIds, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> SendAsync(string deviceId, MidiMessageType message, int channel, int data1, int data2, CancellationToken cancellationToken = default)
        {
            if (Throw)
                throw new InvalidOperationException("port failed");

            if (!Present)
                return Task.FromResult(false);

            Sent.Add($"{deviceId}:{message}:{channel}:{data1}:{data2}");
            return Task.FromResult(true);
        }
    }
}
