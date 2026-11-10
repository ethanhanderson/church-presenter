using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class PrefixedComboField : UserControl
{
    public static readonly DependencyProperty PrefixIconProperty =
        DependencyProperty.Register(nameof(PrefixIcon), typeof(string), typeof(PrefixedComboField), new PropertyMetadata(string.Empty, OnPrefixChanged));

    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(nameof(ItemsSource), typeof(object), typeof(PrefixedComboField), new PropertyMetadata(null));

    public static readonly DependencyProperty SelectedItemProperty =
        DependencyProperty.Register(nameof(SelectedItem), typeof(object), typeof(PrefixedComboField), new PropertyMetadata(null));

    public static readonly DependencyProperty ItemTemplateProperty =
        DependencyProperty.Register(nameof(ItemTemplate), typeof(DataTemplate), typeof(PrefixedComboField), new PropertyMetadata(null));

    public static readonly DependencyProperty FieldAutomationIdProperty =
        DependencyProperty.Register(nameof(FieldAutomationId), typeof(string), typeof(PrefixedComboField), new PropertyMetadata(string.Empty, OnAutomationIdChanged));

    public PrefixedComboField()
    {
        InitializeComponent();
        ApplyPrefixPresentation();
        Loaded += (_, _) => ApplyPrefixPresentation();
    }

    public string PrefixIcon
    {
        get => (string)GetValue(PrefixIconProperty);
        set => SetValue(PrefixIconProperty, value);
    }

    public object? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public DataTemplate? ItemTemplate
    {
        get => (DataTemplate?)GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    public string FieldAutomationId
    {
        get => (string)GetValue(FieldAutomationIdProperty);
        set => SetValue(FieldAutomationIdProperty, value);
    }

    private static void OnPrefixChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PrefixedComboField field)
            field.ApplyPrefixPresentation();
    }

    private static void OnAutomationIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PrefixedComboField field || e.NewValue is not string id || string.IsNullOrEmpty(id))
            return;

        AutomationProperties.SetAutomationId(field.ValueBox, id);
    }

    private void ApplyPrefixPresentation()
    {
        if (PrefixIconElement is null || PrefixHost is null || ValueBox is null)
            return;

        bool hasIcon = !string.IsNullOrEmpty(PrefixIcon);
        PrefixHost.Visibility = hasIcon ? Visibility.Visible : Visibility.Collapsed;
        PrefixIconElement.Visibility = hasIcon ? Visibility.Visible : Visibility.Collapsed;
        ValueBox.SetValue(Grid.ColumnProperty, hasIcon ? 1 : 0);
        if (hasIcon)
            ValueBox.ClearValue(Grid.ColumnSpanProperty);
        else
            ValueBox.SetValue(Grid.ColumnSpanProperty, 2);
    }
}
