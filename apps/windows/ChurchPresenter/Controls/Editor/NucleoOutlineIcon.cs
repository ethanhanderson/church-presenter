using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

using ChurchPresenter.Services.Icons;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Attached Nucleo kind for <see cref="MenuFlyoutItem"/> templates that host
/// <see cref="NucleoOutlineIcon"/> directly instead of <see cref="MenuFlyoutItem.Icon"/>.
/// The default Icon Viewbox does not show bitmap masks.
/// </summary>
public static class NucleoMenuFlyout
{
    public static readonly DependencyProperty IconKindProperty =
        DependencyProperty.RegisterAttached(
            "IconKind",
            typeof(string),
            typeof(NucleoMenuFlyout),
            new PropertyMetadata(nameof(NucleoUiOutlineKind.AlignLeft)));

    public static string GetIconKind(DependencyObject obj) =>
        obj.GetValue(IconKindProperty) as string ?? nameof(NucleoUiOutlineKind.AlignLeft);

    public static void SetIconKind(DependencyObject obj, string value) =>
        obj.SetValue(IconKindProperty, value);
}

/// <summary>
/// Nucleo UI outline 18px icon as a native <see cref="IconElement"/>. Vanilla SVGs
/// stay the source of truth. Geometry is parsed once, then drawn with Win2D into
/// a white-on-transparent PNG mask. <see cref="BitmapIcon"/> with
/// <see cref="BitmapIcon.ShowAsMonochrome"/> paints that mask using
/// <see cref="IconElement.Foreground"/>, including
/// <c>MenuFlyoutItemForegroundDisabled</c> / <c>TextFillColorDisabledBrush</c>
/// when the host menu item or button is disabled.
/// </summary>
public sealed class NucleoOutlineIcon : BitmapIcon
{
    private const float DipSize = 16f;

    public static readonly DependencyProperty KindProperty =
        DependencyProperty.Register(
            nameof(Kind),
            typeof(string),
            typeof(NucleoOutlineIcon),
            new PropertyMetadata(nameof(NucleoUiOutlineKind.AlignLeft), OnVisualChanged));

    public static readonly DependencyProperty StrokeWidthProperty =
        DependencyProperty.Register(
            nameof(StrokeWidth),
            typeof(double),
            typeof(NucleoOutlineIcon),
            new PropertyMetadata(1.0, OnVisualChanged));

    public static readonly DependencyProperty PreserveStyleForegroundProperty =
        DependencyProperty.Register(
            nameof(PreserveStyleForeground),
            typeof(bool),
            typeof(NucleoOutlineIcon),
            new PropertyMetadata(false, OnVisualChanged));

    private static readonly Dictionary<NucleoUiOutlineKind, string> FileNames = new()
    {
        [NucleoUiOutlineKind.AlignLeft] = "align-left.svg",
        [NucleoUiOutlineKind.AlignHorizontal] = "align-horizontal.svg",
        [NucleoUiOutlineKind.AlignRight] = "align-right.svg",
        [NucleoUiOutlineKind.AlignTop] = "align-top.svg",
        [NucleoUiOutlineKind.AlignVertical] = "align-vertical.svg",
        [NucleoUiOutlineKind.AlignBottom] = "align-bottom.svg",
        [NucleoUiOutlineKind.TextAlignLeft] = "text-align-left.svg",
        [NucleoUiOutlineKind.TextAlignCenter] = "text-align-center.svg",
        [NucleoUiOutlineKind.TextAlignRight] = "text-align-right.svg",
        [NucleoUiOutlineKind.TextAlignJustify] = "text-align-justify.svg",
        [NucleoUiOutlineKind.ArrowUpToLine] = "arrow-up-to-line.svg",
        [NucleoUiOutlineKind.ArrowsToLineY] = "arrows-to-line-y.svg",
        [NucleoUiOutlineKind.ArrowDownToLine] = "arrow-down-to-line.svg",
        [NucleoUiOutlineKind.TextStrikethrough] = "text-strikethrough.svg",
        [NucleoUiOutlineKind.TextUnderline] = "text-underline.svg",
        [NucleoUiOutlineKind.TextUnderlineSolid] = "text-underline-solid.svg",
        [NucleoUiOutlineKind.TextUnderlineDotted] = "text-underline-dotted.svg",
        [NucleoUiOutlineKind.TextUnderlineWavy] = "text-underline-wavy.svg",
        [NucleoUiOutlineKind.TextSkipInk] = "text-skip-ink.svg",
        [NucleoUiOutlineKind.TextSkipInkOff] = "text-skip-ink-off.svg",
        [NucleoUiOutlineKind.BulletList] = "bullet-list.svg",
        [NucleoUiOutlineKind.LineHeight] = "line-height.svg",
        [NucleoUiOutlineKind.LetterSpacing] = "letter-spacing.svg",
        [NucleoUiOutlineKind.AlignTidyUp] = "align-tidy-up.svg",
        [NucleoUiOutlineKind.Align2DistributeVertical] = "align-2-distribute-vertical.svg",
        [NucleoUiOutlineKind.Align2DistributeHorizontal] = "align-2-distribute-horizontal.svg",
        [NucleoUiOutlineKind.Angle] = "angle.svg",
        [NucleoUiOutlineKind.RotateObjClockwise] = "rotate-obj-clockwise.svg",
        [NucleoUiOutlineKind.ArrowsOppositeDirectionX] = "arrows-opposite-direction-x.svg",
        [NucleoUiOutlineKind.FlipHorizontal] = "flip-horizontal.svg",
        [NucleoUiOutlineKind.FlipVertical] = "flip-vertical.svg",
        [NucleoUiOutlineKind.AspectRatioSquare] = "aspect-ratio-square.svg",
        [NucleoUiOutlineKind.SquareDotted] = "square-dotted.svg",
        [NucleoUiOutlineKind.CornerRadius] = "corner-radius.svg",
        [NucleoUiOutlineKind.CornerRadiusTopLeft] = "corner-radius-top-left.svg",
        [NucleoUiOutlineKind.CornerRadiusTopRight] = "corner-radius-top-right.svg",
        [NucleoUiOutlineKind.CornerRadiusBottomRight] = "corner-radius-bottom-right.svg",
        [NucleoUiOutlineKind.CornerRadiusBottomLeft] = "corner-radius.svg",
        [NucleoUiOutlineKind.CornerRadiusIndividual] = "corner-radius-individual.svg",
        [NucleoUiOutlineKind.Expand] = "expand.svg",
        [NucleoUiOutlineKind.Eye] = "eye.svg",
        [NucleoUiOutlineKind.EyeSlash] = "eye-slash.svg",
        [NucleoUiOutlineKind.Droplet] = "droplet.svg",
        [NucleoUiOutlineKind.CirclesFour] = "circles-four.svg",
        [NucleoUiOutlineKind.BorderWidth] = "border-width.svg",
        [NucleoUiOutlineKind.Border] = "border.svg",
        [NucleoUiOutlineKind.Sliders] = "sliders.svg",
        [NucleoUiOutlineKind.Fill] = "fill.svg",
        [NucleoUiOutlineKind.Gradient] = "gradient.svg",
        [NucleoUiOutlineKind.Material2] = "material-2.svg",
        [NucleoUiOutlineKind.Bullseye] = "bullseye.svg",
        [NucleoUiOutlineKind.ChartPie] = "chart-pie.svg",
        [NucleoUiOutlineKind.Image] = "image.svg",
        [NucleoUiOutlineKind.AnimationObj] = "animation-obj.svg",
        [NucleoUiOutlineKind.Star] = "star.svg",
        [NucleoUiOutlineKind.OrderedList] = "ordered-list.svg",
    };

    private static readonly ConcurrentDictionary<string, NucleoUiSvgDocument> Documents = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Uri> MaskUris = new(StringComparer.OrdinalIgnoreCase);

    private Control? _enabledHost;
    private ToggleButton? _toggleHost;
    private long _toggleCheckedCallbackToken;
    private XamlRoot? _xamlRoot;
    private bool _applyingForeground;

    public NucleoOutlineIcon()
    {
        ShowAsMonochrome = true;
        Width = DipSize;
        Height = DipSize;
        MinWidth = DipSize;
        MinHeight = DipSize;
        IsTabStop = false;
        UseLayoutRounding = true;
        Loaded += OnLoaded;
        ActualThemeChanged += (_, _) => Refresh();
        Unloaded += OnUnloaded;
    }

    public string Kind
    {
        get => GetValue(KindProperty) as string ?? nameof(NucleoUiOutlineKind.AlignLeft);
        set => SetValue(KindProperty, value);
    }

    /// <summary>Nucleo UI outline stroke width. Maps to <c>--nucleo-stroke-width</c> (1 instead of the 1.5 package fallback).</summary>
    public double StrokeWidth
    {
        get => (double)GetValue(StrokeWidthProperty);
        set => SetValue(StrokeWidthProperty, value);
    }

    /// <summary>Keep <see cref="IconElement.Foreground"/> from the applied style instead of forcing primary text.</summary>
    public bool PreserveStyleForeground
    {
        get => (bool)GetValue(PreserveStyleForegroundProperty);
        set => SetValue(PreserveStyleForegroundProperty, value);
    }

    public void Refresh()
    {
        AttachXamlRoot();
        AttachEnabledHost();
        ApplyMask();
        ApplyForeground();
    }

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is NucleoOutlineIcon icon)
            icon.Refresh();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Refresh();
        DispatcherQueue.TryEnqueue(Refresh);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachXamlRoot();
        DetachEnabledHost();
    }

    private void ApplyMask()
    {
        try
        {
            NucleoUiOutlineKind kind = NucleoUiOutlineKind.AlignLeft;
            if (!string.IsNullOrEmpty(Kind))
                Enum.TryParse(Kind, ignoreCase: true, out kind);

            if (!FileNames.TryGetValue(kind, out string? fileName))
                throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "Unknown Nucleo icon kind.");

            string svg = ReadSvg(fileName);
            NucleoUiSvgDocument document = Documents.GetOrAdd(fileName, _ => NucleoUiSvgParser.Parse(svg));
            float dpi = ResolveDpi();
            string stamp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(svg)))[..8];
            string cacheFileName = $"{kind}-sw{StrokeWidth:0.##}-dpi{dpi:0.#}-{stamp}.png";
            UriSource = MaskUris.GetOrAdd(
                cacheFileName,
                static (name, state) => NucleoUiCompositionIconEngine.EnsureMaskPng(
                    state.document,
                    state.strokeWidth,
                    DipSize,
                    state.dpi,
                    name),
                (document, strokeWidth: (float)StrokeWidth, dpi));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load Nucleo icon '{Kind}': {ex}");
        }
    }

    private void ApplyForeground()
    {
        if (PreserveStyleForeground && IsHostEnabled())
            return;

        _applyingForeground = true;
        try
        {
            Foreground = new SolidColorBrush(ResolveEffectiveColor());
        }
        finally
        {
            _applyingForeground = false;
        }
    }

    private bool IsHostEnabled() =>
        _enabledHost is not { IsEnabled: false } && FindAncestorControl() is not { IsEnabled: false };

    private float ResolveDpi()
    {
        double scale = XamlRoot?.RasterizationScale ?? 1.0;
        if (scale <= 0)
            scale = 1.0;
        return (float)(96.0 * scale);
    }

    private void AttachXamlRoot()
    {
        if (ReferenceEquals(_xamlRoot, XamlRoot))
            return;

        DetachXamlRoot();
        _xamlRoot = XamlRoot;
        if (_xamlRoot is not null)
            _xamlRoot.Changed += OnXamlRootChanged;
    }

    private void DetachXamlRoot()
    {
        if (_xamlRoot is null)
            return;

        _xamlRoot.Changed -= OnXamlRootChanged;
        _xamlRoot = null;
    }

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => Refresh();

    private void AttachEnabledHost()
    {
        Control? host = FindAncestorControl();
        if (ReferenceEquals(_enabledHost, host))
            return;

        DetachEnabledHost();
        if (host is null)
            return;

        _enabledHost = host;
        host.IsEnabledChanged += OnHostIsEnabledChanged;

        if (host is ToggleButton toggle)
        {
            _toggleHost = toggle;
            _toggleCheckedCallbackToken = toggle.RegisterPropertyChangedCallback(
                ToggleButton.IsCheckedProperty,
                OnToggleHostPropertyChanged);
        }
    }

    private void DetachEnabledHost()
    {
        if (_toggleHost is not null && _toggleCheckedCallbackToken != 0)
        {
            _toggleHost.UnregisterPropertyChangedCallback(
                ToggleButton.IsCheckedProperty,
                _toggleCheckedCallbackToken);
            _toggleCheckedCallbackToken = 0;
            _toggleHost = null;
        }

        if (_enabledHost is null)
            return;

        _enabledHost.IsEnabledChanged -= OnHostIsEnabledChanged;
        _enabledHost = null;
    }

    private void OnToggleHostPropertyChanged(DependencyObject sender, DependencyProperty dp)
    {
        if (PreserveStyleForeground)
            return;

        ApplyForeground();
    }

    private void OnHostIsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (PreserveStyleForeground && IsHostEnabled())
            ClearValue(ForegroundProperty);

        ApplyForeground();
    }

    private Control? FindAncestorControl()
    {
        DependencyObject? current = VisualTreeHelper.GetParent(this);
        while (current is not null)
        {
            if (current is Control control)
                return control;

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private Color ResolveEffectiveColor()
    {
        if (_enabledHost is { IsEnabled: false } || FindAncestorControl() is { IsEnabled: false })
        {
            if (TryThemeColor("MenuFlyoutItemForegroundDisabled", out Color menuDisabled))
                return menuDisabled;
            if (TryThemeColor("TextFillColorDisabledBrush", out Color textDisabled))
                return textDisabled;
        }

        if (_enabledHost is ToggleButton { IsChecked: true } && !PreserveStyleForeground)
        {
            if (TryThemeColor("TextOnAccentFillColorPrimaryBrush", out Color onAccent))
                return onAccent;
            if (TryThemeColor("ToggleButtonForegroundChecked", out Color checkedForeground))
                return checkedForeground;
        }

        if (_enabledHost is Control { Foreground: SolidColorBrush hostForeground }
            && hostForeground.Color.A > 0
            && !PreserveStyleForeground)
        {
            return hostForeground.Color;
        }

        if (!_applyingForeground && Foreground is SolidColorBrush local && local.Color.A > 0)
            return local.Color;

        if (TryThemeColor("TextFillColorPrimaryBrush", out Color primary))
            return primary;

        return Color.FromArgb(255, 255, 255, 255);
    }

    private static bool TryThemeColor(string key, out Color color)
    {
        if (Application.Current.Resources.TryGetValue(key, out object? resource))
        {
            switch (resource)
            {
                case SolidColorBrush brush:
                    color = brush.Color;
                    return true;
                case Color themeColor:
                    color = themeColor;
                    return true;
            }
        }

        color = default;
        return false;
    }

    private static string ReadSvg(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Icons", "Nucleo", fileName);
        if (File.Exists(path))
            return File.ReadAllText(path);

        try
        {
            path = Path.Combine(
                Windows.ApplicationModel.Package.Current.InstalledLocation.Path,
                "Assets",
                "Icons",
                "Nucleo",
                fileName);
            if (File.Exists(path))
                return File.ReadAllText(path);
        }
        catch (InvalidOperationException)
        {
            // Not running as a packaged app.
        }

        throw new FileNotFoundException($"Nucleo SVG '{fileName}' was not found in the app package.");
    }
}
