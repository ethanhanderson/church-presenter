using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Features.Cloud.SetLists;

/// <summary>State of the Sunday Manager sign-in on the Settings page.</summary>
/// <remarks>
/// Requires: constructed on the UI thread, so the dispatcher queue is captured.
/// Ensures: reads <see cref="SundayManagerAuth"/> state on construction and on every state change, on the UI thread; errors show as short
/// messages with no exception text (I141); it signs in through the Sunday Manager client only, never the workspace sign-in (I136).
/// </remarks>
public sealed partial class SundayManagerConnectionViewModel : ObservableObject, IDisposable
{
    private readonly SundayManagerAuth _auth;
    private readonly DispatcherQueue? _dispatcher;

    public SundayManagerConnectionViewModel(SundayManagerAuth auth)
    {
        _auth = auth;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _auth.Client.StateChanged += OnStateChanged;
        ReadState();
    }

    [ObservableProperty]
    public partial string Email { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSignedIn { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    /// <summary>"Connected" or "Not connected", for the Settings card.</summary>
    public static string StatusOf(CloudAccountState state) => state is CloudAccountState.SignedIn ? "Connected" : "Not connected";

    /// <summary>Restores the stored session, then reads the state. Offline or expired leaves the form with a short message.</summary>
    public Task LoadAsync() => RunAsync(async () =>
    {
        await _auth.Client.RestoreSessionAsync().ConfigureAwait(true);
        ReadState();
        Message = _auth.Client.State switch
        {
            CloudAccountState.Offline => "Can't reach Sunday Manager. Try again.",
            CloudAccountState.Expired => "Sign-in expired. Sign in again.",
            _ => string.Empty,
        };
    });

    public Task SignInAsync(string password) => RunAsync(async () =>
    {
        await _auth.Client.SignInWithPasswordAsync(Email.Trim(), password).ConfigureAwait(true);
        ReadState();
        Message = IsSignedIn ? string.Empty : "Check your email and password.";
    });

    public Task SignOutAsync() => RunAsync(async () =>
    {
        await _auth.Client.SignOutAsync().ConfigureAwait(true);
        ReadState();
        Message = string.Empty;
    });

    public void Dispose() => _auth.Client.StateChanged -= OnStateChanged;

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is null || _dispatcher.HasThreadAccess)
            ReadState();
        else
            _dispatcher.TryEnqueue(ReadState);
    }

    private void ReadState()
    {
        var state = _auth.Client.State;
        IsSignedIn = state is CloudAccountState.SignedIn;
        if (state is CloudAccountState.SignedIn signedIn)
            Email = signedIn.Email;
    }

    private async Task RunAsync(Func<Task> work)
    {
        IsBusy = true;
        Message = string.Empty;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (CloudException ex)
        {
            Message = ex.Failure is CloudFailure.Offline
                ? "Can't reach Sunday Manager. Try again."
                : CloudFailureMessages.Describe(ex.Failure);
        }
        catch (Exception)
        {
            Message = "Sunday Manager didn't respond. Try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
