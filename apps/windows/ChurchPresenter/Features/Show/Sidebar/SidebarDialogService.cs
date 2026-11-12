using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;

using Windows.UI;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <inheritdoc />
public sealed class SidebarDialogService : ISidebarDialogService
{
    // WinUI throws when two ContentDialogs open at once, so one gate covers every dialog (REQ-WIN-023).
    private readonly SemaphoreSlim _gate = new(1, 1);

    public XamlRoot? XamlRoot { get; set; }

    public Task<string?> PromptNameAsync(string title, string? initialName, string primaryText, CancellationToken cancellationToken) =>
        PromptTextAsync(title, "Name", initialName, primaryText);

    public Task<string?> PromptUrlAsync(string title, string? initialUrl, CancellationToken cancellationToken) =>
        PromptTextAsync(title, "Stream address", initialUrl, "Save");

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText, CancellationToken cancellationToken)
    {
        var dialog = Create(title, confirmText, new TextBlock { Text = message, TextWrapping = TextWrapping.WrapWholeWords });
        return await ShowAsync(dialog).ConfigureAwait(true) == ContentDialogResult.Primary;
    }

    public async Task<(bool Confirmed, bool Checked)> ConfirmWithOptionAsync(
        string title,
        string message,
        string optionText,
        bool optionDefault,
        string confirmText,
        CancellationToken cancellationToken)
    {
        var box = new CheckBox { Content = optionText, IsChecked = optionDefault };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.WrapWholeWords });
        panel.Children.Add(box);
        var result = await ShowAsync(Create(title, confirmText, panel)).ConfigureAwait(true);
        return (result == ContentDialogResult.Primary, box.IsChecked == true);
    }

    public async Task<SidebarRemoveChoice> ConfirmRemoveOccurrenceAsync(string label, int instanceCount, CancellationToken cancellationToken)
    {
        if (instanceCount <= 1)
        {
            var ok = await ConfirmAsync("Remove from Playlist", $"Remove \"{label}\" from this playlist? The presentation file stays on disk.", "Remove", cancellationToken).ConfigureAwait(true);
            return ok ? SidebarRemoveChoice.ThisOccurrence : SidebarRemoveChoice.Cancel;
        }

        var (confirmed, all) = await ConfirmWithOptionAsync(
            "Remove from Playlist",
            $"Remove \"{label}\" from this playlist? The presentation file stays on disk.",
            $"Remove all {instanceCount} copies from the playlist",
            false,
            "Remove",
            cancellationToken).ConfigureAwait(true);
        if (!confirmed)
            return SidebarRemoveChoice.Cancel;

        return all ? SidebarRemoveChoice.AllOccurrences : SidebarRemoveChoice.ThisOccurrence;
    }

    public async Task<string?> PickColorAsync(string? initialHex, CancellationToken cancellationToken)
    {
        var picker = new ColorPicker { IsAlphaEnabled = false, IsHexInputVisible = true };
        if (TryParse(initialHex, out var initial))
            picker.Color = initial;

        var result = await ShowAsync(Create("Header color", "Use color", picker)).ConfigureAwait(true);
        if (result != ContentDialogResult.Primary)
            return null;

        var c = picker.Color;
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    public async Task<IReadOnlyList<string>> PickFilesAsync(IReadOnlyList<string> extensions, bool multiple, CancellationToken cancellationToken)
    {
        if (App.MainWindow is null)
            return Array.Empty<string>();

        var picker = new FileOpenPicker(App.MainWindow.AppWindow.Id) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        foreach (var extension in extensions)
            picker.FileTypeFilter.Add(extension);

        if (!multiple)
        {
            var one = await picker.PickSingleFileAsync();
            return string.IsNullOrWhiteSpace(one?.Path) ? Array.Empty<string>() : new[] { one.Path };
        }

        var many = await picker.PickMultipleFilesAsync();
        return many.Select(f => f.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
    }

    public async Task<IReadOnlyList<string>> PickMediaAsync(IReadOnlyList<SidebarTarget> binItems, IReadOnlyList<string> fileExtensions, CancellationToken cancellationToken)
    {
        var list = new ListView
        {
            ItemsSource = binItems,
            DisplayMemberPath = nameof(SidebarTarget.Name),
            SelectionMode = ListViewSelectionMode.Multiple,
            MinWidth = 320,
            MaxHeight = 320,
        };
        var browse = new Button { Content = "Browse files...", HorizontalAlignment = HorizontalAlignment.Left };
        var empty = new TextBlock { Text = "The Media Bin is empty.", Opacity = 0.7, Visibility = binItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = "Media Bin", Style = Application.Current.Resources["BodyStrongTextBlockStyle"] as Style });
        panel.Children.Add(empty);
        panel.Children.Add(list);
        panel.Children.Add(browse);
        var dialog = Create("New Media Item", "Add", panel);
        var browseRequested = false;
        browse.Click += (_, _) =>
        {
            browseRequested = true;
            dialog.Hide();
        };

        var result = await ShowAsync(dialog).ConfigureAwait(true);
        if (browseRequested)
            return await PickFilesAsync(fileExtensions, true, cancellationToken).ConfigureAwait(true);

        return result == ContentDialogResult.Primary
            ? list.SelectedItems.OfType<SidebarTarget>().Select(t => t.Id).ToList()
            : Array.Empty<string>();
    }
    public async Task<string?> PickSaveFileAsync(string suggestedName, string extension, string description, CancellationToken cancellationToken)
    {
        if (App.MainWindow is null)
            return null;

        var picker = new FileSavePicker(App.MainWindow.AppWindow.Id) { SuggestedFileName = suggestedName };
        picker.FileTypeChoices.Add(description, new List<string> { extension });
        var file = await picker.PickSaveFileAsync();
        return string.IsNullOrWhiteSpace(file?.Path) ? null : file.Path;
    }

    public async Task<string?> PickFolderAsync(CancellationToken cancellationToken)
    {
        if (App.MainWindow is null)
            return null;

        var picker = new FolderPicker(App.MainWindow.AppWindow.Id) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        var folder = await picker.PickSingleFolderAsync();
        return string.IsNullOrWhiteSpace(folder?.Path) ? null : folder.Path;
    }

    public async Task<string?> PickFromListAsync(string title, string primaryText, IReadOnlyList<SidebarTarget> choices, CancellationToken cancellationToken)
    {
        if (choices.Count == 0)
            return null;

        var combo = new ComboBox
        {
            ItemsSource = choices,
            DisplayMemberPath = nameof(SidebarTarget.Name),
            SelectedIndex = 0,
            MinWidth = 280,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var result = await ShowAsync(Create(title, primaryText, combo)).ConfigureAwait(true);
        return result == ContentDialogResult.Primary ? (combo.SelectedItem as SidebarTarget)?.Id : null;
    }

    private async Task<string?> PromptTextAsync(string title, string header, string? initial, string primaryText)
    {
        var box = new TextBox { Header = header, Text = initial ?? string.Empty, MinWidth = 320 };
        box.Loaded += (_, _) =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectAll();
        };
        var dialog = Create(title, primaryText, box);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                dialog.Hide();
                dialog.Tag = "enter";
            }
        };

        var result = await ShowAsync(dialog).ConfigureAwait(true);
        var accepted = result == ContentDialogResult.Primary || Equals(dialog.Tag, "enter");
        var text = box.Text.Trim();
        return accepted && text.Length > 0 ? text : null;
    }

    private ContentDialog Create(string title, string primaryText, object content)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = primaryText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        if (Application.Current.Resources.TryGetValue("DefaultContentDialogStyle", out var style) && style is Style defaultStyle)
            dialog.Style = defaultStyle;

        if (XamlRoot?.Content is FrameworkElement root)
            dialog.RequestedTheme = root.ActualTheme;

        return dialog;
    }

    public Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog)
    {
        dialog.XamlRoot ??= XamlRoot;
        return ShowAsync(dialog);
    }

    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        if (dialog.XamlRoot is null || !await _gate.WaitAsync(0).ConfigureAwait(true))
            return ContentDialogResult.None;

        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool TryParse(string? hex, out Color color)
    {
        color = default;
        if (hex is not { Length: 7 } || hex[0] != '#')
            return false;

        try
        {
            color = Color.FromArgb(
                255,
                System.Convert.ToByte(hex.Substring(1, 2), 16),
                System.Convert.ToByte(hex.Substring(3, 2), 16),
                System.Convert.ToByte(hex.Substring(5, 2), 16));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
