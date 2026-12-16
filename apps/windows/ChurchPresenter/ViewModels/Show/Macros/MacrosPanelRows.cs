using System.Collections.ObjectModel;
using ChurchPresenter.Services.Automation;

using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// One macro row or tile of the Macros panel (I173). Adapts <see cref="MacroPanelRow"/>; holds no logic.
/// Ensures: <see cref="Load"/> keeps the instance for the same id, so a list refresh never resets focus or an inline rename. Gap: C825.
/// </summary>
public sealed partial class MacroPanelRowViewModel : ObservableObject
{
    /// <summary>The macro id.</summary>
    public string Id { get; }

    /// <summary>The last row model loaded.</summary>
    [ObservableProperty]
    public partial MacroPanelRow Row { get; private set; }

    /// <summary>
    /// True while the run outline shows: while the macro runs (<see cref="MacroPanelRow.IsRunning"/>), and for at least
    /// <see cref="MacroPanelLayout.MinRunHighlight"/> after a run starts, so an instant macro still flashes. Set by <see cref="MacrosPanelViewModel"/>.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowsRunHighlight { get; set; }

    /// <summary>True while the name shows a TextBox (New macro, Rename).</summary>
    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    /// <summary>The text in the rename box.</summary>
    [ObservableProperty]
    public partial string RenameText { get; set; } = string.Empty;

    /// <summary>The action chips in run order.</summary>
    public ObservableCollection<MacroPanelChipViewModel> Chips { get; } = [];

    /// <summary>Creates the row from its first model.</summary>
    public MacroPanelRowViewModel(MacroPanelRow row)
    {
        Id = row.Id;
        Row = row;
        Load(row);
    }

    /// <summary>Requires: <paramref name="row"/> has the same id. Ensures: the row and its chips match <paramref name="row"/>; chip instances kept by action id.</summary>
    public void Load(MacroPanelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Row = row;
        MacroPanelSync.ById(
            Chips,
            row.Chips,
            chip => chip.Chip.ActionId,
            model => model.ActionId,
            model => new MacroPanelChipViewModel(Id, model),
            (chip, model) => chip.Chip = model);
    }
}

/// <summary>One action chip of a row. Adapts <see cref="MacroPanelChip"/>. Gap: C825.</summary>
public sealed partial class MacroPanelChipViewModel(string macroId, MacroPanelChip chip) : ObservableObject
{
    /// <summary>The owning macro id.</summary>
    public string MacroId { get; } = macroId;

    /// <summary>The chip model.</summary>
    [ObservableProperty]
    public partial MacroPanelChip Chip { get; set; } = chip;
}

/// <summary>One entry of the collection flyout. Adapts <see cref="MacroPanelCollection"/>. Gap: C825.</summary>
public sealed partial class MacroPanelCollectionViewModel(MacroPanelCollection collection) : ObservableObject
{
    /// <summary>The collection model.</summary>
    [ObservableProperty]
    public partial MacroPanelCollection Collection { get; set; } = collection;

    /// <summary>True for the shown collection.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>True while the name shows a TextBox.</summary>
    [ObservableProperty]
    public partial bool IsRenaming { get; set; }
}

/// <summary>Keeps bound item instances by id when a list refreshes, so focus, selection, and an inline rename survive.</summary>
internal static class MacroPanelSync
{
    /// <summary>
    /// Ensures: <paramref name="target"/> holds one item per model, in model order; an item with a known id is kept and loaded;
    /// unchanged positions are not touched (a full Clear would drop the ListView selection and keyboard focus).
    /// </summary>
    public static void ById<TItem, TModel>(
        ObservableCollection<TItem> target,
        IReadOnlyList<TModel> models,
        Func<TItem, string> itemId,
        Func<TModel, string> modelId,
        Func<TModel, TItem> create,
        Action<TItem, TModel> load)
    {
        var wanted = models.Select(modelId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int index = target.Count - 1; index >= 0; index--)
        {
            if (!wanted.Contains(itemId(target[index])))
                target.RemoveAt(index);
        }

        for (int index = 0; index < models.Count; index++)
            Place(target, index, models[index], itemId, modelId(models[index]), create, load);
    }

    private static void Place<TItem, TModel>(ObservableCollection<TItem> target, int index, TModel model, Func<TItem, string> itemId, string id, Func<TModel, TItem> create, Action<TItem, TModel> load)
    {
        int found = IndexOf(target, itemId, id, index);
        if (found < 0)
        {
            target.Insert(index, create(model));
            return;
        }

        if (found != index)
            target.Move(found, index);

        load(target[index], model);
    }

    private static int IndexOf<TItem>(ObservableCollection<TItem> target, Func<TItem, string> itemId, string id, int start)
    {
        for (int index = start; index < target.Count; index++)
        {
            if (string.Equals(itemId(target[index]), id, StringComparison.OrdinalIgnoreCase))
                return index;
        }

        return -1;
    }
}
