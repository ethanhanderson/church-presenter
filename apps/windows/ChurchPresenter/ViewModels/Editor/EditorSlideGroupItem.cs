using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.ViewModels;

/// <summary>Collapsible slide group in the editor navigator (arrangement section).</summary>
public sealed partial class EditorSlideGroupItem : ObservableObject
{
    public EditorSlideGroupItem(
        string key,
        string label,
        bool hasSlideGroup,
        SolidColorBrush headerBackgroundBrush,
        SolidColorBrush headerForegroundBrush)
    {
        Key = key;
        Label = label;
        HasSlideGroup = hasSlideGroup;
        HeaderBackgroundBrush = headerBackgroundBrush;
        HeaderForegroundBrush = headerForegroundBrush;
        Slides = new ObservableCollection<WorkspaceSlideCardItem>();
    }

    public string Key { get; }

    public string Label { get; }

    public bool HasSlideGroup { get; }

    public SolidColorBrush HeaderBackgroundBrush { get; }

    public SolidColorBrush HeaderForegroundBrush { get; }

    public ObservableCollection<WorkspaceSlideCardItem> Slides { get; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;
}
