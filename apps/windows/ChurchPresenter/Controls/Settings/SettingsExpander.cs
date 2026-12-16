using System.Collections.ObjectModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace ChurchPresenter.Controls;

/// <summary>
/// A settings row that expands to show more rows. It composes a WinUI <see cref="Expander"/>: the header is laid out
/// like a <see cref="SettingsCard"/> (icon, header, description, and <see cref="Content"/> on the right),
/// and the expanded area lists <see cref="Items"/> (or <see cref="ItemsSource"/> with <see cref="ItemTemplate"/>)
/// followed by <see cref="ItemsFooter"/>. The template is the implicit style in <c>Controls/Settings/SettingsControls.xaml</c>;
/// it gives every <see cref="SettingsCard"/> in the expanded area the nested-row style.
/// </summary>
[ContentProperty(Name = nameof(Content))]
public sealed partial class SettingsExpander : Control
{
    /// <summary>Identifies the <see cref="Content"/> property.</summary>
    public static readonly DependencyProperty ContentProperty =
        DependencyProperty.Register(nameof(Content), typeof(object), typeof(SettingsExpander), new PropertyMetadata(null));

    /// <summary>Identifies the <see cref="Header"/> property.</summary>
    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(object), typeof(SettingsExpander), new PropertyMetadata(null, OnHeaderChanged));

    /// <summary>Identifies the <see cref="Description"/> property.</summary>
    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(object), typeof(SettingsExpander), new PropertyMetadata(null));

    /// <summary>Identifies the <see cref="HeaderIcon"/> property.</summary>
    public static readonly DependencyProperty HeaderIconProperty =
        DependencyProperty.Register(nameof(HeaderIcon), typeof(IconElement), typeof(SettingsExpander), new PropertyMetadata(null));

    /// <summary>Identifies the <see cref="IsExpanded"/> property.</summary>
    public static readonly DependencyProperty IsExpandedProperty =
        DependencyProperty.Register(nameof(IsExpanded), typeof(bool), typeof(SettingsExpander), new PropertyMetadata(false));

    /// <summary>Identifies the <see cref="ItemsSource"/> property.</summary>
    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(nameof(ItemsSource), typeof(object), typeof(SettingsExpander), new PropertyMetadata(null, OnItemsSourceChanged));

    /// <summary>Identifies the <see cref="ItemTemplate"/> property.</summary>
    public static readonly DependencyProperty ItemTemplateProperty =
        DependencyProperty.Register(nameof(ItemTemplate), typeof(DataTemplate), typeof(SettingsExpander), new PropertyMetadata(null));

    /// <summary>Identifies the <see cref="ItemsFooter"/> property.</summary>
    public static readonly DependencyProperty ItemsFooterProperty =
        DependencyProperty.Register(nameof(ItemsFooter), typeof(object), typeof(SettingsExpander), new PropertyMetadata(null));

    // The header card ends 60 px from the right edge (chevron 32 + margins 20 and 8); the right-side control ends 44 px
    // from it. The card already covers this 16 px, so its right padding is the control width less 16.
    private const double HeaderContentGap = 16;

    private Expander? _expander;
    private ItemsControl? _itemsHost;
    private SettingsCard? _headerCard;
    private FrameworkElement? _headerContent;

    /// <summary>Creates a collapsed expander with an empty <see cref="Items"/> list.</summary>
    public SettingsExpander()
    {
        Items = new ObservableCollection<object>();
        IsTabStop = false;
    }

    /// <summary>Gets or sets the control on the right of the header row (for example a ToggleSwitch or a Button).</summary>
    /// <remarks>
    /// Ensures: the control is drawn over the header row, outside the Expander's toggle button, and the header text
    /// stops before it. A Button inside the toggle button failed XAML measure (E_INVALIDARG) and stopped the app,
    /// and a control inside a button is also not reachable as a separate UI Automation element.
    /// </remarks>
    public object? Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    /// <summary>Gets or sets the primary text (or element) of the header row.</summary>
    /// <remarks>Ensures: a string header is also the UI Automation name of the inner <see cref="Expander"/>.</remarks>
    public object? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary>Gets or sets the secondary text (or element) under the header. Null hides the description line.</summary>
    public object? Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>Gets or sets the 20 px icon left of the header.</summary>
    public IconElement? HeaderIcon
    {
        get => (IconElement?)GetValue(HeaderIconProperty);
        set => SetValue(HeaderIconProperty, value);
    }

    /// <summary>Gets or sets whether the expanded area is shown. Follows the user's toggles.</summary>
    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>Gets the fixed rows of the expanded area. Used when <see cref="ItemsSource"/> is null.</summary>
    public IList<object> Items { get; }

    /// <summary>Gets or sets a data source for the expanded rows. When not null, it replaces <see cref="Items"/>.</summary>
    /// <remarks>Requires: each generated row is a <see cref="SettingsCard"/> through <see cref="ItemTemplate"/> to get the nested-row look.</remarks>
    public object? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    /// <summary>Gets or sets the template for each item of <see cref="ItemsSource"/>.</summary>
    public DataTemplate? ItemTemplate
    {
        get => (DataTemplate?)GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    /// <summary>Gets or sets a row shown after all items (for example an "Add" card).</summary>
    public object? ItemsFooter
    {
        get => GetValue(ItemsFooterProperty);
        set => SetValue(ItemsFooterProperty, value);
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _expander = GetTemplateChild("PART_Expander") as Expander;
        _itemsHost = GetTemplateChild("PART_ItemsHost") as ItemsControl;
        _headerCard = GetTemplateChild("PART_HeaderCard") as SettingsCard;
        if (_headerContent is not null)
            _headerContent.SizeChanged -= HeaderContent_SizeChanged;

        _headerContent = GetTemplateChild("PART_HeaderContent") as FrameworkElement;
        if (_headerContent is not null)
            _headerContent.SizeChanged += HeaderContent_SizeChanged;

        UpdateItemsHost();
        UpdateAutomationName();
    }

    private void HeaderContent_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateHeaderInset();

    // The right-side control floats over the header row, so the header card keeps its width free.
    private void UpdateHeaderInset()
    {
        if (_headerCard is null || _headerContent is null)
            return;

        Thickness padding = _headerCard.Padding;
        double right = Math.Max(0, _headerContent.ActualWidth - HeaderContentGap);
        _headerCard.Padding = new Thickness(padding.Left, padding.Top, right, padding.Bottom);
    }

    private static void OnHeaderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SettingsExpander)d).UpdateAutomationName();

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SettingsExpander)d).UpdateItemsHost();

    private void UpdateItemsHost()
    {
        if (_itemsHost is not null)
            _itemsHost.ItemsSource = ItemsSource ?? Items;
    }

    // The header is a card, not a string, so the Expander cannot name itself from its content.
    private void UpdateAutomationName()
    {
        if (_expander is null)
            return;

        string? name = AutomationProperties.GetName(this);
        if (string.IsNullOrEmpty(name))
            name = Header as string;

        AutomationProperties.SetName(_expander, name ?? string.Empty);
    }
}
