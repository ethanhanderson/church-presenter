using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Views;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Features.Cloud.Settings;

/// <summary>Settings page for cloud workspaces: account, workspaces, members, invites, devices.</summary>
/// <remarks>Ensures: code-behind only collects input and confirms; every cloud call goes through <see cref="CloudWorkspacesViewModel"/>.</remarks>
public sealed partial class CloudWorkspacesPage : Page
{
    public CloudWorkspacesViewModel ViewModel { get; }

    public CloudWorkspacesPage()
        : this(App.Services)
    {
    }

    private CloudWorkspacesPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<CloudWorkspacesViewModel>();
        InitializeComponent();
        Loaded += OnPageLoaded;
    }

    public static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static bool Not(bool value) => !value;

    public static bool Not(double fraction) => fraction <= 0;

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnPageLoaded;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        await ViewModel.RefreshAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        string password = PasswordBox.Password;
        PasswordBox.Password = string.Empty;
        await ViewModel.SignInAsync(EmailBox.Text, password);
    }

    private async void SendCode_Click(object sender, RoutedEventArgs e) => await ViewModel.SendCodeAsync(EmailBox.Text);

    private async void VerifyCode_Click(object sender, RoutedEventArgs e)
    {
        string code = CodeBox.Text;
        CodeBox.Text = string.Empty;
        await ViewModel.VerifyCodeAsync(EmailBox.Text, code);
    }

    private async void SignOut_Click(object sender, RoutedEventArgs e) => await ViewModel.SignOutAsync();

    private async void SyncNow_Click(object sender, RoutedEventArgs e) => await ViewModel.SyncNowAsync();

    private async void Pause_Click(object sender, RoutedEventArgs e) => await ViewModel.PauseAsync();

    private async void Resume_Click(object sender, RoutedEventArgs e) => await ViewModel.ResumeAsync();

    private async void Convert_Click(object sender, RoutedEventArgs e)
    {
        var name = new TextBox { Header = "Workspace name", Text = ViewModel.ActiveRootName };
        if (!await ConfirmAsync(
                "Convert to a cloud workspace",
                "This uploads the current workspace so other PCs can join it. Your local files stay in place.",
                "Convert",
                name))
            return;

        await ViewModel.ConvertAsync(name.Text);
    }

    private async void Leave_Click(object sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync(
                "Leave the cloud workspace",
                "This PC stops syncing. The files stay here and the workspace becomes a local workspace. Other members are not affected.",
                "Leave"))
            await ViewModel.LeaveAsync();
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.ManagedWorkspace is not { } workspace)
            return;

        if (await ConfirmAsync(
                "Delete " + workspace.Name,
                "This removes the workspace from the cloud for every member. Every joined copy, including the ones on this PC, becomes a local workspace. No local file is deleted. Only an owner or admin can do this.",
                "Delete"))
            await ViewModel.DeleteAsync(workspace);
    }

    private async void Switch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LocalWorkspaceRow row })
            await ViewModel.SwitchAsync(row);
    }

    private async void Join_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CloudWorkspaceRow row })
            return;

        string? folder = await SettingsStoragePickers.PickFolderAsync("Choose an empty folder");
        if (folder is not null)
            await ViewModel.JoinAsync(row, folder);
    }

    private async void Invite_Click(object sender, RoutedEventArgs e)
    {
        var role = InviteRoleBox.SelectedIndex == 1 ? CloudRole.Admin : CloudRole.Editor;
        await ViewModel.InviteAsync(InviteEmailBox.Text, role);
    }

    private async void RevokeInvite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: InviteRow row })
            await ViewModel.RevokeInviteAsync(row);
    }

    private void CopyInvite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: InviteRow row })
            return;

        var data = new DataPackage();
        data.SetText(row.Invite.Token);
        Clipboard.SetContent(data);
    }

    private async void ToggleRole_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: MemberRow row })
            await ViewModel.ToggleRoleAsync(row);
    }

    private async void Transfer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MemberRow row })
            return;

        if (await ConfirmAsync(
                "Make " + row.Member.Email + " the owner",
                "You become an admin. Only the new owner can undo this.",
                "Transfer"))
            await ViewModel.TransferOwnershipAsync(row);
    }

    private async void RemoveMember_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MemberRow row })
            return;

        if (await ConfirmAsync(
                "Remove " + row.Member.Email,
                "They lose access to the cloud workspace. Their local copy stays on their PC.",
                "Remove"))
            await ViewModel.RemoveMemberAsync(row);
    }

    private async Task<bool> ConfirmAsync(string title, string body, string primary, UIElement? extra = null)
    {
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.WrapWholeWords });
        if (extra is not null)
            content.Children.Add(extra);

        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = primary,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
