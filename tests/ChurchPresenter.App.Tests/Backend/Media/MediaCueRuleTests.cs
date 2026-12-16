using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.App.Tests.Backend.Media;

/// <summary>
/// Cue rules from spec-design-media-audio (MED-001, MED-006..008, MED-014, MED-017/018, MED-043/044). Enforces I95, I96 (rule side), I106.
/// </summary>
[ReferenceArea(ReferenceAreas.MediaCues)]
[TestClass]
public sealed class MediaCueRuleTests
{
    private static MediaAsset Video(MediaCueProfile defaults) => new()
    {
        AssetId = "a1",
        DisplayName = "Loop",
        Kind = MediaAssetKind.Video,
        ResolvedPath = @"C:\media\loop.mp4",
        DefaultCue = defaults,
    };

    [TestMethod]
    [DataRow(MediaCueRole.Foreground, MediaPlaybackMode.Loop, null, true)]
    [DataRow(MediaCueRole.Foreground, MediaPlaybackMode.Stop, null, true)]
    [DataRow(MediaCueRole.Background, MediaPlaybackMode.Loop, null, false)]
    [DataRow(MediaCueRole.Background, MediaPlaybackMode.Stop, null, true)]
    [DataRow(MediaCueRole.Background, MediaPlaybackMode.PlayNext, null, true)]
    [DataRow(MediaCueRole.Background, MediaPlaybackMode.Loop, true, true)]
    [DataRow(MediaCueRole.Foreground, MediaPlaybackMode.Stop, false, false)]
    public void MED_007_008_retrigger_matrix_and_override_wins(MediaCueRole role, MediaPlaybackMode mode, bool? overrideValue, bool expected)
    {
        var profile = new MediaCueProfile { Role = role, PlaybackMode = mode, Retrigger = overrideValue };

        Assert.AreEqual(expected, profile.ResolveRetriggerBehavior());
    }

    [TestMethod]
    public void I96_resolved_cue_carries_the_retrigger_decision_of_the_effective_profile()
    {
        var asset = Video(new MediaCueProfile { Role = MediaCueRole.Background, PlaybackMode = MediaPlaybackMode.Loop });
        var cue = new MediaCue { CueId = "c1", AssetId = "a1", Overrides = new MediaCueOverride { Role = MediaCueRole.Foreground } };

        Assert.IsTrue(cue.Resolve(asset).RetriggersOnTake, "a foreground override always retriggers");
    }

    [TestMethod]
    public void I95_apply_never_mutates_the_asset_default_and_null_fields_inherit()
    {
        var defaults = new MediaCueProfile { Scaling = MediaScalingMode.ScaleToFill, Volume = 0.5, PlaybackMode = MediaPlaybackMode.Loop };
        var before = defaults with { };

        var effective = defaults.Apply(new MediaCueOverride { Scaling = MediaScalingMode.ScaleAndBlur });

        Assert.AreEqual(MediaScalingMode.ScaleAndBlur, effective.Scaling);
        Assert.AreEqual(0.5, effective.Volume);
        Assert.AreEqual(MediaPlaybackMode.Loop, effective.PlaybackMode);
        Assert.AreEqual(before, defaults);
    }

    [TestMethod]
    public void MED_001_resolve_rejects_a_cue_for_a_different_asset()
    {
        var cue = new MediaCue { CueId = "c1", AssetId = "other" };

        var act = () => cue.Resolve(Video(new MediaCueProfile()));

        Assert.Throws<InvalidOperationException>(act);
    }

    [TestMethod]
    public void MED_017_018_I106_four_scaling_modes_exist_including_scale_and_blur()
    {
        Assert.HasCount(4, Enum.GetValues<MediaScalingMode>());
        Assert.Contains(MediaScalingMode.ScaleAndBlur, Enum.GetValues<MediaScalingMode>());
    }

    [TestMethod]
    [Ignore("Gap C526: MediaCueValidation is a stub")]
    public void MED_014_out_before_in_and_non_positive_rate_are_rejected()
    {
        var asset = Video(new MediaCueProfile());
        var profile = new MediaCueProfile { InPoint = TimeSpan.FromSeconds(10), OutPoint = TimeSpan.FromSeconds(5), PlaybackRate = 0 };

        var result = MediaCueValidation.Validate(profile, asset, TimeSpan.FromMinutes(1));

        Assert.IsFalse(result.IsValid);
        Assert.IsGreaterThanOrEqualTo(2, result.Errors.Count());
    }

    [TestMethod]
    [Ignore("Gap C526: MediaCueValidation is a stub")]
    public void MED_014_in_past_duration_clamps_to_zero_and_images_drop_in_out_rate()
    {
        var image = Video(new MediaCueProfile()) with { Kind = MediaAssetKind.Image };
        var profile = new MediaCueProfile { InPoint = TimeSpan.FromMinutes(5), PlaybackRate = 2 };

        var result = MediaCueValidation.Validate(profile, image, null);

        Assert.IsNull(result.Normalized.InPoint);
        Assert.AreEqual(1d, result.Normalized.PlaybackRate);
    }

    [TestMethod]
    [Ignore("Gap C515: MediaImportPreset.CreateProfile is a stub")]
    public void MED_018_default_preset_gives_background_stretch_and_foreground_fit()
    {
        var preset = MediaImportPreset.Default;
        var foregroundPreset = preset with { DefaultRole = MediaCueRole.Foreground };

        Assert.AreEqual(MediaScalingMode.StretchToFill, preset.CreateProfile(MediaAssetKind.Video).Scaling);
        Assert.AreEqual(MediaScalingMode.ScaleToFit, foregroundPreset.CreateProfile(MediaAssetKind.Image).Scaling);
    }

    [TestMethod]
    [Ignore("Gap C512: AudioCueCategoryDefaults is a stub")]
    public void MED_044_effects_default_to_stop_and_retrigger()
    {
        var overrides = AudioCueCategoryDefaults.For(AudioCueCategory.Effect);

        Assert.AreEqual<MediaPlaybackMode?>(MediaPlaybackMode.Stop, overrides.PlaybackMode);
        Assert.IsTrue(overrides.Retrigger);
    }

    [TestMethod]
    [Ignore("Gap C511: LinkedAudioPolicy is a stub")]
    public void MED_026_stage_only_take_never_starts_linked_audio_even_auto_on()
    {
        Assert.IsFalse(LinkedAudioPolicy.ShouldPlayLinkedAudio(LinkedAudioMode.AutoOn, isAudienceTake: false, inputIsLive: true));
        Assert.IsFalse(LinkedAudioPolicy.ShouldPlayLinkedAudio(LinkedAudioMode.Off, isAudienceTake: true, inputIsLive: true));
    }

    [TestMethod]
    [Ignore("Gap C513: PlaybackMarkerCrossing is a stub")]
    public void MED_037_backward_seek_never_refires_markers()
    {
        var marker = new PlaybackMarker("m1", TimeSpan.FromSeconds(5), "Cue", null, null, ["a1"], PerformActionsOnJump: false);

        Assert.IsEmpty(PlaybackMarkerCrossing.Crossed([marker], TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), isJump: false));
        Assert.ContainsSingle(PlaybackMarkerCrossing.Crossed([marker], TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(6), isJump: false));
    }

    [TestMethod]
    [Ignore("Gap C540: NetworkAudioChannelLimits.Clamp is a stub")]
    public void MED_052_ndi_audio_caps_at_eight_channels_without_throwing()
    {
        Assert.AreEqual(8, NetworkAudioChannelLimits.Clamp(LiveVideoTransportKind.Ndi, 16, out bool exceeded));
        Assert.IsTrue(exceeded);
    }
}
