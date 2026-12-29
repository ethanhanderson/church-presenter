using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Pages;

/// <summary>The links at the end of a settings page to the pages that belong to the same task, as Windows Settings has them. <see cref="SettingsNav.RelatedTo"/> says which.</summary>
public sealed partial class RelatedSettings : StackPanel
{
    public RelatedSettings()
    {
        if (Margin == default) Margin = new(0, 20, 0, 0);
        Loaded += OnLoaded;
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Children.Count > 0) return;
        DependencyObject? at = this;
        while (at is not (null or Page)) at = VisualTreeHelper.GetParent(at);
        if (at is not Page page) return;
        Children.Add(new TextBlock { Text = "Related settings", Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], Margin = new(1, 0, 0, 4) });
        foreach (var to in SettingsNav.RelatedTo(page.GetType()))
        {
            var link = new HyperlinkButton { Content = to.Name, Margin = new(-11, 0, 0, 0) };
            link.Click += (_, _) => SettingsNav.Open(page.Frame, to.Page);
            Children.Add(link);
        }
    }
}
