using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class ColorPaintRow : UserControl
{
    public static readonly DependencyProperty ColorTextProperty =
        DependencyProperty.Register(nameof(ColorText), typeof(string), typeof(ColorPaintRow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PaintOpacityProperty =
        DependencyProperty.Register(nameof(PaintOpacity), typeof(double), typeof(ColorPaintRow), new PropertyMetadata(1d));

    public static readonly DependencyProperty IsPaintEnabledProperty =
        DependencyProperty.Register(nameof(IsPaintEnabled), typeof(bool), typeof(ColorPaintRow), new PropertyMetadata(true, OnIsPaintEnabledChanged));

    public static readonly DependencyProperty FieldAutomationIdProperty =
        DependencyProperty.Register(nameof(FieldAutomationId), typeof(string), typeof(ColorPaintRow), new PropertyMetadata(string.Empty, OnFieldAutomationIdChanged));

    public static readonly DependencyProperty ShowOpacityProperty =
        DependencyProperty.Register(nameof(ShowOpacity), typeof(bool), typeof(ColorPaintRow), new PropertyMetadata(true, OnShowOpacityChanged));

    public static readonly DependencyProperty ShowPaintToggleProperty =
        DependencyProperty.Register(nameof(ShowPaintToggle), typeof(bool), typeof(ColorPaintRow), new PropertyMetadata(true, OnShowPaintToggleChanged));

    private readonly InspectorPaintRowFocus _focus;

    public ColorPaintRow()
    {
        InitializeComponent();
        _focus = new InspectorPaintRowFocus(
            this,
            () => ColorField?.IsPickerOpen ?? false,
            () => ColorField?.NestedPopupOwnsEscape ?? false,
            EngageModel,
            () => { },
            () => ColorField?.ClosePicker(),
            ApplyChrome,
            () => ColorField.KeyboardFocusTarget);
        ColorField.FlyoutOpenChanged += (_, open) =>
        {
            if (!open)
                _focus.OnCustomizeSurfaceClosed();
        };
        ColorField.CustomizeEscapeRequested += (_, _) => _focus.DismissFromEscape();
        UpdateVisibilityIcon(IsPaintEnabled);
        UpdateOpacityVisibility(ShowOpacity);
        UpdatePaintToggleVisibility(ShowPaintToggle);
    }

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

    public bool ShowOpacity
    {
        get => (bool)GetValue(ShowOpacityProperty);
        set => SetValue(ShowOpacityProperty, value);
    }

    public bool ShowPaintToggle
    {
        get => (bool)GetValue(ShowPaintToggleProperty);
        set => SetValue(ShowPaintToggleProperty, value);
    }

    private static void OnIsPaintEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorPaintRow row)
            row.UpdateVisibilityIcon((bool)e.NewValue);
    }

    private static void OnFieldAutomationIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ColorPaintRow row || e.NewValue is not string id || string.IsNullOrEmpty(id))
            return;

        AutomationProperties.SetAutomationId(row.OpacityField, $"{id}Opacity");
        AutomationProperties.SetAutomationId(row.VisibilityButton, $"{id}Visibility");
    }

    private static void OnShowOpacityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorPaintRow row)
            row.UpdateOpacityVisibility((bool)e.NewValue);
    }

    private static void OnShowPaintToggleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorPaintRow row)
            row.UpdatePaintToggleVisibility((bool)e.NewValue);
    }

    private void VisibilityButton_Click(object sender, RoutedEventArgs e)
        => IsPaintEnabled = !IsPaintEnabled;

    private void EngageModel()
    {
        if (InspectorNumberScrubber.FindWorkspace(this) is not { } workspace)
            return;

        if (workspace.SelectedFillRowIndex >= 0
            || workspace.SelectedStrokeRowIndex >= 0
            || workspace.SelectedShadowRowIndex >= 0)
        {
            workspace.SelectFillRow(-1);
        }

        workspace.ClearSlideTransitionRowSelection();
    }

    private void ApplyChrome(bool selected)
    {
        InspectorPaintRowSelection.GoTo(this, RowChrome, selected);
        if (ColorField is not null && ColorField.ShowRowSelected != selected)
            ColorField.ShowRowSelected = selected;
    }

    private void UpdateVisibilityIcon(bool isVisible)
    {
        if (VisibilityIcon is null)
            return;

        VisibilityIcon.Glyph = isVisible ? "\uE890" : "\uED1A";
    }

    private void UpdateOpacityVisibility(bool show)
    {
        if (OpacityField is not null)
            OpacityField.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdatePaintToggleVisibility(bool show)
    {
        if (VisibilityButton is not null)
            VisibilityButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }
}
