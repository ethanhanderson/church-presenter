using ChurchPresenter.Cloud.SetLists;

namespace ChurchPresenter.App.Tests.Cloud.SetLists;

[TestClass]
public sealed class SongPresentationFactoryTests
{
    [TestMethod]
    public async Task Lyrics_become_slides_with_sections_and_the_new_id_is_the_manifest_id()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        var song = kit.Song(Guid.NewGuid(), 0, "Amazing Grace", "[Verse 1]\nAmazing grace\nHow sweet\n\n[Chorus]\nMy chains are gone");

        var id = await kit.Factory.CreateFromLyricsAsync(song, library);

        await kit.Catalog.LoadAsync();
        var entry = kit.Catalog.Catalog.Libraries.Single(l => l.Id == library).Presentations.Single();
        var project = kit.Projects.Open(entry.Path);
        Assert.AreEqual(id, project.Manifest.PresentationId);
        Assert.AreEqual("Amazing Grace", project.Manifest.Title);
        Assert.HasCount(2, project.Slides);
        CollectionAssert.AreEqual(new[] { "verse", "chorus" }, project.Slides.Select(s => s.Section).ToArray());
        Assert.HasCount(2, project.Arrangement.Sections);
        Assert.HasCount(2, project.Arrangement.Order);
    }

    [TestMethod]
    public async Task The_arrangement_of_the_song_is_kept_as_a_named_arrangement()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        var song = kit.Song(Guid.NewGuid(), 0, "Arr", "Verse 1\nA\n\nChorus\nB", arrangement: "Acoustic");

        await kit.Factory.CreateFromLyricsAsync(song, library);

        await kit.Catalog.LoadAsync();
        var project = kit.Projects.Open(kit.Catalog.Catalog.Libraries.Single(l => l.Id == library).Presentations.Single().Path);
        var named = project.Arrangement.Arrangements.Single(a => a.Name == "Acoustic");
        Assert.AreEqual(named.Id, project.Arrangement.ActiveArrangementId);
        Assert.HasCount(2, named.Groups);
    }

    [TestMethod]
    public async Task The_same_title_twice_gets_two_unique_folders_with_unsafe_characters_removed()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        var song = kit.Song(Guid.NewGuid(), 0, "Who/What: Is?", "A");

        var first = await kit.Factory.CreateFromLyricsAsync(song, library);
        var second = await kit.Factory.CreateFromLyricsAsync(song, library);

        Assert.AreNotEqual(first, second);
        await kit.Catalog.LoadAsync();
        var paths = kit.Catalog.Catalog.Libraries.Single(l => l.Id == library).Presentations.Select(p => p.Path).ToList();
        Assert.HasCount(2, paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        Assert.IsFalse(paths.Any(p => p.IndexOfAny(['?', ':']) >= 0));
    }

    [TestMethod]
    public async Task An_unknown_library_is_refused_and_creates_nothing()
    {
        var kit = await SetListKit.CreateAsync();

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => kit.Factory.CreateFromLyricsAsync(kit.Song(Guid.NewGuid(), 0, "X", "A"), "no-such-library"));

        await kit.Catalog.LoadAsync();
        Assert.IsFalse(kit.Catalog.Catalog.Libraries.Any(l => l.Presentations.Any(p => p.Title == "X")));
    }
}
