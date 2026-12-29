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

    /// <summary>Opens a box at the anchor to type a stage message action's words. Enter or Save keeps them as one undo step.</summary>
    public static void EditWords(FrameworkElement anchor, StageMessageStep step, Action? changed = null)
    {
        var box = new TextBox { Header = "Stage message", Text = step.Text, Width = 280, PlaceholderText = "Empty clears the stage message" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(box, "SlideActionWords");
        var save = new Button { Content = "Save", Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Right };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(save, "SlideActionWordsSave");
        var flyout = new Flyout { Content = new StackPanel { Spacing = 8, Children = { box, save } } };
        void Commit()
        {
            string before = step.Text, after = box.Text.Trim();
            flyout.Hide();
            if (before == after) return;
            UndoStack.Edit.Do("Change stage message", () => { step.Text = after; changed?.Invoke(); }, () => { step.Text = before; changed?.Invoke(); });
        }
        save.Click += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; Commit(); } };
        flyout.Opened += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        flyout.ShowAt(anchor, new FlyoutShowOptions { Placement = FlyoutPlacementMode.Bottom });
    }

    /// <summary>
    /// The items for one action: Change (the add menu, replacing it), words for a stage message, Move up, Move down,
    /// and Remove. The Show page nests them under the action; the Edit page shows them from the row's More button.
    /// </summary>
    public static void AddActionCommands(IList<MenuFlyoutItemBase> items, Slide slide, MacroStep step, LiveState live, FrameworkElement anchor, Action? changed = null)
    {
        var change = new MenuFlyoutSubItem { Text = "Change", Icon = new FontIcon { Glyph = "\uE70F" } };
        AddChoices(change.Items, live, next => Change(slide, step, next, changed));
        items.Add(change);
        if (step is StageMessageStep words)
        {
            var edit = new MenuFlyoutItem { Text = "Edit words…", Icon = new FontIcon { Glyph = "\uE8D2" } };
            edit.Click += (_, _) => EditWords(anchor, words, changed);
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

    /// <summary>
    /// The Show page's slide card menu: the slide's actions, each with its commands; then "Add action"; then
    /// "Edit actions…", which opens the slide on the Edit page. The items are built when the menu opens, so they
    /// follow the show's current timers, props and macros.
    /// </summary>
    /// <param name="anchor">Where the words box for a stage message opens: the card.</param>
    /// <param name="changed">Called after each change, so the card redraws its badges.</param>
    /// <param name="selected">The slides that get the theme slide or the transition: the selection when the card is in it.</param>
    public static MenuFlyout ForSlide(Slide slide, LiveState live, FrameworkElement anchor, Action changed, Action openInEditor, IReadOnlyList<Slide> selected)
    {
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            foreach (var step in slide.Actions.Steps.ToList())
            {
                var sub = new MenuFlyoutSubItem { Text = SlideActions.TextOf(step), Icon = new FontIcon { Glyph = step.Glyph } };
                AddActionCommands(sub.Items, slide, step, live, anchor, changed);
                menu.Items.Add(sub);
            }
            if (slide.Actions.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
            var add = new MenuFlyoutSubItem { Text = "Add action", Icon = new FontIcon { Glyph = "\uE710" } };
            AddChoices(add.Items, live, step =>
            {
                Add(slide, step, changed);
                // A new stage message has no words yet: ask for them at once.
                if (step is StageMessageStep words) EditWords(anchor, words, changed);
            });
            menu.Items.Add(add);
            menu.Items.Add(new MenuFlyoutSeparator());
            var edit = new MenuFlyoutItem { Text = "Edit actions…", Icon = new FontIcon { Glyph = "\uE70F" } };
            edit.Click += (_, _) => openInEditor();
            menu.Items.Add(edit);
            // A cue has no slide of its own that could come with a transition; the files that it plays have theirs.
            if (slide.Item.Kind == ItemKind.Cue) return;
            menu.Items.Add(new MenuFlyoutSeparator());
            var words = selected.Where(s => s.Item.HasWords).ToList();
            if (words.Count > 0) menu.Items.Add(BinMenu.Command(slide.Theme.Length > 0 ? $"Theme slide: {ThemeCatalog.TextOf(slide.Theme)}…" : "Theme slide…", "\uE790", true, () => ThemePicker.Open(anchor, words, changed)));
            var place = TransitionPlace.Of(selected);
            menu.Items.Add(BinMenu.Command(slide.Transition is { } own ? $"Transition: {own.Text}…" : "Transition…", Pages.Edit.Glyphs.Transition, true, () => TransitionPicker.Open(anchor, place, changed)));
            if (words.Count > 0) menu.Items.Add(BinMenu.Command(slide.Seconds switch { null => "Timing…", 0 => "Timing: waits for you…", var s => $"Timing: {s} s…" }, "\uE916", true, () => TimingPicker.Open(anchor, words.Where(w => w.Item == words[0].Item).ToList(), changed)));
        };
        return menu;
    }
}
