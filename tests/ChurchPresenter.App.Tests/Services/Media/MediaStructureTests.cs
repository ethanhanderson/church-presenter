using System.Text.RegularExpressions;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Structure;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Services.Media;

namespace ChurchPresenter.App.Tests.Services.Media;

/// <summary>
/// Source-scanning verifiers for media invariants I100 and I106, plus media read-model shape checks. They run without WinUI.
/// </summary>
[ReferenceArea(ReferenceAreas.MediaCues)]
[TestClass]
public sealed partial class MediaStructureTests
{
    private static readonly string HostDir = Path.Combine(RepoLocator.Root, "apps", "windows", "ChurchPresenter");

    private static readonly string AllowedPlayerFolder = Path.Combine("Adapters", "Media", "Pipeline") + Path.DirectorySeparatorChar;

    /// <summary>Known old violations (C524). Only new files fail the verifier.</summary>
    private static readonly string[] PlayerBaseline = { Path.Combine("Services", "Media", "MediaStartupWarmupService.cs") };

    [GeneratedRegex(@"new\s+(Windows\.Media\.Playback\.)?MediaPlayer\s*[\(\{]|MediaPlayer\??\s+\w+\s*=\s*new\s*\(")]
    private static partial Regex PlayerConstruction();

    [TestMethod]
    public void I100_only_media_slot_adapters_construct_a_MediaPlayer()
    {
        var sources = EnumerateSources(HostDir, "*.cs");

        Assert.IsNotEmpty(sources, "the host project must exist, or this check proves nothing");
        Assert.IsEmpty(FindPlayerConstructions(sources), "preview and output share the slot adapter player; no second muted player (REQ-WIN-007, I100)");
    }

    [TestMethod]
    public void I100_detector_reports_a_player_built_outside_the_adapters()
    {
        var sources = new Dictionary<string, string>
        {
            [Path.Combine("Controls", "Fake.cs")] = "private readonly MediaPlayer _p = new();",
            [Path.Combine("Views", "Fake2.cs")] = "var p = new MediaPlayer { Volume = 0 };",
            [Path.Combine("Adapters", "Media", "Pipeline", "Ok.cs")] = "var p = new MediaPlayer();",
        };

        Assert.HasCount(2, FindPlayerConstructions(sources));
    }

    private static readonly string[] EntitlementTokens = { "License", "Entitlement", "Subscription", "Activation" };

    [TestMethod]
    public void I106_media_code_has_no_license_or_entitlement_gate()
    {
        var appDir = Path.Combine(RepoLocator.Root, "apps", "windows", "ChurchPresenter.Application");
        var sources = EnumerateSources(Path.Combine(appDir, "Backend", "Media"), "*.cs")
            .Concat(EnumerateSources(Path.Combine(appDir, "Services", "Media"), "*.cs"))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(FindTokens(sources, EntitlementTokens), "all scaling modes and media features are unlocked (MED-018, I106)");
    }

    [TestMethod]
    public void I106_detector_reports_an_entitlement_check()
    {
        Assert.IsNotEmpty(FindTokens(new Dictionary<string, string> { ["Fake.cs"] = "if (!_entitlements.HasLicense) return;" }, EntitlementTokens));
    }

    [TestMethod]
    public void W33_drawer_card_dto_has_no_ui_types_and_keys_thumbnails_by_string()
    {
        var properties = typeof(MediaCatalogCardDto).GetProperties();

        Assert.DoesNotContain(ns => ns.StartsWith("Microsoft.UI", StringComparison.Ordinal), properties.Select(p => p.PropertyType.Namespace ?? string.Empty));
        Assert.AreEqual(typeof(string), typeof(MediaCatalogCardDto).GetProperty(nameof(MediaCatalogCardDto.ThumbnailCacheKey))!.PropertyType);
    }

    [TestMethod]
    public void MED_020_three_transport_lanes_exist()
    {
        Assert.AreSequenceEqual(new MediaPlaybackTarget[] { MediaPlaybackTarget.MediaFiles, MediaPlaybackTarget.AudioFiles, MediaPlaybackTarget.Announcements }, Enum.GetValues<MediaPlaybackTarget>());
    }

    [TestMethod]
    [Ignore("Gap C517: MediaCatalogCardProjection is a stub")]
    public void MED_034_drawer_cards_include_missing_assets_without_reading_files()
    {
        var missing = new MediaAsset { AssetId = "m", DisplayName = "Gone", Kind = MediaAssetKind.Video, Availability = MediaAvailability.Missing(@"Z:\gone.mp4", "Missing") };

        Assert.IsFalse(Assert.ContainsSingle(MediaCatalogCardProjection.Build([missing])).IsAvailable);
    }

    [TestMethod]
    [Ignore("Gap C540: DuplicateAudioAdvisor is a stub")]
    public void MED_030_warns_when_main_and_network_audio_are_both_active()
    {
        Assert.IsTrue(DuplicateAudioAdvisor.ShouldWarn(new AudioOutputRoutingSnapshot(true, true, false)));
        Assert.IsFalse(DuplicateAudioAdvisor.ShouldWarn(new AudioOutputRoutingSnapshot(false, true, true)));
    }

    private static List<string> FindPlayerConstructions(IReadOnlyDictionary<string, string> sources) =>
        sources
            .Where(source => !source.Key.Contains(AllowedPlayerFolder, StringComparison.Ordinal))
            .Where(source => !PlayerBaseline.Any(baseline => source.Key.EndsWith(baseline, StringComparison.Ordinal)))
            .Where(source => PlayerConstruction().IsMatch(source.Value))
            .Select(source => source.Key)
            .ToList();

    private static List<string> FindTokens(IReadOnlyDictionary<string, string> sources, IReadOnlyList<string> tokens) =>
        sources
            .SelectMany(source => tokens
                .Where(token => source.Value.Contains(token, StringComparison.Ordinal))
                .Select(token => $"{source.Key}: {token}"))
            .ToList();

    internal static Dictionary<string, string> EnumerateSources(string folder, string pattern)
    {
        var sep = Path.DirectorySeparatorChar;
        if (!Directory.Exists(folder))
            return new Dictionary<string, string>();

        return Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{sep}obj{sep}") && !file.Contains($"{sep}bin{sep}") && !file.Contains($"{sep}bin_cursor{sep}"))
            .ToDictionary(file => file, File.ReadAllText);
    }
}
