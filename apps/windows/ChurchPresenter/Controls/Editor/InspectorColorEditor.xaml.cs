using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using Windows.System;
using Windows.UI;
using Windows.UI.Core;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorColorEditor : UserControl
{
    private const string DefaultGradientKind = "linearGradient";
    private readonly HashSet<TextBox> _arrowHooked = [];

    public static readonly DependencyProperty ColorTextProperty =
        DependencyProperty.Register(
            nameof(ColorText),
            typeof(string),
            typeof(InspectorColorEditor),
            new PropertyMetadata(string.Empty, OnColorTextChanged));

    public static readonly DependencyProperty PaintOpacityProperty =
        DependencyProperty.Register(
            nameof(PaintOpacity),
            typeof(double),
            typeof(InspectorColorEditor),
            new PropertyMetadata(1d, OnPaintOpacityChanged));

    public static readonly DependencyProperty PaintKindProperty =
        DependencyProperty.Register(
            nameof(PaintKind),
            typeof(string),
            typeof(InspectorColorEditor),
            new PropertyMetadata("solid", OnPaintKindChanged));

    public static readonly DependencyProperty AllowImageKindProperty =
        DependencyProperty.Register(
            nameof(AllowImageKind),
            typeof(bool),
            typeof(InspectorColorEditor),
            new PropertyMetadata(false, OnAllowImageKindChanged));

    public static readonly DependencyProperty GradientAngleProperty =
        DependencyProperty.Register(
            nameof(GradientAngle),
            typeof(double),
            typeof(InspectorColorEditor),
            new PropertyMetadata(90d));

    public static readonly DependencyProperty ImageLabelProperty =
        DependencyProperty.Register(
            nameof(ImageLabel),
            typeof(string),
            typeof(InspectorColorEditor),
            new PropertyMetadata(string.Empty, OnImageLabelChanged));

    public static readonly DependencyProperty GradientStopItemsProperty =
        DependencyProperty.Register(
            nameof(GradientStopItems),
            typeof(object),
            typeof(InspectorColorEditor),
            new PropertyMetadata(null, OnGradientStopItemsChanged));

    public static readonly DependencyProperty SelectedStopIndexProperty =
        DependencyProperty.Register(
            nameof(SelectedStopIndex),
            typeof(int),
            typeof(InspectorColorEditor),
            new PropertyMetadata(0, OnSelectedStopIndexChanged));

    public static readonly DependencyProperty FieldAutomationIdProperty =
        DependencyProperty.Register(
            nameof(FieldAutomationId),
            typeof(string),
            typeof(InspectorColorEditor),
            new PropertyMetadata(string.Empty, OnFieldAutomationIdChanged));

    public static readonly DependencyProperty ShowKindTabsProperty =
        DependencyProperty.Register(
            nameof(ShowKindTabs),
            typeof(bool),
            typeof(InspectorColorEditor),
            new PropertyMetadata(true, OnShowKindTabsChanged));

    private bool _updating;
    private bool _suppressPickerWrites = true;
    private bool _pickerLayoutTightened;
    private int _seedGeneration;
    private string _lastGradientKind = DefaultGradientKind;
    private Color _lastPickerColor = Color.FromArgb(255, 255, 255, 255);

    internal Action<Color>? LivePreviewColor { get; set; }

    public InspectorColorEditor()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Picker.LayoutUpdated += OnPickerLayoutUpdated;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        GradientRamp?.SetStops(GradientStops);
        TightenColorPickerToVisibleChrome();
    }

    private void OnPickerLayoutUpdated(object? sender, object e)
    {
        TightenColorPickerToVisibleChrome();
        if (_pickerLayoutTightened)
            Picker.LayoutUpdated -= OnPickerLayoutUpdated;
    }

    private void TightenColorPickerToVisibleChrome()
    {
        if (_pickerLayoutTightened)
            return;

        if (FindDescendantByName<Grid>(Picker, "RootGrid") is not { } root)
            return;

        var wasUpdating = _updating;
        _updating = true;
        try
        {
            // DefaultColorPickerStyle keeps ColorPickerVerticalOrientationMinWidth (312)
            // after the preview bar collapses, so the 256px spectrum leaves a trailing gap.
            root.MinWidth = 0;

            if (FindDescendantByName<FrameworkElement>(Picker, "ColorSpectrum") is not { } spectrum
                || spectrum.Parent is not Grid spectrumGrid
                || Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(spectrumGrid) is not Grid layout
                || layout.ColumnDefinitions.Count == 0)
            {
                return;
            }

            layout.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            spectrum.HorizontalAlignment = HorizontalAlignment.Stretch;
            _pickerLayoutTightened = true;
        }
        finally
        {
            _updating = wasUpdating;
        }

        PushColorToPicker();
    }

    private static T? FindDescendantByName<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        int childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            DependencyObject child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, index);
            if (child is T element && string.Equals(element.Name, name, StringComparison.Ordinal))
                return element;

            T? descendant = FindDescendantByName<T>(child, name);
            if (descendant is not null)
                return descendant;
        }

        return null;
    }

    public event EventHandler? CloseRequested;

    public event EventHandler? PickImageRequested;

    public event EventHandler? AddGradientStopRequested;

    public event EventHandler<double>? AddGradientStopAtRequested;

    public event EventHandler? ReverseGradientRequested;

    public event EventHandler? RotateGradientRequested;

    public event EventHandler<int>? RemoveGradientStopRequested;

    public event EventHandler<(int Index, double Position)>? GradientStopPositionChanged;

    public event EventHandler<(int Index, double Opacity)>? GradientStopOpacityChanged;

    public event EventHandler<(int Index, string Hex)>? GradientStopHexChanged;

    public ObservableCollection<InspectorColorSwatch> GradientStops { get; } = [];

    public string ColorText
    {
        get => (string)GetValue(ColorTextProperty);
        set => SetValue(ColorTextProperty, value);
    }

    public double PaintOpacity
    {
        get => (double)GetValue(PaintOpacityProperty);
        set => SetValue(PaintOpacityProperty, value);
    }

    public string PaintKind
    {
        get => (string)GetValue(PaintKindProperty);
        set => SetValue(PaintKindProperty, value);
    }

    public bool AllowImageKind
    {
        get => (bool)GetValue(AllowImageKindProperty);
        set => SetValue(AllowImageKindProperty, value);
    }

    public double GradientAngle
    {
        get => (double)GetValue(GradientAngleProperty);
        set => SetValue(GradientAngleProperty, value);
    }

    public string ImageLabel
    {
        get => (string)GetValue(ImageLabelProperty);
        set => SetValue(ImageLabelProperty, value);
    }

    public object? GradientStopItems
    {
        get => GetValue(GradientStopItemsProperty);
        set => SetValue(GradientStopItemsProperty, value);
    }

    public int SelectedStopIndex
    {
        get => (int)GetValue(SelectedStopIndexProperty);
        set => SetValue(SelectedStopIndexProperty, value);
    }

    public string FieldAutomationId
    {
        get => (string)GetValue(FieldAutomationIdProperty);
        set => SetValue(FieldAutomationIdProperty, value);
    }

    public bool ShowKindTabs
    {
        get => (bool)GetValue(ShowKindTabsProperty);
        set => SetValue(ShowKindTabsProperty, value);
    }

    internal bool KeepHostFlyoutOpen =>
        GradientTypeBox is { IsDropDownOpen: true }
        || _nestedStopColorFlyoutCount > 0
        || HasPointerCaptureInSubtree(this)
        || HasNestedStopFlyoutKeepOpen(this);

    internal bool HasNestedPopup =>
        GradientTypeBox is { IsDropDownOpen: true }
        || _nestedStopColorFlyoutCount > 0
        || HasOpenNestedColorPicker(this);

    private int _nestedStopColorFlyoutCount;

    private static bool HasNestedStopFlyoutKeepOpen(DependencyObject root)
    {
        if (root is InspectorColorField { KeepHostFlyoutOpen: true })
            return true;

        int childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            if (HasNestedStopFlyoutKeepOpen(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, index)))
                return true;
        }

        return false;
    }

    private static bool HasOpenNestedColorPicker(DependencyObject root)
    {
        if (root is InspectorColorField { IsPickerOpen: true })
            return true;

        int childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            if (HasOpenNestedColorPicker(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, index)))
                return true;
        }

        return false;
    }

    private static bool HasPointerCaptureInSubtree(DependencyObject root)
    {
        if (root is UIElement { PointerCaptures.Count: > 0 })
            return true;

        int childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            if (HasPointerCaptureInSubtree(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, index)))
                return true;
        }

        return false;
    }

    public void BeginSwatchSeed()
    {
        _suppressPickerWrites = true;
        _seedGeneration++;
    }

    public void EndSwatchSeed()
    {
        SynchronizeFromBoundValues();
        var generation = _seedGeneration;
        DispatcherQueue.TryEnqueue(
            Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            () =>
            {
                if (generation != _seedGeneration)
                    return;

                TightenColorPickerToVisibleChrome();
                PushColorToPicker();
                _suppressPickerWrites = false;
            });
    }

    public void SynchronizeFromBoundValues()
    {
        RememberGradientKind(PaintKind);
        UpdateKindButtons();
        UpdateKindPanels();
        UpdateGradientTypeBox();
        UpdateImageLabel();
        RebuildGradientStops();
        PushColorToPicker();
    }

    private static void OnColorTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorEditor editor && !editor._updating && !editor._suppressPickerWrites)
            editor.PushColorToPicker();
    }

    private static void OnPaintOpacityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorEditor editor && !editor._updating && !editor._suppressPickerWrites)
            editor.PushColorToPicker();
    }

    private static void OnPaintKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorEditor editor)
            editor.SynchronizeFromBoundValues();
    }

    private static void OnAllowImageKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorEditor editor)
        {
            editor.UpdateKindButtons();
            editor.UpdateKindPanels();
        }
    }

    private static void OnImageLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorEditor editor)
            editor.UpdateImageLabel();
    }

    private static void OnGradientStopItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorEditor editor)
            editor.RebuildGradientStops();
    }

    private static void OnShowKindTabsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorEditor editor)
            editor.UpdateKindButtons();
    }

    private static void OnFieldAutomationIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not InspectorColorEditor editor || e.NewValue is not string id || string.IsNullOrEmpty(id))
            return;

        AutomationProperties.SetAutomationId(editor.Picker, $"{id}Picker");
        AutomationProperties.SetAutomationId(editor.CloseButton, $"{id}Close");
        if (editor.GradientTypeBox is not null)
            AutomationProperties.SetAutomationId(editor.GradientTypeBox, $"{id}GradientType");
        if (editor.FlipGradientButton is not null)
            AutomationProperties.SetAutomationId(editor.FlipGradientButton, $"{id}GradientFlip");
        if (editor.RotateGradientButton is not null)
            AutomationProperties.SetAutomationId(editor.RotateGradientButton, $"{id}GradientRotate");
        if (editor.GradientRamp is not null)
            AutomationProperties.SetAutomationId(editor.GradientRamp, $"{id}GradientRamp");
    }

    private void Picker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (_updating || _suppressPickerWrites)
            return;

        _lastPickerColor = args.NewColor;
        if (IsGradientKind(PaintKind))
            ApplyPickerColorToSelectedStop(args.NewColor);

        if (LivePreviewColor is not null)
        {
            LivePreviewColor.Invoke(args.NewColor);
            return;
        }

        _updating = true;
        try
        {
            ColorText = EditorColorHex.FormatRgb(args.NewColor);
            PaintOpacity = EditorNumericPrecision.RoundOpacityUnit(args.NewColor.A / 255d);
        }
        finally
        {
            _updating = false;
        }
    }

    internal void FlushPickerToBindings()
    {
        if (LivePreviewColor is not null)
        {
            LivePreviewColor.Invoke(_lastPickerColor);
            return;
        }

        if (IsGradientKind(PaintKind))
            return;

        _updating = true;
        try
        {
            ColorText = EditorColorHex.FormatRgb(_lastPickerColor);
            PaintOpacity = EditorNumericPrecision.RoundOpacityUnit(_lastPickerColor.A / 255d);
        }
        finally
        {
            _updating = false;
        }
    }

    private void KindButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: string family })
            return;

        switch (family)
        {
            case "gradient":
                PaintKind = IsGradientKind(_lastGradientKind) ? _lastGradientKind : DefaultGradientKind;
                break;
            case "media":
                if (!AllowImageKind)
                    return;

                var previous = PaintKind;
                PaintKind = "image";
                if (!string.Equals(previous, "image", StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(ImageLabel))
                {
                    PickImageRequested?.Invoke(this, EventArgs.Empty);
                }

                break;
            default:
                PaintKind = "solid";
                break;
        }

        UpdateKindButtons();
        UpdateKindPanels();
        UpdateGradientTypeBox();
    }

    private void GradientTypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || GradientTypeBox?.SelectedItem is not ComboBoxItem { Tag: string kind })
            return;

        if (!IsGradientKind(PaintKind) || !IsGradientKind(kind))
            return;

        PaintKind = kind;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
        => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void ChooseImageButton_Click(object sender, RoutedEventArgs e)
        => PickImageRequested?.Invoke(this, EventArgs.Empty);

    private void AddGradientStopButton_Click(object sender, RoutedEventArgs e)
        => AddGradientStopRequested?.Invoke(this, EventArgs.Empty);

    private void FlipGradientButton_Click(object sender, RoutedEventArgs e)
        => ReverseGradientRequested?.Invoke(this, EventArgs.Empty);

    private void RotateGradientButton_Click(object sender, RoutedEventArgs e)
        => RotateGradientRequested?.Invoke(this, EventArgs.Empty);

    private void GradientRamp_StopSelected(object sender, int index)
        => SelectedStopIndex = index;

    private void GradientRamp_StopPositionChanged(object sender, GradientRampPositionEventArgs e)
        => GradientStopPositionChanged?.Invoke(this, (e.Index, e.Position));

    private void GradientRamp_AddStopAtRequested(object sender, double position)
        => AddGradientStopAtRequested?.Invoke(this, position);

    private void GradientStopRow_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int index })
            SelectedStopIndex = index;
    }

    private void GradientStopField_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int index })
            return;

        SelectedStopIndex = index;
        if (sender is TextBox box && _arrowHooked.Add(box))
            box.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(GradientStopField_PreviewKeyDown), true);
    }

    private void GradientStopField_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox box)
            return;

        VirtualKey key = e.OriginalKey is VirtualKey.Up or VirtualKey.Down ? e.OriginalKey : e.Key;
        if (key is not (VirtualKey.Up or VirtualKey.Down))
            return;

        e.Handled = true;
        if (!TryParsePercent(box.Text, out double percent))
            percent = 0;

        double step = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down)
            ? 10
            : 1;
        percent = Math.Clamp(percent + (key == VirtualKey.Up ? step : -step), 0d, 100d);
        bool opacity = box.Parent is StackPanel;
        box.Text = opacity ? percent.ToString("0.##") : percent.ToString("0") + "%";
        CommitStopField(sender, position: !opacity, opacity: opacity);
    }

    private void GradientStopField_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox)
            return;

        if (e.Key != VirtualKey.Enter)
            return;

        CommitStopField(sender);
        e.Handled = true;
    }

    private void StopPosition_LostFocus(object sender, RoutedEventArgs e)
        => CommitStopField(sender, position: true);

    private void StopOpacity_LostFocus(object sender, RoutedEventArgs e)
        => CommitStopField(sender, opacity: true);

    private void RemoveGradientStopButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int index })
            RemoveGradientStopRequested?.Invoke(this, index);
    }

    private void CommitStopField(object sender, bool position = false, bool opacity = false)
    {
        if (sender is not TextBox { Tag: int index } box)
            return;

        if (position)
        {
            if (TryParsePercent(box.Text, out double percent))
                GradientStopPositionChanged?.Invoke(this, (index, percent));
            return;
        }

        if (opacity && TryParsePercent(box.Text, out double opacityPercent))
            GradientStopOpacityChanged?.Invoke(this, (index, EditorNumericPrecision.RoundOpacityUnit(opacityPercent / 100d)));
    }

    private static bool TryParsePercent(string? text, out double percent)
    {
        percent = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim().TrimEnd('%');
        if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out percent)
            && !double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out percent))
        {
            return false;
        }

        percent = Math.Clamp(percent, 0d, 100d);
        return true;
    }

    private void GradientStop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: InspectorColorSwatch swatch })
            return;

        SelectedStopIndex = swatch.Index;
    }

    private void PushColorToPicker()
    {
        if (Picker is null)
            return;

        if (LivePreviewColor is not null && !_suppressPickerWrites)
            return;

        _updating = true;
        try
        {
            if (IsGradientKind(PaintKind) && TryGetSelectedSwatch(out InspectorColorSwatch? swatch) && swatch is not null)
            {
                _lastPickerColor = swatch.Color;
                Picker.Color = _lastPickerColor;
                return;
            }

            var color = EditorColorHex.ParseOrBlack(ColorText);
            byte alpha = (byte)Math.Clamp(Math.Round(Math.Clamp(PaintOpacity, 0, 1) * 255), 0, 255);
            _lastPickerColor = Color.FromArgb(alpha, color.R, color.G, color.B);
            Picker.Color = _lastPickerColor;
        }
        finally
        {
            _updating = false;
        }
    }

    private static void OnSelectedStopIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorEditor editor && !editor._updating)
            editor.SyncSelectedStopChrome();
    }

    private void SyncSelectedStopChrome()
    {
        for (int index = 0; index < GradientStops.Count; index++)
            GradientStops[index].IsSelected = index == SelectedStopIndex;

        if (GradientRamp is not null)
            GradientRamp.SelectedIndex = SelectedStopIndex;

        if (!_suppressPickerWrites)
        {
            _suppressPickerWrites = true;
            try
            {
                if (TryGetSelectedSwatch(out InspectorColorSwatch? swatch) && swatch is not null)
                {
                    _updating = true;
                    try
                    {
                        _lastPickerColor = swatch.Color;
                        if (Picker is not null)
                            Picker.Color = _lastPickerColor;
                    }
                    finally
                    {
                        _updating = false;
                    }
                }
            }
            finally
            {
                _suppressPickerWrites = false;
            }
        }
    }

    private void ApplyPickerColorToSelectedStop(Color color)
    {
        if (!IsGradientKind(PaintKind) || !TryGetSelectedSwatch(out InspectorColorSwatch? swatch) || swatch is null)
            return;

        swatch.PreviewPaint(color);
        GradientRamp?.RefreshBrush(layoutHandles: false);
    }

    private bool TryGetSelectedSwatch(out InspectorColorSwatch? swatch)
    {
        int index = SelectedStopIndex;
        if (index >= 0 && index < GradientStops.Count)
        {
            swatch = GradientStops[index];
            return true;
        }

        swatch = null;
        return false;
    }

    private void UpdateKindButtons()
    {
        if (SolidKindButton is null || GradientKindButton is null || MediaKindButton is null)
            return;

        var kind = PaintKind ?? "solid";
        var showTabs = ShowKindTabs;
        SolidKindButton.Visibility = showTabs ? Visibility.Visible : Visibility.Collapsed;
        GradientKindButton.Visibility = showTabs ? Visibility.Visible : Visibility.Collapsed;
        SolidKindButton.IsChecked = string.Equals(kind, "solid", StringComparison.OrdinalIgnoreCase);
        GradientKindButton.IsChecked = IsGradientKind(kind);
        MediaKindButton.IsChecked = string.Equals(kind, "image", StringComparison.OrdinalIgnoreCase);
        MediaKindButton.Visibility = showTabs && AllowImageKind ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateKindPanels()
    {
        if (Picker is null || GradientPanel is null || ImagePanel is null)
            return;

        var kind = PaintKind ?? "solid";
        var isGradient = IsGradientKind(kind);
        var isImage = string.Equals(kind, "image", StringComparison.OrdinalIgnoreCase);

        Picker.Visibility = isGradient || isImage ? Visibility.Collapsed : Visibility.Visible;
        GradientPanel.Visibility = isGradient ? Visibility.Visible : Visibility.Collapsed;
        ImagePanel.Visibility = isImage ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateGradientTypeBox()
    {
        if (GradientTypeBox is null)
            return;

        var kind = IsGradientKind(PaintKind) ? PaintKind : _lastGradientKind;
        _updating = true;
        try
        {
            foreach (var item in GradientTypeBox.Items)
            {
                if (item is ComboBoxItem comboItem
                    && comboItem.Tag is string tag
                    && string.Equals(tag, kind, StringComparison.OrdinalIgnoreCase))
                {
                    GradientTypeBox.SelectedItem = comboItem;
                    return;
                }
            }

            if (GradientTypeBox.Items.Count > 0)
                GradientTypeBox.SelectedIndex = 0;
        }
        finally
        {
            _updating = false;
        }
    }

    private void UpdateImageLabel()
    {
        if (ImageLabelText is null)
            return;

        ImageLabelText.Text = string.IsNullOrWhiteSpace(ImageLabel) ? "No image selected" : ImageLabel;
    }

    private void RebuildGradientStops()
    {
        GradientStops.Clear();
        if (GradientStopItems is not System.Collections.IEnumerable items)
        {
            GradientRamp?.SetStops(GradientStops);
            return;
        }

        var collected = new List<GradientStop>();
        foreach (var item in items)
        {
            if (item is GradientStop stop)
                collected.Add(stop);
        }

        bool canRemove = collected.Count > GradientStopOps.MinStopCount;
        int selected = Math.Clamp(SelectedStopIndex, 0, Math.Max(0, collected.Count - 1));
        for (int index = 0; index < collected.Count; index++)
        {
            GradientStop stop = collected[index];
            var color = EditorColorHex.ParseOrBlack(stop.Color);
            byte alpha = (byte)Math.Clamp(Math.Round(GradientStopOps.ClampOpacity(stop.Opacity) * 255d), 0, 255);
            var swatchColor = Color.FromArgb(alpha, color.R, color.G, color.B);
            GradientStops.Add(new InspectorColorSwatch(
                index,
                $"{color.R:X2}{color.G:X2}{color.B:X2}",
                swatchColor,
                stop.Position,
                stop.Opacity,
                canRemove,
                index == selected));
        }

        GradientRamp?.SetStops(GradientStops);
        if (GradientRamp is not null)
            GradientRamp.SelectedIndex = selected;
    }

    private void StopColor_FlyoutOpening(object sender, EventArgs e)
    {
        if (sender is InspectorColorField field)
            SelectedStopIndex = field.StopIndex;
    }

    private void StopColor_FlyoutOpenChanged(object sender, bool isOpen)
    {
        if (isOpen)
            _nestedStopColorFlyoutCount++;
        else
            _nestedStopColorFlyoutCount = Math.Max(0, _nestedStopColorFlyoutCount - 1);
    }

    private void StopColor_PreviewColor(object sender, Color color)
    {
        if (sender is InspectorColorField field)
            SelectedStopIndex = field.StopIndex;

        ApplyPickerColorToSelectedStop(color);
        LivePreviewColor?.Invoke(color);
    }

    private void StopColor_HexCommitted(object sender, string hex)
    {
        if (sender is InspectorColorField field)
            SelectedStopIndex = field.StopIndex;

        GradientStopHexChanged?.Invoke(this, (SelectedStopIndex, hex));
    }

    private void RememberGradientKind(string? kind)
    {
        if (IsGradientKind(kind))
            _lastGradientKind = kind!;
    }

    private static bool IsGradientKind(string? kind) =>
        string.Equals(kind, "linearGradient", StringComparison.OrdinalIgnoreCase)
        || string.Equals(kind, "radialGradient", StringComparison.OrdinalIgnoreCase)
        || string.Equals(kind, "angleGradient", StringComparison.OrdinalIgnoreCase)
        || string.Equals(kind, "diamondGradient", StringComparison.OrdinalIgnoreCase);
}
