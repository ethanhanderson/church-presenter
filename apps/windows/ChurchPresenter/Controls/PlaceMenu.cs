using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// Where the slides of a presentation show: on the slide layer, on another layer, or on the stage only. The Show page and the inspector
/// have the same choices in the same words.
/// </summary>
static class PlaceMenu
{
    static LiveState Live => LiveState.Current;

    /// <param name="at">The box for the name of a new layer opens beside it.</param>
    /// <param name="chosen">Runs after a choice, with the layer.</param>
    public static void Fill(IList<MenuFlyoutItemBase> items, ServiceItem item, FrameworkElement at, Action<Layer>? chosen = null)
    {
        void Go(Layer layer) { Live.SetDestination(item, layer); chosen?.Invoke(layer); }
        var now = Live.LayerOf(item);
        foreach (var layer in Live.Places)
        {
            var choice = new RadioMenuFlyoutItem { Text = layer.Name, GroupName = "place", IsChecked = layer == now };
            ToolTipService.SetToolTip(choice, HelpOf(layer));
            choice.Click += (_, _) => Go(layer);
            items.Add(choice);
        }
        items.Add(new MenuFlyoutSeparator());
        var add = new MenuFlyoutItem { Text = "New layer…", Icon = new FontIcon { Glyph = "\uE710" } };
        ToolTipService.SetToolTip(add, "Its slides stay on the screens while the slides of other layers change");
        add.Click += (_, _) => Ask.Name(at, "Name of the new layer", FreeName, "Add", name => Go(Live.AddLayer(name, LayerKind.Slides)));
        items.Add(add);
    }

    /// <summary>A name for a new layer of slides that no layer has.</summary>
    public static string FreeName => Library.FreeName("Second slides", Live.Layers.Select(l => l.Name));

    /// <summary>What a layer does with the slides, in one or two sentences.</summary>
    public static string HelpOf(Layer layer) => layer.Kind switch
    {
        LayerKind.Announcements => "Above the slides. These slides go on while the others change.",
        LayerKind.Stage => "Only the stage screens show these slides. The audience sees and hears no change, so media on the slides does not play.",
        LayerKind.Slides => "A layer of your own. These slides stay while the slides of other layers change. Its place and transition are in the Layers panel.",
        _ => "One presentation takes the place of the other.",
    };
}
