using System.Runtime.InteropServices;

using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Flow;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Onboarding.State;
using ChurchPresenter.Views;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

using Windows.Foundation;

namespace ChurchPresenter.Features.Onboarding;

/// <summary>Decides at launch whether setup opens, and opens it from launch or from the development-only Settings entry (I142).</summary>
/// <remarks>
/// Ensures: setup shows on every launch until Completed is stored; while another dialog is open, the launch check retries once a second until
/// setup is shown or the window has closed; while setup is shown the main window cannot close (the attempt calls
/// <see cref="OnboardingViewModel.ReportCloseBlocked"/>); no member throws; a failure is logged and setup stays closed.
/// </remarks>
internal sealed class OnboardingLauncher(IServiceProvider services, ILogger<OnboardingLauncher> logger)
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>Opens setup when the first-run rule says so.</summary>
    /// <remarks>
    /// Requires: <paramref name="root"/> is not null and belongs to a loaded window; runs on the UI thread.
    /// Ensures: opens at most one dialog at a time; retries while another dialog is open; never throws.
    /// </remarks>
    public async Task ShowIfNeededAsync(XamlRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);
        try
        {
            IOnboardingStateStore store = services.GetRequiredService<IOnboardingStateStore>();
            OnboardingState? state = await store.ReadAsync().ConfigureAwait(true);
            if (OnboardingPolicy.Decide(state) == OnboardingLaunchDecision.Show)
                await ShowUntilShownAsync(root).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Setup check failed; continuing without the setup dialog.");
        }
    }

    private async Task ShowUntilShownAsync(XamlRoot root)
    {
        while (!await ShowAsync(root).ConfigureAwait(true))
        {
            // The window is gone, so nothing is left to retry on.
            if (App.MainWindow is null)
                return;

            await Task.Delay(RetryDelay).ConfigureAwait(true);
            if (App.MainWindow is null)
                return;
        }
    }

    /// <summary>Opens the setup dialog now. Development builds only reach this from Settings.</summary>
    /// <remarks>
    /// Requires: <paramref name="root"/> is not null.
    /// Ensures: returns true when the dialog closes after it was shown; returns false at once, after a log entry and with the dialog detached from
    /// the host and the view model, when another dialog is open or the dialog fails; the main window cannot close while the dialog is shown
    /// and the close handler is removed when it closes; never throws.
    /// </remarks>
    public async Task<bool> ShowAsync(XamlRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);
        OnboardingDialog? dialog = null;
        MainWindow? mainWindow = App.MainWindow as MainWindow;
        try
        {
            OnboardingViewModel viewModel = services.GetRequiredService<OnboardingViewModel>();
            await viewModel.LoadAsync().ConfigureAwait(true);
            dialog = new(viewModel, services.GetRequiredService<OnboardingHost>());
            if (root.Content is FrameworkElement owner)
                dialog.ConfigureForPage(owner);
            else
                dialog.XamlRoot = root;

            // The guard runs inside MainWindow's own close handler, before its save-on-exit flush, so a refused close
            // never marks the flush as done (I142).
            if (mainWindow is not null)
            {
                mainWindow.CloseGuard = () =>
                {
                    viewModel.ReportCloseBlocked();
                    return true;
                };
            }

            await dialog.ShowAsync();
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            dialog?.Detach();
            logger.LogInformation(ex, "Setup did not open because another dialog is showing.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            dialog?.Detach();
            logger.LogWarning(ex, "The setup dialog failed.");
        }
        finally
        {
            if (mainWindow is not null)
                mainWindow.CloseGuard = null;
        }

        return false;
    }
}
