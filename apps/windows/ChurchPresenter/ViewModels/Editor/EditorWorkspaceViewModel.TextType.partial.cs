using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    private int _underlineStopIndex;
    private int _underlineFillRevision;
    public bool IsTextStrikethrough
    {
        get => SelectedTextStyleModel?.Strikethrough == true;
        set => SetExclusiveDecoration(strike: value, underline: value ? false : IsTextUnderline);
    }

    public bool IsTextUnderline
    {
        get => SelectedTextStyleModel?.Underline == true;
        set => SetExclusiveDecoration(strike: value ? false : IsTextStrikethrough, underline: value);
    }

    private void SetExclusiveDecoration(bool strike, bool underline)
    {
        if (strike == IsTextStrikethrough && underline == IsTextUnderline)
        {
            OnPropertyChanged(nameof(IsTextStrikethrough));
            OnPropertyChanged(nameof(IsTextUnderline));
            return;
        }

        SetTextFlag(style =>
        {
            style.Strikethrough = strike;
            style.Underline = underline;
        });
    }

    public string SelectedUnderlineStyle
    {
        get => UnderlineStyleLabel(SelectedTextStyleModel?.UnderlineStyle);
        set => SetTextFlag(style => style.UnderlineStyle = value switch
        {
            "Dotted" => "dotted",
            "Wavy" => "wavy",
            _ => "solid",
        });
    }

    public IReadOnlyList<string> UnderlineStyleOptions { get; } = (string[])["Solid", "Dotted", "Wavy"];

    public double SelectedUnderlineThickness
    {
        get => SelectedTextStyleModel?.UnderlineThickness ?? 0;
        set
        {
            double rounded = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
            if (Math.Abs(SelectedUnderlineThickness - rounded) < 0.0001)
                return;

            PreviewOrCommitTextStyle(style => style.UnderlineThickness = rounded);
        }
    }

    public double SelectedUnderlineOffset
    {
        get => SelectedTextStyleModel?.UnderlineOffset ?? 0;
        set
        {
            double rounded = EditorNumericPrecision.RoundInspectorDecimal(value);
            if (Math.Abs(SelectedUnderlineOffset - rounded) < 0.0001)
                return;

            PreviewOrCommitTextStyle(style => style.UnderlineOffset = rounded);
        }
    }

    public bool IsUnderlineSkipInk
    {
        get => SelectedTextStyleModel?.UnderlineSkipInk != false;
        set => SelectExclusive(value, IsUnderlineSkipInk, () => SetTextFlag(style => style.UnderlineSkipInk = true), nameof(IsUnderlineSkipInk));
    }

    public string SelectedUnderlineColor
    {
        get => SelectedTextStyleModel?.UnderlineColor ?? string.Empty;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
                ClearUnderlineFill();
            else
                SetUnderlineSolidColor(value);
        }
    }

    public bool IsUnderlineStyleSolid
    {
        get => SelectedUnderlineStyle == "Solid";
        set => SelectExclusive(value, IsUnderlineStyleSolid, () => SelectedUnderlineStyle = "Solid", nameof(IsUnderlineStyleSolid));
    }

    public bool IsUnderlineStyleDotted
    {
        get => SelectedUnderlineStyle == "Dotted";
        set => SelectExclusive(value, IsUnderlineStyleDotted, () => SelectedUnderlineStyle = "Dotted", nameof(IsUnderlineStyleDotted));
    }

    public bool IsUnderlineStyleWavy
    {
        get => SelectedUnderlineStyle == "Wavy";
        set => SelectExclusive(value, IsUnderlineStyleWavy, () => SelectedUnderlineStyle = "Wavy", nameof(IsUnderlineStyleWavy));
    }

    public bool IsUnderlineSkipInkOff
    {
        get => !IsUnderlineSkipInk;
        set => SelectExclusive(value, IsUnderlineSkipInkOff, () => SetTextFlag(style => style.UnderlineSkipInk = false), nameof(IsUnderlineSkipInkOff));
    }

    public string UnderlineThicknessLabel =>
        SelectedUnderlineThickness <= 0 ? "Auto" : FormatPercent(SelectedUnderlineThickness);

    public string UnderlineOffsetLabel =>
        Math.Abs(SelectedUnderlineOffset) < 0.01 ? "Auto" : FormatPercent(SelectedUnderlineOffset);

    public string UnderlineThicknessPlaceholder => FormatPercent(100d / 16d);

    public string UnderlineOffsetPlaceholder => FormatPercent(0);

    private static string FormatPercent(double value) => value.ToString("0.##") + "%";

    public bool UnderlineFillFollowsText =>
        SelectedTextStyleModel?.UnderlineFill is null && string.IsNullOrWhiteSpace(SelectedUnderlineColor);

    public bool CanResetUnderlineFill => !UnderlineFillFollowsText;

    public int UnderlineFillRevision => _underlineFillRevision;

    public string UnderlinePaintKind =>
        UnderlineFillFollowsText ? "solid" : NormalizeUnderlineKind(SelectedTextStyleModel?.UnderlineFill?.Kind);

    public double UnderlinePaintOpacity => SelectedTextStyleModel?.UnderlineFill?.Opacity ?? 1;

    public double UnderlineGradientAngle => SelectedTextStyleModel?.UnderlineFill?.Gradient?.Angle ?? 90;

    public IReadOnlyList<GradientStop> UnderlineGradientStops =>
        SelectedTextStyleModel?.UnderlineFill?.Gradient?.Stops ?? [];

    public string UnderlineImagePath => SelectedTextStyleModel?.UnderlineFill?.MediaId ?? string.Empty;

    public string UnderlineImageLabel =>
        string.IsNullOrWhiteSpace(UnderlineImagePath) ? string.Empty : System.IO.Path.GetFileName(UnderlineImagePath);

    public int UnderlineSelectedStopIndex
    {
        get => ClampUnderlineStopIndex(_underlineStopIndex);
        set => _underlineStopIndex = value;
    }

    public string UnderlineColorLabel
    {
        get
        {
            if (UnderlineFillFollowsText)
                return "Auto";

            string kind = UnderlinePaintKind;
            if (IsUnderlineGradient(kind))
            {
                return kind switch
                {
                    "radialGradient" => "Radial",
                    "angleGradient" => "Angular",
                    "diamondGradient" => "Diamond",
                    _ => "Linear",
                };
            }

            if (string.Equals(kind, "image", StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrWhiteSpace(UnderlineImageLabel) ? "Image" : UnderlineImageLabel;

            return SelectedUnderlineColor.TrimStart('#');
        }
    }

    /// <summary>Solid swatch color: the underline fill when set, otherwise the text fill.</summary>
    public string UnderlineColorSwatchHex
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(SelectedUnderlineColor))
                return SelectedUnderlineColor;

            string? fillColor = SelectedTextStyleModel?.UnderlineFill?.Color;
            return string.IsNullOrWhiteSpace(fillColor) ? SelectedTextColor : fillColor;
        }
    }

    public string UnderlineEditorColor =>
        string.IsNullOrWhiteSpace(UnderlineColorSwatchHex) ? "#FFFFFF" : UnderlineColorSwatchHex;

    public bool IsTextCaseNone
    {
        get => SelectedTextCase == "None";
        set => SelectExclusive(value, IsTextCaseNone, () => SelectedTextCase = "None", nameof(IsTextCaseNone));
    }

    public bool IsTextCaseUppercase
    {
        get => SelectedTextCase == "Uppercase";
        set => SelectExclusive(value, IsTextCaseUppercase, () => SelectedTextCase = "Uppercase", nameof(IsTextCaseUppercase));
    }

    public bool IsTextCaseLowercase
    {
        get => SelectedTextCase == "Lowercase";
        set => SelectExclusive(value, IsTextCaseLowercase, () => SelectedTextCase = "Lowercase", nameof(IsTextCaseLowercase));
    }

    public bool IsTextCaseTitle
    {
        get => SelectedTextCase == "Title";
        set => SelectExclusive(value, IsTextCaseTitle, () => SelectedTextCase = "Title", nameof(IsTextCaseTitle));
    }

    public bool IsTextCaseSmallCaps
    {
        get => SelectedTextCase == "Small caps";
        set => SelectExclusive(value, IsTextCaseSmallCaps, () => SelectedTextCase = "Small caps", nameof(IsTextCaseSmallCaps));
    }

    public bool IsTextCaseForcedSmallCaps
    {
        get => SelectedTextCase == "Forced small caps";
        set => SelectExclusive(value, IsTextCaseForcedSmallCaps, () => SelectedTextCase = "Forced small caps", nameof(IsTextCaseForcedSmallCaps));
    }

    public bool IsVerticalTrimNone
    {
        get => !string.Equals(SelectedTextStyleModel?.VerticalTrim, "capHeight", StringComparison.OrdinalIgnoreCase);
        set => SelectExclusive(value, IsVerticalTrimNone, () => SetVerticalTrim("none"), nameof(IsVerticalTrimNone));
    }

    public bool IsVerticalTrimCapHeight
    {
        get => string.Equals(SelectedTextStyleModel?.VerticalTrim, "capHeight", StringComparison.OrdinalIgnoreCase);
        set => SelectExclusive(value, IsVerticalTrimCapHeight, () => SetVerticalTrim("capHeight"), nameof(IsVerticalTrimCapHeight));
    }

    public bool IsListStyleNone
    {
        get => ListStyleKey(SelectedTextStyleModel?.ListStyle) == "none";
        set => SelectExclusive(value, IsListStyleNone, () => SetTextFlag(style => style.ListStyle = "none"), nameof(IsListStyleNone));
    }

    public bool IsListStyleBullet
    {
        get => ListStyleKey(SelectedTextStyleModel?.ListStyle) == "bullet";
        set => SelectExclusive(value, IsListStyleBullet, () => SetTextFlag(style => style.ListStyle = "bullet"), nameof(IsListStyleBullet));
    }

    public bool IsListStyleNumbered
    {
        get => ListStyleKey(SelectedTextStyleModel?.ListStyle) == "numbered";
        set => SelectExclusive(value, IsListStyleNumbered, () => SetTextFlag(style => style.ListStyle = "numbered"), nameof(IsListStyleNumbered));
    }

    public double SelectedParagraphSpacing
    {
        get => SelectedTextStyleModel?.ParagraphSpacing ?? 0;
        set => PreviewOrCommitTextStyle(style =>
            style.ParagraphSpacing = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value)));
    }

    public bool IsTextTruncate
    {
        get => SelectedTextStyleModel?.TruncateText == true;
        set => SelectExclusive(value, IsTextTruncate, () => SetTextFlag(style => style.TruncateText = true), nameof(IsTextTruncate));
    }

    public bool IsTextNoTruncate
    {
        get => !IsTextTruncate;
        set => SelectExclusive(value, IsTextNoTruncate, () => SetTextFlag(style => style.TruncateText = false), nameof(IsTextNoTruncate));
    }

    public double SelectedTextMaxLines
    {
        get => SelectedTextStyleModel?.MaxLines ?? 0;
        set => PreviewOrCommitTextStyle(style =>
            style.MaxLines = (int)Math.Max(0, Math.Round(value, MidpointRounding.AwayFromZero)));
    }

    public string SelectedWrapStyle
    {
        get => WrapStyleLabel(SelectedTextStyleModel?.WrapStyle);
        set => SetTextFlag(style => style.WrapStyle = value switch
        {
            "Balance" => "balance",
            "Pretty" => "pretty",
            _ => "auto",
        });
    }

    public IReadOnlyList<string> WrapStyleOptions { get; } = (string[])["Auto", "Balance", "Pretty"];

    public double SelectedParagraphIndent
    {
        get => SelectedTextStyleModel?.ParagraphIndent ?? 0;
        set => PreviewOrCommitTextStyle(style =>
            style.ParagraphIndent = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value)));
    }

    public bool IsHangingPunctuation
    {
        get => SelectedTextStyleModel?.HangingPunctuation == true;
        set => TurnOn(value, IsHangingPunctuation, style => style.HangingPunctuation = true, nameof(IsHangingPunctuation));
    }

    public bool IsHangingPunctuationOff
    {
        get => !IsHangingPunctuation;
        set => TurnOn(value, IsHangingPunctuationOff, style => style.HangingPunctuation = false, nameof(IsHangingPunctuationOff));
    }

    public bool IsHangingLists
    {
        get => SelectedTextStyleModel?.HangingLists == true;
        set => TurnOn(value, IsHangingLists, style => style.HangingLists = true, nameof(IsHangingLists));
    }

    public bool IsHangingListsOff
    {
        get => !IsHangingLists;
        set => TurnOn(value, IsHangingListsOff, style => style.HangingLists = false, nameof(IsHangingListsOff));
    }

    public bool IsCaseSensitiveForms
    {
        get => SelectedTextStyleModel?.CaseSensitiveForms == true;
        set => TurnOn(value, IsCaseSensitiveForms, style => style.CaseSensitiveForms = true, nameof(IsCaseSensitiveForms));
    }

    public bool IsCaseSensitiveFormsOff
    {
        get => !IsCaseSensitiveForms;
        set => TurnOn(value, IsCaseSensitiveFormsOff, style => style.CaseSensitiveForms = false, nameof(IsCaseSensitiveFormsOff));
    }

    public bool IsCapitalSpacing
    {
        get => SelectedTextStyleModel?.CapitalSpacing == true;
        set => TurnOn(value, IsCapitalSpacing, style => style.CapitalSpacing = true, nameof(IsCapitalSpacing));
    }

    public bool IsCapitalSpacingOff
    {
        get => !IsCapitalSpacing;
        set => TurnOn(value, IsCapitalSpacingOff, style => style.CapitalSpacing = false, nameof(IsCapitalSpacingOff));
    }

    public string SelectedFigureStyle
    {
        get => FigureStyleLabel(SelectedTextStyleModel?.FigureStyle);
        set => SetTextFlag(style => style.FigureStyle = value switch
        {
            "Lining" => "lining",
            "Old style" => "oldstyle",
            _ => "default",
        });
    }

    public IReadOnlyList<string> FigureStyleOptions { get; } = (string[])["Default", "Lining", "Old style"];

    public string SelectedFigureSpacing
    {
        get => FigureSpacingLabel(SelectedTextStyleModel?.FigureSpacing);
        set => SetTextFlag(style => style.FigureSpacing = value switch
        {
            "Proportional" => "proportional",
            "Tabular" => "tabular",
            _ => "default",
        });
    }

    public IReadOnlyList<string> FigureSpacingOptions { get; } = (string[])["Default", "Proportional", "Tabular"];

    public bool IsFigureStyleDefault
    {
        get => FigurePair() is ("Default", "Default");
        set => TurnOn(value, IsFigureStyleDefault, style =>
        {
            style.FigureStyle = "default";
            style.FigureSpacing = "default";
        }, nameof(IsFigureStyleDefault));
    }

    public bool IsFigureProportionalLining
    {
        get => FigurePair() is ("Lining", not "Tabular") or ("Default", "Proportional");
        set => TurnOn(value, IsFigureProportionalLining, style =>
        {
            style.FigureStyle = "lining";
            style.FigureSpacing = "proportional";
        }, nameof(IsFigureProportionalLining));
    }

    public bool IsFigureProportionalOldStyle
    {
        get => FigurePair() is ("Old style", not "Tabular");
        set => TurnOn(value, IsFigureProportionalOldStyle, style =>
        {
            style.FigureStyle = "oldstyle";
            style.FigureSpacing = "proportional";
        }, nameof(IsFigureProportionalOldStyle));
    }

    public bool IsFigureTabularLining
    {
        get => FigurePair() is (not "Old style", "Tabular");
        set => TurnOn(value, IsFigureTabularLining, style =>
        {
            style.FigureStyle = "lining";
            style.FigureSpacing = "tabular";
        }, nameof(IsFigureTabularLining));
    }

    public bool IsFigureTabularOldStyle
    {
        get => FigurePair() is ("Old style", "Tabular");
        set => TurnOn(value, IsFigureTabularOldStyle, style =>
        {
            style.FigureStyle = "oldstyle";
            style.FigureSpacing = "tabular";
        }, nameof(IsFigureTabularOldStyle));
    }

    public bool IsFigureStyleLining
    {
        get => FigureStyleLabel(SelectedTextStyleModel?.FigureStyle) == "Lining";
        set => TurnOn(value, IsFigureStyleLining, style => style.FigureStyle = "lining", nameof(IsFigureStyleLining));
    }

    public bool IsFigureStyleOldStyle
    {
        get => FigureStyleLabel(SelectedTextStyleModel?.FigureStyle) == "Old style";
        set => TurnOn(value, IsFigureStyleOldStyle, style => style.FigureStyle = "oldstyle", nameof(IsFigureStyleOldStyle));
    }

    public bool IsFigureSpacingDefault
    {
        get => FigureSpacingLabel(SelectedTextStyleModel?.FigureSpacing) == "Default";
        set => TurnOn(value, IsFigureSpacingDefault, style => style.FigureSpacing = "default", nameof(IsFigureSpacingDefault));
    }

    public bool IsFigureSpacingProportional
    {
        get => FigureSpacingLabel(SelectedTextStyleModel?.FigureSpacing) == "Proportional";
        set => TurnOn(value, IsFigureSpacingProportional, style => style.FigureSpacing = "proportional", nameof(IsFigureSpacingProportional));
    }

    public bool IsFigureSpacingTabular
    {
        get => FigureSpacingLabel(SelectedTextStyleModel?.FigureSpacing) == "Tabular";
        set => TurnOn(value, IsFigureSpacingTabular, style => style.FigureSpacing = "tabular", nameof(IsFigureSpacingTabular));
    }

    public bool IsNumberPositionNormal
    {
        get => NumberPositionKey(SelectedTextStyleModel?.NumberPosition) == "normal";
        set => SelectExclusive(value, IsNumberPositionNormal, () => SetTextFlag(style => style.NumberPosition = "normal"), nameof(IsNumberPositionNormal));
    }

    public bool IsNumberPositionSubscript
    {
        get => NumberPositionKey(SelectedTextStyleModel?.NumberPosition) == "subscript";
        set => SelectExclusive(value, IsNumberPositionSubscript, () => SetTextFlag(style => style.NumberPosition = "subscript"), nameof(IsNumberPositionSubscript));
    }

    public bool IsNumberPositionSuperscript
    {
        get => NumberPositionKey(SelectedTextStyleModel?.NumberPosition) == "superscript";
        set => SelectExclusive(value, IsNumberPositionSuperscript, () => SetTextFlag(style => style.NumberPosition = "superscript"), nameof(IsNumberPositionSuperscript));
    }

    public bool IsFractions
    {
        get => SelectedTextStyleModel?.Fractions == true;
        set => TurnOn(value, IsFractions, style => style.Fractions = true, nameof(IsFractions));
    }

    public bool IsFractionsOff
    {
        get => !IsFractions;
        set => TurnOn(value, IsFractionsOff, style => style.Fractions = false, nameof(IsFractionsOff));
    }

    public bool IsSlashedZero
    {
        get => SelectedTextStyleModel?.SlashedZero == true;
        set => TurnOn(value, IsSlashedZero, style => style.SlashedZero = true, nameof(IsSlashedZero));
    }

    public bool IsSlashedZeroOff
    {
        get => !IsSlashedZero;
        set => TurnOn(value, IsSlashedZeroOff, style => style.SlashedZero = false, nameof(IsSlashedZeroOff));
    }

    public bool IsLigatures
    {
        get => SelectedTextStyleModel?.Ligatures != false;
        set => TurnOn(value, IsLigatures, style => style.Ligatures = true, nameof(IsLigatures));
    }

    public bool IsLigaturesOff
    {
        get => !IsLigatures;
        set => TurnOn(value, IsLigaturesOff, style => style.Ligatures = false, nameof(IsLigaturesOff));
    }

    public bool IsDiscretionaryLigatures
    {
        get => SelectedTextStyleModel?.DiscretionaryLigatures == true;
        set => TurnOn(value, IsDiscretionaryLigatures, style => style.DiscretionaryLigatures = true, nameof(IsDiscretionaryLigatures));
    }

    public bool IsDiscretionaryLigaturesOff
    {
        get => !IsDiscretionaryLigatures;
        set => TurnOn(value, IsDiscretionaryLigaturesOff, style => style.DiscretionaryLigatures = false, nameof(IsDiscretionaryLigaturesOff));
    }

    public bool IsOrdinals
    {
        get => SelectedTextStyleModel?.Ordinals == true;
        set => TurnOn(value, IsOrdinals, style => style.Ordinals = true, nameof(IsOrdinals));
    }

    public bool IsOrdinalsOff
    {
        get => !IsOrdinals;
        set => TurnOn(value, IsOrdinalsOff, style => style.Ordinals = false, nameof(IsOrdinalsOff));
    }

    public bool IsKerning
    {
        get => SelectedTextStyleModel?.Kerning != false;
        set => TurnOn(value, IsKerning, style => style.Kerning = true, nameof(IsKerning));
    }

    public bool IsKerningOff
    {
        get => !IsKerning;
        set => TurnOn(value, IsKerningOff, style => style.Kerning = false, nameof(IsKerningOff));
    }

    public string StylisticSetsToken => SelectedTextStyleModel?.StylisticSets ?? string.Empty;

    public double FontVariationAxis(string tag, double fallback, double min, double max)
    {
        TextFontModel? font = SelectedTextStyleModel?.Font;
        if (font?.VariationAxes != null && font.VariationAxes.TryGetValue(tag, out double stored))
            return Math.Clamp(stored, min, max);

        if (string.Equals(tag, "wght", StringComparison.Ordinal))
            return Math.Clamp(font?.Weight ?? fallback, min, max);

        if (string.Equals(tag, "opsz", StringComparison.Ordinal))
            return Math.Clamp(font?.Size ?? fallback, min, max);

        return Math.Clamp(fallback, min, max);
    }

    public bool IsOpticalSizeAutomatic
    {
        get
        {
            TextFontModel? font = SelectedTextStyleModel?.Font;
            return font?.VariationAxes == null || !font.VariationAxes.ContainsKey("opsz");
        }
    }

    public void SetOpticalSizeAutomatic(bool automatic)
    {
        PreviewOrCommitTextFont(font =>
        {
            if (!automatic)
                return;

            font.VariationAxes?.Remove("opsz");
        });
        OnPropertyChanged(nameof(SelectedTextStyle));
    }

    public void SetFontVariationAxis(string tag, double value)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return;

        PreviewOrCommitTextFont(font =>
        {
            font.VariationAxes ??= new Dictionary<string, double>(StringComparer.Ordinal);
            font.VariationAxes[tag] = value;
            if (string.Equals(tag, "wght", StringComparison.Ordinal))
                font.Weight = (int)Math.Round(Math.Clamp(value, 1, 999));
        });
        OnPropertyChanged(nameof(SelectedTextStyle));
    }

    public string OpenTypeFeaturesToken =>
        SelectedTextStyleModel?.OpenTypeFeatures is not { } features
            ? string.Empty
            : string.Join(',', features.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{(pair.Value ? 1 : 0)}"));

    public bool OpenTypeEnabled(string tag) => tag switch
    {
        "liga" => IsLigatures,
        "dlig" => IsDiscretionaryLigatures,
        "ordn" => IsOrdinals,
        "kern" => IsKerning,
        "zero" => IsSlashedZero,
        "case" => IsCaseSensitiveForms,
        "cpsp" => IsCapitalSpacing,
        "frac" => IsFractions,
        "calt" => ExtraFeature(tag, true),
        _ => ExtraFeature(tag, false),
    };

    public void ApplyOpenType(string tag, bool enabled)
    {
        switch (tag)
        {
            case "liga":
                if (enabled)
                    IsLigatures = true;
                else
                    IsLigaturesOff = true;
                return;
            case "dlig":
                if (enabled)
                    IsDiscretionaryLigatures = true;
                else
                    IsDiscretionaryLigaturesOff = true;
                return;
            case "ordn":
                if (enabled)
                    IsOrdinals = true;
                else
                    IsOrdinalsOff = true;
                return;
            case "kern":
                if (enabled)
                    IsKerning = true;
                else
                    IsKerningOff = true;
                return;
            case "zero":
                if (enabled)
                    IsSlashedZero = true;
                else
                    IsSlashedZeroOff = true;
                return;
            case "case":
                if (enabled)
                    IsCaseSensitiveForms = true;
                else
                    IsCaseSensitiveFormsOff = true;
                return;
            case "cpsp":
                if (enabled)
                    IsCapitalSpacing = true;
                else
                    IsCapitalSpacingOff = true;
                return;
            case "frac":
                if (enabled)
                    IsFractions = true;
                else
                    IsFractionsOff = true;
                return;
            default:
                if (OpenTypeEnabled(tag) == enabled)
                    return;

                SetTextFlag(style =>
                {
                    style.OpenTypeFeatures ??= new Dictionary<string, bool>(StringComparer.Ordinal);
                    style.OpenTypeFeatures[tag] = enabled;
                });
                return;
        }
    }

    public bool StylisticSetEnabled(int set) => HasStylisticSet(set);

    public void ApplyStylisticSet(int set, bool enabled)
    {
        if (set is < 1 or > 20 || HasStylisticSet(set) == enabled)
            return;

        SetStylisticSet(set, enabled);
    }

    public bool IsStylisticSet1 { get => HasStylisticSet(1); set => SetStylisticSet(1, value); }
    public bool IsStylisticSet2 { get => HasStylisticSet(2); set => SetStylisticSet(2, value); }
    public bool IsStylisticSet3 { get => HasStylisticSet(3); set => SetStylisticSet(3, value); }
    public bool IsStylisticSet4 { get => HasStylisticSet(4); set => SetStylisticSet(4, value); }

    public string TypePreviewText => TextCapitalizationExtensionsPreview(SelectedTextCase);

    private TextStyleModel? SelectedTextStyleModel => (SelectedLayer as TextLayer)?.Style;

    private void TurnOn(bool requested, bool alreadyOn, Action<TextStyleModel> apply, string propertyName) =>
        SelectExclusive(requested, alreadyOn, () => SetTextFlag(apply), propertyName);

    private void SelectExclusive(bool requested, bool alreadySelected, Action apply, string propertyName)
    {
        if (requested)
        {
            if (!alreadySelected)
                apply();
            return;
        }

        if (alreadySelected)
            OnPropertyChanged(propertyName);
    }

    private void SetVerticalTrim(string value)
    {
        if (SelectedLayer is not TextLayer)
            return;

        CommitLayerMutation(layer =>
        {
            if (layer is not TextLayer textLayer)
                return;

            (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).VerticalTrim = value;
            TextBoxSizing sizing = TextBoxSizingPolicy.Parse(textLayer.TextBoxSizing);
            if (TextScaleCatalog.IsFitBox(textLayer.TextFit))
                sizing = TextBoxSizing.AutoHeight;

            ApplyFittedTextBox(textLayer, ReadSelectedTextContent(), sizing);
        });
        NotifyTextTypeSettings();
        OnPropertyChanged(nameof(SelectedLayerX));
        OnPropertyChanged(nameof(SelectedLayerY));
        OnPropertyChanged(nameof(SelectedLayerWidth));
        OnPropertyChanged(nameof(SelectedLayerHeight));
    }

    private void SetTextFlag(Action<TextStyleModel> apply)
    {
        if (SelectedLayer is not TextLayer)
            return;

        CommitLayerMutation(layer =>
        {
            if (layer is TextLayer textLayer)
                apply(textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle());
        });
        NotifyTextTypeSettings();
    }

    private void PreviewOrCommitTextStyle(Action<TextStyleModel> apply)
    {
        if (SelectedLayer is not TextLayer)
            return;

        if (_interactiveGeometryPreview && SelectedLayer is TextLayer live)
        {
            apply(live.Style ??= PresentationModelUtilities.CreateDefaultTextStyle());
            MarkInteractivePreviewMutated();
            NotifyInteractivePreviewChanged(EditorLivePropertyKind.Typography);
            NotifyTextTypeSettings();
            return;
        }

        SetTextFlag(apply);
    }

    private void NotifyTextTypeSettings()
    {
        OnPropertyChanged(nameof(IsTextStrikethrough));
        OnPropertyChanged(nameof(IsTextUnderline));
        OnPropertyChanged(nameof(SelectedUnderlineStyle));
        OnPropertyChanged(nameof(IsUnderlineStyleSolid));
        OnPropertyChanged(nameof(IsUnderlineStyleDotted));
        OnPropertyChanged(nameof(IsUnderlineStyleWavy));
        OnPropertyChanged(nameof(SelectedUnderlineThickness));
        OnPropertyChanged(nameof(UnderlineThicknessLabel));
        OnPropertyChanged(nameof(SelectedUnderlineOffset));
        OnPropertyChanged(nameof(UnderlineOffsetLabel));
        OnPropertyChanged(nameof(IsUnderlineSkipInk));
        OnPropertyChanged(nameof(IsUnderlineSkipInkOff));
        OnPropertyChanged(nameof(SelectedUnderlineColor));
        OnPropertyChanged(nameof(UnderlineColorLabel));
        OnPropertyChanged(nameof(UnderlineColorSwatchHex));
        OnPropertyChanged(nameof(CanResetUnderlineFill));
        OnPropertyChanged(nameof(UnderlinePaintKind));
        OnPropertyChanged(nameof(UnderlinePaintOpacity));
        OnPropertyChanged(nameof(UnderlineGradientAngle));
        OnPropertyChanged(nameof(UnderlineGradientStops));
        OnPropertyChanged(nameof(UnderlineImagePath));
        OnPropertyChanged(nameof(UnderlineImageLabel));
        _underlineFillRevision++;
        OnPropertyChanged(nameof(UnderlineFillRevision));
        OnPropertyChanged(nameof(IsTextCaseNone));
        OnPropertyChanged(nameof(IsTextCaseUppercase));
        OnPropertyChanged(nameof(IsTextCaseLowercase));
        OnPropertyChanged(nameof(IsTextCaseTitle));
        OnPropertyChanged(nameof(IsTextCaseSmallCaps));
        OnPropertyChanged(nameof(IsTextCaseForcedSmallCaps));
        OnPropertyChanged(nameof(IsVerticalTrimNone));
        OnPropertyChanged(nameof(IsVerticalTrimCapHeight));
        OnPropertyChanged(nameof(IsListStyleNone));
        OnPropertyChanged(nameof(IsListStyleBullet));
        OnPropertyChanged(nameof(IsListStyleNumbered));
        OnPropertyChanged(nameof(SelectedParagraphSpacing));
        OnPropertyChanged(nameof(IsTextTruncate));
        OnPropertyChanged(nameof(IsTextNoTruncate));
        OnPropertyChanged(nameof(SelectedTextMaxLines));
        OnPropertyChanged(nameof(SelectedWrapStyle));
        OnPropertyChanged(nameof(SelectedParagraphIndent));
        OnPropertyChanged(nameof(IsHangingPunctuation));
        OnPropertyChanged(nameof(IsHangingPunctuationOff));
        OnPropertyChanged(nameof(IsHangingListsOff));
        OnPropertyChanged(nameof(IsCaseSensitiveFormsOff));
        OnPropertyChanged(nameof(IsCapitalSpacingOff));
        OnPropertyChanged(nameof(IsHangingLists));
        OnPropertyChanged(nameof(IsCaseSensitiveForms));
        OnPropertyChanged(nameof(IsCapitalSpacing));
        OnPropertyChanged(nameof(SelectedFigureStyle));
        OnPropertyChanged(nameof(IsFigureStyleDefault));
        OnPropertyChanged(nameof(IsFigureProportionalLining));
        OnPropertyChanged(nameof(IsFigureProportionalOldStyle));
        OnPropertyChanged(nameof(IsFigureTabularLining));
        OnPropertyChanged(nameof(IsFigureTabularOldStyle));
        OnPropertyChanged(nameof(IsFigureStyleLining));
        OnPropertyChanged(nameof(IsFigureStyleOldStyle));
        OnPropertyChanged(nameof(SelectedFigureSpacing));
        OnPropertyChanged(nameof(IsFigureSpacingDefault));
        OnPropertyChanged(nameof(IsFigureSpacingProportional));
        OnPropertyChanged(nameof(IsFigureSpacingTabular));
        OnPropertyChanged(nameof(IsNumberPositionNormal));
        OnPropertyChanged(nameof(IsNumberPositionSubscript));
        OnPropertyChanged(nameof(IsNumberPositionSuperscript));
        OnPropertyChanged(nameof(IsFractions));
        OnPropertyChanged(nameof(IsFractionsOff));
        OnPropertyChanged(nameof(IsSlashedZeroOff));
        OnPropertyChanged(nameof(IsLigaturesOff));
        OnPropertyChanged(nameof(IsDiscretionaryLigaturesOff));
        OnPropertyChanged(nameof(IsOrdinalsOff));
        OnPropertyChanged(nameof(IsKerningOff));
        OnPropertyChanged(nameof(StylisticSetsToken));
        OnPropertyChanged(nameof(OpenTypeFeaturesToken));
        OnPropertyChanged(nameof(IsSlashedZero));
        OnPropertyChanged(nameof(IsLigatures));
        OnPropertyChanged(nameof(IsDiscretionaryLigatures));
        OnPropertyChanged(nameof(IsOrdinals));
        OnPropertyChanged(nameof(IsKerning));
        OnPropertyChanged(nameof(IsStylisticSet1));
        OnPropertyChanged(nameof(IsStylisticSet2));
        OnPropertyChanged(nameof(IsStylisticSet3));
        OnPropertyChanged(nameof(IsStylisticSet4));
        OnPropertyChanged(nameof(TypePreviewText));
    }

    private (string Style, string Spacing) FigurePair() =>
        (FigureStyleLabel(SelectedTextStyleModel?.FigureStyle), FigureSpacingLabel(SelectedTextStyleModel?.FigureSpacing));

    private bool ExtraFeature(string tag, bool fallback) =>
        SelectedTextStyleModel?.OpenTypeFeatures is { } features && features.TryGetValue(tag, out bool value)
            ? value
            : fallback;

    private bool HasStylisticSet(int set)
    {
        string sets = SelectedTextStyleModel?.StylisticSets ?? string.Empty;
        return sets.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(part => int.TryParse(part, out int value) && value == set);
    }

    private void SetStylisticSet(int set, bool enabled)
    {
        var values = new HashSet<int>();
        foreach (string part in (SelectedTextStyleModel?.StylisticSets ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, out int value))
                values.Add(value);
        }

        if (enabled)
            values.Add(set);
        else
            values.Remove(set);

        string next = string.Join(',', values.Order());
        SetTextFlag(style => style.StylisticSets = next);
    }

    private static string UnderlineStyleLabel(string? value) => (value ?? "solid").ToLowerInvariant() switch
    {
        "dotted" => "Dotted",
        "wavy" => "Wavy",
        _ => "Solid",
    };

    private static string WrapStyleLabel(string? value) => (value ?? "auto").ToLowerInvariant() switch
    {
        "balance" => "Balance",
        "pretty" => "Pretty",
        _ => "Auto",
    };

    private static string FigureStyleLabel(string? value) => (value ?? "default").ToLowerInvariant() switch
    {
        "lining" => "Lining",
        "oldstyle" => "Old style",
        _ => "Default",
    };

    private static string FigureSpacingLabel(string? value) => (value ?? "default").ToLowerInvariant() switch
    {
        "proportional" => "Proportional",
        "tabular" => "Tabular",
        _ => "Default",
    };

    private static string ListStyleKey(string? value) => (value ?? "none").ToLowerInvariant() switch
    {
        "bullet" or "bulleted" => "bullet",
        "numbered" or "ordered" => "numbered",
        _ => "none",
    };

    private static string NumberPositionKey(string? value) => (value ?? "normal").ToLowerInvariant() switch
    {
        "subscript" => "subscript",
        "superscript" => "superscript",
        _ => "normal",
    };

    private static string TextCapitalizationExtensionsPreview(string selected) => selected switch
    {
        "Uppercase" => "The quick brown fox jumps over 17 lazy dogs.".ToUpperInvariant(),
        "Lowercase" => "The quick brown fox jumps over 17 lazy dogs.".ToLowerInvariant(),
        "Title" => "The Quick Brown Fox Jumps Over 17 Lazy Dogs.",
        _ => "The quick brown fox jumps over 17 lazy dogs.",
    };

    public void ClearUnderlineFill() =>
        PreviewOrCommitTextStyle(style =>
        {
            style.UnderlineFill = null;
            style.UnderlineColor = null;
        });

    public void SetUnderlineSolidColor(string hex, double? opacity = null)
    {
        string color = hex.Trim();
        PreviewOrCommitTextStyle(style =>
        {
            TextGlyphFillModel fill = EnsureUnderlineFill(style, color);
            string kind = NormalizeUnderlineKind(fill.Kind);
            if (!IsUnderlineGradient(kind) && !string.Equals(kind, "image", StringComparison.OrdinalIgnoreCase))
                fill.Kind = "solid";

            fill.Color = color;
            if (opacity is double unit)
                fill.Opacity = EditorNumericPrecision.RoundOpacityUnit(unit);

            if (string.Equals(fill.Kind, "solid", StringComparison.OrdinalIgnoreCase))
                style.UnderlineColor = color;
            else if (fill.Gradient?.Stops is { Count: > 0 } stops)
                stops[ClampUnderlineStopIndex(_underlineStopIndex, stops.Count)].Color = color;
        });
    }

    public void SetUnderlinePaintKind(string kind, string? seedColor)
    {
        PreviewOrCommitTextStyle(style =>
        {
            TextGlyphFillModel fill = EnsureUnderlineFill(style, seedColor);
            fill.Kind = NormalizeUnderlineKind(kind);
            if (IsUnderlineGradient(fill.Kind))
                EnsureUnderlineGradient(fill, seedColor ?? fill.Color ?? style.Color);
            if (string.Equals(fill.Kind, "image", StringComparison.OrdinalIgnoreCase))
                fill.Fit ??= "cover";

            MirrorUnderlineColor(style, fill);
        });
    }

    public async Task PickUnderlineImageAsync(string? seedColor)
    {
        string? mediaPath = await PickMediaFileAsync(includeVideo: false, includeImage: true).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(mediaPath))
            return;

        PreviewOrCommitTextStyle(style =>
        {
            TextGlyphFillModel fill = EnsureUnderlineFill(style, seedColor);
            fill.Kind = "image";
            fill.MediaId = mediaPath;
            fill.Fit ??= "cover";
            MirrorUnderlineColor(style, fill);
        });
    }

    public void AddUnderlineGradientStop(double? position = null) =>
        PreviewOrCommitTextStyle(style =>
        {
            TextGlyphFillModel fill = EnsureUnderlineFill(style, null);
            fill.Kind = IsUnderlineGradient(NormalizeUnderlineKind(fill.Kind))
                ? NormalizeUnderlineKind(fill.Kind)
                : "linearGradient";
            EnsureUnderlineGradient(fill, fill.Color ?? style.Color);
            int inserted = GradientStopOps.InsertAt(
                fill.Gradient!.Stops,
                position ?? GradientStopOps.LargestGapMidpoint(fill.Gradient.Stops),
                fill.Color ?? style.Color);
            _underlineStopIndex = inserted;
            MirrorUnderlineColor(style, fill);
        });

    public void ReverseUnderlineGradient() =>
        MutateUnderlineGradient(gradient => GradientStopOps.ReversePositions(gradient.Stops));

    public void RotateUnderlineGradient() =>
        MutateUnderlineGradient(gradient => gradient.Angle = GradientStopOps.RotateAngle(gradient.Angle));

    public void RemoveUnderlineGradientStop(int stopIndex) =>
        MutateUnderlineGradient(gradient =>
        {
            if (GradientStopOps.TryRemoveAt(gradient.Stops, stopIndex))
                _underlineStopIndex = ClampUnderlineStopIndex(stopIndex, gradient.Stops.Count);
        });

    public void SetUnderlineGradientStopPosition(int stopIndex, double position) =>
        MutateUnderlineGradient(gradient =>
        {
            int index = ClampUnderlineStopIndex(stopIndex, gradient.Stops.Count);
            gradient.Stops[index].Position = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(position), 0d, 100d);
        });

    public void SetUnderlineGradientStopOpacity(int stopIndex, double opacity) =>
        MutateUnderlineGradient(gradient =>
        {
            int index = ClampUnderlineStopIndex(stopIndex, gradient.Stops.Count);
            gradient.Stops[index].Opacity = GradientStopOps.ClampOpacity(EditorNumericPrecision.RoundOpacityUnit(opacity));
        });

    public void SetUnderlineGradientStopColor(int stopIndex, string hex) =>
        MutateUnderlineGradient(gradient =>
        {
            int index = ClampUnderlineStopIndex(stopIndex, gradient.Stops.Count);
            gradient.Stops[index].Color = hex.Trim();
        });

    private void MutateUnderlineGradient(Action<FillGradientModel> apply) =>
        PreviewOrCommitTextStyle(style =>
        {
            TextGlyphFillModel fill = EnsureUnderlineFill(style, null);
            if (!IsUnderlineGradient(NormalizeUnderlineKind(fill.Kind)))
                fill.Kind = "linearGradient";

            EnsureUnderlineGradient(fill, fill.Color ?? style.Color);
            apply(fill.Gradient!);
            MirrorUnderlineColor(style, fill);
        });

    private int ClampUnderlineStopIndex(int index) =>
        ClampUnderlineStopIndex(index, SelectedTextStyleModel?.UnderlineFill?.Gradient?.Stops.Count ?? 0);

    private static int ClampUnderlineStopIndex(int index, int count)
    {
        if (count <= 0)
            return 0;

        return Math.Clamp(index, 0, count - 1);
    }

    private static TextGlyphFillModel EnsureUnderlineFill(TextStyleModel style, string? seedColor)
    {
        if (style.UnderlineFill is not null)
            return style.UnderlineFill;

        string color = FirstUnderlineColor(style, seedColor);
        style.UnderlineFill = new TextGlyphFillModel
        {
            Kind = "solid",
            Color = color,
            Opacity = 1,
        };
        style.UnderlineColor = color;
        return style.UnderlineFill;
    }

    private static void EnsureUnderlineGradient(TextGlyphFillModel fill, string fallbackColor)
    {
        fill.Gradient ??= new FillGradientModel();
        fill.Gradient.Angle ??= 90;
        if (fill.Gradient.Stops.Count > 0)
            return;

        string start = string.IsNullOrWhiteSpace(fallbackColor) ? "#FFFFFF" : fallbackColor;
        fill.Gradient.Stops.Add(new GradientStop { Color = start, Position = 0, Opacity = 1 });
        fill.Gradient.Stops.Add(new GradientStop { Color = "#000000", Position = 100, Opacity = 1 });
    }

    private static void MirrorUnderlineColor(TextStyleModel style, TextGlyphFillModel fill)
    {
        if (string.Equals(NormalizeUnderlineKind(fill.Kind), "solid", StringComparison.OrdinalIgnoreCase))
        {
            style.UnderlineColor = string.IsNullOrWhiteSpace(fill.Color) ? null : fill.Color;
            return;
        }

        if (string.IsNullOrWhiteSpace(style.UnderlineColor))
            style.UnderlineColor = FirstUnderlineColor(style, fill.Gradient?.Stops.FirstOrDefault()?.Color);
    }

    private static string FirstUnderlineColor(TextStyleModel style, string? seedColor)
    {
        if (!string.IsNullOrWhiteSpace(seedColor))
            return seedColor.Trim();

        if (!string.IsNullOrWhiteSpace(style.UnderlineColor))
            return style.UnderlineColor;

        return string.IsNullOrWhiteSpace(style.Color) ? "#FFFFFF" : style.Color;
    }

    private static bool IsUnderlineGradient(string? kind) =>
        string.Equals(kind, "linearGradient", StringComparison.OrdinalIgnoreCase)
        || string.Equals(kind, "radialGradient", StringComparison.OrdinalIgnoreCase)
        || string.Equals(kind, "angleGradient", StringComparison.OrdinalIgnoreCase)
        || string.Equals(kind, "diamondGradient", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeUnderlineKind(string? value) => (value ?? "solid").Trim().ToLowerInvariant() switch
    {
        "lineargradient" or "linear-gradient" => "linearGradient",
        "radialgradient" or "radial-gradient" => "radialGradient",
        "anglegradient" or "angle-gradient" => "angleGradient",
        "diamondgradient" or "diamond-gradient" or "diamond" => "diamondGradient",
        "image" => "image",
        _ => "solid",
    };
}
