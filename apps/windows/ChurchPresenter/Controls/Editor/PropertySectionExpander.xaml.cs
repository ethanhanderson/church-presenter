using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class PropertySectionExpander : UserControl
{
    public static readonly DependencyProperty SectionTitleProperty =
        DependencyProperty.Register(nameof(SectionTitle), typeof(string), typeof(PropertySectionExpander), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SectionContentProperty =
        DependencyProperty.Register(nameof(SectionContent), typeof(object), typeof(PropertySectionExpander), new PropertyMetadata(null));

    public static readonly DependencyProperty HeaderActionProperty =
        DependencyProperty.Register(nameof(HeaderAction), typeof(object), typeof(PropertySectionExpander), new PropertyMetadata(null));

    public static readonly DependencyProperty ShowTopDividerProperty =
        DependencyProperty.Register(nameof(ShowTopDivider), typeof(bool), typeof(PropertySectionExpander), new PropertyMetadata(true));

    public PropertySectionExpander()
    {
        InitializeComponent();
    }

    public string SectionTitle
    {
        get => (string)GetValue(SectionTitleProperty);
        set => SetValue(SectionTitleProperty, value);
    }

    public object? SectionContent
    {
        get => GetValue(SectionContentProperty);
        set => SetValue(SectionContentProperty, value);
    }

    public object? HeaderAction
    {
        get => GetValue(HeaderActionProperty);
        set => SetValue(HeaderActionProperty, value);
    }

    public bool ShowTopDivider
    {
        get => (bool)GetValue(ShowTopDividerProperty);
        set => SetValue(ShowTopDividerProperty, value);
    }
}
