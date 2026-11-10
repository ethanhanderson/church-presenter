using System;
using System.Linq;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Features.Show.Deck;

public sealed partial class ShowDeckContentPresenter
{
    private async void BrowseStackArrangementCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox cb || cb.Tag is not ShowPresentationDeckSection section)
            return;
        if (e.AddedItems.Count == 0)
            return;
        if (section.ArrangementPickerSelectedItem is not NamedArrangement selected)
            return;
        await Vm.SetBrowseStackArrangementAsync(section, selected).ConfigureAwait(true);
    }

    private void AutoAdvanceToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton btn)
            return;

        if (btn.Tag is ShowPresentationDeckSection section)
        {
            btn.IsChecked = section.IsAutoAdvanceEnabled;
            _autoAdvanceFlyoutSection = section;
            var flyout = CreateBrowseStackAutoAdvanceMenuFlyout();
            ApplyAutoAdvanceTickMarks(flyout, section.AutoAdvanceSeconds);
            flyout.ShowAt(btn);
            return;
        }

        btn.IsChecked = Vm.IsAutoAdvanceEnabled;
        _autoAdvanceFlyoutSection = null;
        var menu = CreateBrowseStackAutoAdvanceMenuFlyout();
        ApplyAutoAdvanceTickMarks(menu, Vm.AutoAdvanceSeconds);
        menu.ShowAt(btn);
    }

    private MenuFlyout CreateBrowseStackAutoAdvanceMenuFlyout()
    {
        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var off = new MenuFlyoutItem { Text = "Off", Tag = "0" };
        off.Click += AutoAdvance_Off_Click;
        flyout.Items.Add(off);
        flyout.Items.Add(new MenuFlyoutSeparator());
        foreach (var (label, secs) in new[] { ("5 seconds", 5), ("10 seconds", 10), ("15 seconds", 15),
                                               ("30 seconds", 30), ("1 minute", 60), ("2 minutes", 120) })
        {
            var item = new MenuFlyoutItem { Text = label, Tag = secs.ToString() };
            item.Click += AutoAdvancePreset_Click;
            flyout.Items.Add(item);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());
        var custom = new MenuFlyoutItem { Text = "Custom…" };
        custom.Click += AutoAdvanceCustom_Click;
        flyout.Items.Add(custom);
        return flyout;
    }

    private static void ApplyAutoAdvanceTickMarks(MenuFlyout flyout, int currentSecs)
    {
        foreach (var item in flyout.Items.OfType<MenuFlyoutItem>())
        {
            if (item.Tag is not string tag || !int.TryParse(tag, out var tagSecs))
                continue;

            var baseLabel = tagSecs switch
            {
                0 => "Off",
                5 => "5 seconds",
                10 => "10 seconds",
                15 => "15 seconds",
                30 => "30 seconds",
                60 => "1 minute",
                120 => "2 minutes",
                _ => "Off",
            };
            item.Text = tagSecs == currentSecs ? $"{baseLabel} ✓" : baseLabel;
        }
    }

    private void AutoAdvance_Off_Click(object sender, RoutedEventArgs e)
    {
        var path = _autoAdvanceFlyoutSection?.PresentationPath;
        _ = string.IsNullOrEmpty(path)
            ? Vm.SetAutoAdvanceAsync(0)
            : Vm.SetAutoAdvanceForPathAsync(path, 0);
    }

    private void AutoAdvancePreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string tag } || !int.TryParse(tag, out var secs))
            return;

        var path = _autoAdvanceFlyoutSection?.PresentationPath;
        _ = string.IsNullOrEmpty(path)
            ? Vm.SetAutoAdvanceAsync(secs)
            : Vm.SetAutoAdvanceForPathAsync(path, secs);
    }

    private async void AutoAdvanceCustom_Click(object sender, RoutedEventArgs e)
    {
        var currentSecs = _autoAdvanceFlyoutSection?.AutoAdvanceSeconds ?? Vm.AutoAdvanceSeconds;
        var numberBox = new NumberBox
        {
            Minimum = 1,
            Maximum = 3600,
            Value = currentSecs > 0 ? currentSecs : 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            Header = "Seconds per slide",
            MinWidth = 200,
        };

        var dialog = new ContentDialog
        {
            Title = "Custom Auto-Advance",
            Content = numberBox,
            PrimaryButtonText = "Set",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !double.IsNaN(numberBox.Value))
        {
            var secs = (int)Math.Clamp(numberBox.Value, 1, 3600);
            var path = _autoAdvanceFlyoutSection?.PresentationPath;
            _ = string.IsNullOrEmpty(path)
                ? Vm.SetAutoAdvanceAsync(secs)
                : Vm.SetAutoAdvanceForPathAsync(path, secs);
        }
    }
}
