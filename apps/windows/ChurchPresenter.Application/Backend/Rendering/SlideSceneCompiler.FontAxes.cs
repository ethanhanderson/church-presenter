using System.Globalization;

using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Backend.Rendering;

public sealed partial class SlideSceneCompiler
{
    private static int ResolvedFontWeight(TextFontModel font) =>
        font.VariationAxes is { } axes && axes.TryGetValue("wght", out double weight)
            ? (int)Math.Round(Math.Clamp(weight, 1, 999))
            : font.Weight;

    private static string FormatFontAxes(TextFontModel font)
    {
        if (font.VariationAxes is not { Count: > 0 })
            return string.Empty;

        return string.Join(
            ',',
            font.VariationAxes
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}={pair.Value:G9}")));
    }
}
