using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// The source of an ItemsRepeater that shows a list of the app, not of its page. A repeater keeps listening to its source after
/// its page is gone, and the next change of the list then throws E_FAIL out of WinUI. So the source is set only while the
/// repeater is on the screen.
/// </summary>
public static class ShownItems
{
    public static readonly DependencyProperty SourceProperty =
        DependencyProperty.RegisterAttached("Source", typeof(object), typeof(ShownItems), new PropertyMetadata(null, OnChanged));
    public static object? GetSource(ItemsRepeater r) => r.GetValue(SourceProperty);
    public static void SetSource(ItemsRepeater r, object? value) => r.SetValue(SourceProperty, value);

    static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var r = (ItemsRepeater)d;
        r.Loaded -= OnLoaded;
        r.Unloaded -= OnUnloaded;
        r.Loaded += OnLoaded;
        r.Unloaded += OnUnloaded;
        if (r.IsLoaded) r.ItemsSource = e.NewValue;
    }

    static void OnLoaded(object sender, RoutedEventArgs e) => ((ItemsRepeater)sender).ItemsSource = GetSource((ItemsRepeater)sender);
    static void OnUnloaded(object sender, RoutedEventArgs e) { if (!((ItemsRepeater)sender).IsLoaded) ((ItemsRepeater)sender).ItemsSource = null; }
}
