using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The MIDI learn session handed to an editor by <see cref="IControlInputService.BeginLearn"/>.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MidiLearnSessionTests
{
    [TestMethod]
    [DataRow(MidiInputKind.NoteOn, 1, 60, 1, true)]
    [DataRow(MidiInputKind.NoteOn, 1, 60, 0, false)]
    [DataRow(MidiInputKind.ControlChange, 16, 7, 0, true)]
    [DataRow(MidiInputKind.ProgramChange, 1, 127, 0, true)]
    [DataRow(MidiInputKind.ControlChange, 17, 7, 0, false)]
    [DataRow(MidiInputKind.NoteOn, 1, 128, 100, false)]
    public void Only_a_note_press_a_control_change_or_a_program_change_in_range_is_learnable(MidiInputKind kind, int channel, int number, int value, bool learnable) =>
        Assert.AreEqual(learnable, MidiLearnSession.IsLearnable(new MidiInputMessage("pad", kind, channel, number, value)));

    [TestMethod]
    public async Task The_session_ends_once_on_the_first_capture()
    {
        int ended = 0;
        var session = new MidiLearnSession(_ => ended++);
        var first = new MidiLearnResult(new MidiInputMessage("pad", MidiInputKind.NoteOn, 1, 60, 100), "Pad");

        Assert.IsTrue(session.TryCapture(first));
        Assert.IsFalse(session.TryCapture(first with { DeviceName = "Other" }));
        session.Dispose();

        Assert.AreEqual(first, await session.Result);
        Assert.AreEqual(1, ended);
    }

    [TestMethod]
    public async Task Dispose_without_a_capture_cancels_the_result_and_ends_once()
    {
        int ended = 0;
        var session = new MidiLearnSession(_ => ended++);

        session.Dispose();
        session.Dispose();

        await Assert.ThrowsAsync<TaskCanceledException>(() => session.Result);
        Assert.AreEqual(1, ended);
        Assert.IsFalse(session.IsActive);
    }
}
