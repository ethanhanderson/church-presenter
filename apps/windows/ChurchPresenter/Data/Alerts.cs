namespace ChurchPresenter.Data;

/// <summary>What a short message is about, and so what a toast has beside its words. Undo: Ctrl+Z takes it back. Warning and Error: an alert came.</summary>
public enum NoteKind { News, Undo, Warning, Error }

/// <summary>How much an alert matters.</summary>
public enum AlertLevel { Warning, Error }

/// <summary>A button of an alert.</summary>
/// <param name="Leaves">It opens another place, so the list of alerts closes. Else the list stays and shows what became of the alert.</param>
public sealed record AlertAction(string Text, Action Do, bool Leaves = true);

/// <summary>A problem of the app or the show that the operator has to solve or to check.</summary>
/// <param name="Key">It stays the same while the alert is about the same thing, and no other alert has it.</param>
/// <param name="Short">Two or three words for the title bar, such as "No display".</param>
public sealed record Alert(string Key, AlertLevel Level, string Short, string Title, string Message)
{
    /// <summary>The first one is the button, and the others are links below it.</summary>
    public AlertAction[] Actions { get; init; } = [];
    /// <summary>The operator read it. Null for an alert that stays until the problem is gone.</summary>
    public Action? Close { get; init; }

    /// <summary>It shows the same. What its buttons do is not compared.</summary>
    internal bool Shows(Alert other) => (Key, Level, Short, Title, Message, Close is null) == (other.Key, other.Level, other.Short, other.Title, other.Message, other.Close is null)
        && Actions.Select(a => a.Text).SequenceEqual(other.Actions.Select(a => a.Text));
}

/// <summary>
/// The alerts of the app and the show, for the status button in the title bar. The places for messages are these three, and no code makes
/// another one:
/// 1. News, such as what an agent did: <see cref="LiveState.Announce"/>. It is a toast at the bottom middle of the window and goes away by
///    itself. Work that takes a while, such as an import, has a toast until it is done.
/// 2. An alert about the app or the show, which asks for an action or a check, and stays until then: <see cref="Set"/>. News is never here.
/// 3. An alert about one page: an InfoBar of that page, right below its title. Help for one field or one dialog is beside it.
/// Requires: the UI thread. Ensures: a new alert is also a toast, once, so an operator who does not look at the title bar sees it.
/// </summary>
public static class Alerts
{
    static readonly List<(string Source, Alert Alert)> _all = [];

    /// <summary>The worst first, and then the oldest.</summary>
    public static IReadOnlyList<Alert> All => _all.Select(a => a.Alert).OrderByDescending(a => a.Level).ToList();
    public static event Action? Changed;

    /// <summary>All the alerts that one part of the app has now, in place of those that it had.</summary>
    public static void Set(string source, params Alert[] now)
    {
        var before = _all.Where(a => a.Source == source).Select(a => a.Alert).ToList();
        if (before.Count == 0 && now.Length == 0) return;
        // One that stays keeps its place. It takes the new actions, also when it shows the same.
        for (int i = _all.Count - 1; i >= 0; i--)
            if (_all[i].Source == source) { if (Array.Find(now, a => a.Key == _all[i].Alert.Key) is { } next) _all[i] = (source, next); else _all.RemoveAt(i); }
        _all.AddRange(now.Where(a => !before.Exists(b => b.Key == a.Key)).Select(a => (source, a)));
        if (before.Count == now.Length && before.TrueForAll(b => Array.Exists(now, b.Shows))) return;
        Changed?.Invoke();
        foreach (var a in now.Where(a => !before.Exists(b => (b.Key, b.Title, b.Level) == (a.Key, a.Title, a.Level))))
            LiveState.Current.Announce($"{a.Title}. {a.Message}", a.Level == AlertLevel.Error ? NoteKind.Error : NoteKind.Warning);
    }
}
