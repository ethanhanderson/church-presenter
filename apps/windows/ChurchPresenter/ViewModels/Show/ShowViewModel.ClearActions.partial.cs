using System.Collections.ObjectModel;
using System.Globalization;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Pipeline;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.UI.Xaml.Media;

using Windows.UI;

namespace ChurchPresenter.ViewModels;

public partial class ShowViewModel
{
    private void LiveSessionQuery_Changed(object? sender, LiveSessionQueryChangedEventArgs args)
    {
        var dispatcher = App.MainWindow?.DispatcherQueue;
        if (dispatcher == null || dispatcher.HasThreadAccess)
        {
            RefreshLiveSessionState(args.Snapshot);
            return;
        }

        dispatcher.TryEnqueue(() => RefreshLiveSessionState(args.Snapshot));
    }

    private void RefreshLiveSessionState(LiveSessionQuerySnapshot snapshot)
    {
        RefreshOutputClearActions(snapshot);
        RefreshAllSlideDeckState();
        _mediaTransportPresenter.Refresh();
        _ = LoadShowControlsAsync();
    }

    /// <summary>
    /// Rebuilds the clear buttons from the live snapshot.
    /// Ensures: a button is active iff one of its target layers is live; when only activity changes, the existing
    /// view-model instances are updated in place and the collections are not replaced (REQ-STG-074).
    /// Gap: C607 (no built-in Mask clear). Gap: C611 (no red active chrome; no unit test for in-place reuse).
    /// </summary>
    private void RefreshOutputClearActions(LiveSessionQuerySnapshot snapshot)
    {
        // The projection decides rows and IsActive in Application; the host only binds them.
        LayerStackDefinition stack = snapshot.LayerStack;
        ShowClearActionViewModel[] actions = ClearActionProjection.Project(snapshot)
            .Select(row => CreateClearAction(row, snapshot, stack))
            .ToArray();

        ShowClearActionViewModel[] primaryActions = actions
            .Where(static action => action.ClearGroupId is null)
            .ToArray();

        ShowClearActionViewModel[] secondaryActions = actions
            .Where(static action => action.ClearGroupId is not null)
            .OrderBy(static action => GetClearActionSortRank(action))
            .ToArray();

        ApplyLeadingDividers(primaryActions);
        ApplyLeadingDividers(secondaryActions);

        int previousSecondaryCount = SecondaryOutputClearActions.Count;
        SynchronizeActions(PrimaryOutputClearActions, primaryActions);
        SynchronizeActions(SecondaryOutputClearActions, secondaryActions);
        SynchronizeActions(
            OutputClearActions,
            PrimaryOutputClearActions.Concat(SecondaryOutputClearActions));

        if (previousSecondaryCount != SecondaryOutputClearActions.Count)
            OnPropertyChanged(nameof(HasSecondaryOutputClearActions));
    }

    private ShowClearActionViewModel CreateClearAction(ClearActionQuery row, LiveSessionQuerySnapshot snapshot, LayerStackDefinition stack)
    {
        OutputLayerKind[] roles = row.Layers
            .Select(layer => LayerRoles.RoleOf(stack, layer) ?? OutputLayerKind.Slide)
            .ToArray();
        LiveClearGroupQuery? group = snapshot.ClearGroups.FirstOrDefault(candidate => candidate.Id == row.ClearGroupId);

        return new ShowClearActionViewModel
        {
            Id = row.Id,
            Label = row.Name,
            IconGlyph = group is null
                ? ResolveLayerIconGlyph(roles[0])
                : ResolveClearActionIconGlyph(group.Id, group.Name, group.Icon, roles),
            ClearGroupId = row.ClearGroupId,
            Layers = row.Layers,
            Roles = roles,
            IsActive = row.IsActive,
            TintEnabled = group?.TintEnabled ?? false,
            TintColor = group?.TintColor,
            ExecuteRequested = ClearOutputAction,
            CanExecuteRequested = CanClearOutputAction,
        };
    }

    /// <summary>Whether the secondary custom clear-groups bar has any visible saved groups.</summary>
    public bool HasSecondaryOutputClearActions => SecondaryOutputClearActions.Count > 0;

    private static void ApplyLeadingDividers(IReadOnlyList<ShowClearActionViewModel> actions)
    {
        for (int i = 0; i < actions.Count; i++)
            actions[i].HasLeadingDivider = i > 0;
    }

    private static void SynchronizeActions(
        ObservableCollection<ShowClearActionViewModel> target,
        IEnumerable<ShowClearActionViewModel> actions)
    {
        ShowClearActionViewModel[] nextActions = actions.ToArray();
        if (CanReuseActions(target, nextActions))
        {
            for (int i = 0; i < target.Count; i++)
                target[i].UpdateLiveState(nextActions[i].IsActive);

            ApplyLeadingDividers(target);
            return;
        }

        target.Clear();
        foreach (ShowClearActionViewModel action in nextActions)
            target.Add(action);

        ApplyLeadingDividers(target);
    }

    private static bool CanReuseActions(
        IReadOnlyList<ShowClearActionViewModel> current,
        IReadOnlyList<ShowClearActionViewModel> next)
    {
        if (current.Count != next.Count)
            return false;

        for (int i = 0; i < current.Count; i++)
        {
            if (!current[i].HasSameDefinition(next[i]))
                return false;
        }

        return true;
    }

    private void ClearOutputAction(ShowClearActionViewModel? action)
    {
        if (action == null)
            return;

        // An operator Clear All cancels macro runs and pending prop auto-clears first; a batch already handed to the pipeline may land before or after the clear (I163).
        if (IsClearAllAction(action.Id, action.Roles.ToHashSet()))
            _macroAutomation.CancelAll();

        if (!string.IsNullOrWhiteSpace(action.ClearGroupId))
        {
            _ = _cueDispatcher.ClearGroupAsync(action.ClearGroupId);
            return;
        }

        if (action.Layers.Count > 0)
            _ = _cueDispatcher.ClearLayersAsync(action.Layers);
    }

    private bool CanClearOutputAction(ShowClearActionViewModel? action) =>
        action?.IsActive == true;

    private static int GetClearActionSortRank(ShowClearActionViewModel action)
    {
        HashSet<OutputLayerKind> layers = action.Roles.ToHashSet();

        if (layers.SetEquals((OutputLayerKind[])[OutputLayerKind.Slide]))
            return 0;

        if (layers.SetEquals((OutputLayerKind[])[OutputLayerKind.Media, OutputLayerKind.Audio]))
            return 1;

        if (IsClearAllAction(action.Id, layers))
            return 99;

        if (layers.Contains(OutputLayerKind.Messages) || layers.Contains(OutputLayerKind.Props))
            return 2;

        if (layers.Contains(OutputLayerKind.Announcements))
            return 3;

        if (layers.Contains(OutputLayerKind.LiveVideo))
            return 4;

        return 10;
    }

    private static string ResolveClearActionIconGlyph(string id, string name, string icon, IReadOnlyList<OutputLayerKind> layers)
    {
        HashSet<OutputLayerKind> layerSet = layers.ToHashSet();
        string normalizedId = NormalizeClearActionText(id);
        string normalizedName = NormalizeClearActionText(name);

        if (!string.IsNullOrWhiteSpace(icon))
            return icon;

        if (IsClearAllAction(id, layerSet))
            return "\uE894";

        if (layerSet.SetEquals((OutputLayerKind[])[OutputLayerKind.Slide]))
            return ResolveLayerIconGlyph(OutputLayerKind.Slide);

        if (layerSet.SetEquals((OutputLayerKind[])[OutputLayerKind.Media, OutputLayerKind.Audio]) || layerSet.Contains(OutputLayerKind.Media))
            return ResolveLayerIconGlyph(OutputLayerKind.Media);

        if (layerSet.SetEquals((OutputLayerKind[])[OutputLayerKind.Audio]))
            return ResolveLayerIconGlyph(OutputLayerKind.Audio);

        if (layerSet.Contains(OutputLayerKind.Messages) || layerSet.Contains(OutputLayerKind.Props))
            return ResolveLayerIconGlyph(OutputLayerKind.Messages);

        if (layerSet.Contains(OutputLayerKind.Announcements))
            return ResolveLayerIconGlyph(OutputLayerKind.Announcements);

        if (layerSet.Contains(OutputLayerKind.LiveVideo))
            return ResolveLayerIconGlyph(OutputLayerKind.LiveVideo);

        if (layerSet.Contains(OutputLayerKind.Mask))
            return ResolveLayerIconGlyph(OutputLayerKind.Mask);

        if (normalizedId.Contains("overlay", StringComparison.Ordinal) || normalizedName.Contains("overlay", StringComparison.Ordinal))
            return ResolveLayerIconGlyph(OutputLayerKind.Messages);

        return "\uE894";
    }

    private static string ResolveLayerIconGlyph(OutputLayerKind layerKind) =>
        layerKind switch
        {
            OutputLayerKind.Slide => "\uE8B9",
            OutputLayerKind.Media => "\uE91B",
            OutputLayerKind.Audio => "\uE189",
            OutputLayerKind.Messages => "\uE724",
            OutputLayerKind.Props => "\uE7C3",
            OutputLayerKind.Announcements => "\uE789",
            OutputLayerKind.LiveVideo => "\uE714",
            OutputLayerKind.Mask => "\uE72E",
            _ => "\uE894",
        };

    private static bool IsClearAllAction(string id, IReadOnlySet<OutputLayerKind> layers)
    {
        if (string.Equals(id, "clear-all", StringComparison.OrdinalIgnoreCase))
            return true;

        return layers.Count >= OutputRoutingDefaults.Layers.Count(static layer => layer.IsClearable)
            && OutputRoutingDefaults.Layers
                .Where(static layer => layer.IsClearable)
                .All(layer => layers.Contains(layer.Kind));
    }

    private static string NormalizeClearActionText(string value) =>
        value.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
}

/// <summary>Operator-facing clear action shown in the Show output panel.</summary>
public sealed partial class ShowClearActionViewModel : ObservableObject
{
    /// <summary>Stable action id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Display label.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>Symbol-font glyph shown for this clear action.</summary>
    public string IconGlyph { get; init; } = "\uE894";

    /// <summary>Optional configured clear group id.</summary>
    public string? ClearGroupId { get; init; }

    /// <summary>Layers the clear action clears, sent to <c>ICueDispatcher.ClearLayersAsync</c>.</summary>
    public IReadOnlyList<LayerId> Layers { get; init; } = Array.Empty<LayerId>();

    /// <summary>Behavior role of each layer in <see cref="Layers"/>, for icons and button order.</summary>
    public IReadOnlyList<OutputLayerKind> Roles { get; init; } = Array.Empty<OutputLayerKind>();

    /// <summary>Whether any target layer currently contributes output.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>Whether this action should draw a divider before itself.</summary>
    public bool HasLeadingDivider { get; set; }

    /// <summary>Whether the action uses a configured tint.</summary>
    public bool TintEnabled { get; init; }

    /// <summary>Optional configured tint color.</summary>
    public string? TintColor { get; init; }

    /// <summary>Optional button background brush when a configured tint is enabled.</summary>
    public Brush? ButtonBackgroundBrush => TintEnabled && TryParseHexColor(TintColor, out Color color)
        ? new SolidColorBrush(Color.FromArgb(ResolveTintBackgroundAlpha(color.A, IsActive), color.R, color.G, color.B))
        : null;

    /// <summary>Compatibility brush for any legacy icon-container tint visuals.</summary>
    public Brush? IconBackgroundBrush => ButtonBackgroundBrush;

    private static byte ResolveTintBackgroundAlpha(byte sourceAlpha, bool isActive)
    {
        double opacity = isActive ? 0.55 : 0.25;
        return (byte)Math.Round(sourceAlpha * opacity, MidpointRounding.AwayFromZero);
    }

    /// <summary>Callback invoked when the operator requests this action.</summary>
    public Action<ShowClearActionViewModel>? ExecuteRequested { get; init; }

    /// <summary>Callback used to determine whether this action can run.</summary>
    public Func<ShowClearActionViewModel, bool>? CanExecuteRequested { get; init; }

    /// <summary>Updates live-state visuals while preserving the generated button container.</summary>
    public bool UpdateLiveState(bool isActive)
    {
        if (IsActive == isActive)
            return false;

        IsActive = isActive;
        OnPropertyChanged(nameof(ButtonBackgroundBrush));
        OnPropertyChanged(nameof(IconBackgroundBrush));
        ExecuteCommand.NotifyCanExecuteChanged();
        return true;
    }

    /// <summary>Checks whether a refreshed projection still describes the same clear action.</summary>
    public bool HasSameDefinition(ShowClearActionViewModel other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && string.Equals(Label, other.Label, StringComparison.Ordinal)
            && string.Equals(IconGlyph, other.IconGlyph, StringComparison.Ordinal)
            && string.Equals(ClearGroupId, other.ClearGroupId, StringComparison.Ordinal)
            && TintEnabled == other.TintEnabled
            && string.Equals(TintColor, other.TintColor, StringComparison.Ordinal)
            && Layers.SequenceEqual(other.Layers);
    }

    [RelayCommand(CanExecute = nameof(CanExecute))]
    private void Execute() => ExecuteRequested?.Invoke(this);

    private bool CanExecute() => CanExecuteRequested?.Invoke(this) == true;

    private static bool TryParseHexColor(string? value, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string hex = value.Trim().TrimStart('#');
        if (hex.Length == 6)
            hex = "FF" + hex;

        if (hex.Length != 8
            || !byte.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte a)
            || !byte.TryParse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r)
            || !byte.TryParse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g)
            || !byte.TryParse(hex.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            return false;
        }

        color = Color.FromArgb(a, r, g, b);
        return true;
    }
}
