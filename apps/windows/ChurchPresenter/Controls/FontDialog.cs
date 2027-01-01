using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// Installs fonts that the library has and this PC does not. The same question comes from the alert, the settings, the inspector and the imports: as a
/// dialog, or as a flyout where a dialog is open already.
/// </summary>
static class FontDialog
{
    /// <summary>The mark in a font file is for programs. The user has to know that it does not answer the whole question.</summary>
    public const string Licence = "A font file only says that it may be copied. Its licence can have more rules, for example for a font that somebody paid for.";

    static string Size(LibraryFont f) => $"{(f.Files.Count == 1 ? "1 file" : $"{f.Files.Count} files")} · {LibrarySettingsPage.Size(f.Bytes)}";

    /// <summary>Asks which fonts to install, installs them, and then offers the new start that they need.</summary>
    public static async Task ShowAsync(XamlRoot root, IReadOnlyList<LibraryFont> fonts)
    {
        fonts = fonts.Where(f => f.Place == FontPlace.Stored).ToList();
        if (fonts.Count == 0) return;
        var resources = Application.Current.Resources;
        var body = (Style)resources["BodyTextBlockStyle"];
        var quiet = (Style)resources["SecondaryCaptionTextStyle"];
        var list = new StackPanel { Spacing = 4 };
        var rows = fonts.Select(f =>
        {
            var words = new StackPanel { Children = { new TextBlock { Text = f.Family, Style = body }, new TextBlock { Text = Size(f), Style = quiet } } };
            var box = new CheckBox { Content = words, IsChecked = true, MinHeight = 48 };
            AutomationProperties.SetName(box, $"{f.Family}, {Size(f)}");
            list.Children.Add(fonts.Count > 1 ? box : new StackPanel { Children = { new TextBlock { Text = f.Family, Style = (Style)resources["BodyStrongTextBlockStyle"] }, new TextBlock { Text = Size(f), Style = quiet } } });
            return (Font: f, Box: box);
        }).ToList();
        var problem = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false };
        AutomationProperties.SetAutomationId(problem, "FontsProblem");
        var dialog = new ContentDialog
        {
            XamlRoot = root, RequestedTheme = App.Theme, Style = (Style)resources["DefaultContentDialogStyle"],
            Title = fonts.Count == 1 ? "Install this font?" : "Install these fonts?", PrimaryButtonText = "Install", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            Content = new StackPanel { Spacing = 16, Children = {
                new TextBlock { Text = $"{(fonts.Count == 1 ? "It comes from this library and stays" : "They come from this library and stay")} on this PC, for your Windows account. Other programs can use {(fonts.Count == 1 ? "it" : "them")} too. ChurchPresenter shows {(fonts.Count == 1 ? "it" : "them")} after its next start, and until then the screens stay as they are.", TextWrapping = TextWrapping.Wrap },
                new ScrollViewer { MaxHeight = 240, Content = list }, new TextBlock { Text = Licence, Style = quiet, TextWrapping = TextWrapping.Wrap }, problem } },
        };
        AutomationProperties.SetAutomationId(dialog, "InstallFonts");
        foreach (var r in rows) r.Box.Click += (_, _) => dialog.IsPrimaryButtonEnabled = rows.Exists(x => x.Box.IsChecked == true);
        bool done = false;
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            var wait = e.GetDeferral();
            dialog.IsPrimaryButtonEnabled = list.IsHitTestVisible = false;
            try { await LibraryFonts.InstallAsync(rows.Where(r => r.Box.IsChecked == true).Select(r => r.Font)); done = true; }
            catch (Exception x) when (AppLibrary.IsDiskError(x))
            {
                (problem.Title, problem.Message, problem.IsOpen, e.Cancel) = ("The fonts were not installed", x.Message, true, true);
                dialog.IsPrimaryButtonEnabled = list.IsHitTestVisible = true;
            }
            finally { wait.Complete(); }
        };
        if (await dialog.AskAsync() == ContentDialogResult.Primary && done) await OfferRestartAsync(root);
    }

    /// <summary>The same question in a flyout. <paramref name="done"/> comes when the fonts are installed.</summary>
    public static void Ask(FrameworkElement at, IReadOnlyList<LibraryFont> fonts, Action done) =>
        Controls.Ask.Confirm(at, $"Install {Shortcuts.Some(fonts.Select(f => f.Family).ToList())} for your Windows account? Other programs can use {(fonts.Count == 1 ? "it" : "them")} too. ChurchPresenter shows {(fonts.Count == 1 ? "it" : "them")} after its next start.\n\n{Licence}", "Install",
            async () =>
            {
                try { await LibraryFonts.InstallAsync(fonts); done(); }
                catch (Exception x) when (AppLibrary.IsDiskError(x)) { LiveState.Current.Announce($"The fonts were not installed: {x.Message}", NoteKind.Error); }
            });

    /// <summary>Gives a bar about missing fonts the button that installs those that the library has. For a dialog, where a second one cannot open.</summary>
    public static void OfferIn(InfoBar bar, IEnumerable<string> missing)
    {
        var stored = missing.Select(LibraryFonts.Find).OfType<LibraryFont>().Where(f => f.Place == FontPlace.Stored).ToList();
        if (stored.Count == 0) { bar.ActionButton = null; return; }
        var install = new Button { Content = stored.Count == 1 ? $"Install {stored[0].Family}" : "Install" };
        AutomationProperties.SetAutomationId(install, "InstallFontsHere");
        install.Click += (_, _) => Ask(install, stored, () =>
            (bar.Severity, bar.Title, bar.Message, bar.ActionButton) = (InfoBarSeverity.Success, $"{Shortcuts.Some(stored.Select(f => f.Family).ToList())} {(stored.Count == 1 ? "is" : "are")} installed", "ChurchPresenter shows the slides with it after its next start.", null));
        bar.ActionButton = install;
    }

    static async Task OfferRestartAsync(XamlRoot root)
    {
        bool can = MainWindow.CanRestart;
        var dialog = new ContentDialog
        {
            XamlRoot = root, RequestedTheme = App.Theme, Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = "Restart to use the new fonts", CloseButtonText = can ? "Later" : "OK", DefaultButton = can ? ContentDialogButton.Primary : ContentDialogButton.Close,
            Content = new TextBlock { Text = can ? "ChurchPresenter closes and opens again in this workspace. The screens are off for a few seconds." : "Something is live now, so do it after the service. The alerts in the title bar keep a reminder.", TextWrapping = TextWrapping.Wrap },
        };
        if (can) dialog.PrimaryButtonText = "Restart now";
        AutomationProperties.SetAutomationId(dialog, "RestartForFonts");
        if (await dialog.AskAsync() == ContentDialogResult.Primary) MainWindow.Current?.RestartAsync().Watch();
    }
}
