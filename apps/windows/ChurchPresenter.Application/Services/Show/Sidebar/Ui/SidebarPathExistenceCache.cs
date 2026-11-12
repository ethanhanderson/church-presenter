using System.Collections.Concurrent;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>
/// Answers "does this path exist" for <c>SidebarProjection.BuildItems</c> without disk I/O on the UI thread (LIB-064).
/// A first-time path answers true at once and is probed on a background task. When a probe finds the file missing,
/// <see cref="Changed"/> fires so the sidebar can refresh the missing-source chrome. Answers stay until <see cref="Invalidate"/> replaces them.
/// </summary>
public sealed class SidebarPathExistenceCache
{
    private readonly Func<string, bool> _probe;
    private readonly ConcurrentDictionary<string, bool> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="probe">Does the real check (file system). It runs on a thread pool thread.</param>
    public SidebarPathExistenceCache(Func<string, bool> probe)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
    }

    /// <summary>Raised on a background thread after a probe changes an answer from the assumed true to false, or back.</summary>
    public event EventHandler? Changed;

    /// <summary>Cached answer, or true while the first probe runs.</summary>
    public bool Exists(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return true;

        if (_known.TryGetValue(path, out var known))
            return known;

        if (_pending.TryAdd(path, 0))
            _ = Task.Run(() => ProbeAsync(path));

        return true;
    }

    /// <summary>Probes every known path again in the background. The old answer stays until the new one arrives, so rows do not flicker.</summary>
    public void Invalidate()
    {
        var stale = _known.Keys.ToList();
        foreach (var path in stale)
        {
            if (_pending.TryAdd(path, 0))
                _ = Task.Run(() => ProbeAsync(path));
        }
    }

    private Task ProbeAsync(string path)
    {
        var exists = SafeProbe(path);
        var previous = _known.TryGetValue(path, out var old) ? old : true;
        _known[path] = exists;
        _pending.TryRemove(path, out _);
        if (previous != exists)
            Changed?.Invoke(this, EventArgs.Empty);

        return Task.CompletedTask;
    }

    private bool SafeProbe(string path)
    {
        try
        {
            return _probe(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
