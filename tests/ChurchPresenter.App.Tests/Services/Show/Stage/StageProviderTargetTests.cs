using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;

namespace ChurchPresenter.App.Tests.Services.Show.Stage;

/// <summary>Stage provider and projector behavior (STG). Enforces I110 and I111.</summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class StageProviderTargetTests
{
    private static readonly StageSlideEntry[] Arrangement =
    [
        new("s1", "Verse 1", "breathe", "Verse", "#00f"),
        new("s2", "Chorus", null, "Chorus", "#f00"),
        new("s3", "Bridge", null, "Bridge", "#0f0", IsEnabled: false),
        new("s2", "Chorus", null, "Chorus", "#f00"),
    ];

    [TestMethod]
    public void STG_next_text_is_empty_on_last_slide_unless_the_presentation_loops()
    {
        var projector = new StagePresentationProjector();

        Assert.IsTrue(string.IsNullOrEmpty(projector.Project(new StageProjectionInput("occ", Arrangement, AudienceIndex: 3)).NextSlideText));
        Assert.AreEqual("Verse 1", projector.Project(new StageProjectionInput("occ", Arrangement, AudienceIndex: 3, Loops: true)).NextSlideText);
    }

    [TestMethod]
    public void STG_next_skips_disabled_slides_and_keeps_arrangement_repeats()
    {
        StagePresentationSnapshot snapshot = new StagePresentationProjector()
            .Project(new StageProjectionInput("occ", Arrangement, AudienceIndex: 1));

        Assert.AreEqual("Chorus", snapshot.CurrentSlideText);
        Assert.AreEqual("Chorus", snapshot.NextSlideText, "the disabled bridge is skipped and the repeat is kept");
    }

    [TestMethod]
    public void STG_stage_only_cursor_drives_current_and_next()
    {
        StagePresentationSnapshot snapshot = new StagePresentationProjector()
            .Project(new StageProjectionInput("occ", Arrangement, AudienceIndex: 0, StageOnlyIndex: 1));

        Assert.AreEqual("Chorus", snapshot.CurrentSlideText);
        Assert.AreEqual("Chorus", snapshot.CurrentGroupName);
    }

    [TestMethod]
    public void STG_no_live_occurrence_projects_an_empty_snapshot_without_throwing()
    {
        StagePresentationSnapshot snapshot = new StagePresentationProjector()
            .Project(new StageProjectionInput(null, Arrangement, AudienceIndex: -1));

        Assert.AreEquivalent(new StagePresentationSnapshot(), snapshot);
    }

    [TestMethod]
    public void I111_every_default_provider_is_a_repeatable_pure_read()
    {
        LiveRenderSessionState state = new()
        {
            StagePresentation = new StagePresentationSnapshot { CurrentSlideText = "Verse 1", NextSlideText = "Chorus" },
            GeneratedState = new GeneratedStateSnapshot
            {
                StageMessageText = "Wrap up",
                Timers = new Dictionary<string, TimerSnapshot> { ["t1"] = new() { Id = "t1", DisplayValue = "04:59" } },
            },
        };
        LiveRenderSessionState before = state with { };

        foreach (StageLayoutElementKind kind in Enum.GetValues<StageLayoutElementKind>())
        {
            StageDataRequest request = new() { State = state, ScreenId = "stage", Element = new StageLayoutElement { Id = "e", Kind = kind, SourceId = kind == StageLayoutElementKind.Timer ? "t1" : null } };
            IStageDataProvider provider = StageDataProviderCatalog.DefaultProviders.Single(p => p.CanResolve(request.Element));

            StageDataResult first = provider.Resolve(request);
            StageDataResult second = provider.Resolve(request);

            Assert.AreEqual(first.Payload, second.Payload, $"provider for {kind} must be deterministic");
        }

        Assert.AreEqual(before, state, "providers never mutate live state");
    }

    [TestMethod]
    public void STG_video_countdown_hides_when_no_countdown_is_live_and_element_is_visible_when_active()
    {
        StageDataResult result = new StageGeneratedDataProvider().Resolve(new StageDataRequest
        {
            ScreenId = "stage",
            Element = new StageLayoutElement { Id = "vc", Kind = StageLayoutElementKind.VideoCountdown, VisibleWhenActive = true },
        });

        Assert.IsNull(result.Payload);
    }

    [TestMethod]
    public void STG_timer_element_reads_the_timer_named_by_source_id()
    {
        LiveRenderSessionState state = new()
        {
            GeneratedState = new GeneratedStateSnapshot
            {
                Timers = new Dictionary<string, TimerSnapshot>
                {
                    ["a"] = new() { Id = "a", DisplayValue = "01:00" },
                    ["b"] = new() { Id = "b", DisplayValue = "02:00" },
                },
            },
        };

        StageDataResult result = new StageGeneratedDataProvider().Resolve(new StageDataRequest
        {
            State = state,
            ScreenId = "stage",
            Element = new StageLayoutElement { Id = "t", Kind = StageLayoutElementKind.Timer, SourceId = "b" },
        });

        Assert.AreEqual("02:00", result.Payload!.DisplayName);
    }

    [TestMethod]
    public void STG_empty_current_text_gives_an_empty_payload_unless_visible_when_active()
    {
        var provider = new StagePresentationDataProvider();
        StageLayoutElement shown = new() { Id = "c", Kind = StageLayoutElementKind.CurrentSlideText };

        Assert.IsEmpty(provider.Resolve(new StageDataRequest { ScreenId = "stage", Element = shown }).Payload!.DisplayName);
        Assert.IsNull(provider.Resolve(new StageDataRequest { ScreenId = "stage", Element = shown with { VisibleWhenActive = true } }).Payload);
    }

    [TestMethod]
    [Ignore("Gap C624: no chord chart provider yet")]
    public void STG_chord_provider_returns_null_when_the_slide_has_no_chords()
    {
        Assert.IsNull(new StageExtendedSources().GetChordChart(Arrangement[1]));
        Assert.AreEqual("G C D", new StageExtendedSources().GetChordChart(Arrangement[1] with { ChordChart = "G C D" }));
    }
}
