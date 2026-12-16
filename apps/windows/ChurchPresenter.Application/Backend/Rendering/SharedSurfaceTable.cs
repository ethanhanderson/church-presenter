#nullable enable

using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Names one shared static raster: the pixels of one layer take at one raster size (I159).
/// Two screens that ask for equal keys on one compositor draw once and show the same surface.
/// <see cref="Content"/> is <see cref="RenderLayerStateKey.BuildContentStamp"/>: a build step keeps the take id and changes the content, so the take id alone is not enough.
/// <see cref="Variant"/> tells the rasters of one take apart (the whole scene, or one static run of a layered slide).
/// <see cref="Generation"/> changes after a GPU device replacement, so no screen shows a surface of the lost device.
/// </summary>
public readonly record struct SharedRasterKey(
    LayerId Layer,
    long TakeId,
    string Content,
    string Variant,
    int Width,
    int Height,
    int Generation);

/// <summary>
/// One holder of one shared surface. A sprite owns its lease and releases that lease, never "a key",
/// so a late continuation of an older take cannot release the lease of a newer take.
/// </summary>
public sealed class SurfaceLease<TSurface> where TSurface : class
{
    internal SurfaceLease(SharedRasterKey key, TSurface surface, bool needsDraw)
    {
        Key = key;
        Surface = surface;
        NeedsDraw = needsDraw;
    }

    /// <summary>Gets the key this lease holds.</summary>
    public SharedRasterKey Key { get; }

    /// <summary>Gets the surface. It stays valid while the lease is not released.</summary>
    public TSurface Surface { get; }

    /// <summary>Gets whether the holder must draw into <see cref="Surface"/> (no earlier holder drew it).</summary>
    public bool NeedsDraw { get; }

    /// <summary>Gets whether <see cref="SharedSurfaceTable{TSurface}.Release"/> was called for this lease.</summary>
    public bool IsReleased { get; internal set; }
}

/// <summary>
/// Reference-counted table of shared static surfaces for one compositor (I159), with a bounded list of spare surfaces (C738).
/// The surface type is generic so the policy has no UI framework dependency (I2). The caller serializes calls (the UI thread).
/// Requires: the caller sets a brush of a surface to null (and disposes the brush) before it calls <see cref="Release"/>, and closes only the surfaces returned by <see cref="DrainRetired"/>, on a later dispatcher turn.
/// Ensures: one entry for each live key, however many screens hold it; a surface is never handed out twice for different keys at one time.
/// Ensures: a surface leaves the table (retired) only when its last lease is released and it is not kept as a spare, or when it is a spare that is over the bound or of an older generation.
/// Ensures: at most <see cref="MaxSpares"/> spare surfaces stay in the table, so a released surface does not grow memory without bound; a spare of the right size is reused by the next new key.
/// Ensures: the live surface count is the number of distinct keys in use, so for N screens of one size it does not depend on N.
/// </summary>
public sealed class SharedSurfaceTable<TSurface> where TSurface : class
{
    /// <summary>The number of idle surfaces one table keeps for reuse.</summary>
    public const int DefaultMaxSpares = 2;

    private readonly Dictionary<SharedRasterKey, Entry> _entries = new();

    // Oldest first. A spare has no holder and no brush.
    private readonly List<Spare> _spares = [];
    private readonly List<TSurface> _retired = [];
    private int _generation;

    /// <summary>Initializes a table with <paramref name="maxSpares"/> spare surfaces at most.</summary>
    public SharedSurfaceTable(int maxSpares = DefaultMaxSpares)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxSpares);
        MaxSpares = maxSpares;
    }

    /// <summary>Gets the bound on idle surfaces the table keeps.</summary>
    public int MaxSpares { get; }

    /// <summary>Gets the generation new keys must carry. It rises after a GPU device replacement.</summary>
    public int Generation => _generation;

    /// <summary>Gets the number of surfaces that have at least one holder.</summary>
    public int InUseCount => _entries.Count;

    /// <summary>Gets the number of idle surfaces kept for reuse.</summary>
    public int SpareCount => _spares.Count;

    /// <summary>Gets the number of surfaces waiting for <see cref="DrainRetired"/>.</summary>
    public int RetiredCount => _retired.Count;

    /// <summary>Gets the number of holders of <paramref name="key"/>.</summary>
    public int HolderCount(SharedRasterKey key) => _entries.TryGetValue(key, out Entry? entry) ? entry.Holders : 0;

    /// <summary>
    /// Raises the generation after a GPU device replacement. Surfaces of older generations stay valid for their holders until they release them,
    /// and are never kept as spares or shared with a new key.
    /// Ensures: spares of older generations are retired.
    /// </summary>
    public int AdvanceGeneration()
    {
        _generation++;
        RetireStaleSpares();
        return _generation;
    }

    /// <summary>
    /// Joins the key, creating the surface with <paramref name="create"/> (width, height) when no entry and no spare of the size exists.
    /// Ensures: <see cref="SurfaceLease{TSurface}.NeedsDraw"/> is true for the first holder, and for every holder until <see cref="MarkDrawn"/>.
    /// </summary>
    public SurfaceLease<TSurface> Acquire(SharedRasterKey key, Func<int, int, TSurface> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        if (_entries.TryGetValue(key, out Entry? entry))
        {
            entry.Holders++;
            return new SurfaceLease<TSurface>(key, entry.Surface, needsDraw: !entry.Drawn);
        }

        TSurface surface = TakeSpare(key) ?? create(key.Width, key.Height);
        _entries[key] = new Entry(surface) { Holders = 1 };
        return new SurfaceLease<TSurface>(key, surface, needsDraw: true);
    }

    /// <summary>Records that the pixels of the lease's key are drawn, so later holders do not draw again.</summary>
    public void MarkDrawn(SurfaceLease<TSurface> lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (!lease.IsReleased && _entries.TryGetValue(lease.Key, out Entry? entry) && ReferenceEquals(entry.Surface, lease.Surface))
            entry.Drawn = true;
    }

    /// <summary>
    /// Leaves the key. Returns false and changes nothing when this lease is already released.
    /// Ensures: the last holder to leave moves the surface to the spares (current generation, within the bound) or retires it.
    /// </summary>
    public bool Release(SurfaceLease<TSurface> lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (lease.IsReleased)
            return false;

        lease.IsReleased = true;
        if (!_entries.TryGetValue(lease.Key, out Entry? entry) || !ReferenceEquals(entry.Surface, lease.Surface))
            return false;

        entry.Holders--;
        if (entry.Holders > 0)
            return true;

        _entries.Remove(lease.Key);
        if (lease.Key.Generation != _generation || MaxSpares == 0)
        {
            _retired.Add(entry.Surface);
            return true;
        }

        _spares.Add(new Spare(entry.Surface, lease.Key.Width, lease.Key.Height));
        while (_spares.Count > MaxSpares)
        {
            _retired.Add(_spares[0].Surface);
            _spares.RemoveAt(0);
        }

        return true;
    }

    /// <summary>Takes the surfaces the caller must close now (on a later dispatcher turn). The table forgets them.</summary>
    public IReadOnlyList<TSurface> DrainRetired()
    {
        if (_retired.Count == 0)
            return [];

        TSurface[] surfaces = [.. _retired];
        _retired.Clear();
        return surfaces;
    }

    /// <summary>
    /// Retires every spare, and returns every surface the table holds that has no holder (spares and retired). Used when the last screen leaves the compositor.
    /// Surfaces that still have holders stay; their holders release them.
    /// </summary>
    public IReadOnlyList<TSurface> DrainIdle()
    {
        foreach (Spare spare in _spares)
            _retired.Add(spare.Surface);

        _spares.Clear();
        return DrainRetired();
    }

    private TSurface? TakeSpare(SharedRasterKey key)
    {
        if (key.Generation != _generation)
            return null;

        for (int index = _spares.Count - 1; index >= 0; index--)
        {
            Spare spare = _spares[index];
            if (spare.Width != key.Width || spare.Height != key.Height)
                continue;

            _spares.RemoveAt(index);
            return spare.Surface;
        }

        return null;
    }

    private void RetireStaleSpares()
    {
        // A spare is kept only for the current generation (Release checks it), so a generation change retires all of them.
        foreach (Spare spare in _spares)
            _retired.Add(spare.Surface);

        _spares.Clear();
    }

    private sealed class Entry(TSurface surface)
    {
        public TSurface Surface { get; } = surface;

        public int Holders { get; set; }

        public bool Drawn { get; set; }
    }

    private readonly record struct Spare(TSurface Surface, int Width, int Height);
}

/// <summary>
/// What identifies the pixels of a scene layer take for sharing: the take id and the content stamp (<see cref="RenderLayerStateKey.BuildContentStamp"/>) (I159).
/// </summary>
public readonly record struct SceneRasterIdentity(long TakeId, string Content);
