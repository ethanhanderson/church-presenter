using ChurchPresenter.Backend.Media;
using ChurchPresenter.Models.Media;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.MediaDrawer;

/// <summary>The media inspector: end behavior, role, and destination layer of one library item (C737, C743).</summary>
public sealed partial class MediaDrawerView
{
    private const string StaleDestinationLabel = "Unavailable layer";

    private async void MediaItemInspector_Click(object sender, RoutedEventArgs e)
    {
        if (_contextMenuMediaItem is not { } item)
            return;

        var playlistId = _contextMenuMediaPlaylistId;
        var isAudio = string.Equals(item.Type, "audio", StringComparison.OrdinalIgnoreCase);

        var endBox = BuildEndBehaviorBox(item.CueDefaults);
        var roleBox = BuildRoleBox(item.CueDefaults);
        var layerBox = BuildDestinationBox(item, isAudio);

        var content = new StackPanel { Spacing = 12, MinWidth = 320 };
        content.Children.Add(endBox);
        content.Children.Add(roleBox);
        content.Children.Add(layerBox);

        var dialog = new ContentDialog
        {
            Title = item.Name,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            Content = content,
            XamlRoot = XamlRoot,
        };
        AutomationProperties.SetAutomationId(dialog, "MediaInspectorDialog");

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        var defaults = item.CueDefaults;
        MediaEndChoices.Apply(defaults, (MediaEndChoice)((ComboBoxItem)endBox.SelectedItem).Tag);
        defaults.Role = (MediaCueRole)((ComboBoxItem)roleBox.SelectedItem).Tag == MediaCueRole.Foreground ? "foreground" : null;
        await ViewModel.UpdateMediaItemCueDefaultsAsync(playlistId, item.Id, defaults);

        if (!isAudio && layerBox.SelectedItem is ComboBoxItem { Tag: string layerId })
            await ViewModel.SetMediaItemDestinationAsync(item, playlistId, layerId);

        ViewModel.MediaPanelItems.FirstOrDefault(i => string.Equals(i.Id, item.Id, StringComparison.OrdinalIgnoreCase))?.NotifyCueDefaultsUiChanged();
    }

    private static ComboBox BuildEndBehaviorBox(MediaCueDefaults defaults)
    {
        var box = new ComboBox { Header = "When it ends", HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(box, "MediaInspectorEndBehavior");
        var current = MediaEndChoices.Of(defaults);
        foreach (var (choice, label) in MediaEndChoices.All)
        {
            var entry = new ComboBoxItem { Content = label, Tag = choice };
            box.Items.Add(entry);
            if (choice == current)
                box.SelectedItem = entry;
        }

        return box;
    }

    private static ComboBox BuildRoleBox(MediaCueDefaults defaults)
    {
        var box = new ComboBox { Header = "Play as", HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(box, "MediaInspectorRole");
        var current = defaults.ResolveRole();
        foreach (var (role, label) in new[] { (MediaCueRole.Background, "Background"), (MediaCueRole.Foreground, "Foreground") })
        {
            var entry = new ComboBoxItem { Content = label, Tag = role };
            box.Items.Add(entry);
            if (role == current)
                box.SelectedItem = entry;
        }

        return box;
    }

    // Lists "Default layer" and the enabled layers that accept the item. A stored layer that is missing, off, or not accepting
    // stays selected as "Unavailable layer", so saving the dialog never clears it by accident (I153).
    private ComboBox BuildDestinationBox(MediaLibraryItem item, bool isAudio)
    {
        var box = new ComboBox { Header = PlayOnLayerMenu.Title, HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = !isAudio };
        AutomationProperties.SetAutomationId(box, "MediaInspectorDestination");
        var stack = App.Services.GetRequiredService<ChurchPresenter.Backend.Layers.ILayerStackService>().Current;
        var isImage = string.Equals(item.Type, "image", StringComparison.OrdinalIgnoreCase);
        var choices = MediaDestinationResolver.Choices(stack, isImage, isAudio, item.DestinationLayerId);
        foreach (var choice in choices)
        {
            var entry = new ComboBoxItem { Content = choice.Label, Tag = choice.Id };
            box.Items.Add(entry);
            if (choice.IsChecked)
                box.SelectedItem = entry;
        }

        if (box.SelectedItem == null && !isAudio && !string.IsNullOrWhiteSpace(item.DestinationLayerId))
        {
            var stale = new ComboBoxItem { Content = StaleDestinationLabel, Tag = item.DestinationLayerId };
            box.Items.Add(stale);
            box.SelectedItem = stale;
        }

        return box;
    }
}
