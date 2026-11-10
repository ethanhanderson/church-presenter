using Microsoft.Graphics.Canvas.Text;

using Windows.UI.Text;

namespace ChurchPresenter.Services.Editor;

/// <summary>One installed font family and the Typography picker group it belongs to (AUTH-083).</summary>
public readonly record struct InstalledFontFamily(string Name, FontFamilyCategory Category, bool DrawsOwnName);

/// <summary>Installed font families for the Typography family list. Cached after the first read.</summary>
public static class InstalledFontCatalog
{
    private static InstalledFontFamily[]? _catalog;
    private static string[]? _families;

    public static IReadOnlyList<InstalledFontFamily> Catalog
    {
        get
        {
            EnsureLoaded();
            return _catalog!;
        }
    }

    public static IReadOnlyList<string> Families
    {
        get
        {
            EnsureLoaded();
            return _families!;
        }
    }

    private static void EnsureLoaded()
    {
        if (_catalog != null)
            return;

        try
        {
            using CanvasFontSet fonts = CanvasFontSet.GetSystemFontSet();
            var groups = new Dictionary<string, List<CanvasFontFace>>(StringComparer.OrdinalIgnoreCase);
            foreach (CanvasFontFace face in fonts.Fonts)
            {
                string? name = face.FamilyNames.TryGetValue("en-us", out string? english)
                    ? english
                    : face.FamilyNames.Values.FirstOrDefault();
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                if (!groups.TryGetValue(name, out List<CanvasFontFace>? faces))
                {
                    faces = [];
                    groups.Add(name, faces);
                }

                faces.Add(face);
            }

            _catalog = groups
                .Select(group => Describe(group.Key, group.Value))
                .OrderBy(font => font.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception)
        {
            _catalog = [new InstalledFontFamily("Segoe UI", FontFamilyCategory.Other, true)];
        }

        if (_catalog.Length == 0)
            _catalog = [new InstalledFontFamily("Segoe UI", FontFamilyCategory.Other, true)];

        _families = _catalog.Select(font => font.Name).ToArray();
    }

    private static InstalledFontFamily Describe(string name, List<CanvasFontFace> faces)
    {
        CanvasFontFace face = ChooseRepresentative(faces);
        byte[] panose = face.Panose ?? [];
        return new InstalledFontFamily(
            name,
            FontFamilyClassifier.Classify(face.IsSymbolFont, face.IsMonospaced, panose),
            DrawsOwnName(face, name));
    }

    private static bool DrawsOwnName(CanvasFontFace face, string name)
    {
        foreach (char character in name)
        {
            if (char.IsWhiteSpace(character))
                continue;

            if (!face.HasCharacter(character))
                return false;
        }

        return true;
    }

    private static CanvasFontFace ChooseRepresentative(List<CanvasFontFace> faces)
    {
        CanvasFontFace best = faces[0];
        int bestScore = Score(best);
        for (int index = 1; index < faces.Count; index++)
        {
            int score = Score(faces[index]);
            if (score < bestScore)
            {
                best = faces[index];
                bestScore = score;
            }
        }

        return best;
    }

    private static int Score(CanvasFontFace face)
    {
        int style = face.Style == FontStyle.Normal ? 0 : 1_000;
        int stretch = face.Stretch == FontStretch.Normal ? 0 : 100;
        int weight = Math.Abs(face.Weight.Weight - 400);
        return style + stretch + weight;
    }
}
