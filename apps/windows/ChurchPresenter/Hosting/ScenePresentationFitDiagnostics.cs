using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;

namespace ChurchPresenter.Hosting;

/// <summary>Runtime logging for slide presentation-fit and destination-pixel raster validation.</summary>
internal static class ScenePresentationFitDiagnostics
{
    public static void LogPresentationFit(
        string moment,
        SlideScene scene,
        PixelSize targetRasterSize,
        double fitScale,
        double offsetX,
        double offsetY,
        bool supersamplePass,
        PixelSize? vectorRasterSize = null)
    {
        PixelSize contentSize = SlideSceneFitter.ResolveUniformContentSize(scene.RenderSize, targetRasterSize);
        TextSceneNode? firstText = scene.Nodes.OfType<TextSceneNode>().FirstOrDefault();
        string textDetail = firstText is null
            ? "text=none"
            : $"text=\"{Truncate(firstText.Text, 24)}\" font={firstText.FontSize:0.#} " +
              $"box=({firstText.Transform.X:0.#},{firstText.Transform.Y:0.#},{firstText.Transform.Width:0.#}x{firstText.Transform.Height:0.#})";

        ShowNavigationDiagnostics.Log(
            "Scene.PresentationFit",
            $"moment={moment} scene={scene.RenderSize.Width}x{scene.RenderSize.Height} " +
            $"target={targetRasterSize.Width}x{targetRasterSize.Height} content={contentSize.Width}x{contentSize.Height} " +
            $"scale={fitScale:0.####} offset=({offsetX:0.#},{offsetY:0.#}) supersample={supersamplePass} " +
            $"vector={(vectorRasterSize is { } v ? $"{v.Width}x{v.Height}" : "n/a")} {textDetail}");
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value.Length <= maxLength ? value : value[..maxLength] + "…";
    }
}
