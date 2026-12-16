using ChurchPresenter.Onboarding.Model;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>A mini window drawn in one theme, or half in each for the System choice. It fills the width it is given and keeps a 16:10 shape.</summary>
/// <remarks>Ensures: the halves keep their own theme whatever the app theme is, so each swatch shows what its choice looks like.</remarks>
public sealed partial class ThemeSwatch : UserControl
{
    public ThemeSwatch()
    {
        InitializeComponent();
    }

    private void Swatch_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double height = Math.Round(e.NewSize.Width * 10 / 16);
        if (height > 0 && (double.IsNaN(Height) || Math.Abs(Height - height) > 0.5))
            Height = height;
    }

    /// <summary>Which theme the swatch shows. Set once in markup.</summary>
    public OnboardingTheme Variant
    {
        get;
        set
        {
            field = value;
            LeftHalf.RequestedTheme = value == OnboardingTheme.Dark ? ElementTheme.Dark : ElementTheme.Light;
            RightHalf.RequestedTheme = value == OnboardingTheme.Light ? ElementTheme.Light : ElementTheme.Dark;
        }
    }
}
