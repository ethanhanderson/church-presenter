using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Output;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace ChurchPresenter.Views;

/// <summary>AutomationId text of the Layers page controls, one place for the page and the UI tests.</summary>
internal static class LayersPageIds
{
    /// <summary>Accessible name of a control of a layer row, such as "Opacity, Lobby slides".</summary>
    public static string Label(string what, string layerName) => $"{what}, {layerName}";

    public static string Row(string id) => $"LayersRow_{id}";

    public static string Enabled(string id) => $"LayersEnabled_{id}";

    public static string More(string id) => $"LayersMore_{id}";

    public static string Rename(string id) => $"LayersRename_{id}";

    public static string MoveUp(string id) => $"LayersMoveUp_{id}";

    public static string MoveDown(string id) => $"LayersMoveDown_{id}";

    public static string Delete(string id) => $"LayersDelete_{id}";

    public static string Opacity(string id) => $"LayersOpacity_{id}";

    public static string Blend(string id) => $"LayersBlend_{id}";

    public static string Transition(string id) => $"LayersTransition_{id}";

    public static string MediaLink(string id) => $"LayersMediaLink_{id}";

    public static string DefaultTargetRow(string pickerId) => pickerId + "Row";
}

/// <summary>Picks the audio lane template (enable switch only) or the full layer template.</summary>
public sealed partial class LayerRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? LayerTemplate { get; set; }

    public DataTemplate? AudioTemplate { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) =>
        item is LayerItem { IsAudio: true } ? AudioTemplate : LayerTemplate;

    // ItemsControl calls this overload, and the base version does not forward to the one above.
    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) =>
        SelectTemplateCore(item);
}

/// <summary>
/// Settings > Screens > Layers: manage the layer stack. The page only reads and writes <see cref="LayersSettingsViewModel"/>;
/// every edit reaches the stack through <c>ILayerStackService</c>.
/// </summary>
public sealed partial class SettingsLayersPage : Page
{
    // Content width of the Add and Rename dialogs, inside the ContentDialog limits.
    private const double DialogContentWidth = 360;

    public LayersSettingsViewModel ViewModel { get; }

    public static IReadOnlyList<string> BlendNames { get; } = Enum.GetNames<LayerBlendMode>();

    public SettingsLayersPage()
        : this(App.Services)
    {
    }

    private SettingsLayersPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<LayersSettingsViewModel>();
        InitializeComponent();
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    internal static Visibility ToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Attach();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.Detach();

    private static LayerItem? ItemOf(object? sender) => (sender as FrameworkElement)?.Tag as LayerItem;

    // ── Row events ───────────────────────────────────────────────────────────

    private async void Enabled_Toggled(object sender, RoutedEventArgs e)
    {
        // A toggle the view model set while it refreshed, or one that matches the row, is not an operator edit.
        if (ViewModel.IsRefreshing || sender is not ToggleSwitch { Tag: LayerItem item } toggle || toggle.IsOn == item.IsEnabled)
            return;

        await ViewModel.SetEnabledAsync(item, toggle.IsOn);
    }

    private async void Opacity_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (ViewModel.IsRefreshing || ItemOf(sender) is not { } item || Math.Abs(item.OpacityPercent - e.NewValue) < 0.5)
            return;

        item.OpacityPercent = e.NewValue;
        await ViewModel.SetOpacityAsync(item, e.NewValue);
    }

    private async void Blend_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewModel.IsRefreshing || ItemOf(sender) is not { } item || e.AddedItems.FirstOrDefault() is not string name || name == item.BlendName)
            return;

        await ViewModel.SetBlendAsync(item, name);
    }

    private async void Transition_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewModel.IsRefreshing || ItemOf(sender) is not { } item || e.AddedItems.FirstOrDefault() is not LayerChoice choice || choice == item.TransitionChoice)
            return;

        await ViewModel.SetTransitionAsync(item, choice);
    }

    private async void MediaLink_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewModel.IsRefreshing || ItemOf(sender) is not { } item || e.AddedItems.FirstOrDefault() is not LayerChoice choice || choice == item.MediaChoice)
            return;

        await ViewModel.SetMediaLayerAsync(item, choice);
    }

    private async void DefaultTarget_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewModel.IsRefreshing || (sender as FrameworkElement)?.Tag is not DefaultTargetItem item
            || e.AddedItems.FirstOrDefault() is not LayerChoice choice || choice == item.Choice)
        {
            return;
        }

        await ViewModel.SetDefaultTargetAsync(item, choice);
    }

    private async void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } item)
            await ViewModel.MoveAsync(item, towardTop: true);
    }

    private async void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } item)
            await ViewModel.MoveAsync(item, towardTop: false);
    }

    // Alt+Up and Alt+Down move the layer of the focused row.
    private async void MoveUpAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (ItemOf(args.Element) is { CanMoveUp: true } item)
            await ViewModel.MoveAsync(item, towardTop: true);
    }

    private async void MoveDownAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (ItemOf(args.Element) is { CanMoveDown: true } item)
            await ViewModel.MoveAsync(item, towardTop: false);
    }

    // ── Dialogs ──────────────────────────────────────────────────────────────

    // One dialog at a time: a second ContentDialog while one is open throws.
    private bool _dialogOpen;

    private ContentDialog NewDialog(string automationId, string title, object? content, string primary)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = primary,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        AutomationProperties.SetAutomationId(dialog, automationId);
        return dialog;
    }

    // Shows the dialog. Returns true when the operator pressed the primary button, or pressed Enter in <paramref name="box"/>.
    private async Task<bool> ConfirmAsync(ContentDialog dialog, TextBox? box = null)
    {
        if (_dialogOpen)
            return false;

        bool enter = false;
        if (box is not null)
        {
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.Enter && dialog.IsPrimaryButtonEnabled)
                {
                    enter = true;
                    e.Handled = true;
                    dialog.Hide();
                }
            };
        }

        _dialogOpen = true;
        try
        {
            return await dialog.ShowAsync() == ContentDialogResult.Primary || enter;
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen || ItemOf(sender) is not { } item)
            return;

        var box = new TextBox
        {
            Header = "Name",
            Text = item.Name,
            SelectionStart = 0,
            SelectionLength = item.Name.Length,
            MaxLength = LayerStackEdits.MaxNameLength,
            Width = DialogContentWidth,
        };
        AutomationProperties.SetAutomationId(box, "LayersRenameBox");
        ContentDialog dialog = NewDialog("LayersRenameDialog", "Rename layer", box, "Rename");
        box.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0;
        if (await ConfirmAsync(dialog, box) && box.Text.Trim() != item.Name && box.Text.Trim().Length > 0)
            await ViewModel.RenameAsync(item, box.Text.Trim());
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen || ItemOf(sender) is not { CanDelete: true } item)
            return;

        ContentDialog dialog = NewDialog(
            "LayersDeleteDialog",
            $"Delete “{item.Name}”?",
            "Its routes in every Look and its place in clear groups are removed too.",
            "Delete");
        dialog.DefaultButton = ContentDialogButton.Close;
        if (await ConfirmAsync(dialog))
            await ViewModel.RemoveAsync(item);
    }

    // Reset to the standard layers. The dialog says what is lost, and Cancel is the default button.
    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen)
            return;

        ContentDialog dialog = NewDialog(
            "LayersResetDialog",
            "Reset layers to the defaults?",
            "Your custom layers, their opacity and blend settings, and your default layer choices are removed. Their routes in every Look and their place in clear groups are removed too. Content that is live on a removed layer is cleared.",
            "Reset");
        dialog.DefaultButton = ContentDialogButton.Close;
        if (await ConfirmAsync(dialog))
            await ViewModel.ResetToDefaultAsync();
    }

    private async void AddLayer_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen)
            return;

        var name = new TextBox { Header = "Name", PlaceholderText = "Lobby slides", MaxLength = LayerStackEdits.MaxNameLength };
        AutomationProperties.SetAutomationId(name, "LayersAddNameBox");
        var kind = new ComboBox
        {
            Header = "Content type",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = ViewModel.ContentChoices,
            DisplayMemberPath = nameof(LayerContentChoice.Label),
            SelectedIndex = 0,
        };
        AutomationProperties.SetAutomationId(kind, "LayersAddKindBox");
        var inLooks = new CheckBox { Content = "Show in new Looks", IsChecked = true };
        AutomationProperties.SetAutomationId(inLooks, "LayersAddInLooks");
        // A fixed width keeps the dialog from growing while the operator types.
        var panel = new StackPanel { Spacing = 12, Width = DialogContentWidth };
        panel.Children.Add(name);
        panel.Children.Add(kind);
        panel.Children.Add(inLooks);

        ContentDialog dialog = NewDialog("LayersAddDialog", "Add layer", panel, "Add");
        dialog.IsPrimaryButtonEnabled = false;
        name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = name.Text.Trim().Length > 0;
        if (await ConfirmAsync(dialog, name) && kind.SelectedItem is LayerContentChoice choice && name.Text.Trim().Length > 0)
            await ViewModel.AddAsync(name.Text, choice, inLooks.IsChecked == true);
    }
}
