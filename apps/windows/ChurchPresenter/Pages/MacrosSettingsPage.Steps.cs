using System.Collections.Specialized;
using System.ComponentModel;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Pages.Macros;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace ChurchPresenter.Pages;

/// <summary>The step list of the open macro: its rows, the commands on the selected steps, and the undo steps of all edits.</summary>
public sealed partial class MacrosSettingsPage
{
    // ---- Steps ----
    void Watch(MacroStep s) { s.PropertyChanged += OnStepEdited; _watchedSteps.Add(s); }

    void UnwatchSteps()
    {
        foreach (var s in _watchedSteps) s.PropertyChanged -= OnStepEdited;
        _watchedSteps.Clear();
    }

    void OnStepEdited(object? sender, PropertyChangedEventArgs e)
    {
        // Each field edit also raises Summary; react once per edit. Touch sets Depth and the rows set Error,
        // so those changes come from an edit already handled; reacting again would start the edit loop again.
        if (e.PropertyName is nameof(MacroStep.Summary) or nameof(MacroStep.Depth) or nameof(MacroStep.Indent) or nameof(MacroStep.Rests) or nameof(MacroStep.Error)) return;
        Edited();
    }

    void Edited()
    {
        if (Current is not { } m) return;
        m.Touch();
        ShowStructure(m.Reindent());
        ScheduleDryRun();
        // Typing makes one undo step when the operator pauses.
        _pause.Stop();
        _pause.Start();
    }

    /// <summary>An If or Repeat without its End runs to the last step, so the page says so before the operator runs it.</summary>
    void ShowStructure(string? problem)
    {
        StructureInfo.Message = problem ?? "";
        StructureInfo.IsOpen = problem is not null;
    }

    /// <summary>Every row comes from here, so each row knows its macro and can ask to be built again.</summary>
    StepRow MakeRow(MacroStep s) => StepRow.For(s, Current, OnRowStale);

    /// <summary>
    /// A row whose editors no longer fit its step is replaced. The replace waits for the ComboBox
    /// to finish its own selection change, because removing a control inside its handler can fail.
    /// </summary>
    void OnRowStale(StepRow row) => DispatcherQueue.TryEnqueue(() =>
    {
        int at = StepRows.IndexOf(row);
        if (at < 0) return;
        _syncingRows = true;
        StepRows[at] = MakeRow(row.Step);
        _syncingRows = false;
        Renumber();
    });

    void Renumber()
    {
        var m = Current;
        for (int i = 0; i < StepRows.Count; i++)
        {
            StepRows[i].Number = i + 1;
            StepRows[i].IsCurrent = m is { IsRunning: true } && m.CurrentStep == i;
        }
        NoSteps.Visibility = StepRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- Undo ----
    MacroEdits? _edits;
    readonly DispatcherTimer _pause;

    /// <summary>Makes the edits since the last undo step one step with this name.</summary>
    void RecordEdit(string name)
    {
        _pause.Stop();
        _edits?.Record(name);
    }

    void SettleEdits() => RecordEdit("Change");

    bool _undoing;
    void OnSettling() { SettleEdits(); _undoing = true; }

    /// <summary>After an undo, a step can get the present name of what it uses. That is part of the undo, not a new edit.</summary>
    void OnUndoChanged()
    {
        if (!_undoing) return;
        _undoing = false;
        _pause.Stop();
        _edits?.Forget();
    }

    /// <summary>An undo or an agent gave a macro other steps, so the page shows that macro with them.</summary>
    void OnMacroReplaced(Macro m)
    {
        if (!Live.Macros.Contains(m)) return;
        // The open rows still show the old steps, which are not in the macro any more.
        _edits = null;
        Open(m);
    }

    // ---- Commands on steps ----
    /// <summary>The selected steps, in the order of the macro.</summary>
    List<MacroStep> Selected => StepList.SelectedItems.OfType<StepRow>().OrderBy(r => r.Number).Select(r => r.Step).ToList();

    /// <summary>Does a change of the step list as one undo step, and shows it.</summary>
    /// <param name="change">Returns the steps that are selected after it.</param>
    void Change(string name, Func<Macro, IEnumerable<MacroStep>> change)
    {
        if (Current is not { } m) return;
        SettleEdits();
        var select = change(m).ToHashSet();
        SyncRows(m);
        Edited();
        RecordEdit(name);
        StepList.SelectedItems.Clear();
        foreach (var row in StepRows.Where(r => select.Contains(r.Step))) StepList.SelectedItems.Add(row);
        if (StepRows.LastOrDefault(r => select.Contains(r.Step)) is not { } last) return;
        // The list does not scroll by itself: the page around it does, and it knows the new row only after the layout.
        DispatcherQueue.TryEnqueue(() => (StepList.ContainerFromItem(last) as UIElement)?.StartBringIntoView());
    }

    /// <summary>Gives the list the rows of the macro's steps. A step that stays keeps its row, so its editor does not blink.</summary>
    void SyncRows(Macro m)
    {
        _syncingRows = true;
        for (int i = StepRows.Count - 1; i >= 0; i--) if (!m.Steps.Contains(StepRows[i].Step)) StepRows.RemoveAt(i);
        for (int i = 0; i < m.Steps.Count; i++)
        {
            if (i < StepRows.Count && StepRows[i].Step == m.Steps[i]) continue;
            if (StepRows.FirstOrDefault(r => r.Step == m.Steps[i]) is { } row) StepRows.Move(StepRows.IndexOf(row), i);
            else StepRows.Insert(i, MakeRow(m.Steps[i]));
        }
        _syncingRows = false;
        UnwatchSteps();
        foreach (var s in m.Steps) Watch(s);
        Renumber();
    }

    static string Count(string verb, int steps) => steps == 1 ? $"{verb} step" : $"{verb} {steps} steps";

    void OnAddOpening(object? sender, object e) => Picker.Reset();

    /// <summary>A new step comes after the selected ones, or at the end.</summary>
    void OnStepPicked(StepKind kind)
    {
        AddStepFlyout.Hide();
        Change("Add step", m =>
        {
            var step = kind.Make(m);
            // An If or Repeat without an End is not valid, so the block comes complete and the operator adds steps inside it.
            StepCommands.Insert(m, step is IfStep or RepeatStep ? [step, new EndStep()] : [step], Selected.LastOrDefault());
            return new[] { step };
        });
    }

    void Delete() { if (Selected is { Count: > 0 } steps) Change(Count("Remove", steps.Count), m => { StepCommands.Delete(m, steps); return []; }); }
    void Duplicate() { if (Selected is { Count: > 0 } steps) Change(Count("Duplicate", steps.Count), m => StepCommands.Duplicate(m, steps)); }
    void Copy() { if (Current is { } m) StepCommands.Copy(m, Selected); }
    void Paste() { if (StepCommands.Copied.Count > 0) Change(Count("Paste", StepCommands.Copied.Count), m => StepCommands.Paste(m, Selected.LastOrDefault())); }
    void Turn(bool on) { if (Selected is { Count: > 0 } steps) Change(Count(on ? "Turn on" : "Turn off", steps.Count), _ => { StepCommands.Turn(steps, on); return steps; }); }
    void MoveBy(int by) { if (Selected is { Count: > 0 } steps) Change(Count("Move", steps.Count), m => { StepCommands.Move(m, steps, by); return steps; }); }

    /// <summary>The keys work when a row has the focus. A box in a row keeps them for its own text.</summary>
    void OnStepKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is not ListViewItem) return;
        bool ctrl = Ui.KeyHeld(VirtualKey.Control);
        Action? act = (e.Key, ctrl) switch
        {
            (VirtualKey.Delete, false) => Delete,
            (VirtualKey.C, true) => Copy,
            (VirtualKey.X, true) => () => { Copy(); Delete(); },
            (VirtualKey.V, true) => Paste,
            (VirtualKey.D, true) => Duplicate,
            _ => null,
        };
        if (act is null) return;
        e.Handled = true;
        act();
    }

    void OnStepMore(object sender, RoutedEventArgs e) { if (sender is Button { Tag: StepRow row } button) StepMenu(row).ShowAt(button); }

    void OnStepContext(UIElement sender, ContextRequestedEventArgs e)
    {
        // A box in a row has a menu of its own for its text.
        if (e.OriginalSource is not DependencyObject from || Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(from) is null || RowAt(from) is not { } row) return;
        e.Handled = true;
        var menu = StepMenu(row);
        if (e.TryGetPosition(StepList, out var at)) menu.ShowAt(StepList, at); else menu.ShowAt((FrameworkElement)StepList.ContainerFromItem(row));
    }

    static StepRow? RowAt(DependencyObject? from)
    {
        for (; from is not null; from = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(from))
            if (from is ListViewItem { Content: StepRow row }) return row;
        return null;
    }

    /// <summary>The commands for the selected steps. A row that is not selected becomes the selection, as in every list of Windows.</summary>
    MenuFlyout StepMenu(StepRow row)
    {
        if (!StepList.SelectedItems.Contains(row)) { StepList.SelectedItems.Clear(); StepList.SelectedItems.Add(row); }
        var steps = Selected;
        var own = steps.Where(s => !s.IsStructural).ToList();
        bool off = own.Count > 0 && own.All(s => !s.IsEnabled), whole = Current is { } m && StepCommands.Whole(m, steps).Count > 0;
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        Add(off ? "Turn on" : "Turn off", "\uE7E8", own.Count > 0, () => Turn(off));
        Add(row.Step.Note.Length > 0 ? "Edit note…" : "Add note…", "\uE70B", steps.Count == 1, () => EditNote(row));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Cut", "\uE8C6", whole, () => { Copy(); Delete(); }, "Ctrl+X");
        Add("Copy", "\uE8C8", whole, Copy, "Ctrl+C");
        Add("Paste below", "\uE77F", StepCommands.Copied.Count > 0, Paste, "Ctrl+V");
        Add("Duplicate", "\uF413", whole, Duplicate, "Ctrl+D");
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Move up", "\uE74A", StepRows.Count > 0 && StepRows[0].Step != steps[0], () => MoveBy(-1));
        Add("Move down", "\uE74B", StepRows.Count > 0 && StepRows[^1].Step != steps[^1], () => MoveBy(1));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Remove", "\uE74D", true, Delete, "Delete");
        return menu;

        void Add(string text, string glyph, bool enabled, Action act, string key = "")
        {
            var item = BinMenu.Command(text, glyph, enabled, act);
            item.KeyboardAcceleratorTextOverride = key;
            menu.Items.Add(item);
        }
    }

    /// <summary>Asks for the note of a step in a box at its row. Enter or Save keeps it.</summary>
    void EditNote(StepRow row)
    {
        if (StepList.ContainerFromItem(row) is not FrameworkElement at) return;
        var box = new TextBox { Header = "Note", Text = row.Step.Note, Width = 320, PlaceholderText = "What this step is for" };
        AutomationProperties.SetAutomationId(box, "StepNote");
        var save = new Button { Content = "Save", Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetAutomationId(save, "StepNoteSave");
        var flyout = new Flyout { Content = new StackPanel { Spacing = 8, Children = { box, save } } };
        void Commit()
        {
            flyout.Hide();
            SettleEdits();
            row.Step.Note = box.Text.Trim();
            RecordEdit("Change note");
        }
        save.Click += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) { e.Handled = true; Commit(); } };
        flyout.Opened += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        flyout.ShowAt(at, new() { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom });
    }

    // ---- Drag ----
    bool _ordering;

    /// <summary>
    /// A drag removes each row and adds it again. The page copies the new order to the macro after the last one, because the engine runs
    /// Macro.Steps, not the rows.
    /// </summary>
    void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_syncingRows || _ordering || e.Action != NotifyCollectionChangedAction.Add) return;
        _ordering = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _ordering = false;
            if (Current is not { } m || StepRows.Count != m.Steps.Count) return;
            SettleEdits();
            for (int i = 0; i < StepRows.Count; i++)
                if (m.Steps.IndexOf(StepRows[i].Step) is >= 0 and var from && from != i) m.Steps.Move(from, i);
            Renumber();
            Edited();
            RecordEdit("Move steps");
        });
    }

    // ---- When it runs already ----
    void ShowAgain()
    {
        _loading = true;
        AgainBox.SelectedItem = (AgainBox.ItemsSource as List<Choice>)?.Find(c => Equals(c.Value, Current?.WhenRunning));
        _loading = false;
    }

    void OnAgainPicked(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Current is not { } m || AgainBox.SelectedItem is not Choice { Value: RunAgain again }) return;
        SettleEdits();
        m.WhenRunning = again;
        RecordEdit("Change");
    }
}
