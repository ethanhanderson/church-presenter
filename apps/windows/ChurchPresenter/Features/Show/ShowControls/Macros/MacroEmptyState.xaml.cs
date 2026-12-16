using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

/// <summary>
/// The empty state of a macro list or panel (the macro editor, the Macros panel, and the Action Palette): an icon, a short title, one line on
/// what the area is for, and an optional action such as New Macro. Pure view: the owner sets the text and decides when it shows.
/// </summary>
public sealed partial class MacroEmptyState : UserControl
{
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(MacroEmptyState), new PropertyMetadata("\uE945"));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(MacroEmptyState), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty MessageProperty =
        DependencyProperty.Register(nameof(Message), typeof(string), typeof(MacroEmptyState), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ActionProperty =
        DependencyProperty.Register(nameof(Action), typeof(object), typeof(MacroEmptyState), new PropertyMetadata(null));

    public static readonly DependencyProperty CircleSizeProperty =
        DependencyProperty.Register(nameof(CircleSize), typeof(double), typeof(MacroEmptyState), new PropertyMetadata(48.0));

    public static readonly DependencyProperty IconSizeProperty =
        DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(MacroEmptyState), new PropertyMetadata(20.0));

    public static readonly DependencyProperty TextWidthProperty =
        DependencyProperty.Register(nameof(TextWidth), typeof(double), typeof(MacroEmptyState), new PropertyMetadata(280.0));

    public MacroEmptyState() => InitializeComponent();

    /// <summary>The Segoe Fluent glyph in the circle.</summary>
    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <summary>What is missing, in a few words (for example "No actions yet").</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>One sentence on what the area is for or what to do next; hidden when empty.</summary>
    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>An optional control under the text, such as a button; hidden when null.</summary>
    public object? Action
    {
        get => GetValue(ActionProperty);
        set => SetValue(ActionProperty, value);
    }

    /// <summary>The circle diameter (48 by default; smaller in a narrow panel).</summary>
    public double CircleSize
    {
        get => (double)GetValue(CircleSizeProperty);
        set => SetValue(CircleSizeProperty, value);
    }

    /// <summary>The glyph size (20 by default).</summary>
    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    /// <summary>The widest the text may run before it wraps (280 by default).</summary>
    public double TextWidth
    {
        get => (double)GetValue(TextWidthProperty);
        set => SetValue(TextWidthProperty, value);
    }

    /// <summary>Visible when the text is not empty.</summary>
    public static Visibility VisibleWhenText(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Visible when the value is set.</summary>
    public static Visibility VisibleWhenSet(object? value) => value is null ? Visibility.Collapsed : Visibility.Visible;
}
