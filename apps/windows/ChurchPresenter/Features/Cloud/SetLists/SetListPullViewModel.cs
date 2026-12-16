using System.Collections.ObjectModel;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.SetLists;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.Features.Cloud.SetLists;

/// <summary>One upcoming set list as the dialog lists it.</summary>
public sealed record SetRow(ExternalSet Set, string Title, string Subtitle)
{
    public static SetRow From(ExternalSet set) =>
        new(set, set.ServiceDate.ToString("dddd, MMMM d, yyyy"), set.Notes ?? string.Empty);
}

/// <summary>One target library as the dialog lists it.</summary>
public sealed record LibraryChoice(string Id, string Name);

/// <summary>
/// State and commands of the "Import from Sunday Manager" dialog: sign in, pick group, set list, and library, import, show counts.
/// </summary>
/// <remarks>
/// Requires: commands run on the UI thread.
/// Ensures: signs in through its own <see cref="SundayManagerAuth"/> client, separate from the workspace sign-in (I136); every failure
/// becomes a short <see cref="ErrorMessage"/> with no exception text, so no token or address leaks (I141); an import only edits the catalog
/// and presentations, never a live payload (I10, I140).
/// </remarks>
public sealed partial class SetListPullViewModel : ObservableObject
{
    private readonly ISetListSource _source;
    private readonly SundayManagerAuth _auth;
    private readonly ICatalogService _catalog;

    public SetListPullViewModel(ISetListSource source, SundayManagerAuth auth, ICatalogService catalog)
    {
        _source = source;
        _auth = auth;
        _catalog = catalog;
    }

    public ObservableCollection<ExternalSetGroup> Groups { get; } = new();

    public ObservableCollection<SetRow> Sets { get; } = new();

    public ObservableCollection<LibraryChoice> Libraries { get; } = new();

    [ObservableProperty]
    public partial string Email { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSignedIn { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ResultMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ExternalSetGroup? SelectedGroup { get; set; }

    [ObservableProperty]
    public partial SetRow? SelectedSet { get; set; }

    [ObservableProperty]
    public partial LibraryChoice? SelectedLibrary { get; set; }

    public bool HasError => ErrorMessage.Length > 0;

    public bool HasResult => ResultMessage.Length > 0;

    public bool IsSignedOut => !IsSignedIn;

    /// <summary>"Cancel" before an import, "Done" after a successful one.</summary>
    public string CloseText => HasResult ? "Done" : "Cancel";

    /// <summary>The error shows in the sign-in card when signed out, and in the dialog when signed in.</summary>
    public bool HasSignedInError => HasError && IsSignedIn;

    public bool CanSignIn => !IsBusy && Email.Length > 0 && Password.Length > 0;

    public bool CanPull => !IsBusy && IsSignedIn && SelectedSet is not null && SelectedLibrary is not null;

    /// <summary>Restores a stored session, then loads the lists when it is signed in. Offline or expired leaves the sign-in form.</summary>
    public async Task LoadAsync()
    {
        LoadLibraries();
        await RunAsync(async () =>
        {
            await _auth.Client.RestoreSessionAsync().ConfigureAwait(true);
            await AfterAuthAsync().ConfigureAwait(true);
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private Task SignInAsync() => RunAsync(async () =>
    {
        await _auth.Client.SignInWithPasswordAsync(Email.Trim(), Password).ConfigureAwait(true);
        Password = string.Empty;
        await AfterAuthAsync().ConfigureAwait(true);
    });

    /// <summary>Imports the selected set list. Returns true on success. The dialog stays open to show the counts.</summary>
    public async Task<bool> PullAsync()
    {
        if (!CanPull)
            return false;

        var set = SelectedSet!.Set;
        var libraryId = SelectedLibrary!.Id;
        var title = SelectedSet.Title;
        var ok = false;
        await RunAsync(async () =>
        {
            var result = await _source.PullSetAsync(set.Id, libraryId).ConfigureAwait(true);
            ResultMessage = Describe(title, result);
            ok = true;
        }).ConfigureAwait(true);
        return ok;
    }

    partial void OnSelectedGroupChanged(ExternalSetGroup? value) => _ = LoadSetsAsync(value);

    partial void OnErrorMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(HasSignedInError));
    }

    partial void OnResultMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(CloseText));
    }

    partial void OnIsSignedInChanged(bool value) => RaiseStateChanged();

    partial void OnIsBusyChanged(bool value) => RaiseStateChanged();

    partial void OnEmailChanged(string value) => RaiseStateChanged();

    partial void OnPasswordChanged(string value) => RaiseStateChanged();

    partial void OnSelectedSetChanged(SetRow? value) => RaiseStateChanged();

    partial void OnSelectedLibraryChanged(LibraryChoice? value) => RaiseStateChanged();

    private void RaiseStateChanged()
    {
        OnPropertyChanged(nameof(IsSignedOut));
        OnPropertyChanged(nameof(HasSignedInError));
        OnPropertyChanged(nameof(CanSignIn));
        OnPropertyChanged(nameof(CanPull));
    }

    /// <summary>"Imported {title}. {m} matched, {c} new, {x} missing." Zero parts are left out; with all zero, only the first sentence.</summary>
    internal static string Describe(string title, SetListPullResult r)
    {
        var parts = new List<string>();
        if (r.Matched > 0)
            parts.Add($"{r.Matched} matched");
        if (r.Created > 0)
            parts.Add($"{r.Created} new");
        if (r.Missing > 0)
            parts.Add($"{r.Missing} missing");
        if (r.Ambiguous > 0)
            parts.Add($"{r.Ambiguous} to review");

        var text = $"Imported {title}.";
        return parts.Count == 0 ? text : $"{text} {string.Join(", ", parts)}.";
    }

    private void LoadLibraries()
    {
        Libraries.Clear();
        foreach (var library in _catalog.Catalog.Libraries)
            Libraries.Add(new LibraryChoice(library.Id, library.Name));

        SelectedLibrary ??= Libraries.FirstOrDefault();
    }

    private async Task AfterAuthAsync()
    {
        switch (_auth.Client.State)
        {
            case CloudAccountState.SignedIn signedIn:
                Email = signedIn.Email;
                IsSignedIn = true;
                await LoadGroupsAsync().ConfigureAwait(true);
                break;
            case CloudAccountState.Offline:
                ErrorMessage = "Can't reach Sunday Manager. Try again.";
                break;
            case CloudAccountState.Expired:
                ErrorMessage = "Sign-in expired. Sign in again.";
                break;
            case CloudAccountState.SignedOut when Email.Length > 0:
                ErrorMessage = "Check your email and password.";
                break;
        }
    }

    private async Task LoadGroupsAsync()
    {
        Groups.Clear();
        foreach (var group in await _source.ListGroupsAsync().ConfigureAwait(true))
            Groups.Add(group);

        SelectedGroup = Groups.FirstOrDefault();
        if (Groups.Count == 0)
            ErrorMessage = "No groups on this account.";
    }

    private async Task LoadSetsAsync(ExternalSetGroup? group)
    {
        Sets.Clear();
        SelectedSet = null;
        if (group is null)
            return;

        await RunAsync(async () =>
        {
            var from = DateOnly.FromDateTime(DateTime.Today);
            foreach (var set in await _source.ListUpcomingSetsAsync(group.Id, from).ConfigureAwait(true))
                Sets.Add(SetRow.From(set));
        }).ConfigureAwait(true);
    }

    private async Task RunAsync(Func<Task> work)
    {
        IsBusy = true;
        ErrorMessage = string.Empty;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            ErrorMessage = "Sunday Manager didn't respond. Try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
