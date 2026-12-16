using System.Threading.Tasks;

using ChurchPresenter.Features.Editor.Shells;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.SlideCard;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Features.Editor;

/// <summary>Thin presentation Editor page: hosts the shared <see cref="EditorShellHost"/> with the Presentation shell plugin.</summary>
public sealed partial class EditorWorkspacePage : Page, IEditorShellPage
{
    // Completes after the first document load, so the first-open entrance shows a filled page (I176).
    private readonly TaskCompletionSource _firstDocumentLoad = new();

    public EditorWorkspaceViewModel ViewModel { get; }

    public IEditorShellPlugin Plugin { get; }

    public EditorShellHost ShellHost => EditorHost;

    public EditorWorkspacePage()
        : this(App.Services)
    {
    }

    private EditorWorkspacePage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        InitializeComponent();
        ViewModel = services.GetRequiredService<EditorWorkspaceViewModel>();
        Plugin = services.GetRequiredService<IEditorShellCatalog>().Resolve(EditorShellKind.Presentation);
        ViewModel.AttachShell(Plugin);
        DataContext = ViewModel;
        EditorHost.Attach(ViewModel, Plugin);
        EditorHost.RunFirstOpenEntrance(ChurchPresenter.Services.Shell.FirstOpenKeys.Editor, _firstDocumentLoad.Task);
        Loaded += EditorWorkspacePage_Loaded;
        ActualThemeChanged += EditorWorkspacePage_ActualThemeChanged;
    }

    /// <inheritdoc />
    public Task<bool> CanLeaveAsync() => ViewModel.ConfirmNavigateAwayAsync();

    private void EditorWorkspacePage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        foreach (var slide in ViewModel.Slides)
            slide.NotifyThemeChromeChanged();
    }

    private async void EditorWorkspacePage_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            // The page is kept between visits (I178): the first visit loads the document, a revisit reloads it only if it changed.
            if (_firstDocumentLoad.Task.IsCompleted)
                await ViewModel.ResumeAsync().ConfigureAwait(true);
            else
                await ViewModel.InitializeAsync().ConfigureAwait(true);

            EditorHost.SyncSelection();
        }
        finally
        {
            ChurchPresenter.Hosting.ShowNavigationDiagnostics.Log("PageReady", $"page=Editor revisit={_firstDocumentLoad.Task.IsCompleted}");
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
