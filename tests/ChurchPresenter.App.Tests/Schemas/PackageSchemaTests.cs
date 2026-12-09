using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.Services.Content;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Schemas;

/// <summary>
/// The JSON Schemas under <c>schemas/</c> describe the TARGET file shapes. These tests prove (1) every schema loads and its
/// refs resolve, (2) each schema accepts a target sample and rejects a known-bad one, and (3) the current writers' output
/// matches; where a writer does not match yet, the test is skipped with its Gap caveat.
/// </summary>
[TestClass]
public sealed class PackageSchemaTests
{
    private const string Provenance = "\"provenance\":{\"kind\":\"manual\"}";

    public static IEnumerable<(string Schema, string Json)> TargetSamples =>
    [
        ("cpres.manifest.schema.json", "{\"formatVersion\":\"1.0.0\",\"presentationId\":\"p1\"," + Provenance + ",\"bundleMode\":\"document\",\"themeBinding\":{\"mode\":\"linked\"}}"),
        ("cpres.manifest.schema.json", "{\"formatVersion\":\"1.0.0\",\"presentationId\":\"p1\"," + Provenance + ",\"destinationLayerId\":\"custom-lobby-slides\"}"),
        ("cpres.manifest.schema.json", "{\"formatVersion\":\"1.0.0\",\"presentationId\":\"p1\"," + Provenance + ",\"destinationLayerId\":null}"),
        ("cpres.slides.schema.json", """[{"id":"s1","transition":{"type":"fade"},"buildSteps":[{"layerId":"l1","direction":"in"}],"groupId":"g1"}]"""),
        ("cpres.slides.schema.json", """[{"id":"s1","mediaCues":[{"id":"c1","mediaId":"m1","mediaType":"video","target":"mediaUnderlay","endBehavior":"clearAfterLastFrame","role":"foreground"}]}]"""),
        ("cpres.arrangement.schema.json", """{"order":["s1"],"sections":[{"id":"g1","slideIds":["s1"]}],"arrangements":[{"id":"natural","groups":[{"sectionGroupId":"g1"}]}],"autoAdvanceSeconds":2.5}"""),
        ("cplibrary.manifest.schema.json", """{"formatVersion":"1.0.0","packageType":"library","name":"Hymns","exportedAt":"2026-01-01T00:00:00Z"}"""),
        ("cplibrary.library.schema.json", """{"id":"l1","name":"Hymns","presentations":[{"path":"presentations/Amazing Grace.cpres","presentationId":"p1","destinationLayerId":"Slide"}]}"""),
        ("cpplaylist.manifest.schema.json", """{"formatVersion":"1.2.0","packageType":"playlist","name":"Sunday","exportedAt":"2026-01-01T00:00:00Z","includeMedia":false}"""),
        ("cpplaylist.playlist.schema.json", """{"id":"p1","name":"Sunday","items":[{"id":"a","kind":"header","label":"Welcome","color":"#AABBCC"},{"id":"b","kind":"presentation","path":"presentations/Song.cpres"},{"id":"c","kind":"presentation","path":"presentations/Song.cpres"},{"id":"d","kind":"media","cueId":"cue-1"},{"id":"e","kind":"videoStream","label":"Cam","url":"rtmp://host/live"}]}"""),
        ("cpsupport.manifest.schema.json", """{"formatVersion":"1.0.0","packageType":"support","files":[{"path":"Configurations/Output.json","sha256":"0000000000000000000000000000000000000000000000000000000000000000"}]}"""),
        ("media.index.schema.json", """{"schemaVersion":1,"items":[{"id":"m1","name":"Intro","path":"Media/Files/intro.mp4","type":"video","mime":null,"duration":12.5,"width":1920,"height":1080,"addedAt":"2026-01-01T00:00:00Z","cueDefaults":{"target":"mediaUnderlay","fit":"cover","autoplay":true,"loop":false,"muted":false,"transition":null,"endBehavior":"clearAfterLastFrame","role":"foreground","playNext":true},"destinationLayerId":"custom-lobby-media"}],"playlists":[{"id":"p1","name":"Sunday","createdAt":"2026-01-01T00:00:00Z","updatedAt":null}]}"""),
        ("media.index.schema.json", """{"schemaVersion":1,"items":[{"id":"m2","path":"Media/Files/bg.png","type":"image","cueDefaults":{"loop":true}}],"playlists":[]}"""),
        ("media.playlist.schema.json", """{"schemaVersion":1,"id":"p1","name":"Sunday","items":[{"id":"m1","path":"Media/Files/a.mp3","type":"audio","cueDefaults":{"target":"audio","endBehavior":"fadeToClear"},"destinationLayerId":"audio"}]}"""),
        ("output.layer-stack.schema.json", """{"version":2,"layers":[{"id":"media","name":"Media","builtInKind":"Media","accepts":["Media","Image"],"occupancy":"Single"},{"id":"slide","name":"Slide","builtInKind":"Slide","accepts":["Slide"],"occupancy":"Single","enabled":false},{"id":"custom-lower-third","name":"Lower third","accepts":["Slide","Image"],"occupancy":"Single","opacity":0.9,"blendMode":"Normal"},{"id":"mask","name":"Mask","builtInKind":"Mask","accepts":["Mask"],"occupancy":"Single"}]}"""),
        ("output.layer-stack.schema.json", """{"version":4,"defaultTargets":{"Slide":"custom-lobby-slides","Media":"custom-lobby-media"},"layers":[{"id":"custom-lobby-media","name":"Lobby media","accepts":["Media","Image"],"occupancy":"Single"},{"id":"custom-lobby-slides","name":"Lobby slides","accepts":["Slide"],"occupancy":"Single","enabled":false},{"id":"mask","name":"Mask","builtInKind":"Mask","accepts":["Mask"],"occupancy":"Single"}]}"""),
        ("output.layer-stack.schema.json", """{"version":3,"layers":[{"id":"custom-lobby-media","name":"Lobby media","accepts":["Media","Image"],"occupancy":"Single"},{"id":"custom-lobby-slides","name":"Lobby slides","accepts":["Slide"],"occupancy":"Single","slideMediaLayerId":"custom-lobby-media"},{"id":"mask","name":"Mask","builtInKind":"Mask","accepts":["Mask"],"occupancy":"Single"}]}"""),
        ("output.layer-stack.schema.json", """{"version":2,"audioEnabled":false,"layers":[{"id":"mask","name":"Mask","builtInKind":"Mask","accepts":["Mask"],"occupancy":"Single"}]}"""),
        ("configurations.audio.schema.json", """{"version":1,"outputs":[{"id":"main","name":"Main","volume":1}],"audioBin":"main"}"""),
        ("configurations.audio.schema.json", """{"version":3,"outputs":[{"id":"main","name":"Main","volume":0.8},{"id":"output-stage","name":"Stage","volume":0.5}],"audioBin":"off","layerRoutes":{"media":"output-stage","custom-lobby":"off"}}"""),
    ];

    public static IEnumerable<(string Schema, string Json, string Because)> BadSamples =>
    [
        ("cpres.manifest.schema.json", "{\"formatVersion\":\"2.0.0\",\"presentationId\":\"p1\"," + Provenance + "}", "unsupported major"),
        ("cpres.manifest.schema.json", "{\"formatVersion\":\"1.0.0\",\"presentationId\":\"p1\"," + Provenance + ",\"externalSong\":{}}", "externalSong is never written"),
        ("cpres.manifest.schema.json", "{\"formatVersion\":\"1.0.0\",\"presentationId\":\"p1\"," + Provenance + ",\"destinationLayerId\":\"Lower Third\"}", "destinationLayerId must be a layer slug"),
        ("cpres.slides.schema.json", """[{"id":"s1","animations":{"buildIn":[]}}]""", "animations is absent after save"),
        ("cpres.slides.schema.json", """[{"id":"s1","mediaCues":[{"id":"c1","mediaId":"m1","endBehavior":"explode"}]}]""", "endBehavior is one of three values"),
        ("cpres.slides.schema.json", """[{"id":"s1","mediaCues":[{"id":"c1","mediaId":"m1","role":"midground"}]}]""", "role is foreground or background"),
        ("cplibrary.library.schema.json", """{"id":"l1","name":"H","presentations":[{"path":"presentations/A.cpres","kind":"presentation"}]}""", "library rows carry no kind"),
        ("cplibrary.library.schema.json", """{"id":"l1","name":"H","presentations":[{"path":"../A.cpres"}]}""", "zip-slip path"),
        ("cpplaylist.playlist.schema.json", """{"id":"p","name":"S","items":[{"id":"a","kind":"externalPlan","label":"Plan"}]}""", "externalPlan kind"),
        ("cpplaylist.playlist.schema.json", """{"id":"p","name":"S","items":[{"id":"a","kind":"videoStream","label":"C","url":"rtmp://u:pw@host/live"}]}""", "stream user-info"),
        ("cpsupport.manifest.schema.json", """{"formatVersion":"1.0.0","packageType":"support","files":[{"path":"MachineState/OutputBinding.json","sha256":"0000000000000000000000000000000000000000000000000000000000000000"}]}""", "MachineState entry"),
        ("media.index.schema.json", """{"items":[{"id":"m1","path":"a.mp4","cueDefaults":{"endBehavior":"explode"}}]}""", "endBehavior is one of three values"),
        ("media.index.schema.json", """{"items":[{"id":"m1","path":"a.mp4","cueDefaults":{"role":"midground"}}]}""", "role is foreground or background"),
        ("media.index.schema.json", """{"items":[{"id":"m1","path":"a.mp4","destinationLayerId":"Lower Third"}]}""", "destinationLayerId must be a layer slug"),
        ("media.playlist.schema.json", """{"id":"p1","name":"S","items":[{"id":"m1","path":"a.mp4","cueDefaults":{"playNext":"yes"}}]}""", "playNext is a boolean"),
        ("output.layer-stack.schema.json", """{"version":1,"layers":[{"id":"Lower Third","name":"L","accepts":["Slide"],"occupancy":"Single"}]}""", "custom id must be a lowercase custom- slug"),
        ("output.layer-stack.schema.json", """{"version":1,"layers":[{"id":"custom-a","name":"A","accepts":["Slide"],"occupancy":"Single","opacity":1.5}]}""", "opacity above 1"),
        ("output.layer-stack.schema.json", """{"version":1,"defaultTargets":{"Mask":"mask"},"layers":[{"id":"mask","name":"Mask","builtInKind":"Mask","accepts":["Mask"],"occupancy":"Single"}]}""", "Mask has no default layer setting"),
        ("output.layer-stack.schema.json", """{"version":1,"defaultTargets":{"Slide":"Lower Third"},"layers":[{"id":"mask","name":"Mask","builtInKind":"Mask","accepts":["Mask"],"occupancy":"Single"}]}""", "default target must be a layer slug"),
        ("configurations.audio.schema.json", """{"version":0,"outputs":[{"id":"main","name":"Main","volume":1}]}""", "version is 1 or more"),
        ("configurations.audio.schema.json", """{"version":1,"outputs":[{"id":"Output-Stage","name":"Stage","volume":1}]}""", "output id is lower case"),
        ("configurations.audio.schema.json", """{"version":1,"outputs":[{"id":"main","name":"","volume":1}]}""", "name is not empty"),
        ("configurations.audio.schema.json", """{"version":1,"outputs":[{"id":"main","name":"Main","volume":1.5}]}""", "volume is 0 to 1"),
        ("configurations.audio.schema.json", """{"version":1,"outputs":[{"id":"main","name":"Main","volume":1,"deviceId":"x"}]}""", "device ids are machine-local"),
        ("configurations.audio.schema.json", """{"version":1,"outputs":[{"id":"main","name":"Main","volume":1}],"audioBin":"speakers"}""", "audioBin is off or an output id"),
        ("configurations.audio.schema.json", """{"version":1,"outputs":[{"id":"main","name":"Main","volume":1}],"layerRoutes":{"media":"Stage"}}""", "route value is off or an output id"),
        ("configurations.audio.schema.json", """{"version":1,"outputs":[{"id":"main","name":"Main","volume":1}],"muted":["main"]}""", "mute is never stored"),
    ];

    [TestMethod]
    public void Every_schema_file_loads_and_the_set_is_complete()
    {
        Assert.AreSequenceEqual(
            new[]
            {
                "cpcollection.common.schema.json", "cplibrary.library.schema.json", "cplibrary.manifest.schema.json",
                "cpplaylist.manifest.schema.json", "cpplaylist.playlist.schema.json", "cpres.arrangement.schema.json",
                "cpres.manifest.schema.json", "cpres.slides.schema.json", "cpsupport.manifest.schema.json",
                "configurations.audio.schema.json", "configurations.macros.schema.json", "machinestate.control.schema.json", "machinestate.macropanel.schema.json", "media.index.schema.json", "media.playlist.schema.json", "output.layer-stack.schema.json",
            },
            SchemaSet.FileNames,
            SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    [DynamicData(nameof(TargetSamples))]
    public void A_target_sample_is_valid(string schema, string json) =>
        Assert.IsEmpty(SchemaSet.Validate(schema, json));

    [TestMethod]
    [DynamicData(nameof(BadSamples))]
    public void A_known_bad_sample_is_rejected(string schema, string json, string because) =>
        Assert.IsNotEmpty(SchemaSet.Validate(schema, json), because);

    [TestMethod]
    public async Task Writer_cpres_arrangement_matches_the_target_schema()
    {
        var folder = await SaveDailyStorePresentationAsync();
        Assert.IsEmpty(SchemaSet.Validate("cpres.arrangement.schema.json", await File.ReadAllTextAsync(Path.Combine(folder, "arrangement.json"))));
    }

    [TestMethod]
    [Ignore("Gap C350: PresentationManifest has no provenance property (and may write externalSong).")]
    public async Task Writer_cpres_manifest_matches_the_target_schema()
    {
        var folder = await SaveDailyStorePresentationAsync();
        Assert.IsEmpty(SchemaSet.Validate("cpres.manifest.schema.json", await File.ReadAllTextAsync(Path.Combine(folder, "manifest.json"))));
    }

    [TestMethod]
    [Ignore("Gap C350: the slide writer still emits 'animations'.")]
    public async Task Writer_cpres_slides_matches_the_target_schema()
    {
        var folder = await SaveDailyStorePresentationAsync();
        Assert.IsEmpty(SchemaSet.Validate("cpres.slides.schema.json", await File.ReadAllTextAsync(Path.Combine(folder, "slides.json"))));
    }

    [TestMethod]
    public async Task Writer_cplibrary_manifest_matches_the_target_schema()
    {
        var package = await ExportLibraryAsync();
        Assert.IsEmpty(SchemaSet.Validate("cplibrary.manifest.schema.json", ContentRootFixture.ReadEntry(package, "manifest.json")));
    }

    [TestMethod]
    [Ignore("Gap C312, C313: library rows carry kind and itemId, and paths use Presentations/ (capital P).")]
    public async Task Writer_cplibrary_library_matches_the_target_schema()
    {
        var package = await ExportLibraryAsync();
        Assert.IsEmpty(SchemaSet.Validate("cplibrary.library.schema.json", ContentRootFixture.ReadEntry(package, "library.json")));
    }

    [TestMethod]
    public async Task Writer_cpplaylist_manifest_matches_the_target_schema()
    {
        var package = await ExportPlaylistAsync();
        Assert.IsEmpty(SchemaSet.Validate("cpplaylist.manifest.schema.json", ContentRootFixture.ReadEntry(package, "manifest.json")));
    }

    [TestMethod]
    [Ignore("Gap C312, C313: playlist rows use itemId (not id) and Presentations/ (capital P).")]
    public async Task Writer_cpplaylist_playlist_matches_the_target_schema()
    {
        var package = await ExportPlaylistAsync();
        Assert.IsEmpty(SchemaSet.Validate("cpplaylist.playlist.schema.json", ContentRootFixture.ReadEntry(package, "playlist.json")));
    }

    [TestMethod]
    public async Task Writer_cpsupport_manifest_matches_the_target_schema()
    {
        var f = await ContentRootFixture.CreateAsync();
        await File.WriteAllTextAsync(f.Paths.GetSharedConfigPath("Timers"), """{"timers":[]}""");
        var package = ContentRootFixture.NewTempPath(".cpsupport");
        await f.NewSupportService().ExportAsync(package);

        Assert.IsEmpty(SchemaSet.Validate("cpsupport.manifest.schema.json", ContentRootFixture.ReadEntry(package, "manifest.json")));
    }

    /// <summary>Saves a presentation through the production daily-store writer and returns its folder.</summary>
    private static async Task<string> SaveDailyStorePresentationAsync()
    {
        var f = await ContentRootFixture.CreateAsync();
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projects = new PresentationProjectService(f.Paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var folder = Path.Combine(f.Paths.GetPresentationsRootDirectory(), "Schema Probe");
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest { PresentationId = "schema-probe", Title = "Schema Probe" },
            Slides = [new PresentationSlide { Id = "slide-1", Type = "lyric", Section = "verse", SectionLabel = "Verse 1" }],
        };

        projects.Save(project, folder);
        return folder;
    }

    private static async Task<string> ExportLibraryAsync()
    {
        var f = await ContentRootFixture.CreateAsync();
        var library = await f.AddLibraryAsync("Hymns", "Amazing Grace");
        var package = ContentRootFixture.NewTempPath(".cplibrary");
        await f.NewPackageService().ExportLibraryAsync(library.Id, package);
        return package;
    }

    private static async Task<string> ExportPlaylistAsync()
    {
        var f = await ContentRootFixture.CreateAsync();
        var library = await f.AddLibraryAsync("Hymns", "Amazing Grace");
        var playlist = await f.AddMixedPlaylistAsync("Sunday", library.Presentations[0].Path);
        var package = ContentRootFixture.NewTempPath(".cpplaylist");
        await f.NewPackageService().ExportPlaylistAsync(playlist.Id, package);
        return package;
    }
}
