using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;

using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Model;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>One choice in a screen picker: "None" or one display.</summary>
internal sealed record DisplayChoice(int? Index, string Label);

/// <summary>The Displays page of the setup dialog: a scaled, clickable arrangement preview and the audience and stage pickers.</summary>
/// <remarks>
/// Requires: <see cref="ViewModel"/> is set before the page is shown.
/// Ensures: the pickers and the preview always show <see cref="OnboardingViewModel.AudienceDisplay"/>, <see cref="OnboardingViewModel.StageDisplay"/>,
/// and the display list; the page changes state only through <c>AssignAudienceCommand</c> and <c>AssignStageCommand</c>.
/// </remarks>
public sealed partial class DisplaysStep : UserControl
{
    private const double PreviewMargin = 8;
    private const double MinTileHeightForName = 48;
    private bool _syncing;
    private List<DisplayChoice> _choices = [];

    public DisplaysStep()
    {
        InitializeComponent();
    }

    public OnboardingViewModel? ViewModel
    {
        get;
        set
        {
            Detach(field);
            field = value;
            if (value is null)
                return;

            value.Displays.CollectionChanged += OnDisplaysChanged;
            value.PropertyChanged += OnViewModelPropertyChanged;
            Refresh();
        }
    }

    private void Detach(OnboardingViewModel? old)
    {
        if (old is null)
            return;

        old.Displays.CollectionChanged -= OnDisplaysChanged;
        old.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnDisplaysChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OnboardingViewModel.AudienceDisplay) or nameof(OnboardingViewModel.StageDisplay))
            SyncSelection();
    }

    private void Refresh()
    {
        if (ViewModel is not { } vm)
            return;

        _choices = [new DisplayChoice(null, "None"), .. vm.Displays.Select(static d => new DisplayChoice(d.Index, OnboardingBindings.DisplayLabel(d)))];
        _syncing = true;
        try
        {
            AudienceCombo.ItemsSource = _choices;
            StageCombo.ItemsSource = _choices;
        }
        finally
        {
            _syncing = false;
        }

        bool single = vm.Displays.Count <= 1;
        OneScreenBar.IsOpen = single;
        OneScreenBar.Visibility = single ? Visibility.Visible : Visibility.Collapsed;
        SyncSelection();
    }

    private void SyncSelection()
    {
        if (ViewModel is not { } vm)
            return;

        _syncing = true;
        try
        {
            AudienceCombo.SelectedItem = _choices.FirstOrDefault(c => c.Index == vm.AudienceDisplay);
            StageCombo.SelectedItem = _choices.FirstOrDefault(c => c.Index == vm.StageDisplay);
        }
        finally
        {
            _syncing = false;
        }

        DrawPreview();
    }

    private void AudienceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && ViewModel is { } vm && AudienceCombo.SelectedItem is DisplayChoice choice)
            vm.AssignAudienceCommand.Execute(choice.Index);
    }

    private void StageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && ViewModel is { } vm && StageCombo.SelectedItem is DisplayChoice choice)
            vm.AssignStageCommand.Execute(choice.Index);
    }

    private void Identify_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm)
            return;

        foreach (OnboardingDisplay display in vm.Displays)
            vm.IdentifyCommand.Execute(display.Index);
    }

    private void PreviewCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawPreview();

    private void DrawPreview()
    {
        PreviewCanvas.Children.Clear();
        if (ViewModel is not { } vm || vm.Displays.Count == 0 || PreviewCanvas.ActualWidth <= 0 || PreviewCanvas.ActualHeight <= 0)
            return;

        int minX = vm.Displays.Min(static d => d.X);
        int minY = vm.Displays.Min(static d => d.Y);
        double totalWidth = Math.Max(1, vm.Displays.Max(static d => d.X + d.Width) - minX);
        double totalHeight = Math.Max(1, vm.Displays.Max(static d => d.Y + d.Height) - minY);
        double availableWidth = Math.Max(1, PreviewCanvas.ActualWidth - 2 * PreviewMargin);
        double availableHeight = Math.Max(1, PreviewCanvas.ActualHeight - 2 * PreviewMargin);
        double scale = Math.Min(availableWidth / totalWidth, availableHeight / totalHeight);
        double offsetX = (PreviewCanvas.ActualWidth - totalWidth * scale) / 2;
        double offsetY = (PreviewCanvas.ActualHeight - totalHeight * scale) / 2;

        foreach (OnboardingDisplay display in vm.Displays)
        {
            Button tile = CreateTileButton(vm, display, display.Width * scale, display.Height * scale);
            Canvas.SetLeft(tile, offsetX + (display.X - minX) * scale);
            Canvas.SetTop(tile, offsetY + (display.Y - minY) * scale);
            PreviewCanvas.Children.Add(tile);
        }
    }

    private Button CreateTileButton(OnboardingViewModel vm, OnboardingDisplay display, double width, double height)
    {
        Button button = new()
        {
            Width = Math.Max(1, width),
            Height = Math.Max(1, height),
            Tag = display.Index,
            Style = (Style)Resources["DisplayTileButtonStyle"],
            Content = CreateTile(vm, display, height),
        };
        string role = vm.AudienceDisplay == display.Index ? "audience" : vm.StageDisplay == display.Index ? "stage" : "not used";
        AutomationProperties.SetName(button, $"Screen {display.Index + 1}, {display.Name}, {role}");
        ToolTipService.SetToolTip(button, "Click to set audience / stage / clear");
        button.Click += Tile_Click;
        return button;
    }

    /// <summary>Click cycles a display: not used to audience, audience to stage, stage to not used.</summary>
    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm || sender is not FrameworkElement { Tag: int index })
            return;

        if (vm.AudienceDisplay == index)
            vm.AssignStageCommand.Execute(index);
        else if (vm.StageDisplay == index)
            vm.AssignStageCommand.Execute(null);
        else
            vm.AssignAudienceCommand.Execute(index);
    }

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e) => StepLayout.Apply(this, e.NewSize.Width);

    private Border CreateTile(OnboardingViewModel vm, OnboardingDisplay display, double height)
    {
        bool isAudience = vm.AudienceDisplay == display.Index;
        bool isStage = vm.StageDisplay == display.Index;

        StackPanel content = new() { Margin = new Thickness(6, 4, 6, 4), VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(new TextBlock
        {
            Text = (display.Index + 1).ToString(CultureInfo.CurrentCulture),
            Style = (Style)Resources[isAudience ? "DisplayNumberAudienceStyle" : "DisplayNumberNormalStyle"],
        });
        if (height >= MinTileHeightForName)
        {
            content.Children.Add(new TextBlock
            {
                Text = display.Name,
                Style = (Style)Resources[isAudience ? "DisplayNameAudienceStyle" : "DisplayNameNormalStyle"],
            });
        }

        return new Border
        {
            Style = (Style)Resources[isAudience ? "DisplayTileAudienceStyle" : isStage ? "DisplayTileStageStyle" : "DisplayTileNoneStyle"],
            Child = content,
        };
    }
}
