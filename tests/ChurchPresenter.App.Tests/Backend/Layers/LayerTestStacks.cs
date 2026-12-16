using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>
/// Builds real stacks through <see cref="LayerStackDefinition.TryCreate"/>. The built-in layers are written out here,
/// so tests do not depend on the default stack order or on <see cref="LayerStackDefaults"/>.
/// </summary>
internal static class LayerTestStacks
{
    public static LayerDefinition BuiltIn(OutputLayerKind kind)
    {
        (LayerContentKinds accepts, LayerOccupancy occupancy) = kind switch
        {
            OutputLayerKind.LiveVideo => (LayerContentKinds.LiveVideo, LayerOccupancy.Single),
            OutputLayerKind.Media => (LayerContentKinds.Media | LayerContentKinds.Image, LayerOccupancy.Single),
            OutputLayerKind.Slide => (LayerContentKinds.Slide, LayerOccupancy.Single),
            OutputLayerKind.Announcements => (LayerContentKinds.Slide, LayerOccupancy.Single),
            OutputLayerKind.Props => (LayerContentKinds.Prop, LayerOccupancy.Multi),
            OutputLayerKind.Messages => (LayerContentKinds.Message, LayerOccupancy.Multi),
            OutputLayerKind.Mask => (LayerContentKinds.Mask, LayerOccupancy.Single),
            _ => (LayerContentKinds.Audio, LayerOccupancy.Single),
        };

        return new LayerDefinition
        {
            Id = BuiltInLayerIds.For(kind),
            Name = kind.ToString(),
            BuiltInKind = kind,
            Accepts = accepts,
            Occupancy = occupancy,
            VisibleByDefaultInLooks = kind != OutputLayerKind.Audio,
            SlideMediaLayerId = kind == OutputLayerKind.Slide ? new LayerId(BuiltInLayerIds.Media) : null,
        };
    }

    public static LayerDefinition Custom(
        string id,
        LayerContentKinds accepts,
        bool visibleByDefault = true,
        LayerId? slideMediaLayerId = null) => new()
        {
            Id = new LayerId(id),
            Name = id,
            Accepts = accepts,
            Occupancy = LayerOccupancy.Single,
            VisibleByDefaultInLooks = visibleByDefault,
            SlideMediaLayerId = slideMediaLayerId,
        };

    /// <summary>The visual list: built-ins in a fixed test order, then the custom layers, then Mask.</summary>
    public static List<LayerDefinition> Visual(
        IEnumerable<LayerDefinition>? customLayers = null,
        Func<LayerDefinition, LayerDefinition>? change = null)
    {
        List<LayerDefinition> visual =
        [
            BuiltIn(OutputLayerKind.LiveVideo),
            BuiltIn(OutputLayerKind.Media),
            BuiltIn(OutputLayerKind.Slide),
            BuiltIn(OutputLayerKind.Announcements),
            BuiltIn(OutputLayerKind.Props),
            BuiltIn(OutputLayerKind.Messages),
            .. customLayers ?? [],
            BuiltIn(OutputLayerKind.Mask),
        ];
        return change is null ? visual : visual.Select(change).ToList();
    }

    public static LayerStackResult TryBuild(
        IEnumerable<LayerDefinition>? customLayers = null,
        Func<LayerDefinition, LayerDefinition>? change = null,
        int version = 1)
    {
        LayerDefinition audio = BuiltIn(OutputLayerKind.Audio);
        return LayerStackDefinition.TryCreate(version, Visual(customLayers, change), change is null ? audio : change(audio));
    }

    public static LayerStackDefinition Build(
        IEnumerable<LayerDefinition>? customLayers = null,
        Func<LayerDefinition, LayerDefinition>? change = null)
    {
        LayerStackResult result = TryBuild(customLayers, change);
        return result.Stack ?? throw new InvalidOperationException("Test stack is invalid: " + result.Error);
    }
}
