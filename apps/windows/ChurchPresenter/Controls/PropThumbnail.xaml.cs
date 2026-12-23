using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>The shared prop thumbnail. Set Prop.</summary>
public sealed partial class PropThumbnail : UserControl
{
    public static readonly DependencyProperty PropProperty = DependencyProperty.Register(nameof(Prop), typeof(PropItem), typeof(PropThumbnail), new PropertyMetadata(null));

    public PropItem? Prop { get => (PropItem?)GetValue(PropProperty); set => SetValue(PropProperty, value); }

    public PropThumbnail() => InitializeComponent();
}
