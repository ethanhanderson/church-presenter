using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

[ReferenceArea(ReferenceAreas.CacheAndRecovery)]
[TestClass]
public sealed class PreparedCueCacheTests
{
    [TestMethod]
    public void Set_and_TryGet_returns_hot_cache_hit()
    {
        PreparedCueCache cache = new();
        CueRequest request = CreateRequest("slide-1");
        PreparedCueRecord record = CreateRecord("slide-1");

        cache.Set(request, record);

        bool hit = cache.TryGet(request, out PreparedCueRecord cached, out CacheHitTier tier);
        Assert.IsTrue(hit);
        Assert.AreEqual(record, cached);
        Assert.AreEqual(CacheHitTier.Hot, tier);
    }

    [TestMethod]
    public void Invalidate_removes_matching_content()
    {
        PreparedCueCache cache = new();
        CueRequest request = CreateRequest("slide-1");
        PreparedCueRecord record = CreateRecord("slide-1");
        cache.Set(request, record);

        cache.Invalidate(new ContentRef { Kind = ContentRefKind.Slide, Id = "slide-1" });

        Assert.IsFalse(cache.TryGet(request, out _, out CacheHitTier tier));
        Assert.AreEqual(CacheHitTier.Miss, tier);
    }

    [TestMethod]
    public void Evicts_least_recently_used_entries_when_byte_budget_exceeded()
    {
        PreparedCueCache cache = new(maxHotBytes: 100);
        CueRequest first = CreateRequest("first");
        CueRequest second = CreateRequest("second");
        cache.Set(first, CreateRecord("first", sizeCostBytes: 60));
        cache.Set(second, CreateRecord("second", sizeCostBytes: 60));

        Assert.IsFalse(cache.TryGet(first, out _, out _));
        Assert.IsTrue(cache.TryGet(second, out PreparedCueRecord cached, out _));
        Assert.AreEqual("second", cached.ContentRef.Id);
    }

    private static CueRequest CreateRequest(string id) =>
        new()
        {
            CueKind = CueKind.Slide,
            Layer = OutputLayerKind.Slide,
            ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = id },
        };

    private static PreparedCueRecord CreateRecord(string id, int sizeCostBytes = 1) =>
        new()
        {
            Target = BuiltInLayerIds.For(OutputLayerKind.Slide), Role = OutputLayerKind.Slide,
            ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = id },
            Payload = new RenderPayloadDescriptor { Id = id, Kind = RenderPayloadKind.Presentation },
            SizeCostBytes = sizeCostBytes,
        };
}
