using System.Collections.ObjectModel;
using System.ComponentModel;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Output;
using ChurchPresenter.Services.Settings;
using ChurchPresenter.Services.Themes;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ChurchPresenter.ViewModels;

/// <summary>One option of the mask picker: the stored id and the label the operator sees.</summary>
public sealed record LookPickerOption(string Id, string Label);

/// <summary>One Look tab.</summary>
public sealed partial class LookListItem : ObservableObject
{
    public string Id { get; init; } = string.Empty;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>True for the live Look; the Looks bar names it in the live indicator.</summary>
    [ObservableProperty]
    public partial bool IsLive { get; set; }
}

/// <summary>
/// One sheet of a tile's exploded layer stack: a layer that is on, with its icon on the sheet and its name beside it.
/// <paramref name="Slot"/> is the layer's fixed place in <see cref="LookLayers.TopFirst"/> (0 is the top of the output),
/// so a layer sits at the same height in every tile and an off layer leaves its gap. <paramref name="Top"/> is the top of
/// the sheet's layout box in the stack area.
/// </summary>
public sealed record LookLayerChip(string Glyph, string Name, int Slot, double Top);

/// <summary>
/// One audience screen of the selected Look, as the gallery tile shows it: a stack of the layers that are on, top of the
/// output first, so each layer reads on its own line and nothing overlaps.
/// Ensures: every property follows the routing of the selected Look; the view model updates it in place on an edit, so the
/// tile changes at once.
/// </summary>
public sealed partial class LookScreenTile : ObservableObject
{
    private IReadOnlyDictionary<LayerId, bool> _states = new Dictionary<LayerId, bool>();
    private IReadOnlyList<LayerDefinition> _layers = [];
    private static readonly LayerId SlideLayer = new(BuiltInLayerIds.Slide);
    private static readonly LayerId MaskLayer = new(BuiltInLayerIds.Mask);
    private const double SheetBoxHeight = 62;

    public string FeedId { get; init; } = string.Empty;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>On or off per layer id of the stack, custom layers included. Audio is never here (I101).</summary>
    public IReadOnlyDictionary<LayerId, bool> LayerStates => _states;

    /// <summary>Theme variant id of the Slide layer; "" is the presentation's theme.</summary>
    [ObservableProperty]
    public partial string ThemeId { get; set; } = string.Empty;

    /// <summary>Mask id; "" when no mask.</summary>
    [ObservableProperty]
    public partial string MaskId { get; set; } = string.Empty;

    /// <summary>"Presentation default" or a theme slide label; shown with the Slide icon when Slide is on.</summary>
    [ObservableProperty]
    public partial string ThemeLabel { get; set; } = string.Empty;

    /// <summary>The mask name; shown with the Mask icon when a mask is on.</summary>
    [ObservableProperty]
    public partial string MaskLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility ThemeLineVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial Visibility MaskLineVisibility { get; set; } = Visibility.Collapsed;

    /// <summary>
    /// The layers that are on as sheets, bottom of the output first (Video input, Media, Slide, Announcements, Props,
    /// Messages, Mask), so the page draws the top layer last, in front of the others.
    /// </summary>
    public ObservableCollection<LookLayerChip> Stack { get; } = [];

    // The stack is a fixed vertical grid of one slot per layer kind. The page draws each sheet centred in its layout box,
    // so this step leaves the same gap between every pair of slots, in every tile.
    private const double SlotStep = 30;

    /// <summary>UI Automation name, such as "Livestream, Lyrics Lower Third: Verse, Slide, Video input".</summary>
    [ObservableProperty]
    public partial string AutomationName { get; set; } = string.Empty;

    internal bool IsOn(LayerId layer) => _states.TryGetValue(layer, out bool on) && on;

    /// <summary>Visible height of the layer stack area: one slot step per layer up to <see cref="MaxVisibleSlots"/>, plus the sheet box.</summary>
    [ObservableProperty]
    public partial double StackHeight { get; set; } = SheetBoxHeight + (7 - 1) * SlotStep;

    /// <summary>Full height of all sheets. It is more than <see cref="StackHeight"/> past <see cref="MaxVisibleSlots"/> layers; the tile then scrolls.</summary>
    [ObservableProperty]
    public partial double StackContentHeight { get; set; } = SheetBoxHeight + (7 - 1) * SlotStep;

    /// <summary>The most sheets a tile shows without scrolling.</summary>
    public const int MaxVisibleSlots = 8;

    /// <summary>
    /// Copies the routing of one screen into the tile.
    /// Requires: <paramref name="layers"/> are the visual layers of the stack, top of the output first.
    /// </summary>
    internal void Apply(
        OutputLookFeedRouting routing,
        string name,
        string themeLabel,
        string maskLabel,
        IReadOnlyList<LayerDefinition> layers)
    {
        Name = name;
        _layers = layers;
        _states = layers.ToDictionary(static layer => layer.Id, layer => LookRoutingEditor.IsOn(routing, layer));
        OnPropertyChanged(nameof(LayerStates));

        ThemeId = LookRoutingEditor.ThemeIdOf(routing);
        MaskId = LookRoutingEditor.MaskIdOf(routing);
        ThemeLabel = themeLabel;
        MaskLabel = maskLabel;
        ThemeLineVisibility = Show(IsOn(SlideLayer));
        MaskLineVisibility = Show(IsOn(MaskLayer));
        StackContentHeight = SheetBoxHeight + (Math.Max(layers.Count, 1) - 1) * SlotStep;
        StackHeight = SheetBoxHeight + (Math.Clamp(layers.Count, 1, MaxVisibleSlots) - 1) * SlotStep;
        SyncStack();
        AutomationName = BuildAutomationName();
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    // Updates the stack only when it differs, so the tile does not flicker on a reload.
    private void SyncStack()
    {
        // Each layer keeps its own slot, so an off layer leaves a gap instead of moving the layers below it up.
        List<LookLayerChip> wanted = _layers
            .Select((layer, slot) => (layer, slot))
            .Where(entry => IsOn(entry.layer.Id))
            .Select(static entry => new LookLayerChip(
                LookLayers.Glyph(entry.layer),
                LookLayers.Name(entry.layer),
                entry.slot,
                entry.slot * SlotStep))
            .Reverse()
            .ToList();
        if (Stack.SequenceEqual(wanted))
            return;

        Stack.Clear();
        foreach (LookLayerChip chip in wanted)
            Stack.Add(chip);
    }
    private string BuildAutomationName()
    {
        var parts = new List<string> { Name };
        if (IsOn(SlideLayer))
            parts.Add(ThemeLabel);

        if (IsOn(MaskLayer))
            parts.Add(MaskLabel);

        parts.AddRange(Stack.OrderBy(static chip => chip.Slot).Select(static chip => chip.Name));
        return string.Join(", ", parts.Where(static part => part.Length > 0));
    }
}

/// <summary>One switch of the settings panel.</summary>
public sealed partial class LookLayerSwitch : ObservableObject
{
    public LayerId Layer { get; init; }

    /// <summary>False when the layer is off in the stack; a Look cannot show it, so its switch is disabled.</summary>
    [ObservableProperty]
    public partial bool IsAvailable { get; set; } = true;

    /// <summary>Layer name, such as "Video input".</summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    /// <summary>Segoe Fluent Icons glyph of the layer.</summary>
    [ObservableProperty]
    public partial string Glyph { get; set; } = string.Empty;

    /// <summary>True for the first switch of a group (Media, Props, Mask); the page draws a divider above it.</summary>
    public bool StartsGroup { get; init; }

    /// <summary>On for every selected screen, off for none, null when the selected screens differ.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MixedVisibility), nameof(IsOnForSwitch))]
    public partial bool? IsOn { get; set; }

    /// <summary>Visible when <see cref="IsOn"/> is null: a dash next to the switch.</summary>
    public Visibility MixedVisibility => IsOn is null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Two-way target of the ToggleSwitch: shows off while mixed. Ensures: setting it sets <see cref="IsOn"/>, and the view
    /// model applies it to every selected screen.
    /// </summary>
    public bool IsOnForSwitch
    {
        get => IsOn == true;
        set => IsOn = value;
    }
}

