using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Cloud.SetLists;

/// <summary>
/// Dialog that imports one upcoming set list from Sunday Manager into a playlist. Signs in first when needed, then shows the counts and
/// stays open so the operator can read them. See <see cref="SetListPullViewModel"/>.
/// </summary>
public sealed partial class SetListPullDialog : ContentDialog
{
    public SetListPullDialog(SetListPullViewModel viewModel)
    {
        Vm = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        SignInCard.SignIn = password =>
        {
            Vm.Password = password;
            return Vm.SignInCommand.ExecuteAsync(null);
        };
        Opened += async (_, _) => await Vm.LoadAsync().ConfigureAwait(true);
    }

    internal SetListPullViewModel Vm { get; }

    internal static Visibility BoolToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>No Import button until the user is signed in, so the sign-in card's button is the only primary action.</summary>
    internal static string ImportText(bool signedIn) => signedIn ? "Import" : string.Empty;

    internal static Visibility EmptyVisibility(int count, bool busy) =>
        count == 0 && !busy ? Visibility.Visible : Visibility.Collapsed;

    private async void Dialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // Keep the dialog open to show the result counts.
        args.Cancel = true;
        var deferral = args.GetDeferral();
        try
        {
            await Vm.PullAsync().ConfigureAwait(true);
        }
        finally
        {
            deferral.Complete();
        }
    }
}
