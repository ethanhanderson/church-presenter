using System.Text.Json;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Workspace;

/// <summary>
/// Regression tests for <see cref="ShowSessionCache"/>:
/// caching, path normalisation, prefetch scheduling, and invalidation.
/// </summary>
[TestClass]
public sealed class ShowSessionCacheTests
{
    private static PresentationDocument MakeDoc(string path) => new()
    {
        SourcePath = path,
        Manifest = new PresentationManifestDto { Title = System.IO.Path.GetFileNameWithoutExtension(path) },
        Slides = new List<SlideDto>
        {
            new() { Id = "s1", Type = "blank", Layers = JsonSerializer.SerializeToElement(Array.Empty<object>()) },
        },
    };

    private static (ShowSessionCache cache, FakePresentationDocumentService docsMock)
        CreateCache(params (string raw, string resolved)[] paths)
    {
        var (cache, docsMock, _) = CreateCacheWithAvailability(paths);
        return (cache, docsMock);
    }

    private static (ShowSessionCache cache, FakePresentationDocumentService docsMock, HashSet<string> existingPaths)
        CreateCacheWithAvailability(params (string raw, string resolved)[] paths)
    {
        var docsMock = new FakePresentationDocumentService();
        var contentMock = new FakeContentDirectoryService();
        var existingPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (raw, resolved) in paths)
        {
            var previousResolvePresentationPath = contentMock.ResolvePresentationPathHandler;
            contentMock.ResolvePresentationPathHandler = pathArg => Equals(pathArg, raw) ? resolved : previousResolvePresentationPath is { } previousResolvePresentationPathHandler ? previousResolvePresentationPathHandler(pathArg) : default!;
            var previousResolvePresentationPath2 = contentMock.ResolvePresentationPathHandler;
            contentMock.ResolvePresentationPathHandler = pathArg => Equals(pathArg, resolved) ? resolved : previousResolvePresentationPath2 is { } previousResolvePresentationPath2Handler ? previousResolvePresentationPath2Handler(pathArg) : default!;
            var openResult = MakeDoc(resolved);
            var previousOpen = docsMock.OpenHandler;
            docsMock.OpenHandler = pathArg => Equals(pathArg, resolved) ? openResult : previousOpen is { } previousOpenHandler ? previousOpenHandler(pathArg) : default!;
            existingPaths.Add(resolved);
        }

        var cache = new ShowSessionCache(
            docsMock,
            contentMock,
            NullLogger<ShowSessionCache>.Instance,
            existingPaths.Contains);

        return (cache, docsMock, existingPaths);
    }

    // ── GetOrLoad ────────────────────────────────────────────────────────────

    [TestMethod]
    public void GetOrLoad_loads_and_caches_document()
    {
        var (cache, docsMock) = CreateCache((@"relative\a.cpres", @"C:\abs\a.cpres"));

        var doc1 = cache.GetOrLoad(@"relative\a.cpres");
        var doc2 = cache.GetOrLoad(@"relative\a.cpres");

        Assert.IsNotNull(doc1);
        Assert.AreSame(doc2, doc1, "second call should return cached instance");
        Assert.ContainsSingle(call => Equals(call, @"C:\abs\a.cpres"), docsMock.OpenCalls);
    }

    [TestMethod]
    public void TryGet_returns_null_before_load()
    {
        var (cache, _) = CreateCache((@"a.cpres", @"C:\a.cpres"));

        Assert.IsNull(cache.TryGet(@"a.cpres"), "cache is empty before first load");
    }

    [TestMethod]
    public void TryGet_returns_doc_after_GetOrLoad()
    {
        var (cache, _) = CreateCache((@"a.cpres", @"C:\a.cpres"));
        cache.GetOrLoad(@"a.cpres");

        Assert.IsNotNull(cache.TryGet(@"a.cpres"));
    }

    // ── UpdateEntry ──────────────────────────────────────────────────────────

    [TestMethod]
    public void UpdateEntry_replaces_cached_document()
    {
        var (cache, _) = CreateCache((@"a.cpres", @"C:\a.cpres"));
        cache.GetOrLoad(@"a.cpres");

        var updated = MakeDoc(@"C:\a.cpres");
        cache.UpdateEntry(@"C:\a.cpres", updated);

        Assert.AreSame(updated, cache.TryGet(@"C:\a.cpres"));
    }

    // ── Invalidate ───────────────────────────────────────────────────────────

    [TestMethod]
    public void Invalidate_removes_cached_entry()
    {
        var (cache, docsMock) = CreateCache((@"a.cpres", @"C:\a.cpres"));
        cache.GetOrLoad(@"a.cpres");
        cache.Invalidate(@"C:\a.cpres");

        Assert.IsNull(cache.TryGet(@"C:\a.cpres"), "entry should be removed after invalidation");

        // Re-loading should go to disk again.
        cache.GetOrLoad(@"C:\a.cpres");
        Assert.HasCount(2, docsMock.OpenCalls.Where(call => Equals(call, @"C:\a.cpres")));
    }

    [TestMethod]
    public void TryGet_prunes_cached_entry_when_bundle_file_was_deleted()
    {
        var (cache, docsMock, existingPaths) = CreateCacheWithAvailability((@"a.cpres", @"C:\a.cpres"));
        cache.GetOrLoad(@"a.cpres");
        existingPaths.Remove(@"C:\a.cpres");

        Assert.IsNull(cache.TryGet(@"a.cpres"), "deleted bundles should not be served from memory");
        Assert.IsNull(cache.GetOrLoad(@"a.cpres"), "deleted bundles should not be re-opened");
        Assert.ContainsSingle(call => Equals(call, @"C:\a.cpres"), docsMock.OpenCalls);
    }

    [TestMethod]
    public void TryGet_prunes_cached_entry_when_bundle_file_was_replaced_at_same_path()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var resolvedPath = Path.Combine(root, "a.cpres");
        File.WriteAllText(resolvedPath, "first");

        var docsMock = new FakePresentationDocumentService();
        var original = MakeDoc(resolvedPath);
        original.Manifest.Title = "Original";
        var replacement = MakeDoc(resolvedPath);
        replacement.Manifest.Title = "Replacement";
        var openResults = new Queue<PresentationDocument>([original, replacement]);
        docsMock.OpenHandler = pathArg => Equals(pathArg, resolvedPath) && openResults.TryDequeue(out var next) ? next : default!;

        var contentMock = new FakeContentDirectoryService();
        var previousResolvePresentationPath = contentMock.ResolvePresentationPathHandler;
        contentMock.ResolvePresentationPathHandler = pathArg => Equals(pathArg, "a.cpres") ? resolvedPath : previousResolvePresentationPath is { } previousResolvePresentationPathHandler ? previousResolvePresentationPathHandler(pathArg) : default!;
        var previousResolvePresentationPath2 = contentMock.ResolvePresentationPathHandler;
        contentMock.ResolvePresentationPathHandler = pathArg => Equals(pathArg, resolvedPath) ? resolvedPath : previousResolvePresentationPath2 is { } previousResolvePresentationPath2Handler ? previousResolvePresentationPath2Handler(pathArg) : default!;

        var cache = new ShowSessionCache(
            docsMock,
            contentMock,
            NullLogger<ShowSessionCache>.Instance,
            contentStore: new ContentStore(NullLogger<ContentStore>.Instance));

        Assert.AreSame(original, cache.GetOrLoad("a.cpres"));
        File.WriteAllText(resolvedPath, "replacement-content");

        Assert.IsNull(cache.TryGet("a.cpres"), "same-path replacements should invalidate cached documents");
        Assert.AreSame(replacement, cache.GetOrLoad("a.cpres"));
        Assert.HasCount(2, docsMock.OpenCalls.Where(call => Equals(call, resolvedPath)));
    }

    // ── ClearSession ─────────────────────────────────────────────────────────

    [TestMethod]
    public void ClearSession_empties_cache_and_session_paths()
    {
        var (cache, _) = CreateCache((@"a.cpres", @"C:\a.cpres"));
        cache.GetOrLoad(@"a.cpres");

        cache.ClearSession();

        Assert.IsEmpty(cache.SessionPaths);
        Assert.IsNull(cache.TryGet(@"C:\a.cpres"));
    }

    [TestMethod]
    public async Task PruneMissingFiles_removes_deleted_entries_from_cache_and_session_order()
    {
        var (cache, _, existingPaths) = CreateCacheWithAvailability(
            (@"a.cpres", @"C:\a.cpres"),
            (@"b.cpres", @"C:\b.cpres"));

        await cache.LoadSessionAsync(new[]
        {
            new PresentationRefDto { Path = @"a.cpres" },
            new PresentationRefDto { Path = @"b.cpres" },
        });
        existingPaths.Remove(@"C:\b.cpres");

        var pruned = cache.PruneMissingFiles();

        Assert.AreEqual(@"C:\b.cpres", Assert.ContainsSingle(pruned));
        Assert.AreSequenceEqual(new string[] { @"C:\a.cpres" }, cache.SessionPaths);
        Assert.IsNull(cache.TryGet(@"C:\b.cpres"));
    }

    // ── SetSessionOrder ──────────────────────────────────────────────────────

    [TestMethod]
    public void SetSessionOrder_sets_resolved_paths_without_loading_documents()
    {
        var (cache, docsMock) = CreateCache(
            (@"a.cpres", @"C:\a.cpres"),
            (@"b.cpres", @"C:\b.cpres"));

        cache.SetSessionOrder(new[]
        {
            new PresentationRefDto { Path = @"b.cpres" },
            new PresentationRefDto { Path = @"a.cpres" },
        });

        Assert.AreSequenceEqual(new string[] { @"C:\b.cpres", @"C:\a.cpres" }, cache.SessionPaths);
        Assert.IsEmpty(docsMock.OpenCalls);
    }

    [TestMethod]
    public async Task LIB_009_media_stream_and_structural_rows_are_never_opened_as_presentations()
    {
        var (cache, docsMock) = CreateCache((@"a.cpres", @"C:\a.cpres"), (@"clip.mp4", @"C:\clip.mp4"));

        await cache.LoadSessionAsync(new[]
        {
            new PresentationRefDto { Path = @"clip.mp4", Kind = PlaylistCatalogItemKinds.Media },
            new PresentationRefDto { Path = @"a.cpres" },
            new PresentationRefDto { Url = "https://x.example/s", Kind = PlaylistCatalogItemKinds.VideoStream },
        });

        Assert.AreSequenceEqual(new string[] { @"C:\a.cpres" }, cache.SessionPaths);
        Assert.DoesNotContain(call => Equals(call, @"C:\clip.mp4"), docsMock.OpenCalls);
    }

    // ── LoadSessionAsync ─────────────────────────────────────────────────────

    [TestMethod]
    public async Task LoadSessionAsync_loads_first_item_eagerly()
    {
        var (cache, docsMock) = CreateCache(
            (@"a.cpres", @"C:\a.cpres"),
            (@"b.cpres", @"C:\b.cpres"));

        var items = new List<PresentationRefDto>
        {
            new() { Path = @"a.cpres", Title = "A" },
            new() { Path = @"b.cpres", Title = "B" },
        };

        await cache.LoadSessionAsync(items);

        Assert.IsNotNull(cache.TryGet(@"C:\a.cpres"), "first item loaded eagerly");
        Assert.HasCount(2, cache.SessionPaths);
    }

    [TestMethod]
    public async Task LoadSessionAsync_loads_all_items_in_background()
    {
        var (cache, docsMock) = CreateCache(
            (@"a.cpres", @"C:\a.cpres"),
            (@"b.cpres", @"C:\b.cpres"),
            (@"c.cpres", @"C:\c.cpres"));

        var items = new List<PresentationRefDto>
        {
            new() { Path = @"a.cpres", Title = "A" },
            new() { Path = @"b.cpres", Title = "B" },
            new() { Path = @"c.cpres", Title = "C" },
        };

        await cache.LoadSessionAsync(items);
        await Task.Delay(50); // Allow background loads to complete.

        Assert.IsNotNull(cache.TryGet(@"C:\b.cpres"), "remaining items loaded in background");
        Assert.IsNotNull(cache.TryGet(@"C:\c.cpres"));
    }

    [TestMethod]
    public async Task LoadSessionAsync_preserves_previously_loaded_docs_across_sessions()
    {
        // Once loaded, a presentation stays in the cache regardless of which session is active.
        var (cache, _) = CreateCache(
            (@"a.cpres", @"C:\a.cpres"),
            (@"b.cpres", @"C:\b.cpres"));

        await cache.LoadSessionAsync(new[] { new PresentationRefDto { Path = @"a.cpres" } });
        Assert.IsNotNull(cache.TryGet(@"C:\a.cpres"));

        await cache.LoadSessionAsync(new[] { new PresentationRefDto { Path = @"b.cpres" } });

        // a.cpres remains cached — it was previously loaded and is never evicted.
        Assert.IsNotNull(cache.TryGet(@"C:\a.cpres"), "loaded docs are retained across sessions");
        Assert.IsNotNull(cache.TryGet(@"C:\b.cpres"), "new session item should be loaded");
        // SessionPaths reflects only the active session's items.
        Assert.HasCount(1, cache.SessionPaths);
        Assert.Contains(@"C:\b.cpres", cache.SessionPaths);
    }

    // ── SchedulePrefetch ─────────────────────────────────────────────────────

    [TestMethod]
    public async Task SchedulePrefetch_loads_next_items_in_background()
    {
        var (cache, docsMock) = CreateCache(
            (@"a.cpres", @"C:\a.cpres"),
            (@"b.cpres", @"C:\b.cpres"),
            (@"c.cpres", @"C:\c.cpres"));

        // Set up session order manually via LoadSessionAsync.
        await cache.LoadSessionAsync(new[]
        {
            new PresentationRefDto { Path = @"a.cpres" },
            new PresentationRefDto { Path = @"b.cpres" },
            new PresentationRefDto { Path = @"c.cpres" },
        });
        await Task.Delay(50);

        // All items should be cached now (background load).
        Assert.IsNotNull(cache.TryGet(@"C:\b.cpres"));
        Assert.IsNotNull(cache.TryGet(@"C:\c.cpres"));

        // Verify that SchedulePrefetch doesn't reload already-warm items.
        docsMock.ClearInvocations();
        cache.SchedulePrefetch(@"C:\a.cpres", lookAhead: 2);
        await Task.Delay(50);

        Assert.IsEmpty(docsMock.OpenCalls);
    }
}