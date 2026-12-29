using ChurchPresenter.Data;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Macros;

/// <summary>A row with a condition that <see cref="ConditionMenu"/> can write.</summary>
public interface IConditionRow
{
    /// <summary>Puts a whole condition in place of the one that the row has, and shows it.</summary>
    void Use(string condition);
}

/// <summary>
/// Ready conditions with the names of this show, so that a condition needs no typing. The text stays in the box, where the operator can
/// change it or add to it with "and" and "or".
/// </summary>
public static class ConditionMenu
{
    static LiveState Live => LiveState.Current;

    public static void Fill(MenuFlyout menu, IConditionRow row)
    {
        menu.Items.Clear();
        Add("A layer is on", "\uE81E", Live.Layers.Select(l => (l.Name, $"on(\"{l.Key}\")")));
        Add("A layer is off", "\uE894", Live.Layers.Select(l => (l.Name, $"not on(\"{l.Key}\")")));
        Add("Less than 10 s are left", "\uE9F5", Live.Layers.Where(l => l.Key is "media" or "audio").Select(l => (l.Name, $"remaining(\"{l.Key}\") < 10")));
        Add("A timer is at 0", "\uE916", Live.Timers.Select(t => (t.Name, $"timer({Text(t.Name)}) <= 0")));
        Add("A timer runs", "\uE916", Live.Timers.Select(t => (t.Name, $"running({Text(t.Name)})")));
        Add("This item is live", "\uE8A5", Live.Items.Select(i => (i.Title, $"item() == {Text(i.Title)}")));
        Add("A slide of this group is live", "\uE8FD", MacroChoices.Groups.Select(g => (g.Label, $"group() == {Text(g.Label)}")));
        Add("This look is live", "\uE890", LookPresets.All.Select(l => (l.Name, $"livelook() == {Text(l.Name)}")));
        Add("A macro runs", "\uEA86", Live.Macros.Select(m => (m.Name, $"macro({Text(m.Name)})")));
        Add("A recording or a stream runs", "\uE7C8", Captures.All.Select(c => (c.Name, $"capturing({Text(c.Name)})")));
        Add("A variable has this value", "\uE943", Live.Variables.Select(v => (v.Name, $"{v.Name} == {(v.Value is double or bool ? Script.Text(v.Value) : Text(Script.Text(v.Value)))}")));

        void Add(string text, string glyph, IEnumerable<(string Name, string Condition)> choices)
        {
            // A script has no way to write a quote inside a text.
            var list = choices.Where(c => c.Name.Length > 0 && !c.Name.Contains('"')).DistinctBy(c => c.Condition).ToList();
            if (list.Count == 0) return;
            var sub = new MenuFlyoutSubItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            foreach (var (name, condition) in list)
            {
                var item = new MenuFlyoutItem { Text = name };
                item.Click += (_, _) => row.Use(condition);
                sub.Items.Add(item);
            }
            menu.Items.Add(sub);
        }
    }

    static string Text(string name) => $"\"{name}\"";
}
