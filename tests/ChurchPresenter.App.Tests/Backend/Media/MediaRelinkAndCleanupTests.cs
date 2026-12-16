using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.App.Tests.Backend.Media;

/// <summary>
/// Relink (MED-035, MED-050, MED-SEC-001) and cleanup (MED-038, MED-039) rules. Enforces I98 and I107 on the Backend side.
/// </summary>
[ReferenceArea(ReferenceAreas.MediaCues)]
[TestClass]
public sealed class MediaRelinkAndCleanupTests
{
    private static readonly MediaSearchRoot[] Roots =
    [
        new() { RootId = "r0", RootPath = @"C:\MediaSearch", Priority = 0 },
    ];

    private static MediaAsset MissingAsset(string path) => new()
    {
        AssetId = "a1",
        DisplayName = "Logo",
        Kind = MediaAssetKind.Image,
        StoragePolicy = MediaStoragePolicy.Referenced,
        OriginalSourcePath = path,
        Availability = MediaAvailability.Missing(path, "Missing"),
    };

    [TestMethod]
    public void MED_SEC_001_a_same_name_file_outside_every_search_root_is_never_chosen()
    {
        var result = MediaRelinker.TryRelink(MissingAsset(@"D:\old\logo.png"), Roots, [@"C:\Elsewhere\logo.png", @"C:\MediaSearch\..\Secret\logo.png"]);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(MediaAvailabilityStatus.Missing, result.Availability.Status);
    }

    [TestMethod]
    public void MED_034_I107_no_candidate_keeps_the_asset_missing_with_its_last_known_path()
    {
        var result = MediaRelinker.TryRelink(MissingAsset(@"D:\old\logo.png"), Roots, []);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(@"D:\old\logo.png", result.Availability.LastKnownPath);
    }

    [TestMethod]
    [Ignore("Gap C507: TryRelink auto-picks among ambiguous matches; MediaRelinkPlanner is a stub")]
    public void MED_050_relink_never_auto_picks_among_ambiguous_matches()
    {
        var plan = MediaRelinkPlanner.Plan(
            MissingAsset(@"D:\old\logo.png"),
            Roots,
            [new(@"C:\MediaSearch\a\logo.png", 10, null), new(@"C:\MediaSearch\b\logo.png", 10, null)]);

        Assert.IsTrue(plan.IsAmbiguous);
        Assert.IsNull(plan.AutoPick);
        Assert.HasCount(2, plan.Candidates);
    }

    [TestMethod]
    [Ignore("Gap C507: MediaRelinkPlanner is a stub")]
    public void MED_050_exact_case_match_wins_over_case_insensitive_match()
    {
        var plan = MediaRelinkPlanner.Plan(
            MissingAsset(@"D:\old\Logo.png"),
            Roots,
            [new(@"C:\MediaSearch\a\logo.png", 10, null), new(@"C:\MediaSearch\b\Logo.png", 10, null)]);

        Assert.AreEqual(MediaRelinkMatchKind.ExactFileName, plan.AutoPick!.MatchKind);
        Assert.EndsWith(@"b\Logo.png", plan.AutoPick.FullPath);
    }

    [TestMethod]
    public void I98_a_referenced_managed_asset_is_never_a_cleanup_candidate()
    {
        var asset = MissingAsset(@"D:\x.png") with { StoragePolicy = MediaStoragePolicy.Managed };
        var graph = new MediaCleanupReferenceGraph
        {
            Nodes = [new MediaReferenceNode { NodeId = "n1", Surface = MediaReferenceSurface.Macro, AssetIds = new HashSet<string>(["A1"], StringComparer.OrdinalIgnoreCase) }],
        };

        Assert.IsFalse(Assert.ContainsSingle(graph.Analyze([asset])).EligibleForCleanup);
    }

    [TestMethod]
    public void MED_039_unmanaged_referenced_storage_is_never_eligible_even_when_unreferenced()
    {
        var graph = new MediaCleanupReferenceGraph();

        Assert.IsFalse(graph.Analyze([MissingAsset(@"D:\x.png")]).Single().EligibleForCleanup);
    }

    [TestMethod]
    [Ignore("Gap C518: MediaReferenceSurface lacks Messages, Announcements, SlideAction and still has ExternalPlan")]
    public void MED_038_cleanup_surfaces_cover_messages_announcements_and_slide_actions_and_no_vendor_plan()
    {
        var names = Enum.GetNames<MediaReferenceSurface>();

        Assert.ContainsAll(["Messages", "Announcements", "SlideAction"], names);
        Assert.DoesNotContain("ExternalPlan", names);
    }
}
