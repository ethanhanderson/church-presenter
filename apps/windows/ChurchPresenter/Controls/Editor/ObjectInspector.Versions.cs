using ChurchPresenter.Data;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.Controls.Editor;

// What is not the same on all screens.
public sealed partial class ObjectInspector
{
    PanelSection? SectionOf(string name, CanvasObject t) => name switch
    {
        "Position" => PositionSection, "Layout" => LayoutSection, "Shape" => IsShader(t) ? ShaderSection : ShapeSection, "Shader" => ShaderSection, "Shows" => LiveSection, "Text" => TextSection, "Text color" => ColorSection,
        "Fill" => FillSection, "Border" => BorderSection, "Shadow" => ShadowSection, _ => LayerSection,
    };

    void ShowVersions(CanvasObject t)
    {
        var set = t.VersionOf;
        bool only = t.Whole.Show == ShowRule.Never;
        var own = _shown.Where(o => o.Differs && o.Whole.Show != ShowRule.Never).ToList();
        bool off = set is not null && _shown.TrueForAll(o => o.Show == ShowRule.Never);
        VersionReset.Content = off ? "Show here" : "Same as all screens";
        VersionText.Text = set is not null ? off ? $"Not on {set.Name}" : only ? $"Only on {set.Name}" : own.Count > 0 ? $"Different on {set.Name}" : ""
            : t.Versions.Count > 0 ? $"{(only ? "Only" : "Different")} on {string.Join(", ", t.Versions.Sets)}" : "";
        VersionReset.Visibility = Ui.Vis(set is not null && (off || own.Count > 0) && Fields.IsEnabled);
        VersionPanel.Visibility = Ui.Has(VersionText.Text);

        var marks = new Dictionary<PanelSection, List<(string, Action)>>();
        foreach (var (section, label, names) in ScreenVersions.Values)
        {
            if (SectionOf(section, t) is not { } at) continue;
            if (!marks.TryGetValue(at, out var list)) marks[at] = list = [];
            if (set is not null && Fields.IsEnabled && own.Exists(o => names.Any(n => o.Whole.Versions.Has(set.Name, n)))) list.Add((label, () => { Flush(); ScreenVersions.Reset(Selection!.Objects!, own, names); }));
        }
        foreach (var (section, list) in marks) if (list.Count > 0 || section.Own.Count > 0) section.Own = list;
    }

    /// <summary>An object that is not on these screens comes back as it was here. Its other values go back to those of all screens with the next click.</summary>
    void OnVersionReset(object s, RoutedEventArgs e)
    {
        Flush();
        if (_shown.TrueForAll(o => o.VersionOf is not null && o.Show == ShowRule.Never))
            Change("show", "Show here", All, o => o.Show, (o, v) => o.Show = v, (o, _) => o.Whole.Show == ShowRule.Never ? ShowRule.Always : o.Whole.Show, true);
        else ScreenVersions.Reset(Selection!.Objects!, _shown);
    }
}
