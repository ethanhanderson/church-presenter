using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.System;

namespace ChurchPresenter.Features.Onboarding;

/// <summary>The setup dialog's account sign-in card, shared by the Cloud account and Sunday Manager steps.</summary>
/// <remarks>
/// Requires: the owner sets the callbacks it needs (<see cref="SignIn"/>, <see cref="SignOut"/>, and for the code option
/// <see cref="SendCode"/> and <see cref="VerifyCode"/>) and binds <see cref="Email"/> two-way.
/// Ensures: the password never leaves the card except as the <see cref="SignIn"/> argument, and it is cleared once the card shows the
/// signed-in state; Enter in the password box signs in, Enter in the code box verifies; automation ids are
/// <see cref="IdPrefix"/> + Email, Password, SignInButton, SendCodeButton, CodeBox, VerifyCodeButton, SignOutButton.
/// <see cref="IsSplit"/> switches between a compact card (header above the form) and a split card (brand panel beside the form).
/// </remarks>
public sealed partial class SignInCard : UserControl
{
    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), string.Empty);
    public static readonly DependencyProperty CaptionProperty = Register(nameof(Caption), string.Empty);
    public static readonly DependencyProperty GlyphProperty = Register(nameof(Glyph), "");
    public static readonly DependencyProperty BadgeGlyphProperty = Register(nameof(BadgeGlyph), string.Empty);
    public static readonly DependencyProperty EmailProperty = Register(nameof(Email), string.Empty);
    public static readonly DependencyProperty MessageProperty = Register(nameof(Message), string.Empty);
    public static readonly DependencyProperty IsSignedInProperty = Register(nameof(IsSignedIn), false, OnSignedInChanged);
    public static readonly DependencyProperty IsBusyProperty = Register(nameof(IsBusy), false);
    public static readonly DependencyProperty IsCodeSentProperty = Register(nameof(IsCodeSent), false);
    public static readonly DependencyProperty ShowCodeOptionProperty = Register(nameof(ShowCodeOption), false);
    public static readonly DependencyProperty IsSplitProperty = Register(nameof(IsSplit), false, OnSplitChanged);
    public static readonly DependencyProperty IdPrefixProperty = Register(nameof(IdPrefix), "OnboardingSignIn", OnIdPrefixChanged);

    public SignInCard()
    {
        InitializeComponent();
        ApplyIds();
        ApplyLayout();
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }

    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    /// <summary>An optional small glyph on the app mark's corner, so a product mark can differ from a plain step icon. Empty hides it.</summary>
    public string BadgeGlyph { get => (string)GetValue(BadgeGlyphProperty); set => SetValue(BadgeGlyphProperty, value); }

    public string Email { get => (string)GetValue(EmailProperty); set => SetValue(EmailProperty, value); }

    public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }

    public bool IsSignedIn { get => (bool)GetValue(IsSignedInProperty); set => SetValue(IsSignedInProperty, value); }

    public bool IsBusy { get => (bool)GetValue(IsBusyProperty); set => SetValue(IsBusyProperty, value); }

    public bool IsCodeSent { get => (bool)GetValue(IsCodeSentProperty); set => SetValue(IsCodeSentProperty, value); }

    public bool ShowCodeOption { get => (bool)GetValue(ShowCodeOptionProperty); set => SetValue(ShowCodeOptionProperty, value); }

    public bool IsSplit { get => (bool)GetValue(IsSplitProperty); set => SetValue(IsSplitProperty, value); }

    public string IdPrefix { get => (string)GetValue(IdPrefixProperty); set => SetValue(IdPrefixProperty, value); }

    /// <summary>Signs in with the typed password.</summary>
    public Func<string, Task>? SignIn { get; set; }

    public Func<Task>? SignOut { get; set; }

    public Func<Task>? SendCode { get; set; }

    /// <summary>Verifies the typed one-time code.</summary>
    public Func<string, Task>? VerifyCode { get; set; }

    public static string SignInLabel(bool busy) => busy ? "Signing in…" : "Sign in";

    private static DependencyProperty Register<T>(string name, T defaultValue, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, typeof(T), typeof(SignInCard), new PropertyMetadata(defaultValue, changed));

    private static void OnSignedInChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && d is SignInCard card)
        {
            card.PasswordInput.Password = string.Empty;
            card.CodeBox.Text = string.Empty;
        }
    }

    private static void OnSplitChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((SignInCard)d).ApplyLayout();

    private static void OnIdPrefixChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((SignInCard)d).ApplyIds();

    private void ApplyIds()
    {
        string prefix = IdPrefix;
        AutomationProperties.SetAutomationId(EmailBox, prefix + "Email");
        AutomationProperties.SetAutomationId(PasswordInput, prefix + "Password");
        AutomationProperties.SetAutomationId(SignInButton, prefix + "SignInButton");
        AutomationProperties.SetAutomationId(SendCodeButton, prefix + "SendCodeButton");
        AutomationProperties.SetAutomationId(CodeBox, prefix + "CodeBox");
        AutomationProperties.SetAutomationId(VerifyButton, prefix + "VerifyCodeButton");
        AutomationProperties.SetAutomationId(SignOutButton, prefix + "SignOutButton");
    }

    /// <summary>Compact: header row above the form. Split: a tinted brand panel on the left, divided from the form on the right.</summary>
    private void ApplyLayout()
    {
        if (IsSplit)
            ApplySplit();
        else
            ApplyCompact();

        BrandPanel.BorderBrush = Brush("CardStrokeColorDefaultBrush");
        ArrangeBrand(IsSplit);
    }

    private void ApplySplit()
    {
        BrandColumn.Width = new GridLength(5, GridUnitType.Star);
        FormColumn.Width = new GridLength(7, GridUnitType.Star);
        Grid.SetRowSpan(BrandPanel, 2);
        Grid.SetRow(FormPanel, 0);
        Grid.SetRowSpan(FormPanel, 2);
        Grid.SetColumn(FormPanel, 1);
        BrandPanel.Padding = new Thickness(28);
        BrandPanel.Background = Brush("CardBackgroundFillColorSecondaryBrush");
        BrandPanel.BorderThickness = new Thickness(0, 0, 1, 0);
        BrandPanel.CornerRadius = new CornerRadius(8, 0, 0, 8);
        FormPanel.Padding = new Thickness(28);
    }

    private void ApplyCompact()
    {
        BrandColumn.Width = new GridLength(1, GridUnitType.Star);
        FormColumn.Width = new GridLength(0);
        Grid.SetRowSpan(BrandPanel, 1);
        Grid.SetRow(FormPanel, 1);
        Grid.SetRowSpan(FormPanel, 1);
        Grid.SetColumn(FormPanel, 0);
        BrandPanel.Padding = new Thickness(20, 20, 20, 0);
        BrandPanel.Background = null;
        BrandPanel.BorderThickness = new Thickness(0);
        BrandPanel.CornerRadius = new CornerRadius(8, 8, 0, 0);
        FormPanel.Padding = new Thickness(20, 16, 20, 20);
    }

    /// <summary>Split stacks the tile above the text and centers the group; compact puts the tile beside the text.</summary>
    private void ArrangeBrand(bool split)
    {
        BrandGrid.VerticalAlignment = split ? VerticalAlignment.Center : VerticalAlignment.Top;
        Grid.SetRow(BrandText, split ? 1 : 0);
        Grid.SetColumn(BrandText, split ? 0 : 1);
        Grid.SetColumnSpan(BrandText, split ? 2 : 1);
        double tile = split ? 56 : 44;
        double badge = split ? 26 : 22;
        BrandTile.Width = tile;
        BrandTile.Height = tile;
        BrandGlyph.FontSize = split ? 26 : 22;
        BrandBadge.Width = badge;
        BrandBadge.Height = badge;
        BadgeIcon.FontSize = split ? 13 : 11;
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    private async void SignIn_Click(object sender, RoutedEventArgs e) => await RunSignInAsync();

    private async void Password_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;

        e.Handled = true;
        await RunSignInAsync();
    }

    private async Task RunSignInAsync()
    {
        if (IsBusy || SignIn is null)
            return;

        await SignIn(PasswordInput.Password);
    }

    private async void SendCode_Click(object sender, RoutedEventArgs e)
    {
        if (!IsBusy && SendCode is not null)
            await SendCode();
    }

    private async void Verify_Click(object sender, RoutedEventArgs e) => await RunVerifyAsync();

    private async void Code_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;

        e.Handled = true;
        await RunVerifyAsync();
    }

    private async Task RunVerifyAsync()
    {
        if (!IsBusy && VerifyCode is not null)
            await VerifyCode(CodeBox.Text.Trim());
    }

    private async void SignOut_Click(object sender, RoutedEventArgs e)
    {
        if (!IsBusy && SignOut is not null)
            await SignOut();
    }
}
