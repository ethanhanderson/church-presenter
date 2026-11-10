using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

/// <summary>Layer row in the editor layers tree with display metadata.</summary>
public sealed partial class EditorLayerTreeItem : ObservableObject
{
    public EditorLayerTreeItem(SlideLayer layer)
    {
        Layer = layer ?? throw new ArgumentNullException(nameof(layer));
        RefreshFromLayer();
    }

    public SlideLayer Layer { get; private set; }

    public void AttachLayer(SlideLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (!string.Equals(Layer.Id, layer.Id, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Attached layer must keep the same id.", nameof(layer));

        Layer = layer;
        RefreshFromLayer();
    }

    public string Id => Layer.Id;

    public string Name
    {
        get => Layer.Name;
        set
        {
            if (string.Equals(Layer.Name, value, StringComparison.Ordinal))
                return;

            Layer.Name = value;
            OnPropertyChanged();
        }
    }

    public string IconGlyph => Layer switch
    {
        TextLayer => "\uE8D2",
        ShapeLayer => "\uE7C9",
        MediaLayer media when string.Equals(media.MediaType, "video", StringComparison.OrdinalIgnoreCase) => "\uE768",
        MediaLayer => "\uEB9F",
        WebLayer => "\uE774",
        VectorLayer => "\uED63",
        _ => "\uE8A5",
    };

    public bool IsLocked
    {
        get => Layer.Locked;
        set
        {
            if (Layer.Locked == value)
                return;

            Layer.Locked = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LockIconGlyph));
        }
    }

    public bool IsVisible
    {
        get => Layer.Visible;
        set
        {
            if (Layer.Visible == value)
                return;

            Layer.Visible = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(VisibilityIconGlyph));
            OnPropertyChanged(nameof(RowContentOpacity));
        }
    }

    public string LockIconGlyph => IsLocked ? "\uE72E" : "\uE785";

    public string VisibilityIconGlyph => IsVisible ? "\uE890" : "\uED1A";

    public double RowContentOpacity => IsVisible ? 1.0 : 0.5;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    public partial string RenameDraft { get; set; } = string.Empty;

    public void BeginRename()
    {
        RenameDraft = Name;
        IsRenaming = true;
    }

    public void CancelRename() => IsRenaming = false;

    public void RefreshFromLayer()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(IconGlyph));
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(LockIconGlyph));
        OnPropertyChanged(nameof(VisibilityIconGlyph));
        OnPropertyChanged(nameof(RowContentOpacity));
    }
}
