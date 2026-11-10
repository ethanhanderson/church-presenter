using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Unified inspector color field: editable hex/kind text plus a preview swatch that opens the ColorPicker flyout (AUTH-083).
/// </summary>
public sealed partial class InspectorColorField : UserControl
{
    public static readonly DependencyProperty ColorTextProperty =
        DependencyProperty.Register(nameof(ColorText), typeof(string), typeof(InspectorColorField), new PropertyMetadata(string.Empty, OnDisplayChanged));

    public static readonly DependencyProperty PaintOpacityProperty =
        DependencyProperty.Register(nameof(PaintOpacity), typeof(double), typeof(InspectorColorField), new PropertyMetadata(1d, OnDisplayChanged));

    public static readonly DependencyProperty PaintKindProperty =
        DependencyProperty.Register(nameof(PaintKind), typeof(string), typeof(InspectorColorField), new PropertyMetadata("solid", OnDisplayChanged));

    public static readonly DependencyProperty AllowImageKindProperty =
        DependencyProperty.Register(nameof(AllowImageKind), typeof(bool), typeof(InspectorColorField), new PropertyMetadata(false));

    public static readonly DependencyProperty ShowKindTabsProperty =
        DependencyProperty.Register(nameof(ShowKindTabs), typeof(bool), typeof(InspectorColorField), new PropertyMetadata(true));

    public static readonly DependencyProperty GradientAngleProperty =
        DependencyProperty.Register(nameof(GradientAngle), typeof(double), typeof(InspectorColorField), new PropertyMetadata(90d, OnDisplayChanged));

    public static readonly DependencyProperty ImageLabelProperty =
        DependencyProperty.Register(nameof(ImageLabel), typeof(string), typeof(InspectorColorField), new PropertyMetadata(string.Empty, OnDisplayChanged));

    public static readonly DependencyProperty GradientStopItemsProperty =
        DependencyProperty.Register(nameof(GradientStopItems), typeof(object), typeof(InspectorColorField), new PropertyMetadata(null, OnDisplayChanged));

    public static readonly DependencyProperty ImagePathProperty =
        DependencyProperty.Register(nameof(ImagePath), typeof(string), typeof(InspectorColorField), new PropertyMetadata(string.Empty, OnDisplayChanged));

    public static readonly DependencyProperty PreviewRevisionProperty =
        DependencyProperty.Register(nameof(PreviewRevision), typeof(int), typeof(InspectorColorField), new PropertyMetadata(0, OnDisplayChanged));

    public static readonly DependencyProperty SelectedStopIndexProperty =
        DependencyProperty.Register(nameof(SelectedStopIndex), typeof(int), typeof(InspectorColorField), new PropertyMetadata(0));

    public static readonly DependencyProperty FieldAutomationIdProperty =
        DependencyProperty.Register(nameof(FieldAutomationId), typeof(string), typeof(InspectorColorField), new PropertyMetadata(string.Empty, OnFieldAutomationIdChanged));

    public static readonly DependencyProperty OpacityGeometryComponentProperty =
        DependencyProperty.Register(nameof(OpacityGeometryComponent), typeof(InspectorGeometryComponent), typeof(InspectorColorField), new PropertyMetadata(InspectorGeometryComponent.None));

    public static readonly DependencyProperty PreviewEntryIndexProperty =
        DependencyProperty.Register(nameof(PreviewEntryIndex), typeof(int), typeof(InspectorColorField), new PropertyMetadata(-1));

    public static readonly DependencyProperty StartInteractivePreviewProperty =
        DependencyProperty.Register(nameof(StartInteractivePreview), typeof(bool), typeof(InspectorColorField), new PropertyMetadata(true));

    public static readonly DependencyProperty ApplyAlphaToOpacityProperty =
        DependencyProperty.Register(nameof(ApplyAlphaToOpacity), typeof(bool), typeof(InspectorColorField), new PropertyMetadata(true));

    public static readonly DependencyProperty CompactProperty =
        DependencyProperty.Register(nameof(Compact), typeof(bool), typeof(InspectorColorField), new PropertyMetadata(false, OnCompactChanged));

    public static readonly DependencyProperty ShowRowSelectedProperty =
        DependencyProperty.Register(nameof(ShowRowSelected), typeof(bool), typeof(InspectorColorField), new PropertyMetadata(false, OnShowRowSelectedChanged));

    public static readonly DependencyProperty StopIndexProperty =
        DependencyProperty.Register(nameof(StopIndex), typeof(int), typeof(InspectorColorField), new PropertyMetadata(0));

    private bool _hideFromEditorClose;
    private bool _colorFlyoutOpen;
    private bool _ownsInteractivePreview;
    private bool _isEditingText;
    private EditorWorkspaceViewModel? _previewWorkspace;

    public InspectorColorField()
    {
        InitializeComponent();
        ColorEditor.AddHandler(UIElement.KeyDownEvent, new Microsoft.UI.Xaml.Input.KeyEventHandler(ColorEditor_KeyDown), true);
        Loaded += (_, _) => ApplyDensity();
        ActualThemeChanged += (_, _) => ApplyDensity();
        UpdateDisplay();
    }

    public event EventHandler? PickImageRequested;

    public event EventHandler? AddGradientStopRequested;

    public event EventHandler<double>? AddGradientStopAtRequested;

    public event EventHandler? ReverseGradientRequested;

    public event EventHandler? RotateGradientRequested;

    public event EventHandler<int>? RemoveGradientStopRequested;

    public event EventHandler<(int Index, double Position)>? GradientStopPositionChanged;

    public event EventHandler<(int Index, double Opacity)>? GradientStopOpacityChanged;

    public event EventHandler<(int Index, string Hex)>? GradientStopHexChanged;

    public event EventHandler<Color>? PreviewColor;

    public event EventHandler<bool>? FlyoutOpenChanged;

    public event EventHandler? FlyoutOpening;

    public event EventHandler<string>? HexCommitted;

    public event EventHandler<bool>? SelectionActiveChanged;

    public event EventHandler? CustomizeEscapeRequested;

    internal bool IsSelectionActive { get; private set; }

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

    public bool ShowKindTabs
    {
        get => (bool)GetValue(ShowKindTabsProperty);
        set => SetValue(ShowKindTabsProperty, value);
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

    public string ImagePath
    {
        get => (string)GetValue(ImagePathProperty);
        set => SetValue(ImagePathProperty, value);
    }

    public int PreviewRevision
    {
        get => (int)GetValue(PreviewRevisionProperty);
        set => SetValue(PreviewRevisionProperty, value);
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

    public InspectorGeometryComponent OpacityGeometryComponent
    {
        get => (InspectorGeometryComponent)GetValue(OpacityGeometryComponentProperty);
        set => SetValue(OpacityGeometryComponentProperty, value);
    }

    public int PreviewEntryIndex
    {
        get => (int)GetValue(PreviewEntryIndexProperty);
        set => SetValue(PreviewEntryIndexProperty, value);
    }

    public bool StartInteractivePreview
    {
        get => (bool)GetValue(StartInteractivePreviewProperty);
        set => SetValue(StartInteractivePreviewProperty, value);
    }

    public bool ApplyAlphaToOpacity
    {
        get => (bool)GetValue(ApplyAlphaToOpacityProperty);
        set => SetValue(ApplyAlphaToOpacityProperty, value);
    }

    public bool Compact
    {
        get => (bool)GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    public bool ShowRowSelected
    {
        get => (bool)GetValue(ShowRowSelectedProperty);
        set => SetValue(ShowRowSelectedProperty, value);
    }

    public int StopIndex
    {
        get => (int)GetValue(StopIndexProperty);
        set => SetValue(StopIndexProperty, value);
    }

    internal bool KeepHostFlyoutOpen =>
        ColorFlyout.IsOpen || ColorEditor.KeepHostFlyoutOpen;

    internal bool IsPickerOpen => _colorFlyoutOpen || ColorFlyout is { IsOpen: true };

    internal bool NestedPopupOwnsEscape => IsPickerOpen && ColorEditor.HasNestedPopup;

    internal Control? KeyboardFocusTarget =>
        ValueBox is { Visibility: Visibility.Visible, IsTabStop: true } ? ValueBox : SwatchButton;

    internal void OpenPicker() => ColorFlyout.ShowAt(SwatchButton);

    internal void ClosePicker()
    {
        if (ColorFlyout is not { IsOpen: true })
            return;

        _hideFromEditorClose = true;
        ColorFlyout.Hide();
    }

    private void ColorEditor_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Handled || e.Key != Windows.System.VirtualKey.Escape || CustomizeEscapeRequested is null)
            return;

        if (ColorEditor.HasNestedPopup)
            return;

        CustomizeEscapeRequested.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    public void ApplyLivePreview(Color color, int? stopIndex = null)
    {
        SwatchBorder.ApplyLiveColor(color, stopIndex ?? SelectedStopIndex);
        UpdateLiveSolidCaption(color);
    }

    private static void OnDisplayChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorField field)
            field.UpdateDisplay();
    }

    private static void OnCompactChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorField field)
            field.ApplyDensity();
    }

    private static void OnShowRowSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorColorField field)
            field.UpdateSelectionChrome();
    }

    private static void OnFieldAutomationIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not InspectorColorField field || e.NewValue is not string id || string.IsNullOrEmpty(id))
            return;

        AutomationProperties.SetAutomationId(field.SwatchButton, $"{id}Swatch");
        AutomationProperties.SetAutomationId(field.SwatchBorder, $"{id}SwatchPreview");
        AutomationProperties.SetAutomationId(field.ValueBox, $"{id}Color");
        AutomationProperties.SetAutomationId(field.KindLabel, $"{id}Kind");
    }

    private void ApplyDensity()
    {
        if (HostBorder is null || ValueBox is null || KindLabel is null || SwatchButton is null || SwatchBorder is null)
            return;

        VisualStateManager.GoToState(this, Compact ? "CompactDensity" : "DefaultDensity", false);
        if (Compact)
        {
            HostBorder.MinHeight = 24;
            HostBorder.Padding = new Thickness(6, 2, 6, 2);
            HostBorder.CornerRadius = new CornerRadius(4);
            ValueBox.FontSize = 12;
            KindLabel.FontSize = 12;
            SwatchButton.CornerRadius = new CornerRadius(3);
            SwatchBorder.CornerRadius = new CornerRadius(3);
            return;
        }

        HostBorder.ClearValue(FrameworkElement.MinHeightProperty);
        HostBorder.ClearValue(Border.PaddingProperty);
        HostBorder.ClearValue(Border.CornerRadiusProperty);
        ValueBox.ClearValue(TextBox.FontSizeProperty);
        KindLabel.ClearValue(TextBlock.FontSizeProperty);
        SwatchButton.ClearValue(Control.CornerRadiusProperty);
        SwatchBorder.ClearValue(Grid.CornerRadiusProperty);
    }

    private void ColorFlyout_Opening(object sender, object e)
    {
        FlyoutOpening?.Invoke(this, EventArgs.Empty);
        FlyoutOpenChanged?.Invoke(this, true);
        _colorFlyoutOpen = true;
        UpdateSelectionChrome();
        if (StartInteractivePreview)
            BeginInspectorColorPreview();

        ColorEditor.BeginSwatchSeed();
        ColorEditor.AllowImageKind = AllowImageKind;
        ColorEditor.ShowKindTabs = ShowKindTabs;
        ColorEditor.PaintKind = ShowKindTabs ? PaintKind : "solid";
        ColorEditor.PaintOpacity = PaintOpacity;
        ColorEditor.GradientAngle = GradientAngle;
        ColorEditor.GradientStopItems = GradientStopItems;
        ColorEditor.ImageLabel = ImageLabel;
        ColorEditor.SelectedStopIndex = SelectedStopIndex;
        ColorEditor.ColorText = NormalizeHex(ColorText);
        ColorEditor.SynchronizeFromBoundValues();
        ColorEditor.LivePreviewColor = OnLivePreviewColor;
    }

    private void ColorFlyout_Opened(object sender, object e)
        => ColorEditor.EndSwatchSeed();

    private void ColorFlyout_Closed(object sender, object e)
    {
        _hideFromEditorClose = false;
        ColorEditor.FlushPickerToBindings();
        ColorEditor.LivePreviewColor = null;
        ColorEditor.BeginSwatchSeed();
        if (StartInteractivePreview)
        {
            EndInspectorColorPreview();
            _previewWorkspace = null;
        }

        FlyoutOpenChanged?.Invoke(this, false);
        _colorFlyoutOpen = false;
        UpdateDisplay();
        UpdateSelectionChrome();
    }

    private void ColorFlyout_Closing(FlyoutBase sender, FlyoutBaseClosingEventArgs args)
    {
        if (_hideFromEditorClose)
        {
            _hideFromEditorClose = false;
            return;
        }

        if (ColorEditor.KeepHostFlyoutOpen)
            args.Cancel = true;
    }

    private void ColorEditor_CloseRequested(object sender, EventArgs e)
    {
        _hideFromEditorClose = true;
        ColorFlyout.Hide();
    }

    private void ColorEditor_PickImageRequested(object sender, EventArgs e)
        => PickImageRequested?.Invoke(this, EventArgs.Empty);

    private void ColorEditor_AddGradientStopRequested(object sender, EventArgs e)
        => AddGradientStopRequested?.Invoke(this, EventArgs.Empty);

    private void ColorEditor_AddGradientStopAtRequested(object sender, double position)
        => AddGradientStopAtRequested?.Invoke(this, position);

    private void ColorEditor_ReverseGradientRequested(object sender, EventArgs e)
        => ReverseGradientRequested?.Invoke(this, EventArgs.Empty);

    private void ColorEditor_RotateGradientRequested(object sender, EventArgs e)
        => RotateGradientRequested?.Invoke(this, EventArgs.Empty);

    private void ColorEditor_RemoveGradientStopRequested(object sender, int stopIndex)
        => RemoveGradientStopRequested?.Invoke(this, stopIndex);

    private void ColorEditor_GradientStopPositionChanged(object sender, (int Index, double Position) e)
        => GradientStopPositionChanged?.Invoke(this, e);

    private void ColorEditor_GradientStopOpacityChanged(object sender, (int Index, double Opacity) e)
        => GradientStopOpacityChanged?.Invoke(this, e);

    private void ColorEditor_GradientStopHexChanged(object sender, (int Index, string Hex) e)
        => GradientStopHexChanged?.Invoke(this, e);

    private void ValueBox_GotFocus(object sender, RoutedEventArgs e)
    {
        _isEditingText = !ValueBox.IsReadOnly;
        UpdateSelectionChrome();
    }

    private void ValueBox_LostFocus(object sender, RoutedEventArgs e)
    {
        CommitHex();
        _isEditingText = false;
        UpdateDisplay();
        UpdateSelectionChrome();
    }

    private void ValueBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter)
            return;

        CommitHex();
        e.Handled = true;
    }

    private void KindLabel_Tapped(object sender, TappedRoutedEventArgs e)
    {
        ColorFlyout.ShowAt(SwatchButton);
        e.Handled = true;
    }

    private void CommitHex()
    {
        if (ValueBox.Visibility != Visibility.Visible || ValueBox.IsReadOnly)
            return;

        if (!EditorColorHex.TryParse(ValueBox.Text, out var color))
        {
            UpdateDisplay();
            return;
        }

        string formatted = EditorColorHex.FormatRgb(color);
        HexCommitted?.Invoke(this, formatted);
        if (StartInteractivePreview && !string.Equals(ColorText, formatted, StringComparison.OrdinalIgnoreCase))
            ColorText = formatted;
    }

    private void UpdateDisplay()
    {
        if (ValueBox is null || KindLabel is null || _isEditingText)
            return;

        if (TryGetKindLabel(PaintKind, out string label))
        {
            KindLabel.Text = string.Equals(label, "Image", StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(ImageLabel)
                ? ImageLabel
                : label;
            KindLabel.Visibility = Visibility.Visible;
            ValueBox.Visibility = Visibility.Collapsed;
            ValueBox.IsTabStop = false;
            ValueBox.IsReadOnly = true;
            return;
        }

        KindLabel.Visibility = Visibility.Collapsed;
        ValueBox.Visibility = Visibility.Visible;
        ValueBox.IsTabStop = true;
        ValueBox.IsReadOnly = false;
        ValueBox.Text = EditorColorHex.FormatDisplay(ColorText);
    }

    private void UpdateSelectionChrome()
    {
        bool selected = ShowRowSelected
            || _colorFlyoutOpen
            || ValueBox is { Visibility: Visibility.Visible, FocusState: not FocusState.Unfocused };

        string state = !selected
            ? "Unfocused"
            : Compact ? "InputFocused" : "RowFieldSelected";
        VisualStateManager.GoToState(this, state, true);

        if (IsSelectionActive == selected)
            return;

        IsSelectionActive = selected;
        SelectionActiveChanged?.Invoke(this, selected);
    }

    private static bool TryGetKindLabel(string? kind, out string label)
    {
        if (string.Equals(kind, "image", StringComparison.OrdinalIgnoreCase))
        {
            label = "Image";
            return true;
        }

        if (string.Equals(kind, "linearGradient", StringComparison.OrdinalIgnoreCase))
        {
            label = "Linear";
            return true;
        }

        if (string.Equals(kind, "radialGradient", StringComparison.OrdinalIgnoreCase))
        {
            label = "Radial";
            return true;
        }

        if (string.Equals(kind, "angleGradient", StringComparison.OrdinalIgnoreCase))
        {
            label = "Angular";
            return true;
        }

        if (string.Equals(kind, "diamondGradient", StringComparison.OrdinalIgnoreCase))
        {
            label = "Diamond";
            return true;
        }

        label = string.Empty;
        return false;
    }

    private void UpdateLiveSolidCaption(Color color)
    {
        if (ValueBox is null || _isEditingText)
            return;

        var kind = PaintKind ?? "solid";
        if (ObjectFillKindExtensions.IsGradient(ObjectFillKindExtensions.Parse(kind))
            || string.Equals(kind, "image", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ValueBox.Text = EditorColorHex.FormatDisplay(EditorColorHex.FormatRgb(color));
    }

    private void BeginInspectorColorPreview()
    {
        if (InspectorNumberScrubber.FindWorkspace(this) is not EditorWorkspaceViewModel workspace)
            return;

        _previewWorkspace = workspace;
        bool already = workspace.IsInteractiveGeometryPreview;
        workspace.BeginInteractiveGeometryPreview();
        if (OpacityGeometryComponent is not InspectorGeometryComponent.None)
            workspace.ArmInteractivePaintPreview(OpacityGeometryComponent, PreviewEntryIndex);

        _ownsInteractivePreview = !already && workspace.IsInteractiveGeometryPreview;
    }

    private void EndInspectorColorPreview()
    {
        if (!_ownsInteractivePreview)
            return;

        _ownsInteractivePreview = false;
        InspectorNumberScrubber.FindWorkspace(this)?.EndInteractiveGeometryPreview();
    }

    private void OnLivePreviewColor(Color color)
    {
        SwatchBorder.ApplyLiveColor(color, SelectedStopIndex);
        UpdateLiveSolidCaption(color);
        PreviewColor?.Invoke(this, color);

        if (!StartInteractivePreview || _previewWorkspace is not { } workspace)
            return;

        string hex = EditorColorHex.FormatRgb(color);
        double opacity = EditorNumericPrecision.RoundOpacityUnit(color.A / 255d);
        int index = PreviewEntryIndex;
        if (OpacityGeometryComponent is InspectorGeometryComponent.StrokeOpacity
            or InspectorGeometryComponent.StrokeWidth)
        {
            workspace.PreviewStrokePaintAt(index, hex, opacity);
            return;
        }

        if (OpacityGeometryComponent is InspectorGeometryComponent.FillOpacity)
        {
            workspace.PreviewFillPaintAt(index, hex, opacity);
            return;
        }

        if (!string.IsNullOrEmpty(FieldAutomationId))
            workspace.PreviewInspectorColorField(FieldAutomationId, hex, opacity, ApplyAlphaToOpacity);
    }

    private static string NormalizeHex(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "#FFFFFF";

        var trimmed = text.Trim();
        return trimmed.StartsWith('#') ? trimmed : $"#{trimmed.TrimStart('#')}";
    }
}
