using System.ComponentModel;

using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Views;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>The Workspace page of the setup dialog: local library, new cloud workspace, or join.</summary>
/// <remarks>
/// Requires: <see cref="ViewModel"/> is set before the page is shown.
/// Ensures: the page changes state only through the view model; selecting a card never changes any element's size or position. Wide: the
/// visible cards share one row of equal columns and fill the step above the folder bar. Narrow: the cards stack as rows above the folder bar.
/// </remarks>
public sealed partial class WorkspaceStep : UserControl
{
    private const double CardSpacing = 12;
    private const double WideCardMinHeight = 200;

    private bool _wide;
    private ScrollViewer? _scroller;

    public WorkspaceStep()
    {
        InitializeComponent();
    }

    public OnboardingViewModel? ViewModel
    {
        get;
        set
        {
            if (field is { } old)
                old.PropertyChanged -= OnViewModelPropertyChanged;

            field = value;
            if (value is not null)
                value.PropertyChanged += OnViewModelPropertyChanged;

            Bindings?.Update();
            ArrangeCards();
        }
    }

    private RadioButton[] VisibleCards => ViewModel?.IsActiveRootBound == true
        ? [CurrentCloudCard, JoinCard]
        : [LocalCard, NewCard, JoinCard];

    // ---- Folder bar text -------------------------------------------------------------------------------------------

    /// <summary>The folder bar follows the choice: the library folder, the folder a new workspace uploads, or the folder a join downloads to.</summary>
    public static string FolderLabelFor(WorkspaceChoice choice) => choice switch
    {
        WorkspaceChoice.CloudNew => "Uploads from",
        WorkspaceChoice.CloudJoin => "Downloads to",
        _ => "Library folder",
    };

    public static string FolderPathFor(WorkspaceChoice choice, string localRoot, string activeRoot, string joinFolder) => choice switch
    {
        WorkspaceChoice.CurrentCloud => activeRoot,
        WorkspaceChoice.CloudJoin => string.IsNullOrWhiteSpace(joinFolder) ? "Choose an empty folder" : joinFolder,
        _ => OnboardingBindings.LibraryPathText(localRoot, activeRoot),
    };

    public static Visibility ShowChangeFolder(WorkspaceChoice choice) =>
        choice == WorkspaceChoice.CurrentCloud ? Visibility.Collapsed : Visibility.Visible;

    // ---- Life cycle -------------------------------------------------------------------------------------------------

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OnboardingViewModel.IsActiveRootBound) or nameof(OnboardingViewModel.Workspace))
            ArrangeCards();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        _scroller = StepLayout.FindScroller(this);
        if (_scroller is not null)
            _scroller.SizeChanged += Scroller_SizeChanged;

        FitHeight();
        ArrangeCards();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        if (_scroller is not null)
            _scroller.SizeChanged -= Scroller_SizeChanged;

        _scroller = null;
    }

    private void Scroller_SizeChanged(object sender, SizeChangedEventArgs e) => FitHeight();

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _wide = StepLayout.Apply(this, e.NewSize.Width);
        ArrangeCards();
    }

    /// <summary>Wide cards fill the step: the page is at least as tall as the scroll viewport, less the scroller's bottom padding.</summary>
    private void FitHeight()
    {
        if (_scroller is { } scroller)
            MinHeight = StepLayout.FillHeight(scroller);
    }

    // ---- Layout -----------------------------------------------------------------------------------------------------

    private void ArrangeCards()
    {
        RadioButton[] visible = VisibleCards;
        CardsRow.Height = _wide ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        CardGrid.ColumnDefinitions.Clear();
        CardGrid.RowDefinitions.Clear();
        CardGrid.ColumnSpacing = _wide ? CardSpacing : 0;
        CardGrid.RowSpacing = _wide ? 0 : 8;
        for (int i = 0; i < visible.Length; i++)
        {
            if (_wide)
                CardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            else
                CardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetColumn(visible[i], _wide ? i : 0);
            Grid.SetRow(visible[i], _wide ? 0 : i);
        }

        foreach (RadioButton card in new[] { CurrentCloudCard, LocalCard, NewCard, JoinCard })
        {
            if (_wide)
                ArrangeCentered(card);
            else
                ArrangeRow(card);
        }
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    /// <summary>Wide card: icon tile above centered text, centered in the card.</summary>
    private static void ArrangeCentered(RadioButton card)
    {
        (Grid content, Border tile, FontIcon icon, StackPanel text) = Parts(card);
        card.VerticalContentAlignment = VerticalAlignment.Stretch;
        card.MinHeight = WideCardMinHeight;
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.Margin = new Thickness(0);
        content.RowSpacing = 14;
        content.VerticalAlignment = VerticalAlignment.Center;
        content.HorizontalAlignment = HorizontalAlignment.Center;
        StyleTile(tile, icon, 56, 26, Brush("SubtleFillColorSecondaryBrush"), HorizontalAlignment.Center);
        Grid.SetColumn(text, 0);
        Grid.SetRow(text, 1);
        AlignText(text, TextAlignment.Center, HorizontalAlignment.Center);
    }

    /// <summary>Narrow row: bare glyph on the left, text beside it, room on the right for the check badge.</summary>
    private static void ArrangeRow(RadioButton card)
    {
        (Grid content, Border tile, FontIcon icon, StackPanel text) = Parts(card);
        card.VerticalContentAlignment = VerticalAlignment.Top;
        card.MinHeight = 0;
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.Margin = new Thickness(0, 0, 28, 0);
        content.ColumnSpacing = 16;
        content.VerticalAlignment = VerticalAlignment.Top;
        content.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleTile(tile, icon, double.NaN, 20, null, HorizontalAlignment.Left);
        Grid.SetRow(text, 0);
        Grid.SetColumn(text, 1);
        AlignText(text, TextAlignment.Left, HorizontalAlignment.Stretch);
    }

    private static (Grid Content, Border Tile, FontIcon Icon, StackPanel Text) Parts(RadioButton card)
    {
        var content = (Grid)card.Content;
        content.RowDefinitions.Clear();
        content.ColumnDefinitions.Clear();
        var tile = (Border)content.Children[0];
        return (content, tile, (FontIcon)tile.Child, (StackPanel)content.Children[1]);
    }

    private static void StyleTile(Border tile, FontIcon icon, double size, double glyph, Brush? background, HorizontalAlignment alignment)
    {
        tile.Width = size;
        tile.Height = size;
        tile.Background = background;
        tile.HorizontalAlignment = alignment;
        icon.FontSize = glyph;
    }

    private static void AlignText(StackPanel text, TextAlignment alignment, HorizontalAlignment horizontal)
    {
        text.HorizontalAlignment = horizontal;
        foreach (TextBlock line in text.Children.OfType<TextBlock>())
            line.TextAlignment = alignment;
    }

    // ---- Input ------------------------------------------------------------------------------------------------------

    private void Local_Checked(object sender, RoutedEventArgs e) => Choose(WorkspaceChoice.Local);

    private void CloudNew_Checked(object sender, RoutedEventArgs e) => Choose(WorkspaceChoice.CloudNew);

    private void CloudJoin_Checked(object sender, RoutedEventArgs e) => Choose(WorkspaceChoice.CloudJoin);

    private void CurrentCloud_Checked(object sender, RoutedEventArgs e) => Choose(WorkspaceChoice.CurrentCloud);

    private void Choose(WorkspaceChoice choice)
    {
        if (ViewModel is { } vm && vm.Workspace != choice)
            vm.Workspace = choice;
    }

    /// <summary>Picks the folder the bar shows: the join target for a join, otherwise the library folder.</summary>
    private async void ChangeFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = await SettingsStoragePickers.PickFolderAsync("Use this folder");
            if (ViewModel is not { } vm || string.IsNullOrWhiteSpace(path))
                return;

            if (vm.Workspace == WorkspaceChoice.CloudJoin)
                vm.JoinFolder = path;
            else
                vm.LocalRoot = path;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The picker failed; keep the folder as it was so the app does not crash.
        }
    }
}
