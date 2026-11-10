using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorLayerPaintRow : UserControl
{
    public static readonly DependencyProperty ColorTextProperty =
        DependencyProperty.Register(nameof(ColorText), typeof(string), typeof(InspectorLayerPaintRow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PaintOpacityProperty =
        DependencyProperty.Register(nameof(PaintOpacity), typeof(double), typeof(InspectorLayerPaintRow), new PropertyMetadata(1d));

    public static readonly DependencyProperty IsPaintEnabledProperty =
        DependencyProperty.Register(nameof(IsPaintEnabled), typeof(bool), typeof(InspectorLayerPaintRow), new PropertyMetadata(true, OnIsPaintEnabledChanged));

    public static readonly DependencyProperty FieldAutomationIdProperty =
        DependencyProperty.Register(nameof(FieldAutomationId), typeof(string), typeof(InspectorLayerPaintRow), new PropertyMetadata(string.Empty, OnFieldAutomationIdChanged));

    public static readonly DependencyProperty OpacityGeometryComponentProperty =
        DependencyProperty.Register(
            nameof(OpacityGeometryComponent),
            typeof(InspectorGeometryComponent),
            typeof(InspectorLayerPaintRow),
            new PropertyMetadata(InspectorGeometryComponent.None));

    public static readonly DependencyProperty PaintKindProperty =
        DependencyProperty.Register(nameof(PaintKind), typeof(string), typeof(InspectorLayerPaintRow), new PropertyMetadata("solid"));

    public static readonly DependencyProperty AllowImageKindProperty =
        DependencyProperty.Register(nameof(AllowImageKind), typeof(bool), typeof(InspectorLayerPaintRow), new PropertyMetadata(false));

    public static readonly DependencyProperty ShowKindTabsProperty =
        DependencyProperty.Register(nameof(ShowKindTabs), typeof(bool), typeof(InspectorLayerPaintRow), new PropertyMetadata(true));

    public static readonly DependencyProperty GradientAngleProperty =
        DependencyProperty.Register(nameof(GradientAngle), typeof(double), typeof(InspectorLayerPaintRow), new PropertyMetadata(90d));

    public static readonly DependencyProperty ImageLabelProperty =
        DependencyProperty.Register(nameof(ImageLabel), typeof(string), typeof(InspectorLayerPaintRow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty GradientStopItemsProperty =
        DependencyProperty.Register(nameof(GradientStopItems), typeof(object), typeof(InspectorLayerPaintRow), new PropertyMetadata(null));

    public static readonly DependencyProperty ImagePathProperty =
        DependencyProperty.Register(nameof(ImagePath), typeof(string), typeof(InspectorLayerPaintRow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PreviewRevisionProperty =
        DependencyProperty.Register(nameof(PreviewRevision), typeof(int), typeof(InspectorLayerPaintRow), new PropertyMetadata(0));

    public static readonly DependencyProperty SelectedStopIndexProperty =
        DependencyProperty.Register(nameof(SelectedStopIndex), typeof(int), typeof(InspectorLayerPaintRow), new PropertyMetadata(0));

    public static readonly DependencyProperty PreviewEntryIndexProperty =
        DependencyProperty.Register(nameof(PreviewEntryIndex), typeof(int), typeof(InspectorLayerPaintRow), new PropertyMetadata(-1));

    public static readonly DependencyProperty IsRowSelectedProperty =
        DependencyProperty.Register(nameof(IsRowSelected), typeof(bool), typeof(InspectorLayerPaintRow), new PropertyMetadata(false, OnIsRowSelectedChanged));

    private readonly InspectorPaintRowFocus _focus;
    private bool _chromeReady;
    private bool _auxiliaryOpen;
    private Func<bool>? _auxiliaryNestedOwnsEscape;
    private Action? _auxiliaryClose;

    public InspectorLayerPaintRow()
    {
        InitializeComponent();
        _focus = new InspectorPaintRowFocus(
            this,
            CustomizeOpen,
            NestedPopupOwnsEscape,
            () => RowActivateRequested?.Invoke(this, EventArgs.Empty),
            () => RowDismissRequested?.Invoke(this, EventArgs.Empty),
            CloseCustomize,
            ApplyChrome,
            () => ColorField.KeyboardFocusTarget);
        ColorField.FlyoutOpenChanged += (_, open) =>
        {
            if (!open)
                _focus.OnCustomizeSurfaceClosed();
        };
        ColorField.CustomizeEscapeRequested += (_, _) => _focus.DismissFromEscape();
        UpdateVisibilityIcon(IsPaintEnabled);
        _chromeReady = true;
        if (IsRowSelected)
            _focus.NoteModelSelected();
    }

    public event EventHandler? RemoveRequested;

    public event EventHandler? RowActivateRequested;

    public event EventHandler? RowDismissRequested;

    public event EventHandler? PickImageRequested;

    public event EventHandler? AddGradientStopRequested;

    public event EventHandler<double>? AddGradientStopAtRequested;

    public event EventHandler? ReverseGradientRequested;

    public event EventHandler? RotateGradientRequested;

    public event EventHandler<int>? RemoveGradientStopRequested;

    public event EventHandler<(int Index, double Position)>? GradientStopPositionChanged;

    public event EventHandler<(int Index, double Opacity)>? GradientStopOpacityChanged;

    public event EventHandler<(int Index, string Hex)>? GradientStopHexChanged;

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

    public bool IsPaintEnabled
    {
        get => (bool)GetValue(IsPaintEnabledProperty);
        set => SetValue(IsPaintEnabledProperty, value);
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

    public int PreviewEntryIndex
    {
        get => (int)GetValue(PreviewEntryIndexProperty);
        set => SetValue(PreviewEntryIndexProperty, value);
    }

    public bool IsRowSelected
    {
        get => (bool)GetValue(IsRowSelectedProperty);
        set => SetValue(IsRowSelectedProperty, value);
    }

    private static void OnFieldAutomationIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not InspectorLayerPaintRow row || e.NewValue is not string id || string.IsNullOrEmpty(id))
            return;

        AutomationProperties.SetAutomationId(row.OpacityField, $"{id}Opacity");
        AutomationProperties.SetAutomationId(row.VisibilityButton, $"{id}Visibility");
        AutomationProperties.SetAutomationId(row.RemoveButton, $"{id}Remove");
    }

    private void ColorField_PickImageRequested(object sender, EventArgs e)
        => PickImageRequested?.Invoke(this, EventArgs.Empty);

    private void ColorField_AddGradientStopRequested(object sender, EventArgs e)
        => AddGradientStopRequested?.Invoke(this, EventArgs.Empty);

    private void ColorField_AddGradientStopAtRequested(object sender, double position)
        => AddGradientStopAtRequested?.Invoke(this, position);

    private void ColorField_ReverseGradientRequested(object sender, EventArgs e)
        => ReverseGradientRequested?.Invoke(this, EventArgs.Empty);

    private void ColorField_RotateGradientRequested(object sender, EventArgs e)
        => RotateGradientRequested?.Invoke(this, EventArgs.Empty);

    private void ColorField_RemoveGradientStopRequested(object sender, int stopIndex)
        => RemoveGradientStopRequested?.Invoke(this, stopIndex);

    private void ColorField_GradientStopPositionChanged(object sender, (int Index, double Position) e)
        => GradientStopPositionChanged?.Invoke(this, e);

    private void ColorField_GradientStopOpacityChanged(object sender, (int Index, double Opacity) e)
        => GradientStopOpacityChanged?.Invoke(this, e);

    private void ColorField_GradientStopHexChanged(object sender, (int Index, string Hex) e)
        => GradientStopHexChanged?.Invoke(this, e);

    internal void SetAuxiliaryCustomize(bool open, Func<bool>? nestedOwnsEscape, Action? close)
    {
        _auxiliaryOpen = open;
        _auxiliaryNestedOwnsEscape = nestedOwnsEscape;
        _auxiliaryClose = close;
        if (open)
            _focus.NoteModelSelected();
        else
            _focus.OnCustomizeSurfaceClosed();
    }

    internal void DismissFromEscape() => _focus.DismissFromEscape();

    private bool CustomizeOpen() =>
        (ColorField?.IsPickerOpen ?? false) || _auxiliaryOpen;

    private bool NestedPopupOwnsEscape() =>
        (ColorField?.NestedPopupOwnsEscape ?? false)
        || (_auxiliaryNestedOwnsEscape?.Invoke() ?? false);

    private void CloseCustomize()
    {
        ColorField?.ClosePicker();
        _auxiliaryClose?.Invoke();
    }

    private void ApplyChrome(bool selected)
    {
        InspectorPaintRowSelection.GoTo(this, RowChrome, selected);
        if (ColorField is not null && ColorField.ShowRowSelected != selected)
            ColorField.ShowRowSelected = selected;
    }

    private static void OnIsRowSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not InspectorLayerPaintRow row || !row._chromeReady)
            return;

        if (e.NewValue is true)
            row._focus.NoteModelSelected();
        else
            row._focus.NoteModelCleared();
    }

    private void RemoveButton_Click(object sender, RoutedEventArgs e)
        => RemoveRequested?.Invoke(this, EventArgs.Empty);

    private void VisibilityButton_Click(object sender, RoutedEventArgs e)
        => IsPaintEnabled = !IsPaintEnabled;

    private static void OnIsPaintEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorLayerPaintRow row && e.NewValue is bool enabled)
            row.UpdateVisibilityIcon(enabled);
    }

    private void UpdateVisibilityIcon(bool isEnabled)
    {
        if (VisibilityIcon is null)
            return;

        VisibilityIcon.Glyph = isEnabled ? "\uE890" : "\uED1A";
    }
}
