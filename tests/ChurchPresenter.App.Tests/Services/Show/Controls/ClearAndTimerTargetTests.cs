using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Controls;

/// <summary>Clear membership and timer behavior (STG). Enforces I115.</summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class ClearAndTimerTargetTests
{
    [TestMethod]
    public void STG_clear_presentation_media_never_clears_the_slide_layer()
    {
        Assert.Contains(OutputLayerKind.Media, OutputRoutingDefaults.ExpandClearScope(OutputClearScope.PresentationMedia));
        Assert.DoesNotContain(OutputLayerKind.Slide, OutputRoutingDefaults.ExpandClearScope(OutputClearScope.PresentationMedia));
    }

    [TestMethod]
    [Ignore("Gap C610: PresentationMedia also clears Audio; Music and AudioEffects clear the whole Audio layer")]
    public void STG_clear_presentation_media_clears_media_only_and_audio_members_split_by_tag()
    {
        Assert.AreSequenceEqual(new OutputLayerKind[] { OutputLayerKind.Media }, OutputRoutingDefaults.ExpandClearScope(OutputClearScope.PresentationMedia));
        Assert.AreEqual<(OutputLayerKind Layer, string? AudioTag)>((OutputLayerKind.Audio, "music"), ClearGroupCatalog.ResolveTarget(ClearMember.Music));
        Assert.AreEqual<(OutputLayerKind Layer, string? AudioTag)>((OutputLayerKind.Audio, "effect"), ClearGroupCatalog.ResolveTarget(ClearMember.AudioEffects));
    }

    [TestMethod]
    [Ignore("Gap C609: default clear groups are not seeded")]
    public void STG_default_clear_groups_exist_and_clear_all_holds_every_member()
    {
        IReadOnlyList<ClearGroupDefinition> groups = ClearGroupCatalog.CreateDefaultGroups();

        Assert.AreSequenceEqual(new string[] { "Clear All", "Clear Slide", "Clear Media", "Clear Overlays", "Clear Announcements" }, groups.Select(g => g.Name));
        Assert.AreSequenceEqual(Enum.GetValues<ClearMember>(), groups[0].Members, SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    [Ignore("Gap C607: Mask is not a built-in clear (IsClearable = false)")]
    public void STG_mask_is_a_built_in_single_clear()
    {
        Assert.IsTrue(OutputRoutingDefaults.Layers.Single(l => l.Kind == OutputLayerKind.Mask).IsClearable);
    }

    [TestMethod]
    [Ignore("Gap C613: GeneratedTimerKind still has PlanningCenterLive, SystemClock, VideoCountdown")]
    public void STG_timer_kinds_are_countdown_countdown_to_time_and_elapsed_only()
    {
        Assert.AreSequenceEqual(new string[] { "Countdown", "CountdownToTime", "ElapsedTime" }, Enum.GetNames<GeneratedTimerKind>());
    }

    [TestMethod]
    public void STG_countdown_overrun_shows_a_minus_sign_only_when_overrun_is_allowed()
    {
        Assert.AreEqual("-00:05", TimerDisplayFormat.Format(TimeSpan.FromSeconds(-5), allowsOverrun: true));
        Assert.AreEqual("00:00", TimerDisplayFormat.Format(TimeSpan.FromSeconds(-5), allowsOverrun: false));
        Assert.AreEqual("1:15:00", TimerDisplayFormat.Format(TimeSpan.FromMinutes(75), allowsOverrun: false));
    }

    [TestMethod]
    [Ignore("Gap C615: ShowTimerService tracks one current timer; starting another replaces it")]
    public void I115_two_timers_run_at_the_same_time()
    {
        IShowTimerRuntime runtime = null!;
        DateTimeOffset now = DateTimeOffset.UtcNow;

        Assert.IsTrue(runtime.Start("a", now));
        Assert.IsTrue(runtime.Start("b", now));

        Assert.AreSequenceEqual(new[] { "a", "b" }, runtime.Running.Keys, SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    public async Task STG_stop_and_reset_of_an_unknown_timer_publish_nothing()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        SettingsService settings = TestServiceFactory.CreateSettingsService(paths);
        await settings.LoadAsync();
        FakeCueDispatcher dispatcher = new();
        ShowTimerService timers = new(settings, NullLogger<ShowTimerService>.Instance, dispatcher);

        timers.StopTimer("missing");
        timers.ResetTimer("missing");

        Assert.IsNull(dispatcher.LastTimer);
    }

    [TestMethod]
    public async Task STG_starting_a_saved_timer_publishes_one_running_snapshot_with_the_same_id()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        SettingsService settings = TestServiceFactory.CreateSettingsService(paths);
        await settings.LoadAsync();
        FakeCueDispatcher dispatcher = new();
        ShowTimerService timers = new(settings, NullLogger<ShowTimerService>.Instance, dispatcher);
        ShowTimerDefinition saved = await timers.SaveTimerAsync(new ShowTimerDefinition { Name = "Sermon", Kind = "countdown", DurationSeconds = 90 });

        timers.StartTimer(saved.Id);

        Assert.AreEqual(saved.Id, dispatcher.LastTimer!.Id);
        Assert.AreEqual(GeneratedTimerStatus.Running, dispatcher.LastTimer.Status);
        Assert.AreEqual("01:30", dispatcher.LastTimer.DisplayValue);
    }
}
