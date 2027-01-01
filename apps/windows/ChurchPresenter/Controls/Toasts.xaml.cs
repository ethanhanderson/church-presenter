using System.Collections.ObjectModel;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>One message that shows for a short time, or the work that goes on now.</summary>
public sealed class Toast : Observable
{
    /// <summary>Work: it stays until the work is done.</summary>
    internal Toast() { Line = new(""); IsWork = Visibility.Visible; }

    internal Toast(NoteLine line, Action<Toast> ends)
    {
        Line = line;
        _ends = Ui.Pause(Time(line), () => ends(this));
        _ends.Start();
    }

    readonly DispatcherTimer? _ends;
    internal NoteLine Line { get; private set; }
    public Visibility IsWork { get; } = Visibility.Collapsed;
    /// <summary>The words of work change all the time, such as the name of a file, and the width of its toast does not.</summary>
    public double Width => IsWork == Visibility.Visible ? 400 : double.NaN;
    /// <summary>How much of the work is done, from 0 to 1. Nobody knows it yet while <see cref="IsEndless"/>.</summary>
    public double Part { get; private set; }
    public bool IsEndless { get; private set; }
    internal Action? Cancel { get; private set; }

    internal void Work(string text, double part, Action? cancel)
    {
        (Line, IsEndless, Part, Cancel) = (new(text), double.IsNaN(part), double.IsNaN(part) ? 0 : part, cancel);
        foreach (var name in new[] { nameof(Text), nameof(Part), nameof(IsEndless), nameof(CanAct) }) Raise(name);
    }

    public string Text => Line.Text;
    public Visibility IsError => Ui.Vis(Line.Kind == NoteKind.Error);
    public Visibility IsWarning => Ui.Vis(Line.Kind == NoteKind.Warning);
    public string Act => _ends is null ? "Cancel" : Line.Kind == NoteKind.Undo ? "Undo" : "Show";
    public string ActName => _ends is null ? "Cancel the import" : Line.Kind == NoteKind.Undo ? $"Undo: {Text}" : $"Show the alerts: {Text}";
    public string Tip => _ends is null ? ActName : Line.Kind == NoteKind.Undo ? "Undo (Ctrl+Z)" : "Show the alerts";
    public Visibility CanAct => Ui.Vis(_ends is null ? Cancel is not null : Line.Kind != NoteKind.News && !_isOver);
    bool _isOver;

    /// <summary>Takes the Undo away when Ctrl+Z would take back something else now.</summary>
    internal void Look() { if (Line.Kind == NoteKind.Undo && !_isOver && !LiveState.Current.UndoMark.Equals(Line.Mark)) { _isOver = true; Raise(nameof(CanAct)); } }

    /// <summary>Milliseconds: as long as a person needs to read it, and more when there is something to press.</summary>
    internal static int Time(NoteLine line) => Math.Clamp(1800 + 65 * line.Text.Length, line.Kind == NoteKind.News ? 0 : 7000, 10_000);

    internal void Hold() => _ends?.Stop();
    internal void Go() { _ends?.Stop(); _ends?.Start(); }
}

/// <summary>
/// The short messages at the bottom middle of the window: what the app or an agent did, or did not do and why. The newest is at the
/// bottom. It shows what <see cref="LiveState.Announce"/> says, so no other code calls it. Ensures: a toast takes no focus; the same
/// words do not show twice at a time; at most three show, and above them the work that goes on now; a screen reader gets each one as a
/// notification.
/// </summary>
public sealed partial class Toasts : UserControl
{
    const int Most = 3;
    readonly ObservableCollection<Toast> _shown = [];

    /// <summary>The operator wants to see the alert that a toast is about.</summary>
    public event Action? Asked;

    public Toasts()
    {
        InitializeComponent();
        List.ItemsSource = _shown;
        UndoStack.Edit.Changed += Look;
        Trash.Changed += Look;
        LiveState.Current.OutputChanged += Look;
    }

    /// <summary>The window closes, so nothing outside holds this any more.</summary>
    public void Stop()
    {
        UndoStack.Edit.Changed -= Look;
        Trash.Changed -= Look;
        LiveState.Current.OutputChanged -= Look;
        foreach (var t in _shown) t.Hold();
    }

    void Look() { foreach (var t in _shown) t.Look(); }

    public void Show(NoteLine line)
    {
        if (_shown.FirstOrDefault(t => t.Text == line.Text && t.Line.Kind == line.Kind) is { } same)
        {
            // The words are there already, so only its time starts again. An Undo is for the newest of them.
            if (line.Kind != NoteKind.Undo) { same.Go(); return; }
            End(same);
        }
        int first = _work is null ? 0 : 1;
        while (_shown.Count >= Most + first) End(_shown[first]);
        _shown.Add(new Toast(line, End));
        Say(line.Kind == NoteKind.Undo ? $"{line.Text.TrimEnd('.')}. Press Ctrl+Z to undo." : line.Text);
    }

    void Say(string text) => FrameworkElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, text, "ChurchPresenterNote");

    Toast? _work;

    /// <summary>The import that goes on now, with a bar for how much is done. A screen reader hears only its start. Requires: <see cref="EndWork"/> comes after it.</summary>
    internal void ShowWork(string text, double part, Action? cancel)
    {
        bool isNew = _work is null;
        (_work ??= new()).Work(text, part, cancel);
        if (!isNew) return;
        _shown.Insert(0, _work);
        Say(text);
    }

    internal void EndWork() { if (_work is not null) _shown.Remove(_work); _work = null; }

    void End(Toast toast) { toast.Hold(); _shown.Remove(toast); }

    void OnAct(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: Toast toast }) return;
        if (toast == _work) { toast.Cancel?.Invoke(); return; }
        UndoStack.Edit.Settle(); // A change that waits becomes a step now, and then this Undo is not for it.
        toast.Look();
        bool can = toast.CanAct == Visibility.Visible;
        End(toast);
        if (!can) return;
        if (toast.Line.Kind == NoteKind.Undo) LiveState.Current.UndoLast(); else Asked?.Invoke();
    }

    void OnHold(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { Tag: Toast toast }) toast.Hold(); }
    void OnLetGo(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { Tag: Toast toast } && _shown.Contains(toast)) toast.Go(); }
}
