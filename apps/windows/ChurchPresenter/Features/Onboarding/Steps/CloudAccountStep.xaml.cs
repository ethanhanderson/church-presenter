using ChurchPresenter.Onboarding;
using ChurchPresenter.Views;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>The Cloud account page of the setup dialog: sign-in, invite code, workspace name, and join target.</summary>
/// <remarks>
/// Requires: <see cref="ViewModel"/> is set before the page is shown.
/// Ensures: the password and codes go to the view model commands and are cleared after a successful call; the page changes state only through the view model.
/// </remarks>
public sealed partial class CloudAccountStep : UserControl
{
    public CloudAccountStep()
    {
        InitializeComponent();
        AccountCard.SignIn = password => ViewModel?.SignInCommand.ExecuteAsync(password) ?? Task.CompletedTask;
        AccountCard.SignOut = () => ViewModel?.SignOutCommand.ExecuteAsync(null) ?? Task.CompletedTask;
        AccountCard.SendCode = () => ViewModel?.SendCodeCommand.ExecuteAsync(null) ?? Task.CompletedTask;
        AccountCard.VerifyCode = code => ViewModel?.VerifyCodeCommand.ExecuteAsync(code) ?? Task.CompletedTask;
    }

    public OnboardingViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings?.Update();
        }
    }

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e) => StepLayout.Apply(this, e.NewSize.Width);

    private async void AcceptInvite_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm)
            return;

        await vm.AcceptInviteCommand.ExecuteAsync(InviteCodeBox.Text);
        if (vm.AccountMessage.StartsWith("You joined", StringComparison.Ordinal))
            InviteCodeBox.Text = string.Empty;
    }

    private async void BrowseJoin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = await SettingsStoragePickers.PickFolderAsync("Download here");
            if (ViewModel is { } vm && !string.IsNullOrWhiteSpace(path))
                vm.JoinFolder = path;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The picker failed; keep the folder as it was so the app does not crash.
        }
    }
}
