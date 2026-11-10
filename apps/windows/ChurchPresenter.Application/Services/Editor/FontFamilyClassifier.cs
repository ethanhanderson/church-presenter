namespace ChurchPresenter.Services.Editor;

/// <summary>Groups an installed font family for the Typography font picker (AUTH-083).</summary>
public enum FontFamilyCategory
{
    Other = 0,
    SansSerif,
    Serif,
    Monospace,
    Script,
    Display,
    Symbol,
}

/// <summary>
/// Classifies one font face from its symbol and monospace flags and Panose bytes (AUTH-083).
/// Byte 0 is family kind. For text (kind 2), byte 1 is serif style and byte 3 is proportion.
/// </summary>
public static class FontFamilyClassifier
{
    private const byte FamilyText = 2;
    private const byte FamilyScript = 3;
    private const byte FamilyDecorative = 4;
    private const byte FamilySymbol = 5;
    private const byte SerifStyleScript = 16;
    private const byte ProportionMonospaced = 9;

    public static FontFamilyCategory Classify(bool isSymbolFont, bool isMonospaced, ReadOnlySpan<byte> panose)
    {
        byte familyKind = panose.Length > 0 ? panose[0] : (byte)0;
        if (isSymbolFont || familyKind == FamilySymbol)
            return FontFamilyCategory.Symbol;

        bool textFamily = familyKind == FamilyText;
        if (isMonospaced || (textFamily && panose.Length > 3 && panose[3] == ProportionMonospaced))
            return FontFamilyCategory.Monospace;

        if (familyKind == FamilyScript || (textFamily && panose.Length > 1 && panose[1] == SerifStyleScript))
            return FontFamilyCategory.Script;

        if (familyKind == FamilyDecorative)
            return FontFamilyCategory.Display;

        if (textFamily && panose.Length > 1)
        {
            byte serifStyle = panose[1];
            if (serifStyle is >= 2 and <= 10)
                return FontFamilyCategory.Serif;
            if (serifStyle is >= 11 and <= 15)
                return FontFamilyCategory.SansSerif;
        }

        return FontFamilyCategory.Other;
    }
}
