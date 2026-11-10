namespace ChurchPresenter.Services.Editor;

/// <summary>
/// ProPresenter scale behavior labels for a text box (AUTH-069, AUTH-086).
/// The box the operator draws stays put unless the mode is fit-box-to-text.
/// </summary>
public static class TextScaleCatalog
{
    public const string NoneLabel = "None";
    public const string ShrinkLabel = "Scale down to fit";
    public const string GrowLabel = "Scale up to fit";
    public const string ShrinkOrGrowLabel = "Scale up or down";
    public const string FitBoxLabel = "Fit box to text";

    public static readonly string[] Labels =
    [
        NoneLabel,
        ShrinkLabel,
        GrowLabel,
        ShrinkOrGrowLabel,
        FitBoxLabel,
    ];

    public static string Label(string? textFit) => (textFit ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "shrinktofit" or "shrink-to-fit" => ShrinkLabel,
        "growtofit" or "grow-to-fit" => GrowLabel,
        "shrinkorgrowtofit" or "shrink-or-grow" => ShrinkOrGrowLabel,
        "fitboxtotext" or "fit-box-to-text" => FitBoxLabel,
        _ => NoneLabel,
    };

    public static string ToDocument(string? label) => label switch
    {
        ShrinkLabel => "shrinkToFit",
        GrowLabel => "growToFit",
        ShrinkOrGrowLabel => "shrinkOrGrowToFit",
        FitBoxLabel => "fitBoxToText",
        _ => "none",
    };

    public static bool IsFitBox(string? textFit) =>
        string.Equals(Label(textFit), FitBoxLabel, StringComparison.Ordinal);
}
