
using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Settings;

[TestClass]
public sealed class SettingsServiceTests
{
    // ── Factory helpers ───────────────────────────────────────────────────────

    private static (SettingsService svc, string root) CreateService()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return (CreateService(root), root);
    }

    private static SettingsService CreateService(string root)
    {
        var paths = BuildPaths(root);
        var machineState = new MachineStateService(paths, NullLogger<MachineStateService>.Instance);
        var sharedConfig = new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance);
        return new SettingsService(paths, sharedConfig, machineState, NullLogger<SettingsService>.Instance);
    }

    private static FakeContentDirectoryService BuildPaths(string root)
    {
        var machineStateDir = Path.Combine(root, "MachineState");
        var configDir = Path.Combine(root, "Configurations");
        Directory.CreateDirectory(machineStateDir);
        Directory.CreateDirectory(configDir);

        var paths = new FakeContentDirectoryService();
        paths.GetAppDataDirectoryHandler = () => root;
        paths.GetMachineStateDirectoryHandler = () => machineStateDir;
        paths.GetMachineStatePathHandler = name => Path.Combine(machineStateDir, $"{name}.json");
        paths.GetConfigurationsDirectoryHandler = () => configDir;
        paths.GetSharedConfigPathHandler = name => Path.Combine(configDir, $"{name}.json");
        paths.GetConfigurationsManifestPathHandler = () => Path.Combine(configDir, "Manifest.json");
        paths.GetDocumentsDataDirectoryHandler = () => Path.Combine(root, "Documents");
        paths.GetDefaultDocumentsDataDirectoryHandler = () => Path.Combine(root, "Documents");
        return paths;
    }

    // ── Missing / invalid / null-section scenarios ────────────────────────────

    [TestMethod]
    public async Task LoadAsync_missing_file_uses_defaults()
    {
        var (svc, _) = CreateService();
        await svc.LoadAsync();

        Assert.AreEqual("system", svc.Settings.Theme);
    }

    [TestMethod]
    public async Task LoadAsync_invalid_json_uses_defaults()
    {
        var (svc, root) = CreateService();
        await File.WriteAllTextAsync(Path.Combine(root, "settings.json"), "{ not valid json");

        await svc.LoadAsync();

        Assert.AreEqual("system", svc.Settings.Theme);
        Assert.AreEqual("slides", svc.Settings.Show.DefaultCenterView);
        Assert.IsNotNull(svc.Settings.Output.AudienceMonitorIds);
    }

    [TestMethod]
    public async Task LoadAsync_null_sections_coalesces_defaults()
    {
        var (svc, root) = CreateService();

        var payload = """
            {
              "output": null,
              "editor": null,
              "show": null,
              "reflow": null,
              "recentFiles": null,
              "updates": null
            }
            """;
        await File.WriteAllTextAsync(Path.Combine(root, "settings.json"), payload);

        await svc.LoadAsync();

        Assert.IsNotNull(svc.Settings.Output);
        Assert.IsNotNull(svc.Settings.Editor);
        Assert.IsNotNull(svc.Settings.Show);
        Assert.AreEqual("slides", svc.Settings.Show.DefaultCenterView);
        Assert.IsNotNull(svc.Settings.Reflow);
        Assert.IsNotNull(svc.Settings.RecentFiles);
        Assert.IsNotNull(svc.Settings.Updates);
    }

    [TestMethod]
    public async Task LoadAsync_accepts_the_removed_integration_block_and_the_next_save_drops_it()
    {
        var (svc, root) = CreateService();
        // The key names are assembled so the repository holds no source token of the removed integration.
        var block = "\"music" + "Manager\": { \"supabase" + "Url\": \"https://x.example\", \"publishableKey\": \"pk-OLD-SECRET\" }";
        var payload = "{ \"integrations\": { " + block + " } }";
        await File.WriteAllTextAsync(Path.Combine(root, "settings.json"), payload);
        var oldIntegrations = Path.Combine(root, "Configurations", "Integrations.json");
        await File.WriteAllTextAsync(oldIntegrations, "{ \"schemaVersion\": 1, " + block + " }");

        await svc.LoadAsync();
        await svc.SaveAsync();

        Assert.IsNotNull(svc.Settings.Output);
        Assert.IsFalse(File.Exists(oldIntegrations), "the stale Integrations.json is removed on save");
        var stored = Directory.GetFiles(Path.Combine(root, "Configurations"), "*.json").Concat(Directory.GetFiles(Path.Combine(root, "MachineState"), "*.json"));
        Assert.DoesNotContain(f => File.ReadAllText(f).Contains("pk-OLD-SECRET"), stored);
    }

    // ── Roundtrip persistence ─────────────────────────────────────────────────

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_both_monitor_roles()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s =>
        {
            s.Output.AudienceMonitorIds.Add("1");
            s.Output.StageMonitorIds.Add("2");
        });

        await svc.SaveAsync();

        var svc2 = CreateService(root);
        await svc2.LoadAsync();

        Assert.AreEqual("1", Assert.ContainsSingle(svc2.Settings.Output.AudienceMonitorIds));
        Assert.AreEqual("2", Assert.ContainsSingle(svc2.Settings.Output.StageMonitorIds));
    }

    // ── Legacy migration ──────────────────────────────────────────────────────

    [TestMethod]
    public async Task LoadAsync_migrates_legacy_monitorIds_to_audienceMonitorIds_and_clears_legacy()
    {
        var (svc, root) = CreateService();

        var payload = """
            {
              "output": {
                "monitorIds": ["3"]
              }
            }
            """;
        await File.WriteAllTextAsync(Path.Combine(root, "settings.json"), payload);

        await svc.LoadAsync();

        Assert.AreEqual("3", Assert.ContainsSingle(svc.Settings.Output.AudienceMonitorIds), "legacy monitorIds must be promoted to audienceMonitorIds");
        Assert.IsTrue(
            svc.Settings.Output.LegacyMonitorIds is null || svc.Settings.Output.LegacyMonitorIds.Count == 0,
            "legacy field must be cleared after migration");
    }

    [TestMethod]
    public async Task LoadAsync_does_not_overwrite_audienceMonitorIds_when_both_fields_present()
    {
        var (svc, root) = CreateService();

        // File has both fields — audienceMonitorIds takes precedence, legacy is ignored.
        var payload = """
            {
              "output": {
                "monitorIds": ["0"],
                "audienceMonitorIds": ["1"]
              }
            }
            """;
        await File.WriteAllTextAsync(Path.Combine(root, "settings.json"), payload);

        await svc.LoadAsync();

        Assert.AreEqual("1", Assert.ContainsSingle(svc.Settings.Output.AudienceMonitorIds), "audienceMonitorIds must win when it is non-empty, even if legacyMonitorIds is also present");
    }

    // ── Guard clauses ─────────────────────────────────────────────────────────

    // ── Show deck toolbar settings ────────────────────────────────────────────

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_deck_view_mode()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s => s.Show.DeckViewMode = "list");

        await svc.SaveAsync();

        var svc2 = CreateService(root);
        await svc2.LoadAsync();

        Assert.AreEqual("list", svc2.Settings.Show.DeckViewMode);
    }

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_group_by_section()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s => s.Show.GroupBySection = true);

        await svc.SaveAsync();

        var svc2 = CreateService(root);
        await svc2.LoadAsync();

        Assert.IsTrue(svc2.Settings.Show.GroupBySection);
    }

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_transparent_thumbnail_background_enabled()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s => s.Show.TransparentThumbnailBackgroundEnabled = false);

        await svc.SaveAsync();

        var svc2 = CreateService(root);
        await svc2.LoadAsync();

        Assert.IsFalse(svc2.Settings.Show.TransparentThumbnailBackgroundEnabled);
    }

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_transparent_thumbnail_color()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s => s.Show.TransparentThumbnailColor = "#1A2B3C");

        await svc.SaveAsync();

        var svc2 = CreateService(root);
        await svc2.LoadAsync();

        Assert.AreEqual("#1A2B3C", svc2.Settings.Show.TransparentThumbnailColor);
    }

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_deck_scale_step()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s => s.Show.DeckScaleStep = 4);

        await svc.SaveAsync();

        var svc2 = CreateService(root);
        await svc2.LoadAsync();

        Assert.AreEqual(4, svc2.Settings.Show.DeckScaleStep);
    }

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_global_show_transitions()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s =>
        {
            s.Show.GlobalSlideTransition = new ShowToolbarTransitionDto
            {
                Mode = "custom",
                DissolveDurationMs = 350,
                Custom = new SlideTransition
                {
                    Type = "wipe",
                    Duration = 600,
                    Parameters = new Dictionary<string, string> { ["direction"] = "fromRight" },
                },
            };
            s.Show.GlobalMediaTransition = new ShowToolbarTransitionDto
            {
                Mode = "dissolve",
                DissolveDurationMs = 450,
            };
            s.Show.FavoriteTransitions = new List<string> { "wipe", "slide" };
            s.Show.RecentTransitions = new List<string> { "zoom-in", "cut" };
        });

        await svc.SaveAsync();

        var svc2 = CreateService(root);
        await svc2.LoadAsync();

        Assert.AreEqual("custom", svc2.Settings.Show.GlobalSlideTransition.Mode);
        Assert.IsNotNull(svc2.Settings.Show.GlobalSlideTransition.Custom);
        Assert.AreEqual("wipe", svc2.Settings.Show.GlobalSlideTransition.Custom!.Type);
        Assert.AreEqual(600, svc2.Settings.Show.GlobalSlideTransition.Custom.Duration);
        Assert.AreEqual("fromRight", svc2.Settings.Show.GlobalSlideTransition.Custom.Parameters!["direction"]);
        Assert.AreEqual("dissolve", svc2.Settings.Show.GlobalMediaTransition.Mode);
        Assert.AreEqual(450, svc2.Settings.Show.GlobalMediaTransition.DissolveDurationMs);
        Assert.AreSequenceEqual(new string[] { "wipe", "slide" }, svc2.Settings.Show.FavoriteTransitions);
        Assert.AreSequenceEqual(new string[] { "zoom-in", "cut" }, svc2.Settings.Show.RecentTransitions);
    }

    [TestMethod]
    public async Task SaveAsync_writes_global_show_transitions_to_portable_show_config()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s =>
        {
            s.Show.GlobalSlideTransition = new ShowToolbarTransitionDto
            {
                Mode = "cut",
                DissolveDurationMs = 200,
            };
            s.Show.GlobalMediaTransition = new ShowToolbarTransitionDto
            {
                Mode = "custom",
                Custom = new SlideTransition
                {
                    Type = "fade",
                    Duration = 500,
                    Easing = "ease-out",
                },
            };
        });

        await svc.SaveAsync();

        var showJson = await File.ReadAllTextAsync(Path.Combine(root, "Configurations", "Show.json"));

        Assert.Contains("\"globalSlideTransition\"", showJson);
        Assert.Contains("\"globalMediaTransition\"", showJson);
        Assert.Contains("\"mode\": \"cut\"", showJson);
        Assert.Contains("\"mode\": \"custom\"", showJson);
    }

    [TestMethod]
    public void Update_preserves_global_transitions_when_only_unrelated_show_fields_change()
    {
        var (_, root) = CreateService();
        var svc = CreateService(root);
        svc.Update(s =>
        {
            s.Show.GlobalSlideTransition = new ShowToolbarTransitionDto
            {
                Mode = "dissolve",
                DissolveDurationMs = 750,
            };
            s.Show.GlobalMediaTransition = new ShowToolbarTransitionDto
            {
                Mode = "cut",
            };
        });

        svc.Update(s => s.Show.DeckViewMode = "list");

        Assert.AreEqual("dissolve", svc.Settings.Show.GlobalSlideTransition.Mode);
        Assert.AreEqual(750, svc.Settings.Show.GlobalSlideTransition.DissolveDurationMs);
        Assert.AreEqual("cut", svc.Settings.Show.GlobalMediaTransition.Mode);
    }

    [TestMethod]
    public async Task LoadAsync_missing_deck_fields_uses_defaults()
    {
        var (svc, root) = CreateService();

        var payload = """
            {
              "show": {
                "defaultCenterView": "slides"
              }
            }
            """;
        await File.WriteAllTextAsync(Path.Combine(root, "settings.json"), payload);

        await svc.LoadAsync();

        Assert.AreEqual("thumbnail", svc.Settings.Show.DeckViewMode, "omitted field should default to thumbnail");
        Assert.IsFalse(svc.Settings.Show.GroupBySection);
        Assert.IsFalse(svc.Settings.Show.TransparentThumbnailBackgroundEnabled);
        Assert.AreEqual("#000000", svc.Settings.Show.TransparentThumbnailColor);
        Assert.AreEqual(2, svc.Settings.Show.DeckScaleStep);
    }
}