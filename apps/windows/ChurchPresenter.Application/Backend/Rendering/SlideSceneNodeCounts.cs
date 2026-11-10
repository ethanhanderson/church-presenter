namespace ChurchPresenter.Backend.Rendering;

/// <summary>Counts scene node kinds for deck thumbnail vector-composite validation.</summary>
public readonly record struct SlideSceneNodeCounts(
    int Text,
    int Shape,
    int Vector,
    int Media,
    int Other)
{
    public int VectorLike => Text + Shape + Vector;

    public int RasterLike => Media;

    public bool HasText => Text > 0;

    public bool HasRaster => Media > 0;

    public static SlideSceneNodeCounts Count(SlideScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        int text = 0;
        int shape = 0;
        int vector = 0;
        int media = 0;
        int other = 0;

        foreach (SlideSceneNode node in scene.Nodes)
            Accumulate(node, ref text, ref shape, ref vector, ref media, ref other);

        return new SlideSceneNodeCounts(text, shape, vector, media, other);
    }

    private static void Accumulate(
        SlideSceneNode node,
        ref int text,
        ref int shape,
        ref int vector,
        ref int media,
        ref int other)
    {
        if (!node.IsVisible)
            return;

        switch (node)
        {
            case TextSceneNode:
            case DynamicTextSceneNode:
                text++;
                break;
            case ShapeSceneNode:
                shape++;
                break;
            case VectorSceneNode:
                vector++;
                break;
            case MediaSceneNode:
            case RasterImageSceneNode:
                media++;
                break;
            case GroupSceneNode group:
                foreach (SlideSceneNode child in group.Children)
                    Accumulate(child, ref text, ref shape, ref vector, ref media, ref other);
                break;
            default:
                other++;
                break;
        }
    }
}
