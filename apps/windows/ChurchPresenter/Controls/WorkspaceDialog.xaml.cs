using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>Asks for the name of a new workspace, or for another name of one. Ensures: it closes with a name only when the workspace has it on the disk.</summary>
public sealed partial class WorkspaceDialog : ContentDialog
{
    readonly Workspace? _of;
    Workspace? _result;

    WorkspaceDialog(XamlRoot root, Workspace? of)
    {
        InitializeComponent();
        (XamlRoot, RequestedTheme, _of) = (root, App.Theme, of);
        NameBox.MaxLength = Workspaces.LongestName;
        (Title, PrimaryButtonText, AboutText.Text, ProblemBar.Title) = of is null
            ? ("New workspace", "Create and open", "A workspace has its own songs, services, themes, and media. Nothing in it mixes with another workspace. All workspaces use the displays and the sound of this computer.", "The workspace was not made")
            : ("Rename the workspace", "Rename", $"Its folder stays in the same place: {of.Folder}", "The workspace has its old name");
        SamplesBox.Visibility = Ui.Vis(of is null);
        NameBox.Text = of?.Name ?? "";
        NameBox.SelectAll();
        IsPrimaryButtonEnabled = of is not null;
    }

    /// <summary>Makes a workspace. Null when the user cancels.</summary>
    public static Task<Workspace?> NewAsync(XamlRoot root) => ShowAsync(root, null);
    /// <summary>Gives a workspace another name. Null when the user cancels.</summary>
    public static Task<Workspace?> RenameAsync(XamlRoot root, Workspace of) => ShowAsync(root, of);

    static async Task<Workspace?> ShowAsync(XamlRoot root, Workspace? of)
    {
        var dialog = new WorkspaceDialog(root, of);
        return await dialog.AskAsync() == ContentDialogResult.Primary ? dialog._result : null;
    }

    void OnTyped(object sender, TextChangedEventArgs e)
    {
        var why = Workspaces.WhyNot(NameBox.Text, _of);
        IsPrimaryButtonEnabled = why.Length == 0;
        // An empty box says itself what it needs.
        NameProblem.Text = NameBox.Text.Trim().Length == 0 ? "" : why;
        ProblemBar.IsOpen = false;
    }

    void OnAccept(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        try { _result = _of is null ? Workspaces.Create(NameBox.Text, SamplesBox.IsChecked == true) : Workspaces.Rename(_of, NameBox.Text); }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { (ProblemBar.Message, ProblemBar.IsOpen, e.Cancel) = (x.Message, true, true); }
    }
}
