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

/// <summary>Layer order, names, and icons of the Looks page.</summary>
internal static class LookLayers
{
    /// <summary>The layers a Look shows, top of the output first: every visual layer of the stack. Audio is never shown (I101).</summary>
    public static IReadOnlyList<LayerDefinition> TopFirst(LayerStackDefinition stack) =>
        stack.VisualBottomToTop.Reverse().ToList();

    /// <summary>The operator-facing name: the stack name, with "Video input" for the unrenamed built-in video layer.</summary>
    public static string Name(LayerDefinition layer) =>
        layer.BuiltInKind == OutputLayerKind.LiveVideo && layer.Name == "Live Video" ? "Video input" : layer.Name;

    /// <summary>The glyph of a layer of the stack, built-in or custom.</summary>
    public static string Glyph(LayerDefinition layer) => LayerGlyphs.For(layer);

    public static string Glyph(OutputLayerKind kind) => kind switch
    {
        OutputLayerKind.Slide => "",
        OutputLayerKind.Media => "",
        OutputLayerKind.Messages => "",
        OutputLayerKind.Props => "",
        OutputLayerKind.Announcements => "",
        OutputLayerKind.LiveVideo => "",
        OutputLayerKind.Mask => "",
        _ => string.Empty,
    };
}


/// <summary>Reads and writes the layer routes of one screen of a Look, keyed by layer id (C740).</summary>
internal static class LookRoutingEditor
{
    private static readonly LayerId SlideLayer = new(BuiltInLayerIds.Slide);
    private static readonly LayerId MaskLayer = new(BuiltInLayerIds.Mask);

    public static string ThemeIdOf(OutputLookFeedRouting routing) =>
        routing.ResolveLayerRoute(SlideLayer)?.ThemeVariantId ?? string.Empty;

    public static string MaskIdOf(OutputLookFeedRouting routing) =>
        routing.ResolveLayerRoute(MaskLayer)?.MaskId ?? string.Empty;

    // A mask is on when it has an id; the Mask layer flag alone is on in the seed Look with no mask.
    // A disabled layer is off for every Look (LookRouteResolver, I157).
    public static bool IsOn(OutputLookFeedRouting routing, LayerDefinition layer) =>
        layer.Id == MaskLayer
            ? layer.IsEnabled && MaskIdOf(routing).Length > 0
            : LookRouteResolver.IsVisible(routing, layer);

    public static void SetLayer(OutputLookFeedRouting routing, LayerId layer, bool on, string firstMaskId)
    {
        if (layer != MaskLayer)
        {
            routing.SetRoute(layer, on);
            return;
        }

        // On keeps the mask the screen has, or takes the first one.
        SetMask(routing, on ? (MaskIdOf(routing).Length > 0 ? MaskIdOf(routing) : firstMaskId) : string.Empty);
    }

    public static void SetTheme(OutputLookFeedRouting routing, string themeVariantId)
    {
        routing.SetRoute(SlideLayer, true);
        routing.ResolveLayerRoute(SlideLayer)!.ThemeVariantId = themeVariantId.Length == 0 ? null : themeVariantId;
    }

    public static void SetMask(OutputLookFeedRouting routing, string maskId)
    {
        routing.SetRoute(MaskLayer, maskId.Length > 0);
        routing.ResolveLayerRoute(MaskLayer)!.MaskId = maskId.Length == 0 ? null : maskId;
    }
}
