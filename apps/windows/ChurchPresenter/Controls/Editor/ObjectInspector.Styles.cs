using ChurchPresenter.Data;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

// The saved styles of the letters and of the fills: the menu in the title of their sections.
public sealed partial class ObjectInspector
{
    void ShowStyles()
    {
        ShowStyle(TextSection, SavedStyles.Text, IsText);
        ShowStyle(ColorSection, SavedStyles.TextColor, IsText);
        ShowStyle(FillSection, SavedStyles.Fill, HasFill);
        ShowStyle(BorderSection, SavedStyles.Border, o => HasBorder(o) && o.StrokeWidth > 0);
    }

    void ShowStyle(PanelSection section, SavedStyles.Slot slot, Func<CanvasObject, bool> on)
    {
        var all = Fields.IsEnabled ? _shown.Where(on).ToList() : [];
        if (all.Count == 0) { section.Look = null; return; }
        bool same = Same(all, slot.Get);
        var style = same ? SavedStyles.Find(slot.Use, slot.Get(all[0])) : null;
        bool own = style is not null && all.Exists(o => SavedStyles.OwnOf(o, slot).Any());
        var name = !same ? "Mixed" : style is null ? "" : own ? $"• {style.Name}" : style.Name;
        var tip = !same ? "These objects have different saved styles" : style is null ? "Saved styles" : own ? $"Saved style {style.Name}, with values of its own" : $"Saved style {style.Name}";
        section.Look = (name, tip, at => OpenStyles(at, slot, all, style, own));
    }

    void OpenStyles(Button at, SavedStyles.Slot slot, List<CanvasObject> all, SavedStyle? style, bool own)
    {
        Flush();
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        void Line(string text, string glyph, bool enabled, Action act, string id)
        {
            var item = BinMenu.Command(text, glyph, enabled, act);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(item, id);
            menu.Items.Add(item);
        }
        foreach (var s in SavedStyles.All.Where(s => s.Use == slot.Use))
        {
            var item = new ToggleMenuFlyoutItem { Text = s.Name, IsChecked = s == style, KeyboardAcceleratorTextOverride = s.Meta };
            // The color of the content itself, and not one of the theme.
            if (s.Fills is [.., { Color: { } color }]) item.Icon = new FontIcon { Glyph = "\uE91F", Foreground = new SolidColorBrush(color) };
            item.Click += (_, _) => Give(slot, all, s);
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuFlyoutItem { Text = "No saved styles yet", IsEnabled = false });
        menu.Items.Add(new MenuFlyoutSeparator());
        var from = Target is { } t && all.Contains(t) ? t : all[^1];
        Line("Save as a style…", "\uE74E", true, () => Ask.Name(at, "Name of the style", Library.FreeName(slot.Use == StyleUse.Text ? $"{from.FontFamily} {from.FontSize:0.#}" : "Fill", SavedStyles.All.Select(s => s.Name)), "Save", name =>
            SavedStyles.Save(SavedStyles.From(from, slot, name), slot, all.Where(o => Alike(o, from, slot)).ToList())), "StyleSave");
        if (style is not null)
        {
            Line("Change the style to this look", "\uE74A", own, () => SavedStyles.Update(style, from, slot), "StyleUpdate");
            Line("Go back to the style", "\uE7A7", own, () => Give(slot, all, style), "StyleBack");
            Line("Take the style off", "\uE711", true, () => Change($"style {slot.Name}", "Take the style off", all.Contains, slot.Get, slot.Set, (_, _) => "", true), "StyleOff");
            menu.Items.Add(new MenuFlyoutSeparator());
            Line("Rename the style…", "\uE8AC", true, () => Ask.Name(at, "Name of the style", style.Name, "Rename", name => Rename(style, name)), "StyleRename");
            Line("Delete the style…", "\uE74D", true, () => Ask.Delete(at, style, () => { ContentLists.Delete(style); Refresh(); }), "StyleDelete");
        }
        menu.ShowAt(at);
    }

    static bool Alike(CanvasObject a, CanvasObject b, SavedStyles.Slot slot) => a == b || (slot.Paint is { } part ? a.Paints(part).SequenceEqual(b.Paints(part)) : TextLook.Of(a).Equals(TextLook.Of(b)));

    static void Rename(SavedStyle style, string name)
    {
        var (was, to) = (style.Name, Library.FreeName(name, SavedStyles.All.Where(s => s != style).Select(s => s.Name)));
        if (to != was) ContentLists.Edit("Rename style", style, () => style.Name = to, () => style.Name = was);
    }

    /// <summary>Gives the objects a style with all of its values.</summary>
    void Give(SavedStyles.Slot slot, List<CanvasObject> all, SavedStyle style)
    {
        if (slot.Paint is { } part)
            Change($"style {slot.Name}", "Use a style", all.Contains, o => (Name: slot.Get(o), State: StateOf(o, part)), (o, v) => { slot.Set(o, v.Name); o.Restore(part, v.State.Item1); if (part == PaintPart.Border) o.StrokeWidth = v.State.Item2; },
                (o, was) => (style.Name, (o.With(part, style.Fills, was.State.Item1), was.State.Item2)), true);
        else
            Change($"style {slot.Name}", "Use a style", all.Contains, o => (Name: slot.Get(o), Look: TextLook.Of(o)), (o, v) => { slot.Set(o, v.Name); foreach (var p in TextLook.Parts) if (!ObjectVersions.Same(p.Get(o), p.Of(v.Look))) p.Set(o, p.Of(v.Look)); },
                (_, _) => (style.Name, style.Text), true);
    }
}
