using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// The one action menu that the Show page's slide menu and the Edit page's Actions section share. ProPresenter's
/// Action Palette is a window to drag actions from, and each dropped action is set up afterwards. Here one click on a
/// filled-in choice (Timer › Countdown › Restart) adds an action that already works.
/// Every change goes through <see cref="SlideActionList"/> and records one step in UndoStack.Edit.
/// </summary>
public static class SlideActionMenu
{
    static IEnumerable<string> Props => PropCatalog.All.Select(p => p.Name);

    static string GroupName(SlideActionGroup g) => g switch { SlideActionGroup.Clear => "Clear", SlideActionGroup.Media => "Media", _ => "Show controls" };
    static string GroupGlyph(SlideActionGroup g) => g switch { SlideActionGroup.Clear => "\uE894", SlideActionGroup.Media => "\uE8B2", _ => "\uE945" };

    /// <summary>
    /// Adds the add-action entries to a menu: one <see cref="MenuFlyoutSubItem"/> for each group (Clear, Media, Show),
    /// with icons, and nested sub-items along each choice's Path.
    /// Ensures: clicking an entry calls pick with a new step from that choice; a group with no choices is left out.
    /// </summary>
    public static void AddChoices(IList<MenuFlyoutItemBase> items, LiveState live, Action<MacroStep> pick)
    {
        var choices = SlideActions.Choices(live, Props);
        foreach (var group in Enum.GetValues<SlideActionGroup>())
        {
            var inGroup = choices.Where(c => c.Group == group).ToList();
            if (inGroup.Count == 0) continue;
            var root = new MenuFlyoutSubItem { Text = GroupName(group), Icon = new FontIcon { Glyph = GroupGlyph(group) } };
            foreach (var c in inGroup)
            {
                IList<MenuFlyoutItemBase> parent = root.Items;
                foreach (var step in c.Path)
                {
                    if (parent.OfType<MenuFlyoutSubItem>().FirstOrDefault(s => s.Text == step) is not { } sub)
                    {
                        sub = new MenuFlyoutSubItem { Text = step, Icon = new FontIcon { Glyph = c.Glyph } };
                        parent.Add(sub);
                    }
                    parent = sub.Items;
                }
                var entry = new MenuFlyoutItem { Text = c.Name, Icon = new FontIcon { Glyph = c.Glyph } };
                var make = c.Make;
                entry.Click += (_, _) => pick(make());
                parent.Add(entry);
            }
            items.Add(root);
        }
    }

    // ---- Changes, each one undo step ----

    public static void Add(Slide slide, MacroStep step, Action? changed = null) =>
        UndoStack.Edit.Do($"Add action: {step.Summary}", () => { slide.Actions.InsertExisting(slide.Actions.Count, step); changed?.Invoke(); }, () => { slide.Actions.Remove(step); changed?.Invoke(); });

    public static void Remove(Slide slide, MacroStep step, Action? changed = null)
    {
        int at = slide.Actions.Steps.IndexOf(step);
        if (at < 0) return;
        UndoStack.Edit.Do($"Remove action: {step.Summary}", () => { slide.Actions.Remove(step); changed?.Invoke(); }, () => { slide.Actions.InsertExisting(at, step); changed?.Invoke(); });
    }

    /// <summary>Moves an action to a new place. An index outside the list does nothing, so Move up on the first action is safe.</summary>
    public static void Move(Slide slide, MacroStep step, int to, Action? changed = null)
    {
        int from = slide.Actions.Steps.IndexOf(step);
        if (from < 0 || to < 0 || to >= slide.Actions.Count || to == from) return;
        UndoStack.Edit.Do("Move action", () => { slide.Actions.Move(step, to); changed?.Invoke(); }, () => { slide.Actions.Move(step, from); changed?.Invoke(); });
    }

    public static void Change(Slide slide, MacroStep old, MacroStep replacement, Action? changed = null) =>
        UndoStack.Edit.Do($"Change action: {replacement.Summary}", () => { slide.Actions.ReplaceExisting(old, replacement); changed?.Invoke(); }, () => { slide.Actions.ReplaceExisting(replacement, old); changed?.Invoke(); });

    /// <summary>An action that is off stays on the slide and does nothing.</summary>
    public static void Turn(MacroStep step, bool on, Action? changed = null) =>
        UndoStack.Edit.Do($"Turn {(on ? "on" : "off")} action: {step.Summary}", () => { step.IsEnabled = on; changed?.Invoke(); }, () => { step.IsEnabled = !on; changed?.Invoke(); });

    /// <summary>Opens a box at the anchor to type the words of a stage message action, or of the same action on more slides. Enter or Save keeps them as one undo step.</summary>
    public static void EditWords(FrameworkElement anchor, StageMessageStep step, Action? changed = null) => EditWords(anchor, new[] { step }, changed);

    public static void EditWords(FrameworkElement anchor, IReadOnlyList<StageMessageStep> steps, Action? changed = null)
    {
        var box = new TextBox { Header = "Stage message", Text = steps[0].Text, Width = 280, PlaceholderText = "Empty clears the stage message" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(box, "SlideActionWords");
        var save = new Button { Content = "Save", Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Right };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(save, "SlideActionWordsSave");
        var flyout = new Flyout { Content = new StackPanel { Spacing = 8, Children = { box, save } } };
        void Commit()
        {
            string before = steps[0].Text, after = box.Text.Trim();
            flyout.Hide();
            if (before == after) return;
            void Put(string text) { foreach (var step in steps) step.Text = text; changed?.Invoke(); }
            UndoStack.Edit.Do("Change stage message", () => Put(after), () => Put(before));
        }
        save.Click += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; Commit(); } };
        flyout.Opened += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        flyout.ShowAt(anchor, new FlyoutShowOptions { Placement = FlyoutPlacementMode.Bottom });
    }

    /// <summary>
    /// Asks for what a new action needs before it is there: a MIDI message has no useful start. Other actions go on at once. Ensures: done
    /// gets the step, unless the user closes the box.
    /// </summary>
    public static void SetUp(FrameworkElement anchor, MacroStep step, Action<MacroStep> done)
    {
        if (step is not MidiStep midi) { done(step); return; }
        var made = midi.Copy();
        var editor = new ContentControl { Content = Pages.Macros.StepRow.For(made), ContentTemplateSelector = (DataTemplateSelector)new Pages.Macros.StepEditors()["StepEditors"], IsTabStop = false };
        var panel = new StackPanel { Spacing = 12, Children = { new TextBlock { Text = "Send MIDI", Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] }, editor } };
        var save = new Button { Content = "Save", Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Right };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(save, "SlideActionSave");
        panel.Children.Add(save);
        var flyout = new Flyout { Content = panel, FlyoutPresenterStyle = new Style(typeof(FlyoutPresenter)) { BasedOn = (Style)Application.Current.Resources["DefaultFlyoutPresenterStyle"], Setters = { new Setter(FrameworkElement.MaxWidthProperty, 600.0) } } };
        // A box that still has the focus gives its number to the step only when it loses it, so the button takes it first.
        save.Click += (_, _) => { save.Focus(FocusState.Programmatic); flyout.Hide(); done(made); };
        // The menu that asks closes first, or it would take this flyout down with it.
        anchor.DispatcherQueue.TryEnqueue(() => { if (anchor.XamlRoot is not null) flyout.ShowAt(anchor, new FlyoutShowOptions { Placement = FlyoutPlacementMode.Bottom }); });
    }

    /// <summary>
    /// The items for one action: Change (the add menu, replacing it), words for a stage message, Move up, Move down,
    /// and Remove. The Show page nests them under the action; the Edit page shows them from the row's More button.
    /// </summary>
    public static void AddActionCommands(IList<MenuFlyoutItemBase> items, Slide slide, MacroStep step, LiveState live, FrameworkElement anchor, Action? changed = null)
    {
        var change = new MenuFlyoutSubItem { Text = "Change", Icon = new FontIcon { Glyph = "\uE70F" } };
        AddChoices(change.Items, live, next => SetUp(anchor, next, made => Change(slide, step, made, changed)));
        items.Add(change);
        if (step is StageMessageStep words)
        {
            var edit = new MenuFlyoutItem { Text = "Edit words…", Icon = new FontIcon { Glyph = "\uE8D2" } };
            edit.Click += (_, _) => EditWords(anchor, words, changed);
            items.Add(edit);
        }
        if (step is MidiStep)
        {
            var edit = new MenuFlyoutItem { Text = "Edit message…", Icon = new FontIcon { Glyph = "\uE8D2" } };
            edit.Click += (_, _) => SetUp(anchor, step, made => Change(slide, step, made, changed));
            items.Add(edit);
        }
        int at = slide.Actions.Steps.IndexOf(step);
        var up = new MenuFlyoutItem { Text = "Move up", Icon = new FontIcon { Glyph = "\uE74A" }, IsEnabled = at > 0 };
        up.Click += (_, _) => Move(slide, step, at - 1, changed);
        var down = new MenuFlyoutItem { Text = "Move down", Icon = new FontIcon { Glyph = "\uE74B" }, IsEnabled = at < slide.Actions.Count - 1 };
        down.Click += (_, _) => Move(slide, step, at + 1, changed);
        var remove = new MenuFlyoutItem { Text = "Remove", Icon = new FontIcon { Glyph = "\uE74D" } };
        remove.Click += (_, _) => Remove(slide, step, changed);
        var turn = new MenuFlyoutItem { Text = step.IsEnabled ? "Turn off" : "Turn on", Icon = new FontIcon { Glyph = "\uE7E8" } };
        turn.Click += (_, _) => Turn(step, !step.IsEnabled, changed);
        items.Add(turn);
        items.Add(up);
        items.Add(down);
        items.Add(new MenuFlyoutSeparator());
        items.Add(remove);
    }
}
