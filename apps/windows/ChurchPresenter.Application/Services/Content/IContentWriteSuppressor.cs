namespace ChurchPresenter.Services.Content;

/// <summary>
/// Suppresses content-root watcher notifications for in-app writes that already publish change-bus events.
/// </summary>
public interface IContentWriteSuppressor
{
    /// <summary>Registers a path that should not trigger external-change handling until it expires.</summary>
    void Suppress(string path, TimeSpan duration);

    /// <summary>Returns <c>true</c> when watcher events for <paramref name="path"/> should be ignored.</summary>
    bool IsSuppressed(string path);
}

/// <inheritdoc />
public sealed class ContentWriteSuppressor : IContentWriteSuppressor
{
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _suppressedUntil = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public void Suppress(string path, TimeSpan duration)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        var fullPath = Path.GetFullPath(path);
        lock (_gate)
        {
            _suppressedUntil[fullPath] = DateTimeOffset.UtcNow.Add(duration);
        }
    }

    /// <inheritdoc />
    public bool IsSuppressed(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var fullPath = Path.GetFullPath(path);
        lock (_gate)
        {
            if (!_suppressedUntil.TryGetValue(fullPath, out var until))
                return false;

            if (until <= DateTimeOffset.UtcNow)
            {
                _suppressedUntil.Remove(fullPath);
                return false;
            }

            return true;
        }
    }
}
