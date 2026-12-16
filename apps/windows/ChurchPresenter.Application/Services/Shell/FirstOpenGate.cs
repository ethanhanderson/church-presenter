using System.Collections.Concurrent;

namespace ChurchPresenter.Services.Shell;

/// <summary>
/// Keys of the shell pages whose main content plays an entrance the first time the page opens after launch.
/// </summary>
public static class FirstOpenKeys
{
    public const string Show = "Show";
    public const string Editor = "Editor";
    public const string Reflow = "Reflow";
    public const string ThemeLibrary = "ThemeLibrary";
    public const string Settings = "Settings";
}

/// <summary>
/// Remembers which pages have opened in this app session, so the content entrance of a page plays only on its first open (I176).
/// </summary>
public interface IFirstOpenGate
{
    /// <summary>
    /// Requires: <paramref name="key"/> is not empty.
    /// Ensures: returns true the first time a key is claimed on this instance and false on every later call; thread-safe; keys compare ordinally.
    /// </summary>
    bool TryClaim(string key);

    /// <summary>Ensures: true after <see cref="TryClaim"/> has claimed <paramref name="key"/> on this instance.</summary>
    bool HasOpened(string key);
}

/// <summary>Session-lifetime <see cref="IFirstOpenGate"/>; one singleton per app process (I176).</summary>
public sealed class FirstOpenGate : IFirstOpenGate
{
    private readonly ConcurrentDictionary<string, byte> _opened = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public bool TryClaim(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return _opened.TryAdd(key, 0);
    }

    /// <inheritdoc />
    public bool HasOpened(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return _opened.ContainsKey(key);
    }
}
