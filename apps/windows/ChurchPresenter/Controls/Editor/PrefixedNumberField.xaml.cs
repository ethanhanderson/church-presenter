using System.ComponentModel;
using System.Globalization;
using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class PrefixedNumberField : UserControl
{
    public static readonly DependencyProperty PrefixProperty =
        DependencyProperty.Register(nameof(Prefix), typeof(string), typeof(PrefixedNumberField), new PropertyMetadata(string.Empty, OnPrefixChanged));

    public static readonly DependencyProperty PrefixIconProperty =
        DependencyProperty.Register(nameof(PrefixIcon), typeof(string), typeof(PrefixedNumberField), new PropertyMetadata(string.Empty, OnPrefixChanged));

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(PrefixedNumberField), new PropertyMetadata(0d, OnValueChanged));

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(PrefixedNumberField), new PropertyMetadata(double.NaN, OnBoundsChanged));

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(PrefixedNumberField), new PropertyMetadata(double.NaN, OnBoundsChanged));

    public static readonly DependencyProperty SmallChangeProperty =
        DependencyProperty.Register(nameof(SmallChange), typeof(double), typeof(PrefixedNumberField), new PropertyMetadata(1d));

    public static readonly DependencyProperty SuffixProperty =
        DependencyProperty.Register(nameof(Suffix), typeof(string), typeof(PrefixedNumberField), new PropertyMetadata(string.Empty, OnSuffixChanged));

    public static readonly DependencyProperty SuffixScrubHandleProperty =
        DependencyProperty.Register(nameof(SuffixScrubHandle), typeof(bool), typeof(PrefixedNumberField), new PropertyMetadata(false, OnSuffixChanged));

    public static readonly DependencyProperty FieldAutomationIdProperty =
        DependencyProperty.Register(nameof(FieldAutomationId), typeof(string), typeof(PrefixedNumberField), new PropertyMetadata(string.Empty, OnAutomationIdChanged));

    public static readonly DependencyProperty LiveGeometryPreviewProperty =
        DependencyProperty.Register(nameof(LiveGeometryPreview), typeof(bool), typeof(PrefixedNumberField), new PropertyMetadata(true));

    public static readonly DependencyProperty LiveTypingPreviewProperty =
        DependencyProperty.Register(nameof(LiveTypingPreview), typeof(bool), typeof(PrefixedNumberField), new PropertyMetadata(false));

    public static readonly DependencyProperty GeometryComponentProperty =
        DependencyProperty.Register(nameof(GeometryComponent), typeof(InspectorGeometryComponent), typeof(PrefixedNumberField), new PropertyMetadata(InspectorGeometryComponent.None, OnDecimalFormattingChanged));

    public static readonly DependencyProperty DecimalPlacesProperty =
        DependencyProperty.Register(nameof(DecimalPlaces), typeof(int), typeof(PrefixedNumberField), new PropertyMetadata(-1, OnDecimalFormattingChanged));

    public static readonly DependencyProperty PreviewEntryIndexProperty =
        DependencyProperty.Register(nameof(PreviewEntryIndex), typeof(int), typeof(PrefixedNumberField), new PropertyMetadata(-1));

    private EditorWorkspaceViewModel? _workspace;
    private bool _syncingBox;
    private bool _suffixScrubAttached;
    private bool _liveTypingHooked;
    private bool _ownsTypingSession;
    private bool _applyingTyping;
    private TextBox? _liveTypingInput;

    public PrefixedNumberField()
    {
        InitializeComponent();
        ValueBox.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(ValueBox_PreviewKeyDown), true);
        InspectorNumberBoxChrome.Apply(ValueBox, EffectiveDecimalPlaces);
        ApplySuffixPresentation();
        InspectorNumberScrubber.Attach(
            PrefixHitTarget,
            ValueBox,
            () => LiveGeometryPreview,
            ApplyLiveGeometryScrub,
            GetPaintPreviewArm);
        AttachSuffixScrubberIfNeeded();
        ApplyPrefixPresentation();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            ResolveWorkspace();
            ApplyBounds();
            ApplyPrefixPresentation();
            ApplySuffixPresentation();
            ApplyDecimalFormatter();
            SyncDisplayFromValue();
            HookLiveTyping();
        };
        Unloaded += (_, _) =>
        {
            DetachLiveTyping();
            DetachWorkspace();
        };
    }

    public string Prefix
    {
        get => (string)GetValue(PrefixProperty);
        set => SetValue(PrefixProperty, value);
    }

    public string PrefixIcon
    {
        get => (string)GetValue(PrefixIconProperty);
        set => SetValue(PrefixIconProperty, value);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double SmallChange
    {
        get => (double)GetValue(SmallChangeProperty);
        set => SetValue(SmallChangeProperty, value);
    }

    public string Suffix
    {
        get => (string)GetValue(SuffixProperty);
        set => SetValue(SuffixProperty, value);
    }

    /// <summary>When true, <see cref="Suffix"/> is shown on a right-side scrub handle instead of inside the NumberBox.</summary>
    public bool SuffixScrubHandle
    {
        get => (bool)GetValue(SuffixScrubHandleProperty);
        set => SetValue(SuffixScrubHandleProperty, value);
    }

    public string FieldAutomationId
    {
        get => (string)GetValue(FieldAutomationIdProperty);
        set => SetValue(FieldAutomationIdProperty, value);
    }

    public bool LiveGeometryPreview
    {
        get => (bool)GetValue(LiveGeometryPreviewProperty);
        set => SetValue(LiveGeometryPreviewProperty, value);
    }

    /// <summary>
    /// While the inner input is focused, each parsed number updates the canvas
    /// through the live layer-property session. The session commits on lost focus.
    /// </summary>
    public bool LiveTypingPreview
    {
        get => (bool)GetValue(LiveTypingPreviewProperty);
        set => SetValue(LiveTypingPreviewProperty, value);
    }

    public InspectorGeometryComponent GeometryComponent
    {
        get => (InspectorGeometryComponent)GetValue(GeometryComponentProperty);
        set => SetValue(GeometryComponentProperty, value);
    }

    /// <summary>
    /// Maximum fraction digits. Default <c>-1</c> uses two places, or whole pixels
    /// for X/Y/width/height (REQ-EDT-023, REQ-SEL-046).
    /// </summary>
    public int DecimalPlaces
    {
        get => (int)GetValue(DecimalPlacesProperty);
        set => SetValue(DecimalPlacesProperty, value);
    }

    public int PreviewEntryIndex
    {
        get => (int)GetValue(PreviewEntryIndexProperty);
        set => SetValue(PreviewEntryIndexProperty, value);
    }

    private int EffectiveDecimalPlaces
    {
        get
        {
            if (GeometryComponent is InspectorGeometryComponent.X
                or InspectorGeometryComponent.Y
                or InspectorGeometryComponent.Width
                or InspectorGeometryComponent.Height)
            {
                return 0;
            }

            return DecimalPlaces >= 0 ? DecimalPlaces : EditorNumericPrecision.InspectorDecimalPlaces;
        }
    }

    private static void OnPrefixChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PrefixedNumberField field)
            field.ApplyPrefixPresentation();
    }

    private static void OnSuffixChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PrefixedNumberField field)
            field.ApplySuffixPresentation();
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PrefixedNumberField field)
            field.SyncDisplayFromValue();
    }

    private static void OnBoundsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PrefixedNumberField field)
            field.ApplyBounds();
    }

    private static void OnAutomationIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PrefixedNumberField field)
            AutomationProperties.SetAutomationId(field.ValueBox, (string)e.NewValue);
    }

    private static void OnDecimalFormattingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PrefixedNumberField field)
            field.ApplyDecimalFormatter();
    }

    private void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        => ResolveWorkspace();

    private void ResolveWorkspace()
    {
        DetachWorkspace();
        _workspace = DataContext as EditorWorkspaceViewModel ?? FindWorkspace(this);
        if (_workspace is null)
            return;

        _workspace.PropertyChanged += OnWorkspacePropertyChanged;
        if (LiveGeometryPreview)
            _workspace.LiveGeometryPreviewFrame += OnLiveGeometryPreviewFrame;
    }

    private void DetachWorkspace()
    {
        if (_workspace is null)
            return;

        _workspace.PropertyChanged -= OnWorkspacePropertyChanged;
        _workspace.LiveGeometryPreviewFrame -= OnLiveGeometryPreviewFrame;
        _workspace = null;
    }

    private void OnWorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorWorkspaceViewModel.IsInteractiveGeometryPreview))
            SyncDisplayFromValue();
    }

    private void OnLiveGeometryPreviewFrame(object? sender, EventArgs e)
    {
        if (!LiveGeometryPreview
            || GeometryComponent == InspectorGeometryComponent.None
            || _workspace is null
            || ValueBox is null)
        {
            return;
        }

        if (LiveTypingPreview && _liveTypingInput is { FocusState: not FocusState.Unfocused })
            return;

        double display = GeometryComponent switch
        {
            InspectorGeometryComponent.X => _workspace.SelectedLayerX,
            InspectorGeometryComponent.Y => _workspace.SelectedLayerY,
            InspectorGeometryComponent.Width => _workspace.SelectedLayerWidth,
            InspectorGeometryComponent.Height => _workspace.SelectedLayerHeight,
            InspectorGeometryComponent.Rotation => _workspace.SelectedLayerRotation,
            InspectorGeometryComponent.Opacity => _workspace.SelectedLayerOpacity * 100d,
            InspectorGeometryComponent.FillOpacity => ResolveFillOpacityDisplay(_workspace) * 100d,
            InspectorGeometryComponent.StrokeOpacity => ResolveStrokeOpacityDisplay(_workspace) * 100d,
            InspectorGeometryComponent.CornerRadius => _workspace.SelectedLayerCornerRadius,
            InspectorGeometryComponent.CornerRadiusTopLeft => _workspace.SelectedLayerCornerRadiusTopLeft,
            InspectorGeometryComponent.CornerRadiusTopRight => _workspace.SelectedLayerCornerRadiusTopRight,
            InspectorGeometryComponent.CornerRadiusBottomRight => _workspace.SelectedLayerCornerRadiusBottomRight,
            InspectorGeometryComponent.CornerRadiusBottomLeft => _workspace.SelectedLayerCornerRadiusBottomLeft,
            InspectorGeometryComponent.StrokeWidth => ResolveStrokeWidthDisplay(_workspace),
            InspectorGeometryComponent.FontSize => _workspace.SelectedTextFontSize,
            InspectorGeometryComponent.LineHeight => _workspace.SelectedTextLineHeight,
            InspectorGeometryComponent.LetterSpacing => _workspace.SelectedTextLetterSpacing,
            InspectorGeometryComponent.ParagraphSpacing => _workspace.SelectedParagraphSpacing,
            InspectorGeometryComponent.ParagraphIndent => _workspace.SelectedParagraphIndent,
            InspectorGeometryComponent.UnderlineThickness => _workspace.SelectedUnderlineThickness,
            InspectorGeometryComponent.UnderlineOffset => _workspace.SelectedUnderlineOffset,
            InspectorGeometryComponent.MaxLines => _workspace.SelectedTextMaxLines,
            _ => Value,
        };
        InspectorNumberBoxChrome.SetDisplayValue(ValueBox, display);
    }

    private void ApplyPrefixPresentation()
    {
        if (PrefixLabel is null || ValueBox is null || PrefixHitTarget is null)
            return;

        var prefix = Prefix ?? string.Empty;
        var prefixIcon = PrefixIcon ?? string.Empty;
        bool hasTextPrefix = !string.IsNullOrEmpty(prefix);
        bool hasIconPrefix = !string.IsNullOrEmpty(prefixIcon);

        PrefixLabel.Visibility = hasTextPrefix ? Visibility.Visible : Visibility.Collapsed;
        if (PrefixIconElement is not null)
            PrefixIconElement.Visibility = hasIconPrefix ? Visibility.Visible : Visibility.Collapsed;
        PrefixHitTarget.Visibility = hasTextPrefix || hasIconPrefix ? Visibility.Visible : Visibility.Collapsed;

        var name = hasTextPrefix ? prefix : AutomationProperties.GetName(this);
        if (!string.IsNullOrEmpty(name))
            AutomationProperties.SetName(ValueBox, name);
    }

    private void ValueBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            // Enter commits the digits and stays in the field. Letting it bubble
            // moves focus and light-dismisses the effect settings flyout.
            CommitTypedValue();
            e.Handled = true;
            return;
        }

        if (!TryGetStepKey(e, out VirtualKey key))
            return;

        // Mark handled on the NumberBox before the inner TextBox sees Down.
        // A single-line TextBox consumes that key, which skips decrement.
        e.Handled = true;
        double step = SmallChange > 0 && !double.IsNaN(SmallChange) ? SmallChange : 1;
        if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down))
            step *= 10;

        double current = ReadSteppableValue();
        bool increase = key == VirtualKey.Up;
        double next = current + (increase ? step : -step);
        next = ClampToBounds(next);
        double rounded = EditorNumericPrecision.RoundInspectorDecimal(next, EffectiveDecimalPlaces);
        if (ValuesEqual(rounded, EditorNumericPrecision.RoundInspectorDecimal(current, EffectiveDecimalPlaces)))
        {
            double unit = EffectiveDecimalPlaces <= 0 ? 1d : Math.Pow(10, -EffectiveDecimalPlaces);
            rounded = EditorNumericPrecision.RoundInspectorDecimal(current + (increase ? unit : -unit), EffectiveDecimalPlaces);
            rounded = ClampToBounds(rounded);
        }

        ApplyLiveGeometryScrub(rounded);
        if (!ValuesEqual(ValueBox.Value, rounded))
        {
            _syncingBox = true;
            ValueBox.Value = rounded;
            _syncingBox = false;
        }

        InspectorNumberBoxChrome.SetDisplayValue(ValueBox, rounded);
    }

    private double ReadSteppableValue()
    {
        if (InspectorNumberBoxChrome.TryGetInputBox(ValueBox, out TextBox input)
            && TryParseSteppableText(input.Text, out double typed))
        {
            return typed;
        }

        if (!double.IsNaN(Value))
            return Value;

        return double.IsNaN(ValueBox.Value) ? 0 : ValueBox.Value;
    }

    private bool TryParseSteppableText(string? text, out double typed)
    {
        typed = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string trimmed = text.Trim();
        if (!string.IsNullOrEmpty(Suffix) && trimmed.EndsWith(Suffix, StringComparison.Ordinal))
            trimmed = trimmed[..^Suffix.Length];

        trimmed = trimmed.Trim().TrimEnd('%').Trim();
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out typed)
            || double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out typed);
    }

    private double ClampToBounds(double value)
    {
        if (!double.IsNaN(Minimum) && !double.IsInfinity(Minimum))
            value = Math.Max(Minimum, value);
        if (!double.IsNaN(Maximum) && !double.IsInfinity(Maximum))
            value = Math.Min(Maximum, value);
        return value;
    }

    private void CommitTypedValue()
    {
        if (ValueBox is null || !InspectorNumberBoxChrome.TryGetInputBox(ValueBox, out TextBox input))
            return;

        string text = input.Text.Trim();
        if (Suffix is { Length: > 0 } suffix && text.EndsWith(suffix, StringComparison.Ordinal))
            text = text[..^suffix.Length].Trim();

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed)
            && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
        {
            return;
        }

        if (double.IsNaN(parsed) || double.IsInfinity(parsed))
            return;

        parsed = EditorNumericPrecision.RoundInspectorDecimal(ClampToBounds(parsed), EffectiveDecimalPlaces);
        ApplyLiveGeometryScrub(parsed);
        if (!ValuesEqual(ValueBox.Value, parsed))
        {
            _syncingBox = true;
            ValueBox.Value = parsed;
            _syncingBox = false;
        }

        InspectorNumberBoxChrome.SetDisplayValue(ValueBox, parsed);
    }

    private static bool TryGetStepKey(KeyRoutedEventArgs e, out VirtualKey key)
    {
        key = e.OriginalKey;
        if (key is not (VirtualKey.Up or VirtualKey.Down))
            key = e.Key;

        return key is VirtualKey.Up or VirtualKey.Down;
    }

    private void ValueBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_syncingBox || _applyingTyping)
            return;

        // Position and size scrubs write the workspace directly. Their number box
        // must not publish a second value while that preview is running. Effect
        // fields have no geometry component, so a typed commit still has to land.
        if (_workspace is { IsInteractiveGeometryPreview: true }
            && GeometryComponent != InspectorGeometryComponent.None)
        {
            return;
        }

        if (double.IsNaN(args.NewValue))
            return;

        double rounded = EditorNumericPrecision.RoundInspectorDecimal(args.NewValue, EffectiveDecimalPlaces);
        if (ValuesEqual(Value, rounded))
        {
            if (!ValuesEqual(sender.Value, rounded))
            {
                _syncingBox = true;
                sender.Value = rounded;
                _syncingBox = false;
            }

            InspectorNumberBoxChrome.RefreshDisplay(sender);
            return;
        }

        Value = rounded;
        if (!ValuesEqual(sender.Value, rounded))
        {
            _syncingBox = true;
            sender.Value = rounded;
            _syncingBox = false;
        }

        InspectorNumberBoxChrome.RefreshDisplay(sender);
    }

    private void SyncDisplayFromValue()
    {
        if (ValueBox is null || _applyingTyping)
            return;

        bool livePreview = LiveGeometryPreview
            && _workspace is { IsInteractiveGeometryPreview: true };

        _syncingBox = true;
        if (livePreview)
            InspectorNumberBoxChrome.SetDisplayValue(ValueBox, Value);
        else if (!ValuesEqual(ValueBox.Value, Value))
            ValueBox.Value = Value;
        else
            InspectorNumberBoxChrome.RefreshDisplay(ValueBox);

        if (!string.IsNullOrEmpty(Suffix) && !SuffixScrubHandle)
            InspectorNumberBoxChrome.RefreshDisplay(ValueBox);

        _syncingBox = false;
    }

    private void ApplyLiveGeometryScrub(double value)
    {
        double rounded = EditorNumericPrecision.RoundInspectorDecimal(value, EffectiveDecimalPlaces);
        if (GeometryComponent == InspectorGeometryComponent.None
            || _workspace is not EditorWorkspaceViewModel workspace)
        {
            Value = rounded;
            InspectorNumberBoxChrome.SetDisplayValue(ValueBox, rounded);
            return;
        }

        switch (GeometryComponent)
        {
            case InspectorGeometryComponent.X:
                workspace.SelectedLayerX = rounded;
                break;
            case InspectorGeometryComponent.Y:
                workspace.SelectedLayerY = rounded;
                break;
            case InspectorGeometryComponent.Width:
                workspace.SelectedLayerWidth = rounded;
                break;
            case InspectorGeometryComponent.Height:
                workspace.SelectedLayerHeight = rounded;
                break;
            case InspectorGeometryComponent.Rotation:
                workspace.SelectedLayerRotation = rounded;
                break;
            case InspectorGeometryComponent.Opacity:
                workspace.SelectedLayerOpacity = rounded / 100d;
                break;
            case InspectorGeometryComponent.FillOpacity:
                if (PreviewEntryIndex >= 0)
                    workspace.SetFillOpacityAt(PreviewEntryIndex, rounded / 100d);
                else
                    workspace.SelectedFillOpacity = rounded / 100d;
                break;
            case InspectorGeometryComponent.StrokeOpacity:
                if (PreviewEntryIndex >= 0)
                    workspace.SetStrokeOpacityAt(PreviewEntryIndex, rounded / 100d);
                else
                    workspace.SelectedStrokeOpacity = rounded / 100d;
                break;
            case InspectorGeometryComponent.CornerRadius:
                workspace.SelectedLayerCornerRadius = rounded;
                break;
            case InspectorGeometryComponent.CornerRadiusTopLeft:
                workspace.SelectedLayerCornerRadiusTopLeft = rounded;
                break;
            case InspectorGeometryComponent.CornerRadiusTopRight:
                workspace.SelectedLayerCornerRadiusTopRight = rounded;
                break;
            case InspectorGeometryComponent.CornerRadiusBottomRight:
                workspace.SelectedLayerCornerRadiusBottomRight = rounded;
                break;
            case InspectorGeometryComponent.CornerRadiusBottomLeft:
                workspace.SelectedLayerCornerRadiusBottomLeft = rounded;
                break;
            case InspectorGeometryComponent.StrokeWidth:
                if (PreviewEntryIndex >= 0)
                    workspace.SetStrokeWidthAt(PreviewEntryIndex, rounded);
                else
                    workspace.SelectedStrokeWidth = rounded;
                break;
            case InspectorGeometryComponent.FontSize:
                workspace.SelectedTextFontSize = rounded;
                break;
            case InspectorGeometryComponent.LineHeight:
                workspace.SelectedTextLineHeight = rounded;
                break;
            case InspectorGeometryComponent.LetterSpacing:
                workspace.SelectedTextLetterSpacing = rounded;
                break;
            case InspectorGeometryComponent.ParagraphSpacing:
                workspace.SelectedParagraphSpacing = rounded;
                break;
            case InspectorGeometryComponent.ParagraphIndent:
                workspace.SelectedParagraphIndent = rounded;
                break;
            case InspectorGeometryComponent.UnderlineThickness:
                workspace.SelectedUnderlineThickness = rounded;
                break;
            case InspectorGeometryComponent.UnderlineOffset:
                workspace.SelectedUnderlineOffset = rounded;
                break;
            case InspectorGeometryComponent.MaxLines:
                workspace.SelectedTextMaxLines = rounded;
                break;
            default:
                Value = rounded;
                break;
        }

        InspectorNumberBoxChrome.SetDisplayValue(ValueBox, rounded);
    }

    private void ApplyBounds()
    {
        if (double.IsNaN(Minimum))
            ValueBox.ClearValue(NumberBox.MinimumProperty);
        else
            ValueBox.Minimum = Minimum;

        if (double.IsNaN(Maximum))
            ValueBox.ClearValue(NumberBox.MaximumProperty);
        else
            ValueBox.Maximum = Maximum;
    }

    private void ApplyDecimalFormatter()
    {
        if (ValueBox is null)
            return;

        InspectorNumberBoxChrome.ApplyNumberFormatter(ValueBox, EffectiveDecimalPlaces);
    }

    private void ApplySuffixPresentation()
    {
        if (ValueBox is null || SuffixHitTarget is null || SuffixLabel is null)
            return;

        bool useScrubHandle = SuffixScrubHandle && !string.IsNullOrEmpty(Suffix);
        SuffixHitTarget.Visibility = useScrubHandle ? Visibility.Visible : Visibility.Collapsed;
        SuffixLabel.Text = Suffix;
        InspectorNumberBoxChrome.SetSuffix(ValueBox, useScrubHandle ? string.Empty : Suffix);
        AttachSuffixScrubberIfNeeded();
    }

    private void AttachSuffixScrubberIfNeeded()
    {
        if (_suffixScrubAttached || SuffixHitTarget is null)
            return;

        if (SuffixScrubHandle && !string.IsNullOrEmpty(Suffix))
        {
            InspectorNumberScrubber.Attach(
                SuffixHitTarget,
                ValueBox,
                () => LiveGeometryPreview,
                ApplyLiveGeometryScrub,
                GetPaintPreviewArm);
            _suffixScrubAttached = true;
        }
    }

    private (InspectorGeometryComponent Component, int EntryIndex)? GetPaintPreviewArm()
    {
        if (PreviewEntryIndex < 0)
            return null;

        return GeometryComponent switch
        {
            InspectorGeometryComponent.FillOpacity
            or InspectorGeometryComponent.StrokeOpacity
            or InspectorGeometryComponent.StrokeWidth => (GeometryComponent, PreviewEntryIndex),
            _ => null,
        };
    }

    private double ResolveFillOpacityDisplay(EditorWorkspaceViewModel workspace) =>
        PreviewEntryIndex >= 0
            ? workspace.GetFillAt(PreviewEntryIndex)?.Opacity ?? workspace.SelectedFillOpacity
            : workspace.SelectedFillOpacity;

    private double ResolveStrokeOpacityDisplay(EditorWorkspaceViewModel workspace) =>
        PreviewEntryIndex >= 0
            ? workspace.GetStrokeAt(PreviewEntryIndex)?.Opacity ?? workspace.SelectedStrokeOpacity
            : workspace.SelectedStrokeOpacity;

    private double ResolveStrokeWidthDisplay(EditorWorkspaceViewModel workspace) =>
        PreviewEntryIndex >= 0
            ? workspace.GetStrokeAt(PreviewEntryIndex)?.Width ?? workspace.SelectedStrokeWidth
            : workspace.SelectedStrokeWidth;

    private void HookLiveTyping()
    {
        if (!LiveTypingPreview || _liveTypingHooked || ValueBox is null)
            return;

        if (!InspectorNumberBoxChrome.TryGetInputBox(ValueBox, out TextBox input))
        {
            ValueBox.LayoutUpdated += OnLiveTypingLayoutUpdated;
            return;
        }

        _liveTypingInput = input;
        input.TextChanged += OnLiveTypingTextChanged;
        input.LostFocus += OnLiveTypingLostFocus;
        _liveTypingHooked = true;
    }

    private void OnLiveTypingLayoutUpdated(object? sender, object e)
    {
        if (ValueBox is null)
            return;

        ValueBox.LayoutUpdated -= OnLiveTypingLayoutUpdated;
        HookLiveTyping();
    }

    private void DetachLiveTyping()
    {
        if (ValueBox is not null)
            ValueBox.LayoutUpdated -= OnLiveTypingLayoutUpdated;

        if (_liveTypingInput is not null)
        {
            _liveTypingInput.TextChanged -= OnLiveTypingTextChanged;
            _liveTypingInput.LostFocus -= OnLiveTypingLostFocus;
            _liveTypingInput = null;
        }

        _liveTypingHooked = false;
        if (_ownsTypingSession && _workspace is not null)
        {
            _ownsTypingSession = false;
            _workspace.EndInteractiveGeometryPreview();
        }
    }

    private void OnLiveTypingTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncingBox || _applyingTyping || !LiveTypingPreview || _workspace is null)
            return;

        if (sender is not TextBox input)
            return;

        string text = input.Text.Trim();
        if (text.Length == 0 || text is "-" or "." or "-.")
            return;

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed)
            || double.IsNaN(parsed)
            || double.IsInfinity(parsed))
        {
            return;
        }

        if (!double.IsNaN(Minimum))
            parsed = Math.Max(Minimum, parsed);
        if (!double.IsNaN(Maximum))
            parsed = Math.Min(Maximum, parsed);

        parsed = EditorNumericPrecision.RoundInspectorDecimal(parsed, EffectiveDecimalPlaces);
        bool started = !_workspace.IsInteractiveGeometryPreview;
        _workspace.BeginInteractiveGeometryPreview();
        if (started && _workspace.IsInteractiveGeometryPreview)
            _ownsTypingSession = true;

        if (!_workspace.IsInteractiveGeometryPreview)
            return;

        _applyingTyping = true;
        try
        {
            ApplyLiveGeometryScrub(parsed);
        }
        finally
        {
            _applyingTyping = false;
        }
    }

    private void OnLiveTypingLostFocus(object sender, RoutedEventArgs e)
    {
        if (!_ownsTypingSession || _workspace is null)
            return;

        _ownsTypingSession = false;
        _workspace.EndInteractiveGeometryPreview();
    }

    private static EditorWorkspaceViewModel? FindWorkspace(DependencyObject start)
    {
        DependencyObject? current = start;
        while (current != null)
        {
            if (current is FrameworkElement element && element.DataContext is EditorWorkspaceViewModel workspace)
                return workspace;

            current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private static bool ValuesEqual(double left, double right) =>
        (double.IsNaN(left) && double.IsNaN(right))
        || Math.Abs(left - right) < 1e-9;
}

public enum InspectorGeometryComponent
{
    None,
    X,
    Y,
    Width,
    Height,
    Rotation,
    Opacity,
    FillOpacity,
    StrokeOpacity,
    CornerRadius,
    CornerRadiusTopLeft,
    CornerRadiusTopRight,
    CornerRadiusBottomRight,
    CornerRadiusBottomLeft,
    StrokeWidth,
    FontSize,
    LineHeight,
    LetterSpacing,
    ParagraphSpacing,
    ParagraphIndent,
    UnderlineThickness,
    UnderlineOffset,
    MaxLines,
}
