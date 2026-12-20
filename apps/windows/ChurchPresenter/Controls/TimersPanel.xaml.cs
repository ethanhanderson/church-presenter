using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>The show controls' timer panel: a card per engine timer, and a flyout that adds a timer.</summary>
public sealed partial class TimersPanel : UserControl
{
    public LiveState Live => LiveState.Current;

    const string Scope = "timers";
    readonly CueSelection _sel;

    public TimersPanel()
    {
        InitializeComponent();
        _sel = new CueSelection(TimerList, item => Remove((ShowTimer)item));
        Root.ContextFlyout = UndoMenu.Background(Scope);
    }

    void OnCardMenuOpening(object? sender, object e) { if (sender is MenuFlyout menu) UndoMenu.Fill(menu, Scope); }

    /// <summary>
    /// Deletes the timer. Ctrl+Z or the menu puts it back in its place, stopped where it was, under a free name.
    /// Messages and macros that name it work again once it is back.
    /// </summary>
    void Remove(ShowTimer t)
    {
        _sel.Select(null);
        int at = Live.Timers.IndexOf(t);
        if (at < 0) return;
        if (t.IsRunning) t.Stop();
        Live.Timers.RemoveAt(at);
        Trash.Push(Scope, t.Name, () =>
        {
            if (Live.Timers.Contains(t)) return;
            var name = t.Name;
            for (int n = 2; Live.Timer(name) is not null; n++) name = $"{t.Name} {n}";
            t.Name = name;
            Live.Timers.Insert(Trash.At(at, Live.Timers.Count), t);
        });
    }

    public static string ResetName(string name) => $"Reset {name}";

    void OnToggle(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ShowTimer t) return;
        t.Toggle();
        // The click flips the button by itself; put it back to the timer's state in case the timer did not change.
        if (sender is Microsoft.UI.Xaml.Controls.Primitives.ToggleButton b) b.IsChecked = t.IsRunning;
    }

    void OnOverrunToggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleMenuFlyoutItem { Tag: ShowTimer t } item) t.AllowOverrun = item.IsChecked;
    }

    void OnReset(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ShowTimer t) t.Reset();
    }

    // ---- New timer ----
    ShowTimer? _editing;

    void OnNewTimerOpening(object? sender, object e)
    {
        TimerFlyoutTitle.Text = _editing is null ? "New timer" : "Edit timer";
        TimerSaveButton.Content = _editing is null ? "Add" : "Save";
        if (_editing is { } t) { FillFrom(t); return; }
        NewName.Text = "";
        NewKind.SelectedIndex = 0;
        NewMinutes.Value = 5;
        NewOverrun.IsChecked = true;
        // A round time ten minutes ahead is the usual target: the next service start.
        var soon = DateTime.Now.AddMinutes(10);
        NewTime.SelectedTime = new TimeSpan(soon.Hour, soon.Minute / 5 * 5, 0);
        ShowKindFields();
    }

    void FillFrom(ShowTimer t)
    {
        NewName.Text = t.Name;
        NewKind.SelectedIndex = (int)t.Kind switch { 1 => 1, 2 => 2, _ => 0 };
        NewMinutes.Value = (t.Kind == TimerKind.Elapsed ? t.CueAt : t.Duration) / 60;
        NewTime.SelectedTime = t.Kind == TimerKind.CountdownTo ? t.Target : NewTime.SelectedTime;
        NewOverrun.IsChecked = t.AllowOverrun;
        ShowKindFields();
    }

    void OnTimerFlyoutClosed(object? sender, object e) => _editing = null;

    void OnEditTimer(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ShowTimer t) return;
        _editing = t;
        // The menu lives in a popup; open the editor on the card itself.
        NewTimerFlyout.ShowAt(FindCard(t) ?? NewTimerButton);
    }

    void OnDeleteTimer(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ShowTimer t) Remove(t);
    }

    FrameworkElement? FindCard(ShowTimer t)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (d is Border b && b.Tag == t) return b;
            for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(d); i++) stack.Push(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(d, i));
        }
        return null;
    }

    void OnNewKindChanged(object sender, SelectionChangedEventArgs e) => ShowKindFields();

    void ShowKindFields()
    {
        // RadioButtons can raise a selection change while the flyout content is still being built.
        if (NewMinutes is null || NewTime is null || NewOverrun is null) return;
        int kind = NewKind.SelectedIndex;
        NewMinutes.Visibility = Ui.Hide(kind == 1);
        NewTime.Visibility = Ui.Vis(kind == 1);
        NewOverrun.Visibility = Ui.Hide(kind == 2); // A count up has no zero to pass.
        NewMinutes.Header = kind == 2 ? "Cue the stage at, in minutes (0 for none)" : "Length in minutes";
    }

    void OnAddTimer(object sender, RoutedEventArgs e)
    {
        double minutes = double.IsNaN(NewMinutes.Value) ? 0 : Math.Max(0, NewMinutes.Value);
        var timer = NewKind.SelectedIndex switch
        {
            1 => new ShowTimer { Name = UniqueName(), Kind = TimerKind.CountdownTo, Target = NewTime.SelectedTime ?? DateTime.Now.AddMinutes(10).TimeOfDay },
            2 => new ShowTimer { Name = UniqueName(), Kind = TimerKind.Elapsed, CueAt = minutes * 60 },
            _ => new ShowTimer { Name = UniqueName(), Kind = TimerKind.Countdown, Duration = Math.Max(1, minutes * 60) },
        };
        timer.AllowOverrun = NewOverrun.IsChecked == true;
        // Reset paints the first value without a tick, so the card does not show 00:00 for a second.
        timer.Reset();
        if (_editing is { } old && Live.Timers.IndexOf(old) is var at and >= 0)
        {
            // The timer's settings are fixed when it is made, so an edit puts a new timer in the old one's place.
            Live.Timers[at] = timer;
            if (old.IsRunning) timer.Start();
            if (timer.Name != old.Name) RenameUses(old.Name, timer.Name);
        }
        else Live.Timers.Add(timer);
        NewTimerFlyout.Hide();
    }

    void OnCancelTimer(object sender, RoutedEventArgs e) => NewTimerFlyout.Hide();

    /// <summary>Macros and messages find timers by name, so a new timer never takes a name already in use.</summary>
    string UniqueName()
    {
        var name = NewName.Text.Trim();
        if (name.Length == 0) name = "Timer";
        bool Taken(string n) => Live.Timer(n) is { } t && t != _editing;
        if (!Taken(name)) return name;
        int n = 2;
        while (Taken($"{name} {n}")) n++;
        return $"{name} {n}";
    }

    /// <summary>Messages and macro triggers find a timer by name, so a rename carries over to them.</summary>
    void RenameUses(string from, string to)
    {
        foreach (var m in Live.Messages)
            if (m.Template.Contains("{timer:" + from + "}")) m.SetTemplate(m.Template.Replace("{timer:" + from + "}", "{timer:" + to + "}"));
        foreach (var macro in Live.Macros)
            foreach (var t in macro.Triggers)
                if (t.Kind == TriggerKind.TimerEnds && t.Value == from) t.Value = to;
    }
}
