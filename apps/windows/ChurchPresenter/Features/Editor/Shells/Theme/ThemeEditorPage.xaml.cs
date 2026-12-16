using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.SlideCard;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Features.Editor.Shells;

/// <summary>
/// Thin Theme Editor page: a distinct page type (routes key on page type) that hosts <see cref="EditorShellHost"/> with the Theme plugin.
/// It reloads the theme on entry and flushes on leave (C456); it never writes the active presentation selection.
/// </summary>
public sealed partial class ThemeEditorPage : Page, IEditorShellPage
{
    // Completes after the first theme load, so the first-open entrance shows a filled page (I176).
    private readonly TaskCompletionSource _firstDocumentLoad = new();

    public ThemeEditorPage()
        : this(App.Services)
    {
    }

    private ThemeEditorPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        InitializeComponent();
        ViewModel = services.GetRequiredService<EditorWorkspaceViewModel>();
        Plugin = services.GetRequiredService<IEditorShellCatalog>().Resolve(EditorShellKind.Theme);
        ViewModel.AttachShell(Plugin);
        DataContext = ViewModel;
        ThemeShellHost.Attach(ViewModel, Plugin);
        ThemeShellHost.RunFirstOpenEntrance(ChurchPresenter.Services.Shell.FirstOpenKeys.ThemeLibrary, _firstDocumentLoad.Task);
        Loaded += ThemeEditorPage_Loaded;
        ActualThemeChanged += ThemeEditorPage_ActualThemeChanged;
    }

    public EditorWorkspaceViewModel ViewModel { get; }

    /// <inheritdoc />
    public IEditorShellPlugin Plugin { get; }

    /// <inheritdoc />
    public EditorShellHost ShellHost => ThemeShellHost;

    /// <inheritdoc />
    public Task<bool> CanLeaveAsync() => ViewModel.ConfirmNavigateAwayAsync();

    private void ThemeEditorPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        foreach (var slide in ViewModel.Slides)
            slide.NotifyThemeChromeChanged();
    }

    private async void ThemeEditorPage_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            // The page is kept between visits (I178): the first visit loads the document, a revisit reloads it only if it changed.
            if (_firstDocumentLoad.Task.IsCompleted)
                await ViewModel.ResumeAsync().ConfigureAwait(true);
            else
                await ViewModel.InitializeAsync().ConfigureAwait(true);

            ThemeShellHost.SyncSelection();
        }
        finally
        {
            ChurchPresenter.Hosting.ShowNavigationDiagnostics.Log("PageReady", $"page=ThemeLibrary revisit={_firstDocumentLoad.Task.IsCompleted}");
            _firstDocumentLoad.TrySetResult();
        }

        await ViewModel.WarmSlideCardsAsync().ConfigureAwait(true);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.Detach();
        SlideCardPageLifecycle.OnNavigatedFrom(this, ViewModel.Slides);
        base.OnNavigatedFrom(e);
    }
}
