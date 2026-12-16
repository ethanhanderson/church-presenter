using System.ComponentModel;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.ViewModels;
using ChurchPresenter.Views;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

/// <summary>
/// The Show page Macros panel view (C825, I173). It binds <see cref="MacrosPanelViewModel"/> and changes macros only through it.
/// A click on a row runs the macro; a click on a chip opens the action popover; right-click, Shift+F10, or the context key opens the menu.
/// Ensures: no event handler throws into the dispatcher; a failure shows in <see cref="MacrosPanelViewModel.StatusMessage"/>.
/// </summary>
public sealed partial class MacrosPanelView : UserControl
{
    // A palette tile drag carries this prefix and the action kind as text, so a drop on a row knows it is an action and not other text.
    private const string PaletteDragPrefix = "churchpresenter-macro-action:";
    private const string RowDragFormat = "ChurchPresenter.MacroPanelRow";
    private const string ChipDragFormat = "ChurchPresenter.MacroPanelChip";

    private static FontFamily? _symbolFont;
    private static readonly FontFamily TextFont = new("Segoe UI Variable Display");

    private MacrosPanelViewModel? _panel;
    private MacroActionPopoverViewModel? _shownPopover;
    private bool _dialogOpen;
    private MacroPanelRowViewModel? _draggedRow;
    private MacroPanelChipViewModel? _draggedChip;
    private bool _subscribed;

    public MacrosPanelView()
    {
        InitializeComponent();
        AddAccelerators(MacroList);
        AddAccelerators(MacroGrid);
        Loaded += (_, _) => Subscribe(true);
        Unloaded += (_, _) =>
        {
            // The palette lives in a popup; close it so it does not float over another tab.
            PalettePopup.IsOpen = false;
            Subscribe(false);
        };
    }

    /// <summary>Raised when the operator asks for the full macro editor. The value is the macro to open, or null.</summary>
    public event EventHandler<string?>? OpenEditorRequested;

    /// <summary>The bound panel view model, or null before one is set.</summary>
    public MacrosPanelViewModel? Panel
    {
        get => _panel;
        set
        {
            if (ReferenceEquals(_panel, value))
                return;

            Subscribe(false);
            _panel = value;
            if (IsLoaded)
                Subscribe(true);

            Bindings.Update();
        }
    }

    // x:Load rebuilds this view on each tab switch while the panel view model lives on, so only a loaded view listens to it.
    // An unloaded view also closes the popover: its flyout is gone, so its unsaved draft is discarded (I173).
    private void Subscribe(bool on)
    {
        if (_panel is null || on == _subscribed)
            return;

        _subscribed = on;
        if (on)
        {
            _panel.PropertyChanged += Panel_PropertyChanged;
            return;
        }

        _panel.PropertyChanged -= Panel_PropertyChanged;
        _panel.ClosePopover();
    }

    /// <summary>The font of a tile glyph: the symbol font for an icon glyph, the text font for a digit or letter.</summary>
    public static FontFamily IconFont(string? glyph)
    {
        if (string.IsNullOrEmpty(glyph) || glyph[0] < '')
            return TextFont;

        _symbolFont ??= Application.Current.Resources.TryGetValue("SymbolThemeFontFamily", out object? font) && font is FontFamily family
            ? family
            : new FontFamily("Segoe Fluent Icons");
        return _symbolFont;
    }

    /// <summary>The chip tooltip: the action title, then its warning.</summary>
    public static string ChipTip(MacroPanelChip? chip) =>
        chip is null ? string.Empty : string.Join("\n", new[] { chip.IsEnabled ? chip.Title : $"{chip.Title} (off)", chip.Issue }.OfType<string>());

    /// <summary>A disabled action is skipped at run time, so its chip shows dimmed.</summary>
    public static double ChipOpacity(MacroPanelChip? chip) => chip is { IsEnabled: false } ? 0.4 : 1.0;

    /// <summary>The tile badge backing shows only when at least one badge shows, so an empty backing never draws.</summary>
    public static Visibility AnyBadge(bool hasWarning, bool runOnStartup, bool hasEventTriggers) =>
        hasWarning || runOnStartup || hasEventTriggers ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The chip glyph color: caution for a warning, accent while the run is on it.</summary>
    public static Brush? ChipForeground(MacroPanelChip? chip)
    {
        string key = chip switch
        {
            { Issue: not null } => "SystemFillColorCautionBrush",
            { IsActive: true } => "AccentTextFillColorPrimaryBrush",
            _ => "TextFillColorPrimaryBrush",
        };
        return Application.Current.Resources.TryGetValue(key, out object? brush) ? brush as Brush : null;
    }

    /// <summary>The Segoe Fluent glyph of a palette glyph key.</summary>
    public static string PaletteGlyph(string? key) => MacroEditorRowText.Glyph(key);

    // Rows: a click runs the stored macro at once (owner decision, C825). Enter on a focused row also raises ItemClick.
    private void Macros_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is MacroPanelRowViewModel { IsRenaming: false } row && _panel is { } panel)
            panel.RunCommand.Execute(row);
    }

    private void Chip_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not MacroPanelChipViewModel chip || _panel is null)
            return;

        // If, WaitUntil, and unsupported actions have no popover; they open the full editor.
        if (!chip.Chip.EditsInPopover)
        {
            OpenEditorRequested?.Invoke(this, chip.MacroId);
            return;
        }

        _ = _panel.OpenActionAsync(chip);
    }

    private void Panel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MacrosPanelViewModel.Popover))
            SyncPopover();
    }

    // The view model owns the popover state; the flyout follows it. A popover the view model closed (an edit on the same macro) hides here.
    private void SyncPopover()
    {
        if (_panel?.Popover is not { } popover)
        {
            ActionPopover.Hide();
            return;
        }

        _shownPopover = popover;
        ActionPopover.ShowAt(AnchorFor(popover.MacroId, out FlyoutPlacementMode placement), new FlyoutShowOptions { Placement = placement });
    }

    // The popover sits outside the panel so it never covers the list: beside the full-width list row, or beside the panel top in the grid.
    private FrameworkElement AnchorFor(string macroId, out FlyoutPlacementMode placement)
    {
        MacroPanelRowViewModel? row = _panel?.Rows.FirstOrDefault(r => string.Equals(r.Id, macroId, StringComparison.OrdinalIgnoreCase));
        if (_panel is { IsListView: true } && ContainerOf(row) is { } container)
        {
            placement = FlyoutPlacementMode.Left;
            return container;
        }

        placement = FlyoutPlacementMode.LeftEdgeAlignedTop;
        return this;
    }

    // Light dismiss and Escape close the popover; its unsaved draft is discarded. A flyout hidden for another popover leaves the new one alone.
    private void ActionPopover_Closed(object sender, object e)
    {
        MacroActionPopoverViewModel? closing = _shownPopover;
        _shownPopover = null;
        if (closing is not null && ReferenceEquals(_panel?.Popover, closing))
            _panel!.ClosePopover();
    }

    private void PopoverOpenEditor_Click(object sender, RoutedEventArgs e)
    {
        string? macroId = _panel?.Popover?.MacroId;
        ActionPopover.Hide();
        OpenEditorRequested?.Invoke(this, macroId);
    }

    private void Status_CloseButtonClick(InfoBar sender, object args) => _panel?.ClearStatus();

    // Inline rename: Enter saves, Escape cancels, leaving the box saves. Enter is handled here so it never reaches the list and runs the macro.
    private void RenameBox_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.Focus(FocusState.Programmatic);
            box.SelectAll();
        }
    }

    private void RenameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is not (VirtualKey.Enter or VirtualKey.Escape) || sender is not FrameworkElement { DataContext: MacroPanelRowViewModel row })
            return;

        e.Handled = true;
        _ = CommitRenameAsync(row, e.Key == VirtualKey.Enter);
    }

    private void RenameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MacroPanelRowViewModel row })
            _ = CommitRenameAsync(row, accept: true);
    }

    private async Task CommitRenameAsync(MacroPanelRowViewModel row, bool accept)
    {
        if (_panel is null)
            return;

        await _panel.CommitRenameAsync(row, accept);
        if (ContainerOf(row) is Control container)
            container.Focus(FocusState.Programmatic);
    }

    // The Action Palette: a tile drags its kind as text; a click adds the kind to the selected macro.
    private void PaletteTiles_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.FirstOrDefault() is not MacroPaletteEntry entry || entry.IsHeader)
        {
            e.Cancel = true;
            return;
        }

        e.Data.SetText(PaletteDragPrefix + entry.Kind);
        e.Data.RequestedOperation = DataPackageOperation.Copy;
    }

    private void PaletteTile_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (_panel is null || e.ClickedItem is not MacroPaletteEntry entry)
            return;

        if (_panel.SelectedRow is not { } row)
        {
            _panel.ShowStatus("Select a macro first, or drag the action onto a macro.");
            return;
        }

        _ = _panel.AddActionAsync(row, entry.Kind);
    }

    // Row drag (reorder) is accepted only in a stored collection; a chip drag never lands on a row; otherwise palette text adds an action.
    private void Row_DragOver(object sender, DragEventArgs e)
    {
        if (_draggedRow is { } dragged)
        {
            bool canMove = _panel?.IsStoredCollection == true && sender is FrameworkElement { DataContext: MacroPanelRowViewModel target } && !ReferenceEquals(target, dragged);
            e.AcceptedOperation = canMove ? DataPackageOperation.Move : DataPackageOperation.None;
            e.DragUIOverride.Caption = canMove ? "Move here" : string.Empty;
            return;
        }

        if (_draggedChip is not null || !e.DataView.Contains(StandardDataFormats.Text))
            return;

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Add action";
    }

    private async void Row_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: MacroPanelRowViewModel row } || _panel is not { } panel)
            return;

        if (_draggedRow is { } dragged)
        {
            _draggedRow = null;
            await panel.MoveRowAsync(dragged, row);
            return;
        }

        if (_draggedChip is not null)
            return;

        // The deferral keeps the drop open until the text is read; without it the drop ends at the first await.
        DragOperationDeferral deferral = e.GetDeferral();
        string? kind = null;
        try
        {
            string text = await e.DataView.GetTextAsync();
            kind = text.StartsWith(PaletteDragPrefix, StringComparison.Ordinal) ? text[PaletteDragPrefix.Length..] : null;
        }
        catch (Exception ex)
        {
            panel.ShowStatus($"Could not add the action: {ex.Message}");
        }
        finally
        {
            deferral.Complete();
        }

        if (kind is not null)
            await panel.AddActionAsync(row, kind);
    }

    // Row drag: the view keeps the dragged row so DragOver can decide at once (reading the data package is async).
    private void Rows_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (_panel?.IsStoredCollection != true || e.Items.FirstOrDefault() is not MacroPanelRowViewModel row || row.IsRenaming)
        {
            e.Cancel = true;
            return;
        }

        _draggedRow = row;
        e.Data.SetData(RowDragFormat, row.Id);
        e.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void Rows_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) => _draggedRow = null;

    // Chip drag: an action moves only inside its own macro.
    private void Chips_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.FirstOrDefault() is not MacroPanelChipViewModel chip)
        {
            e.Cancel = true;
            return;
        }

        _draggedChip = chip;
        e.Data.SetData(ChipDragFormat, chip.Chip.ActionId);
        e.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void Chips_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) => _draggedChip = null;

    private void Chip_DragOver(object sender, DragEventArgs e)
    {
        // Handled, so the row under the chip does not also take the drag.
        e.Handled = true;
        bool canMove = _draggedChip is { } dragged && sender is FrameworkElement { DataContext: MacroPanelChipViewModel target }
            && !ReferenceEquals(target, dragged) && string.Equals(target.MacroId, dragged.MacroId, StringComparison.OrdinalIgnoreCase);
        if (canMove)
        {
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = "Move here";
            return;
        }

        // A palette tile or a row over a chip acts as over its row.
        e.Handled = false;
    }

    private async void Chip_Drop(object sender, DragEventArgs e)
    {
        if (_draggedChip is not { } dragged || sender is not FrameworkElement { DataContext: MacroPanelChipViewModel target } || _panel is not { } panel)
            return;

        e.Handled = true;
        _draggedChip = null;
        await panel.MoveActionAsync(dragged, target);
    }

    /// <summary>The Action Palette width in effective pixels: wide enough for four tiles in a row.</summary>
    public double PaletteWidth => 560;

    // The popup sits in the first row of Root, so its origin is the panel's top-left corner; a negative offset puts it left of the panel.
    private void OpenPalette()
    {
        const double gap = 8;
        PalettePopup.HorizontalOffset = -(PaletteWidth + gap);
        PalettePopup.VerticalOffset = 0;
        PaletteCard.MaxHeight = Math.Max(240, Root.ActualHeight);
        PalettePopup.IsOpen = true;
    }

    private void ClosePalette_Click(object sender, RoutedEventArgs e) => PalettePopup.IsOpen = false;

    private ListViewBase ActiveList => _panel?.IsGridView == true ? MacroGrid : MacroList;

    private FrameworkElement? ContainerOf(object? item) =>
        item is null ? null : ActiveList.ContainerFromItem(item) as FrameworkElement;

    // Only one ContentDialog can be open at a time; a second ShowAsync throws.
    private async Task<bool> ConfirmAsync(string title, string message, string action)
    {
        if (_dialogOpen || XamlRoot is null)
            return false;

        _dialogOpen = true;
        try
        {
            // ConfigureForPage sets the XamlRoot and the window's theme (see MacroEditorDialog).
            var dialog = new ContentDialog
            {
                Title = title,
                Content = message,
                PrimaryButtonText = action,
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
            }.ConfigureForPage(this);
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        finally
        {
            _dialogOpen = false;
        }
    }
}
