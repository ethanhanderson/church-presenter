using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The buttons for the look of some words. Ensures: Changed comes only from the user. A change gets the object and the looks that the words
/// have now, and gives what each of them becomes.
/// </summary>
public sealed partial class LookBar : UserControl
{
    static readonly double[] Sizes = [0.25, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1, 1.15, 1.3, 1.5, 1.75, 2, 2.5, 3, 4];

    internal event Action<Func<CanvasObject, IReadOnlyList<TextMark>, Func<TextMark, TextMark>>>? Changed;
    /// <summary>The colors closed, so the words can have the focus again.</summary>
    internal event Action? Closed;

    /// <summary>The colors are open and have the focus.</summary>
    internal bool IsBusy => Colors.IsOpen;

    /// <summary>One of the buttons is this element.</summary>
    internal bool Has(DependencyObject? element)
    {
        while (element is not null && !ReferenceEquals(element, this)) element = VisualTreeHelper.GetParent(element);
        return element is not null;
    }

    public LookBar()
    {
        InitializeComponent();
        Frame.Translation = new(0, 0, 32);
        Frame.Shadow = new ThemeShadow();
        Colors.Opening += (_, _) => { if (Ink.Background is SolidColorBrush { Color: var c }) Pane.Show(c); };
    }

    internal void Show(CanvasObject o, IReadOnlyList<TextMark> looks)
    {
        bool any = looks.Count > 0;
        foreach (var b in new Control[] { LookBold, LookItalic, LookUnderline, LookStrike, LookSmaller, LookLarger, LookColor }) if (b.IsEnabled != any) b.IsEnabled = any;
        LookPlain.IsEnabled = looks.Any(l => !l.Equals(TextMark.Plain));
        (LookBold.IsChecked, LookItalic.IsChecked, LookUnderline.IsChecked, LookStrike.IsChecked) = (any && IsBold(o, looks), any && IsItalic(o, looks), any && IsUnderlined(o, looks), any && IsStruck(o, looks));
        var ink = any ? looks[0].Color ?? Opaque(o.TextColor) : Opaque(o.TextColor);
        if (Ink.Background is not SolidColorBrush { Color: var was } || was != ink) Ink.Background = new SolidColorBrush(ink);
    }

    // Words with only a gradient or a shader have a clear color.
    static Color Opaque(Color c) => Color.FromArgb(255, c.R, c.G, c.B);

    static bool IsBold(CanvasObject o, IReadOnlyList<TextMark> looks) => looks.All(l => (l.Weight ?? o.ShownWeight) >= 600);
    static bool IsItalic(CanvasObject o, IReadOnlyList<TextMark> looks) => looks.All(l => l.Italic ?? o.Italic);
    static bool IsUnderlined(CanvasObject o, IReadOnlyList<TextMark> looks) => looks.All(l => l.Underline ?? o.Underline);
    static bool IsStruck(CanvasObject o, IReadOnlyList<TextMark> looks) => looks.All(l => l.Strike ?? o.Strike);
    /// <summary>What is as in the rest stays null, so it follows the object.</summary>
    static bool? Unless(bool value, bool usual) => value == usual ? null : value;

    static Func<TextMark, TextMark> Bold(CanvasObject o, IReadOnlyList<TextMark> looks)
    {
        bool to = !IsBold(o, looks);
        int? weight = to == o.ShownWeight >= 600 ? null : to ? 700 : 400;
        return m => m with { Weight = weight };
    }
    static Func<TextMark, TextMark> Italic(CanvasObject o, IReadOnlyList<TextMark> looks) { var to = Unless(!IsItalic(o, looks), o.Italic); return m => m with { Italic = to }; }
    static Func<TextMark, TextMark> Underline(CanvasObject o, IReadOnlyList<TextMark> looks) { var to = Unless(!IsUnderlined(o, looks), o.Underline); return m => m with { Underline = to }; }
    static Func<TextMark, TextMark> Strike(CanvasObject o, IReadOnlyList<TextMark> looks) { var to = Unless(!IsStruck(o, looks), o.Strike); return m => m with { Strike = to }; }

    /// <summary>The change of a key with Ctrl.</summary>
    internal static Func<CanvasObject, IReadOnlyList<TextMark>, Func<TextMark, TextMark>> For(VirtualKey key) => key switch { VirtualKey.B => Bold, VirtualKey.I => Italic, _ => Underline };

    void OnBold(object s, RoutedEventArgs e) => Changed?.Invoke(Bold);
    void OnItalic(object s, RoutedEventArgs e) => Changed?.Invoke(Italic);
    void OnUnderline(object s, RoutedEventArgs e) => Changed?.Invoke(Underline);
    void OnStrike(object s, RoutedEventArgs e) => Changed?.Invoke(Strike);
    void OnSmaller(object s, RoutedEventArgs e) => Changed?.Invoke((_, _) => m => m with { Size = Sizes.LastOrDefault(z => z < m.Size * 0.99, Sizes[0]) });
    void OnLarger(object s, RoutedEventArgs e) => Changed?.Invoke((_, _) => m => m with { Size = Sizes.FirstOrDefault(z => z > m.Size * 1.01, Sizes[^1]) });
    void OnColor(Color c) => Changed?.Invoke((_, _) => m => m with { Color = c });
    void OnPlain(object s, RoutedEventArgs e) => Changed?.Invoke((_, _) => _ => TextMark.Plain);
    void OnColorsClosed(object? s, object e) => Closed?.Invoke();
}
