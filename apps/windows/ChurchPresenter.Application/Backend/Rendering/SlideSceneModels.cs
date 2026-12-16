
namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Describes the host intent for a compiled slide scene.
/// </summary>
public enum RenderIntent
{
    /// <summary>A lightweight still thumbnail.</summary>
    Thumbnail,

    /// <summary>An editable vector canvas surface.</summary>
    Editor,

    /// <summary>An operator preview surface.</summary>
    Preview,

    /// <summary>An audience output frame.</summary>
    AudienceOutput,

    /// <summary>A stage preview or confidence display source.</summary>
    StagePreview,

    /// <summary>A static or motion export/capture render.</summary>
    Export,

    /// <summary>A benchmark-only render pass.</summary>
    Benchmark,
}

/// <summary>
/// Host-neutral slide scene node categories.
/// </summary>
public enum SlideSceneNodeKind
{
    /// <summary>Static or tokenized text.</summary>
    Text,

    /// <summary>Basic shape or custom shape node.</summary>
    Shape,

    /// <summary>Raster or vector media node.</summary>
    Media,

    /// <summary>Live video input node.</summary>
    LiveVideo,

    /// <summary>Web content node.</summary>
    Web,

    /// <summary>Vector path node.</summary>
    Vector,

    /// <summary>Nested grouping node.</summary>
    Group,

    /// <summary>Still image raster node.</summary>
    RasterImage,

    /// <summary>Runtime data-linked text node.</summary>
    DynamicText,
}

/// <summary>Compiler classification for how a node is realized by the host.</summary>
public enum ScenePaintClass
{
    StaticVector,
    CachedRaster,
    LiveSurface,
    DynamicGlyphs,
}

/// <summary>Closed blend mode set.</summary>
public enum BlendModeKind
{
    Normal, Multiply, Screen, Overlay, Darken, Lighten, PlusLighter,
}

/// <summary>Object fill kinds.</summary>
public enum ObjectFillKind
{
    Solid, LinearGradient, RadialGradient, AngleGradient, DiamondGradient, Image, Video,
    LiveInput, Web, ObjectRef, BackgroundBlur, BackgroundInvert,
}

/// <summary>Text scale behavior.</summary>
public enum TextScaleBehavior { None, FitBoxToText, ShrinkToFit, GrowToFit, ShrinkOrGrowToFit }

/// <summary>Glyph fill kinds.</summary>
public enum GlyphFillKind { Solid, LinearGradient, RadialGradient, Media, CutOut }

public static class BlendModeKindExtensions
{
    public static BlendModeKind Parse(string? value) => (value ?? "normal").Trim().ToLowerInvariant() switch
    {
        "multiply" => BlendModeKind.Multiply,
        "screen" => BlendModeKind.Screen,
        "overlay" => BlendModeKind.Overlay,
        "darken" => BlendModeKind.Darken,
        "lighten" => BlendModeKind.Lighten,
        "pluslighter" or "plus-lighter" or "plus_lighter" => BlendModeKind.PlusLighter,
        _ => BlendModeKind.Normal,
    };
}

public static class ObjectFillKindExtensions
{
    public static ObjectFillKind Parse(string? value) => (value ?? "solid").Trim().ToLowerInvariant() switch
    {
        "lineargradient" or "linear-gradient" => ObjectFillKind.LinearGradient,
        "radialgradient" or "radial-gradient" => ObjectFillKind.RadialGradient,
        "anglegradient" or "angle-gradient" => ObjectFillKind.AngleGradient,
        "diamondgradient" or "diamond-gradient" or "diamond" => ObjectFillKind.DiamondGradient,
        "image" => ObjectFillKind.Image,
        "video" => ObjectFillKind.Video,
        "liveinput" or "live-input" => ObjectFillKind.LiveInput,
        "web" => ObjectFillKind.Web,
        "objectref" or "object-ref" => ObjectFillKind.ObjectRef,
        "backgroundblur" or "background-blur" => ObjectFillKind.BackgroundBlur,
        "backgroundinvert" or "background-invert" => ObjectFillKind.BackgroundInvert,
        _ => ObjectFillKind.Solid,
    };

    public static bool IsGradient(ObjectFillKind kind) =>
        kind is ObjectFillKind.LinearGradient
            or ObjectFillKind.RadialGradient
            or ObjectFillKind.AngleGradient
            or ObjectFillKind.DiamondGradient;

    public static string ToDocumentKind(ObjectFillKind kind) => kind switch
    {
        ObjectFillKind.LinearGradient => "linearGradient",
        ObjectFillKind.RadialGradient => "radialGradient",
        ObjectFillKind.AngleGradient => "angleGradient",
        ObjectFillKind.DiamondGradient => "diamondGradient",
        ObjectFillKind.Image => "image",
        ObjectFillKind.Video => "video",
        ObjectFillKind.LiveInput => "liveInput",
        ObjectFillKind.Web => "web",
        ObjectFillKind.ObjectRef => "objectRef",
        ObjectFillKind.BackgroundBlur => "backgroundBlur",
        ObjectFillKind.BackgroundInvert => "backgroundInvert",
        _ => "solid",
    };

    public static ObjectFillKind ParseStrokePaint(string? value)
    {
        ObjectFillKind kind = Parse(value);
        return IsGradient(kind) ? kind : ObjectFillKind.Solid;
    }
}

public static class TextScaleBehaviorExtensions
{
    public static TextScaleBehavior Parse(string? value) => (value ?? "none").Trim().ToLowerInvariant() switch
    {
        "fitboxtotext" or "fit-box-to-text" => TextScaleBehavior.FitBoxToText,
        "shrinktofit" or "shrink-to-fit" => TextScaleBehavior.ShrinkToFit,
        "growtofit" or "grow-to-fit" => TextScaleBehavior.GrowToFit,
        "shrinkorgrowtofit" or "shrink-or-grow-to-fit" => TextScaleBehavior.ShrinkOrGrowToFit,
        _ => TextScaleBehavior.None,
    };
}

public static class GlyphFillKindExtensions
{
    public static GlyphFillKind Parse(string? value) => (value ?? "solid").Trim().ToLowerInvariant() switch
    {
        "lineargradient" or "linear-gradient" => GlyphFillKind.LinearGradient,
        "radialgradient" or "radial-gradient" => GlyphFillKind.RadialGradient,
        "media" or "image" or "video" => GlyphFillKind.Media,
        "cutout" or "cut-out" => GlyphFillKind.CutOut,
        _ => GlyphFillKind.Solid,
    };
}

public static class TextCapitalizationExtensions
{
    public static string Parse(string? value) => (value ?? "none").Trim().ToLowerInvariant() switch
    {
        "uppercase" or "allcaps" or "all-caps" => "uppercase",
        "lowercase" => "lowercase",
        "title" or "titlecase" or "title-case" => "title",
        "smallcaps" or "small-caps" or "small_caps" => "smallCaps",
        "smallcapsforced" or "small-caps-forced" or "forcedsmallcaps" => "smallCapsForced",
        _ => "none",
    };

    public static string Apply(string text, string capitalization) => capitalization switch
    {
        "uppercase" => text.ToUpperInvariant(),
        "lowercase" => text.ToLowerInvariant(),
        "title" => System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(text.ToLowerInvariant()),
        _ => text,
    };
}

/// <summary>
/// Layout-only type settings compiled from <see cref="TextStyleModel"/>.
/// List markers, paragraph spacing, and wrap breaks do not rewrite document text.
/// </summary>
public sealed record SceneTextTypeSettings
{
    public bool Strikethrough { get; init; }

    public bool Underline { get; init; }

    public string UnderlineStyle { get; init; } = "solid";

    public double UnderlineThickness { get; init; }

    public double UnderlineOffset { get; init; }

    public bool UnderlineSkipInk { get; init; } = true;

    public string? UnderlineColor { get; init; }

    public SceneFill? UnderlineFill { get; init; }

    public string VerticalTrim { get; init; } = "none";

    public string ListStyle { get; init; } = "none";

    public double ParagraphSpacing { get; init; }

    public bool TruncateText { get; init; }

    public int MaxLines { get; init; }

    public string WrapStyle { get; init; } = "auto";

    public double ParagraphIndent { get; init; }

    public bool HangingPunctuation { get; init; }

    public bool HangingLists { get; init; }

    public bool CaseSensitiveForms { get; init; }

    public bool CapitalSpacing { get; init; }

    public string FigureStyle { get; init; } = "default";

    public string FigureSpacing { get; init; } = "default";

    public string NumberPosition { get; init; } = "normal";

    public bool Fractions { get; init; }

    public bool SlashedZero { get; init; }

    public bool Ligatures { get; init; } = true;

    public bool DiscretionaryLigatures { get; init; }

    public bool Ordinals { get; init; }

    public bool Kerning { get; init; } = true;

    public string StylisticSets { get; init; } = "";

    public bool ContextualAlternates { get; init; } = true;

    public bool RequiredContextualAlternates { get; init; }

    public bool StylisticAlternates { get; init; }

    public bool TerminalForms { get; init; }

    public bool InitialForms { get; init; }

    public bool IsolatedForms { get; init; }

    public bool MedialForms { get; init; }

    public bool UsesCustomUnderline =>
        Underline
        && (!string.Equals(UnderlineStyle, "solid", StringComparison.OrdinalIgnoreCase)
            || UnderlineThickness > 0
            || Math.Abs(UnderlineOffset) > 0.01
            || !string.IsNullOrWhiteSpace(UnderlineColor)
            || UnderlineFill is { Kind: not ObjectFillKind.Solid }
            || !UnderlineSkipInk);

    public string CacheKey() => string.Join(
        '|',
        Strikethrough,
        Underline,
        UnderlineStyle,
        UnderlineThickness.ToString("G17"),
        UnderlineOffset.ToString("G17"),
        UnderlineSkipInk,
        UnderlineColor,
        UnderlineFillKey(UnderlineFill),
        VerticalTrim,
        ListStyle,
        ParagraphSpacing.ToString("G17"),
        TruncateText,
        MaxLines,
        WrapStyle,
        ParagraphIndent.ToString("G17"),
        HangingPunctuation,
        HangingLists,
        CaseSensitiveForms,
        CapitalSpacing,
        FigureStyle,
        FigureSpacing,
        NumberPosition,
        Fractions,
        SlashedZero,
        Ligatures,
        DiscretionaryLigatures,
        Ordinals,
        Kerning,
        StylisticSets,
        ContextualAlternates,
        RequiredContextualAlternates,
        StylisticAlternates,
        TerminalForms,
        InitialForms,
        IsolatedForms,
        MedialForms);

    public SceneTextTypeSettings Scaled(double scale) => this with
    {
        ParagraphSpacing = ParagraphSpacing * scale,
        ParagraphIndent = ParagraphIndent * scale,
    };

    public static SceneTextTypeSettings From(ChurchPresenter.Models.Documents.TextStyleModel style)
    {
        static string Token(string? value, string fallback) =>
            string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

        static bool OpenType(ChurchPresenter.Models.Documents.TextStyleModel style, string tag, bool fallback) =>
            style.OpenTypeFeatures is { } features && features.TryGetValue(tag, out bool value)
                ? value
                : fallback;

        return new SceneTextTypeSettings
        {
            Strikethrough = style.Strikethrough,
            Underline = style.Underline,
            UnderlineStyle = Token(style.UnderlineStyle, "solid").ToLowerInvariant() switch
            {
                "dotted" or "dot" => "dotted",
                "wavy" or "wave" => "wavy",
                _ => "solid",
            },
            UnderlineThickness = style.UnderlineThickness,
            UnderlineOffset = style.UnderlineOffset,
            UnderlineSkipInk = style.UnderlineSkipInk != false,
            UnderlineColor = style.UnderlineColor,
            UnderlineFill = CompileUnderlineFill(style.UnderlineFill),
            VerticalTrim = Token(style.VerticalTrim, "none").ToLowerInvariant() switch
            {
                "capheight" or "cap-height" or "cap_height" => "capHeight",
                _ => "none",
            },
            ListStyle = Token(style.ListStyle, "none").ToLowerInvariant() switch
            {
                "bullet" or "bulleted" or "unordered" => "bullet",
                "numbered" or "ordered" or "number" => "numbered",
                _ => "none",
            },
            ParagraphSpacing = style.ParagraphSpacing,
            TruncateText = style.TruncateText,
            MaxLines = style.MaxLines,
            WrapStyle = Token(style.WrapStyle, "auto").ToLowerInvariant() switch
            {
                "balance" => "balance",
                "pretty" => "pretty",
                _ => "auto",
            },
            ParagraphIndent = style.ParagraphIndent,
            HangingPunctuation = style.HangingPunctuation,
            HangingLists = style.HangingLists,
            CaseSensitiveForms = style.CaseSensitiveForms,
            CapitalSpacing = style.CapitalSpacing,
            FigureStyle = Token(style.FigureStyle, "default").ToLowerInvariant() switch
            {
                "lining" => "lining",
                "oldstyle" or "old-style" => "oldstyle",
                _ => "default",
            },
            FigureSpacing = Token(style.FigureSpacing, "default").ToLowerInvariant() switch
            {
                "proportional" => "proportional",
                "tabular" => "tabular",
                _ => "default",
            },
            NumberPosition = Token(style.NumberPosition, "normal").ToLowerInvariant() switch
            {
                "subscript" or "sub" => "subscript",
                "superscript" or "super" => "superscript",
                _ => "normal",
            },
            Fractions = style.Fractions,
            SlashedZero = style.SlashedZero,
            Ligatures = style.Ligatures != false,
            DiscretionaryLigatures = style.DiscretionaryLigatures,
            Ordinals = style.Ordinals,
            Kerning = style.Kerning != false,
            StylisticSets = style.StylisticSets ?? "",
            ContextualAlternates = OpenType(style, "calt", true),
            RequiredContextualAlternates = OpenType(style, "rclt", false),
            StylisticAlternates = OpenType(style, "salt", false),
            TerminalForms = OpenType(style, "fina", false),
            InitialForms = OpenType(style, "init", false),
            IsolatedForms = OpenType(style, "isol", false),
            MedialForms = OpenType(style, "medi", false),
        };
    }

    private static string UnderlineFillKey(SceneFill? fill)
    {
        if (fill is null)
            return string.Empty;

        string stops = fill.Gradient is null
            ? string.Empty
            : string.Join(
                ",",
                fill.Gradient.Stops.Select(stop => $"{stop.Position:G17}:{stop.Color}:{stop.Opacity:G17}"));
        return string.Join(
            ":",
            fill.Kind,
            fill.Color,
            fill.Opacity.ToString("G17"),
            fill.MediaId,
            fill.Fit,
            fill.Gradient?.Angle?.ToString("G17"),
            stops);
    }

    private static SceneFill? CompileUnderlineFill(ChurchPresenter.Models.Documents.TextGlyphFillModel? fill)
    {
        if (fill is null)
            return null;

        return new SceneFill
        {
            Kind = ObjectFillKindExtensions.Parse(fill.Kind),
            Color = string.IsNullOrWhiteSpace(fill.Color) ? "#FFFFFF" : fill.Color,
            Opacity = fill.Opacity,
            Gradient = fill.Gradient is null
                ? null
                : new SceneGradient
                {
                    Angle = fill.Gradient.Angle,
                    Stops = fill.Gradient.Stops
                        .Select(stop => new SceneGradientStop
                        {
                            Color = stop.Color,
                            Position = stop.Position,
                            Opacity = Math.Clamp(stop.Opacity, 0d, 1d),
                        })
                        .ToArray(),
                },
            MediaId = fill.MediaId,
            Fit = fill.Fit,
            Enabled = true,
        };
    }
}

/// <summary>
/// Host-neutral scene dependency categories.
/// </summary>
public enum SceneDependencyKind
{
    /// <summary>Media dependency.</summary>
    Media,

    /// <summary>Font dependency.</summary>
    Font,

    /// <summary>Runtime token dependency.</summary>
    Token,

    /// <summary>Live device dependency.</summary>
    Device,

    /// <summary>Presentation bundle dependency.</summary>
    Presentation,

    /// <summary>Theme dependency.</summary>
    Theme,
}

/// <summary>
/// Describes a host-neutral slide scene request.
/// </summary>
public sealed record SceneCompileRequest
{
    /// <summary>Presentation project that owns the slide.</summary>
    public PresentationProject? Project { get; init; }

    /// <summary>Slide to compile.</summary>
    public PresentationSlide? Slide { get; init; }

    /// <summary>Optional theme slide selected by presentation, slide, or Look variant.</summary>
    public ThemeTemplateSlide? ThemeSlide { get; init; }

    /// <summary>Optional arrangement instance key for repeated slide/group occurrences.</summary>
    public string? ArrangementInstanceKey { get; init; }

    /// <summary>Optional theme variant selected by an audience Look.</summary>
    public string? ThemeVariantId { get; init; }

    /// <summary>Destination screen class for outputVisibility evaluation.</summary>
    public string? DestinationScreenClass { get; init; }

    /// <summary>Destination screen id for outputVisibility evaluation.</summary>
    public string? DestinationScreenId { get; init; }

    /// <summary>Active Look id for outputVisibility evaluation.</summary>
    public string? LookId { get; init; }

    /// <summary>Current object build index; negative values mean all initially visible nodes are included.</summary>
    public int BuildIndex { get; init; } = -1;

    /// <summary>Optional set of visible layer ids supplied by current playback state.</summary>
    public IReadOnlySet<string>? VisibleLayerIds { get; init; }

    /// <summary>Host intent for the compiled scene.</summary>
    public RenderIntent Intent { get; init; } = RenderIntent.Preview;

    /// <summary>Runtime token values available to dynamic text nodes.</summary>
    public IReadOnlyDictionary<string, string> RuntimeTokens { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Known dependency stamps keyed by dependency id.</summary>
    public IReadOnlyDictionary<string, ContentResourceStamp> DependencyStamps { get; init; } =
        new Dictionary<string, ContentResourceStamp>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Result of compiling a host-neutral slide scene.
/// </summary>
public sealed record SceneCompileResult
{
    /// <summary>Compiled scene snapshot.</summary>
    public SlideScene Scene { get; init; } = SlideScene.Empty;

    /// <summary>Compile diagnostics.</summary>
    public SceneCompileDiagnostics Diagnostics { get; init; } = new();
}

/// <summary>
/// Immutable host-neutral slide scene snapshot.
/// </summary>
public sealed record SlideScene
{
    /// <summary>Empty scene instance.</summary>
    public static SlideScene Empty { get; } = new()
    {
        Id = "scene:empty",
        Version = "empty",
        RenderSize = PixelSize.FullHd,
        Background = SceneBackground.OpaqueBlack,
        Nodes = Array.Empty<SlideSceneNode>(),
    };

    /// <summary>Stable scene id for diffing and diagnostics.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Stable version key derived from content and compile inputs.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>Presentation id associated with this scene.</summary>
    public string? PresentationId { get; init; }

    /// <summary>Presentation source path associated with this scene.</summary>
    public string? PresentationPath { get; init; }

    /// <summary>Slide id associated with this scene.</summary>
    public string? SlideId { get; init; }

    /// <summary>Arrangement instance key for repeated slide instances.</summary>
    public string? ArrangementInstanceKey { get; init; }

    /// <summary>Render size in physical pixels.</summary>
    public PixelSize RenderSize { get; init; } = PixelSize.FullHd;

    /// <summary>Background descriptor for the scene surface.</summary>
    public SceneBackground Background { get; init; } = SceneBackground.OpaqueBlack;

    /// <summary>Ordered scene nodes in z-order.</summary>
    public IReadOnlyList<SlideSceneNode> Nodes { get; init; } = Array.Empty<SlideSceneNode>();

    /// <summary>Dependencies required by this scene.</summary>
    public IReadOnlyList<SceneDependency> Dependencies { get; init; } = Array.Empty<SceneDependency>();

    /// <summary>Compile diagnostics attached to the scene.</summary>
    public SceneCompileDiagnostics Diagnostics { get; init; } = new();
}

/// <summary>
/// Scene background descriptor.
/// </summary>
public sealed record SceneBackground
{
    /// <summary>Default opaque black background.</summary>
    public static SceneBackground OpaqueBlack { get; } = new() { Color = "#000000", AlphaMode = RenderAlphaMode.Opaque };

    /// <summary>No slide fill. Pixels behind the slide show through (AUTH-019).</summary>
    public static SceneBackground Transparent { get; } = new()
    {
        Color = "transparent",
        AlphaMode = RenderAlphaMode.StraightAlpha,
        Opacity = 0,
    };

    /// <summary>Background color, when available.</summary>
    public string? Color { get; init; }

    /// <summary>Background media asset id, when available.</summary>
    public string? MediaId { get; init; }

    /// <summary>Background media type, when available.</summary>
    public string? MediaType { get; init; }

    /// <summary>Fit/crop/stretch policy.</summary>
    public string? Fit { get; init; }

    /// <summary>Gradient angle in degrees, when the background is a gradient.</summary>
    public double? GradientAngle { get; init; }

    /// <summary>Gradient color stops in percentage positions, when the background is a gradient.</summary>
    public IReadOnlyList<SceneGradientStop> GradientStops { get; init; } = Array.Empty<SceneGradientStop>();

    /// <summary>Background opacity.</summary>
    public double Opacity { get; init; } = 1;

    /// <summary>Frame alpha mode implied by the background.</summary>
    public RenderAlphaMode AlphaMode { get; init; } = RenderAlphaMode.Opaque;
}

/// <summary>
/// Host-neutral gradient stop descriptor for scene backgrounds.
/// </summary>
public sealed record SceneGradientStop
{
    /// <summary>Stop color.</summary>
    public string Color { get; init; } = "#000000";

    /// <summary>Stop position from 0 to 100.</summary>
    public double Position { get; init; }

    /// <summary>Stop opacity from 0 to 1 (default 1).</summary>
    public double Opacity { get; init; } = 1;
}

/// <summary>Gradient descriptor for scene fills.</summary>
public sealed record SceneGradient
{
    public double? Angle { get; init; }
    public IReadOnlyList<SceneGradientStop> Stops { get; init; } = Array.Empty<SceneGradientStop>();
}

/// <summary>Object drop shadow.</summary>
public sealed record SceneShadow
{
    public bool Enabled { get; init; }
    public string Color { get; init; } = "#000000";
    public double Opacity { get; init; } = 0.5;
    public double Angle { get; init; }
    public double Offset { get; init; }
    public double Radius { get; init; }

    /// <summary>Shadow direction in degrees; alias of <see cref="Angle"/>.</summary>
    public double AngleDegrees => Angle;
}

/// <summary>Object effect kind in the inspector stack (REQ-OBJ-014).</summary>
public enum SceneEffectKind
{
    DropShadow,
    InnerShadow,
    LayerBlur,
    BackgroundBlur,
    Noise,
    Texture,
    Glass,
}

/// <summary>Uniform or top-to-bottom progressive blur.</summary>
public enum SceneBlurStyle
{
    Uniform,
    Progressive,
}

/// <summary>Noise color count.</summary>
public enum SceneNoiseStyle
{
    Mono,
    Duo,
    Multi,
}

/// <summary>One row in the object effect stack. Index 0 is the top of the stack.</summary>
public sealed record SceneLayerEffect
{
    public SceneEffectKind Kind { get; init; }

    public bool Enabled { get; init; } = true;

    public string Color { get; init; } = "#000000";

    public double Opacity { get; init; } = 0.25;

    public string SecondaryColor { get; init; } = "#FFFFFF";

    public double SecondaryOpacity { get; init; } = 0.25;

    public double OffsetX { get; init; }

    public double OffsetY { get; init; }

    public double Blur { get; init; }

    public double Spread { get; init; }

    public SceneBlurStyle BlurStyle { get; init; }

    public double StartBlur { get; init; }

    public double EndBlur { get; init; }

    public SceneNoiseStyle NoiseStyle { get; init; }

    public double SizeX { get; init; } = 0.5;

    public double SizeY { get; init; } = 0.5;

    public double Density { get; init; } = 1;

    public double Radius { get; init; }

    public bool ClipToShape { get; init; }

    public double LightAngle { get; init; } = -45;

    public double LightIntensity { get; init; } = 0.8;

    public double Refraction { get; init; }

    public double Depth { get; init; }

    public double Dispersion { get; init; }

    public double Frost { get; init; }

    public double Splay { get; init; }
}

/// <summary>Object feather.</summary>
public sealed record SceneFeather
{
    public bool Enabled { get; init; }
    public double Radius { get; init; }
    public string Style { get; init; } = "center";
}

/// <summary>Text glyph outline.</summary>
public sealed record SceneTextOutline
{
    public bool Enabled { get; init; }
    public string Color { get; init; } = "#000000";
    public double Width { get; init; }
}

/// <summary>Line-behind-text mask.</summary>
public sealed record SceneLineFillMask
{
    public bool Enabled { get; init; }
    public double OffsetX { get; init; }
    public double OffsetY { get; init; }
    public string Style { get; init; } = "fullWidth";
}

/// <summary>Glyph fill descriptor.</summary>
public sealed record SceneGlyphFill
{
    public GlyphFillKind Kind { get; init; } = GlyphFillKind.Solid;
    public string? Color { get; init; }
    public double Opacity { get; init; } = 1;
    public SceneGradient? Gradient { get; init; }
    public string? MediaId { get; init; }
    public string? Fit { get; init; }
}

/// <summary>Runtime dynamic text binding.</summary>
public sealed record DynamicTextBinding
{
    public string ProviderId { get; init; } = string.Empty;
    public string? Kind { get; init; }
    public string? Format { get; init; }
    public string? Fallback { get; init; }
}

/// <summary>
/// Visibility link stamp for runtime provider ticks (REQ-OBJ-027).
/// Ensures: evaluation at prepare and on provider ticks toggles runtime visibility only; it never changes frozen scene identity.
/// Gap: C211 (target adds <see cref="SceneVisibilityConditionKind"/> Condition; today only provider id and invert exist).
/// </summary>
public sealed record SceneVisibilityLink
{
    public string ProviderId { get; init; } = string.Empty;
    public bool Invert { get; init; }
}

/// <summary>Arrow control styles.</summary>
public sealed record SceneArrowControl
{
    public string? StartStyle { get; init; }
    public string? EndStyle { get; init; }
}

/// <summary>
/// Base host-neutral scene node.
/// </summary>
public abstract record SlideSceneNode
{
    /// <summary>Stable node id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Node display name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Node category.</summary>
    public abstract SlideSceneNodeKind Kind { get; }

    /// <summary>Source layer or theme reference.</summary>
    public string? SourceReference { get; init; }

    /// <summary>Zero-based z-order.</summary>
    public int ZOrder { get; init; }

    /// <summary>Node bounds and transforms.</summary>
    public SceneNodeTransform Transform { get; init; } = new();

    /// <summary>Whether the node is visible for the compiled build state.</summary>
    public bool IsVisible { get; init; } = true;

    /// <summary>Whether the node is locked in editor surfaces.</summary>
    public bool IsLocked { get; init; }

    /// <summary>Whether the object is hidden in editor surfaces only.</summary>
    public bool EditorHidden { get; init; }

    /// <summary>Compiler paint classification.</summary>
    public ScenePaintClass PaintClass { get; init; } = ScenePaintClass.StaticVector;

    /// <summary>Object fills in document/inspector order (index 0 is the top of the stack).</summary>
    public IReadOnlyList<SceneFill> Fills { get; init; } = Array.Empty<SceneFill>();

    /// <summary>Object strokes in document/inspector order (index 0 is the top of the stack).</summary>
    public IReadOnlyList<SceneStroke> Strokes { get; init; } = Array.Empty<SceneStroke>();

    /// <summary>Object drop shadows in document/inspector order (index 0 is the top shadow).</summary>
    public IReadOnlyList<SceneShadow> Shadows { get; init; } = Array.Empty<SceneShadow>();

    /// <summary>Object effects in inspector order (index 0 is the top of the stack).</summary>
    public IReadOnlyList<SceneLayerEffect> Effects { get; init; } = Array.Empty<SceneLayerEffect>();

    /// <summary>First enabled object drop shadow (isolation / legacy callers).</summary>
    public SceneShadow Shadow { get; init; } = new();

    /// <summary>Object feather.</summary>
    public SceneFeather Feather { get; init; } = new();

    /// <summary>Closed blend mode.</summary>
    public BlendModeKind Blend { get; init; } = BlendModeKind.Normal;

    /// <summary>
    /// Legacy blend mode string for backward compatibility.
    /// Gap: C201. REQ-OBJ-016 prohibits a stringly-typed blend mode on nodes; the target removes this property and readers use <see cref="Blend"/> only.
    /// </summary>
    public string? BlendMode { get; init; }

    /// <summary>Whether this node is a missing-resource placeholder.</summary>
    public bool IsPlaceholder { get; init; }

    /// <summary>Visibility link evaluated on provider ticks.</summary>
    public SceneVisibilityLink? VisibilityLink { get; init; }

    /// <summary>Node-level diagnostics.</summary>
    public IReadOnlyList<string> Diagnostics { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Node transform and bounds in scene coordinates.
/// </summary>
public sealed record SceneNodeTransform
{
    /// <summary>Left coordinate.</summary>
    public double X { get; init; }

    /// <summary>Top coordinate.</summary>
    public double Y { get; init; }

    /// <summary>Node width.</summary>
    public double Width { get; init; }

    /// <summary>Node height.</summary>
    public double Height { get; init; }

    /// <summary>Rotation in degrees.</summary>
    public double Rotation { get; init; }

    /// <summary>Opacity from 0 to 1.</summary>
    public double Opacity { get; init; } = 1;

    /// <summary>Whether the node is flipped horizontally.</summary>
    public bool FlipX { get; init; }

    /// <summary>Whether the node is flipped vertically.</summary>
    public bool FlipY { get; init; }

    /// <summary>Whether content is clipped to bounds.</summary>
    public bool ClipContent { get; init; }

    /// <summary>Optional uniform corner radius.</summary>
    public double? CornerRadius { get; init; }

    /// <summary>Top-left corner radius.</summary>
    public double? CornerRadiusTopLeft { get; init; }

    /// <summary>Top-right corner radius.</summary>
    public double? CornerRadiusTopRight { get; init; }

    /// <summary>Bottom-right corner radius.</summary>
    public double? CornerRadiusBottomRight { get; init; }

    /// <summary>Bottom-left corner radius.</summary>
    public double? CornerRadiusBottomLeft { get; init; }
}

/// <summary>
/// Host-neutral fill descriptor.
/// Gap: C224 (backgroundBlur / backgroundInvert fills carry no sample-source option; the host always samples below the Slide layer).
/// </summary>
public sealed record SceneFill
{
    /// <summary>Fill id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Fill kind.</summary>
    public ObjectFillKind Kind { get; init; } = ObjectFillKind.Solid;

    /// <summary>Whether the fill paints.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Fill color.</summary>
    public string Color { get; init; } = "#FFFFFF";

    /// <summary>Fill opacity.</summary>
    public double Opacity { get; init; } = 1;

    /// <summary>Gradient descriptor when kind is gradient.</summary>
    public SceneGradient? Gradient { get; init; }

    /// <summary>Media id for image/video fills.</summary>
    public string? MediaId { get; init; }

    /// <summary>Media fit policy.</summary>
    public string? Fit { get; init; }

    /// <summary>Web URL for web fills.</summary>
    public string? Url { get; init; }

    /// <summary>Live input source id.</summary>
    public string? SourceId { get; init; }

    /// <summary>Referenced object id for objectRef fills.</summary>
    public string? ObjectId { get; init; }
}

/// <summary>
/// Host-neutral stroke descriptor.
/// </summary>
public sealed record SceneStroke
{
    /// <summary>Stroke id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Whether the stroke paints.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Stroke color.</summary>
    public string Color { get; init; } = "#000000";

    /// <summary>Stroke opacity.</summary>
    public double Opacity { get; init; } = 1;

    /// <summary>Stroke width.</summary>
    public double Width { get; init; } = 1;

    /// <summary>Stroke dash style.</summary>
    public string? Style { get; init; }

    /// <summary>Stroke position (center, inside, outside).</summary>
    public string? Position { get; init; }

    /// <summary>Corner join (miter, round, bevel).</summary>
    public string? Join { get; init; }

    /// <summary>Miter angle in degrees when join is miter.</summary>
    public double MiterAngle { get; init; } = StrokePaintOptions.DefaultMiterAngleDegrees;

    /// <summary>Variable width profile along the path.</summary>
    public string? WidthProfile { get; init; }

    /// <summary>When true, sample the width profile from the end of the path.</summary>
    public bool WidthProfileReversed { get; init; }

    /// <summary>Custom dash pattern.</summary>
    public IReadOnlyList<double> DashPattern { get; init; } = Array.Empty<double>();

    /// <summary>Stroke paint kind (solid or gradient).</summary>
    public ObjectFillKind Kind { get; init; } = ObjectFillKind.Solid;

    /// <summary>Gradient descriptor when kind is gradient.</summary>
    public SceneGradient? Gradient { get; init; }
}

/// <summary>
/// Text scene node.
/// </summary>
public sealed record TextSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.Text;

    /// <summary>Resolved text content.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Font family.</summary>
    public string FontFamily { get; init; } = "Segoe UI";

    /// <summary>Font size.</summary>
    public double FontSize { get; init; } = 72;

    /// <summary>Font weight.</summary>
    public int FontWeight { get; init; } = 700;

    /// <summary>Variable-font axis values, <c>tag=value</c> pairs in tag order.</summary>
    public string FontAxes { get; init; } = "";

    /// <summary>Whether the text is italic.</summary>
    public bool IsItalic { get; init; }

    /// <summary>Horizontal alignment.</summary>
    public string Alignment { get; init; } = "center";

    /// <summary>Vertical alignment.</summary>
    public string VerticalAlignment { get; init; } = "middle";

    /// <summary>Optional line-height multiplier.</summary>
    public double? LineHeight { get; init; }

    /// <summary>Letter spacing.</summary>
    public double LetterSpacing { get; init; }

    /// <summary>Text color.</summary>
    public string Color { get; init; } = "#FFFFFF";

    /// <summary>Text padding.</summary>
    public double Padding { get; init; }

    /// <summary>Token keys resolved inside this text.</summary>
    public IReadOnlyList<string> TokenKeys { get; init; } = Array.Empty<string>();

    /// <summary>Text scale behavior.</summary>
    public TextScaleBehavior ScaleBehavior { get; init; } = TextScaleBehavior.None;

    /// <summary>Capitalization mode.</summary>
    public string Capitalization { get; init; } = "none";

    /// <summary>Decoration, lists, wrap, truncation, and OpenType flags.</summary>
    public SceneTextTypeSettings Type { get; init; } = new();

    /// <summary>Glyph fill descriptor.</summary>
    public SceneGlyphFill? GlyphFill { get; init; }

    /// <summary>Glyph outline.</summary>
    public SceneTextOutline Outline { get; init; } = new();

    /// <summary>Text drop shadow.</summary>
    public SceneShadow TextShadow { get; init; } = new();

    /// <summary>Line-behind-text mask.</summary>
    public SceneLineFillMask? LineFillMask { get; init; }
}

/// <summary>
/// Runtime data-linked text scene node.
/// </summary>
public sealed record DynamicTextSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.DynamicText;

    /// <summary>Runtime binding.</summary>
    public DynamicTextBinding Binding { get; init; } = new();

    /// <summary>Font family.</summary>
    public string FontFamily { get; init; } = "Segoe UI";

    /// <summary>Font size.</summary>
    public double FontSize { get; init; } = 72;

    /// <summary>Font weight.</summary>
    public int FontWeight { get; init; } = 700;

    /// <summary>Variable-font axis values, <c>tag=value</c> pairs in tag order.</summary>
    public string FontAxes { get; init; } = "";

    /// <summary>Whether the text is italic.</summary>
    public bool IsItalic { get; init; }

    /// <summary>Horizontal alignment.</summary>
    public string Alignment { get; init; } = "center";

    /// <summary>Vertical alignment.</summary>
    public string VerticalAlignment { get; init; } = "middle";

    /// <summary>Optional line-height multiplier.</summary>
    public double? LineHeight { get; init; }

    /// <summary>Letter spacing.</summary>
    public double LetterSpacing { get; init; }

    /// <summary>Text color.</summary>
    public string Color { get; init; } = "#FFFFFF";

    /// <summary>Text padding.</summary>
    public double Padding { get; init; }

    /// <summary>Text scale behavior.</summary>
    public TextScaleBehavior ScaleBehavior { get; init; } = TextScaleBehavior.None;

    /// <summary>Capitalization mode.</summary>
    public string Capitalization { get; init; } = "none";

    /// <summary>Decoration, lists, wrap, truncation, and OpenType flags.</summary>
    public SceneTextTypeSettings Type { get; init; } = new();

    /// <summary>Glyph fill descriptor.</summary>
    public SceneGlyphFill? GlyphFill { get; init; }

    /// <summary>Glyph outline.</summary>
    public SceneTextOutline Outline { get; init; } = new();

    /// <summary>Text drop shadow.</summary>
    public SceneShadow TextShadow { get; init; } = new();

    /// <summary>Line-behind-text mask.</summary>
    public SceneLineFillMask? LineFillMask { get; init; }
}

/// <summary>
/// Shape scene node.
/// </summary>
public sealed record ShapeSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.Shape;

    /// <summary>Shape type.</summary>
    public string ShapeType { get; init; } = "rectangle";

    /// <summary>Rounded-rectangle roundness.</summary>
    public double? Roundness { get; init; }

    /// <summary>Star point count.</summary>
    public int? PointCount { get; init; }

    /// <summary>Star inner radius ratio.</summary>
    public double? InnerRadius { get; init; }

    /// <summary>Polygon side count.</summary>
    public int? SideCount { get; init; }

    /// <summary>Arrow control styles.</summary>
    public SceneArrowControl? ArrowControl { get; init; }
}

/// <summary>
/// Media scene node.
/// </summary>
public sealed record MediaSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.Media;

    /// <summary>Media asset id.</summary>
    public string MediaId { get; init; } = string.Empty;

    /// <summary>Media type.</summary>
    public string MediaType { get; init; } = "image";

    /// <summary>Fit/crop/stretch policy.</summary>
    public string Fit { get; init; } = "contain";

    /// <summary>Whether playback loops.</summary>
    public bool Loop { get; init; }

    /// <summary>Whether playback is muted.</summary>
    public bool Muted { get; init; }

    /// <summary>Whether playback starts automatically.</summary>
    public bool Autoplay { get; init; }
}

/// <summary>
/// Still image raster scene node.
/// </summary>
public sealed record RasterImageSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.RasterImage;

    /// <summary>Media asset id.</summary>
    public string MediaId { get; init; } = string.Empty;

    /// <summary>Fit/crop/stretch policy.</summary>
    public string Fit { get; init; } = "contain";
}

/// <summary>
/// Live video scene node.
/// </summary>
public sealed record LiveVideoSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.LiveVideo;

    /// <summary>Live video source id.</summary>
    public string SourceId { get; init; } = string.Empty;

    /// <summary>Fit/crop/stretch policy.</summary>
    public string Fit { get; init; } = "cover";
}

/// <summary>
/// Web scene node.
/// </summary>
public sealed record WebSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.Web;

    /// <summary>Web URL.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>Fit/crop/stretch policy.</summary>
    public string Fit { get; init; } = "contain";

    /// <summary>Zoom factor.</summary>
    public double Zoom { get; init; } = 1;

    /// <summary>Whether the node is interactive in output mode.</summary>
    public bool Interactive { get; init; }

    /// <summary>Optional refresh interval in seconds.</summary>
    public int? RefreshInterval { get; init; }
}

/// <summary>
/// Vector scene node.
/// </summary>
public sealed record VectorSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.Vector;

    /// <summary>Path data.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>Optional view box.</summary>
    public string? ViewBox { get; init; }

    /// <summary>Optional fill rule.</summary>
    public string? FillRule { get; init; }
}

/// <summary>
/// Group scene node.
/// </summary>
public sealed record GroupSceneNode : SlideSceneNode
{
    /// <inheritdoc />
    public override SlideSceneNodeKind Kind => SlideSceneNodeKind.Group;

    /// <summary>Child nodes.</summary>
    public IReadOnlyList<SlideSceneNode> Children { get; init; } = Array.Empty<SlideSceneNode>();
}

/// <summary>
/// Scene dependency descriptor.
/// </summary>
public sealed record SceneDependency
{
    /// <summary>Dependency kind.</summary>
    public SceneDependencyKind Kind { get; init; }

    /// <summary>Dependency id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Source node id, when applicable.</summary>
    public string? NodeId { get; init; }

    /// <summary>Whether the dependency was resolved by compile-time services.</summary>
    public bool IsResolved { get; init; } = true;

    /// <summary>Diagnostic message for missing or unhealthy dependencies.</summary>
    public string? Message { get; init; }

    /// <summary>Resource stamp captured for the dependency at compile time.</summary>
    public ContentResourceStamp? Stamp { get; init; }

    /// <summary>Classified dependency failure, when known.</summary>
    public ContentAccessFailureKind? FailureKind { get; init; }
}

/// <summary>
/// Compile diagnostics and metrics for a scene.
/// </summary>
public sealed record SceneCompileDiagnostics
{
    /// <summary>Compile duration.</summary>
    public TimeSpan CompileDuration { get; init; }

    /// <summary>Total node count.</summary>
    public int NodeCount { get; init; }

    /// <summary>Total visible node count.</summary>
    public int VisibleNodeCount { get; init; }

    /// <summary>Total dependency count.</summary>
    public int DependencyCount { get; init; }

    /// <summary>Warnings surfaced during compilation.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    /// <summary>Errors surfaced during compilation.</summary>
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    /// <summary>Performance metrics emitted by the compiler.</summary>
    public ScenePerformanceMetrics Performance { get; init; } = new();
}

/// <summary>
/// Performance metrics emitted by scene compilers and host adapters.
/// </summary>
public sealed record ScenePerformanceMetrics
{
    /// <summary>Elapsed compile time.</summary>
    public TimeSpan CompileTime { get; init; }

    /// <summary>Elapsed host apply time.</summary>
    public TimeSpan HostApplyTime { get; init; }

    /// <summary>Elapsed frame resolution time.</summary>
    public TimeSpan FrameResolveTime { get; init; }

    /// <summary>Approximate allocated bytes for the measured operation.</summary>
    public long AllocatedBytes { get; init; }

    /// <summary>Scene node count.</summary>
    public int NodeCount { get; init; }

    /// <summary>Rendered visible node count.</summary>
    public int VisibleNodeCount { get; init; }

    /// <summary>Media node count.</summary>
    public int MediaNodeCount { get; init; }
}

/// <summary>
/// Base payload detail record for layer-specific render payloads.
/// </summary>
public abstract record RenderPayloadDetail;

/// <summary>
/// Presentation or announcement scene payload detail.
/// </summary>
public sealed record PresentationRenderPayload : RenderPayloadDetail
{
    /// <summary>Source presentation id.</summary>
    public string? PresentationId { get; init; }

    /// <summary>Source presentation path.</summary>
    public string? PresentationPath { get; init; }

    /// <summary>Source slide id.</summary>
    public string? SlideId { get; init; }

    /// <summary>Arrangement instance key.</summary>
    public string? ArrangementInstanceKey { get; init; }

    /// <summary>Compiled scene snapshot.</summary>
    public SlideScene Scene { get; init; } = SlideScene.Empty;

    /// <summary>Precompiled screen-specific scenes keyed by Look-selected theme variant id.</summary>
    public IReadOnlyDictionary<string, SlideScene> VariantScenes { get; init; } =
        new Dictionary<string, SlideScene>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Applied theme id.</summary>
    public string? ThemeId { get; init; }

    /// <summary>Applied theme variant id.</summary>
    public string? ThemeVariantId { get; init; }

    /// <summary>Active object build index.</summary>
    public int BuildIndex { get; init; } = -1;

    /// <summary>Ordered build-step layer ids captured at prepare time.</summary>
    public IReadOnlyList<string> BuildStepLayerIds { get; init; } = Array.Empty<string>();

    /// <summary>Direction for each <see cref="BuildStepLayerIds"/> entry (<c>in</c>, <c>out</c>, or <c>emphasis</c>).</summary>
    public IReadOnlyList<string> BuildStepDirections { get; init; } = Array.Empty<string>();

    /// <summary>Initially visible layer ids captured at prepare time.</summary>
    public IReadOnlySet<string>? InitiallyVisibleLayerIds { get; init; }

    /// <summary>Current visible layer ids for build and visibility-link state.</summary>
    public IReadOnlySet<string>? VisibleLayerIds { get; init; }

    /// <summary>Visibility bindings evaluated on provider ticks.</summary>
    public IReadOnlyList<FrozenVisibilityBinding> VisibilityBindings { get; init; } = Array.Empty<FrozenVisibilityBinding>();

    /// <summary>Whether the frozen scene contains dynamic glyph nodes.</summary>
    public bool HasDynamicGlyphs { get; init; }

    /// <summary>Whether the frozen scene contains visibility-link bindings.</summary>
    public bool HasVisibilityLinks { get; init; }

    /// <summary>
    /// Provider display tokens captured on timer/clock ticks. Host applies these via glyph surfaces
    /// without rebuilding static batches or rebinding in-slide players (REQ-OBJ-054).
    /// </summary>
    public IReadOnlyDictionary<string, string> GlyphTokens { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Media layer payload detail.
/// </summary>
public sealed record MediaRenderPayload : RenderPayloadDetail
{
    /// <summary>Media layer state represented by this payload.</summary>
    public OutputLayerMedia Media { get; init; } = new();

    /// <summary>Target media slot.</summary>
    public string Target { get; init; } = "mediaUnderlay";
}

/// <summary>
/// Overlay layer payload detail.
/// </summary>
public sealed record OverlayRenderPayload : RenderPayloadDetail
{
    /// <summary>Overlay id.</summary>
    public string OverlayId { get; init; } = string.Empty;

    /// <summary>Overlay kind.</summary>
    public string OverlayKind { get; init; } = string.Empty;

    /// <summary>Optional scene snapshot for scene-based overlays.</summary>
    public SlideScene? Scene { get; init; }
}

/// <summary>
/// Mask layer payload detail. The mask is either vector geometry compiled to a
/// <see cref="Scene"/> or an alpha image referenced by <see cref="SourcePath"/>; the host
/// composites it as a <c>CompositionMaskBrush</c> constraining the layers below it.
/// </summary>
public sealed record MaskRenderPayload : RenderPayloadDetail
{
    /// <summary>Mask asset id.</summary>
    public string MaskId { get; init; } = string.Empty;

    /// <summary>Mask source kind: "vector" or "image".</summary>
    public string MaskKind { get; init; } = "vector";

    /// <summary>Resolved alpha image source path, when <see cref="MaskKind"/> is "image".</summary>
    public string? SourcePath { get; init; }

    /// <summary>Compiled vector mask scene, when <see cref="MaskKind"/> is "vector".</summary>
    public SlideScene? Scene { get; init; }

    /// <summary>Whether the mask alpha is inverted (hide inside the shape instead of outside).</summary>
    public bool Invert { get; init; }
}

/// <summary>
/// Live video payload detail.
/// </summary>
public sealed record LiveVideoRenderPayload : RenderPayloadDetail
{
    /// <summary>Live video source id.</summary>
    public string SourceId { get; init; } = string.Empty;

    /// <summary>Fit/crop/stretch policy.</summary>
    public string Fit { get; init; } = "cover";

    /// <summary>Whether the source includes audio.</summary>
    public bool HasAudio { get; init; }
}

/// <summary>
/// Frozen visibility binding captured at prepare time for runtime provider ticks (REQ-OBJ-027).
/// </summary>
public sealed record FrozenVisibilityBinding
{
    /// <summary>Layer id controlled by the provider.</summary>
    public string LayerId { get; init; } = string.Empty;

    /// <summary>Provider id such as a generated timer id.</summary>
    public string ProviderId { get; init; } = string.Empty;

    /// <summary>Whether visibility is inverted relative to the provider signal.</summary>
    public bool Invert { get; init; }
}
