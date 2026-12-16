using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.App.Tests.Backend.Media;

/// <summary>What media does at its end (C737).</summary>
[TestClass]
public sealed class MediaEndPolicyTests
{
    [TestMethod]
    [DataRow(MediaPlaybackMode.Loop, MediaEndBehavior.HoldLastFrame, false, MediaEndAction.Restart)]
    [DataRow(MediaPlaybackMode.PlayNext, MediaEndBehavior.ClearAfterLastFrame, true, MediaEndAction.Next)]
    [DataRow(MediaPlaybackMode.PlayNext, MediaEndBehavior.ClearAfterLastFrame, false, MediaEndAction.Clear)]
    [DataRow(MediaPlaybackMode.PlayNext, MediaEndBehavior.FadeToClear, false, MediaEndAction.FadeToClear)]
    [DataRow(MediaPlaybackMode.Stop, MediaEndBehavior.HoldLastFrame, true, MediaEndAction.Hold)]
    [DataRow(MediaPlaybackMode.Stop, MediaEndBehavior.ClearAfterLastFrame, true, MediaEndAction.Clear)]
    [DataRow(MediaPlaybackMode.Stop, MediaEndBehavior.FadeToClear, true, MediaEndAction.FadeToClear)]
    public void Decide_maps_playback_mode_and_end_behavior_to_an_action(
        MediaPlaybackMode mode,
        MediaEndBehavior behavior,
        bool hasNext,
        MediaEndAction expected) =>
        Assert.AreEqual(expected, MediaEndPolicy.Decide(mode, behavior, hasNext));
}
