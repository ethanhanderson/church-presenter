using ChurchPresenter.Cloud.Remote;

using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.Onboarding;

// Sign-in commands for the workspaces account and the Sunday Manager account.
public sealed partial class OnboardingViewModel
{
    private const string EmailMissingText = "Enter your email address.";
    private const string CloudFallbackText = "The cloud call failed.";

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task SignInAsync(string password) =>
        RunAsync(
            HasAccountEmail,
            async () =>
            {
                await _cloud.WorkspacesAuth.SignInWithPasswordAsync(AccountEmail.Trim(), password ?? string.Empty).ConfigureAwait(true);
                await AfterWorkspacesSignInAsync().ConfigureAwait(true);
            },
            m => AccountMessage = m);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task SendCodeAsync() =>
        RunAsync(
            HasAccountEmail,
            async () =>
            {
                await _cloud.WorkspacesAuth.SendEmailOtpAsync(AccountEmail.Trim()).ConfigureAwait(true);
                IsCodeSent = true;
                AccountMessage = $"We sent a code to {AccountEmail.Trim()}.";
            },
            m => AccountMessage = m);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task VerifyCodeAsync(string code) =>
        RunAsync(
            HasAccountEmail,
            async () =>
            {
                await _cloud.WorkspacesAuth.VerifyEmailOtpAsync(AccountEmail.Trim(), (code ?? string.Empty).Trim()).ConfigureAwait(true);
                IsCodeSent = false;
                await AfterWorkspacesSignInAsync().ConfigureAwait(true);
            },
            m => AccountMessage = m);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task SignOutAsync() =>
        RunAsync(
            () => true,
            async () =>
            {
                await _cloud.WorkspacesAuth.SignOutAsync().ConfigureAwait(true);
                IsSignedIn = false;
                IsCodeSent = false;
                JoinableWorkspaces.Clear();
                SelectedJoinWorkspace = null;
                AccountMessage = string.Empty;
            },
            m => AccountMessage = m);

    /// <summary>Accepts an invite code; the workspace then appears in JoinableWorkspaces and is selected.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task AcceptInviteAsync(string code) =>
        RunAsync(
            () => true,
            async () =>
            {
                var accepted = await _cloud.WorkspaceApi.AcceptInviteAsync((code ?? string.Empty).Trim()).ConfigureAwait(true);
                await RefreshJoinableAsync().ConfigureAwait(true);
                SelectedJoinWorkspace = JoinableWorkspaces.FirstOrDefault(w => w.Id == accepted.Id);
                AccountMessage = SelectedJoinWorkspace is null
                    ? $"You joined {accepted.Name}. It is already on this PC."
                    : $"You joined {accepted.Name}. It is selected below.";
            },
            m => AccountMessage = m);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task SundayManagerSignInAsync(string password) =>
        RunAsync(
            HasSundayManagerEmail,
            async () =>
            {
                await _cloud.SundayManagerAuth.SignInWithPasswordAsync(SundayManagerEmail.Trim(), password ?? string.Empty).ConfigureAwait(true);
                ReadSignInStates();
                SundayManagerMessage = string.Empty;
            },
            m => SundayManagerMessage = m);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task SundayManagerSignOutAsync() =>
        RunAsync(
            () => true,
            async () =>
            {
                await _cloud.SundayManagerAuth.SignOutAsync().ConfigureAwait(true);
                IsSundayManagerSignedIn = false;
                SundayManagerMessage = string.Empty;
            },
            m => SundayManagerMessage = m);

    private bool HasAccountEmail() => !string.IsNullOrWhiteSpace(AccountEmail);

    private bool HasSundayManagerEmail() => !string.IsNullOrWhiteSpace(SundayManagerEmail);

    private async Task AfterWorkspacesSignInAsync()
    {
        ReadWorkspacesState();
        await RefreshJoinableAsync().ConfigureAwait(true);
        AccountMessage = string.Empty;
    }

    /// <summary>Runs one cloud call with IsBusy set. Shows a failure as text; never throws.</summary>
    private async Task RunAsync(Func<bool> hasEmail, Func<Task> action, Action<string> setMessage)
    {
        if (!CanRun() || IsBusy)
            return;

        if (!hasEmail())
        {
            setMessage(EmailMissingText);
            return;
        }

        IsBusy = true;
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (CloudException ex)
        {
            setMessage(Describe(ex.Failure, isFileTransfer: false));
        }
        catch (Exception)
        {
            setMessage(CloudFallbackText);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
