using System.Collections.ObjectModel;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Output;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.ViewModels;

/// <summary>One option of a layer picker: a stored id (null for "none") and the label the operator sees.</summary>
public sealed record LayerChoice(string? Id, string Label);

/// <summary>Segoe Fluent Icons glyphs for the layers of a stack, shared by the Layers and Looks pages.</summary>
internal static class LayerGlyphs
{
    private const string AudioGlyph = "";

    /// <summary>Ensures: a built-in layer uses its own glyph; a custom layer uses the glyph of the first content kind it accepts.</summary>
    public static string For(LayerDefinition layer)
    {
        if (layer.BuiltInKind is { } kind)
            return kind == OutputLayerKind.Audio ? AudioGlyph : LookLayers.Glyph(kind);

        return LookLayers.Glyph(KindOf(layer.Accepts));
    }

    private static OutputLayerKind KindOf(LayerContentKinds accepts) => accepts switch
    {
        _ when (accepts & LayerContentKinds.Slide) != 0 => OutputLayerKind.Slide,
        _ when (accepts & (LayerContentKinds.Media | LayerContentKinds.Image)) != 0 => OutputLayerKind.Media,
        _ when (accepts & LayerContentKinds.LiveVideo) != 0 => OutputLayerKind.LiveVideo,
        _ when (accepts & LayerContentKinds.Prop) != 0 => OutputLayerKind.Props,
        _ => OutputLayerKind.Messages,
    };
}

/// <summary>One row of the Layers page. Ensures: every property follows the layer stack; the view model updates it in place.</summary>
public sealed partial class LayerItem : ObservableObject
{
    /// <summary>Stable layer id.</summary>
    public LayerId Id { get; init; }

    /// <summary>Id text for automation, such as "custom-lobby-1".</summary>
    public string IdText => Id.Value;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; set; } = string.Empty;

    /// <summary>What the layer accepts, in words, such as "Media and images".</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial bool IsBuiltIn { get; set; }

    [ObservableProperty]
    public partial bool IsAudio { get; set; }

    [ObservableProperty]
    public partial bool CanDelete { get; set; }

    [ObservableProperty]
    public partial bool CanMoveUp { get; set; }

    [ObservableProperty]
    public partial bool CanMoveDown { get; set; }

    [ObservableProperty]
    public partial bool ShowsMediaLink { get; set; }

    /// <summary>Opacity in percent, 0 to 100.</summary>
    [ObservableProperty]
    public partial double OpacityPercent { get; set; } = 100;

    [ObservableProperty]
    public partial string BlendName { get; set; } = nameof(LayerBlendMode.Normal);

    [ObservableProperty]
    public partial IReadOnlyList<LayerChoice> TransitionChoices { get; set; } = [];

    [ObservableProperty]
    public partial LayerChoice? TransitionChoice { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<LayerChoice> MediaChoices { get; set; } = [];

    [ObservableProperty]
    public partial LayerChoice? MediaChoice { get; set; }

    /// <summary>Opacity as a label, such as "80%".</summary>
    public string OpacityLabel => FormattableString.Invariant($"{OpacityPercent:0}%");

    partial void OnOpacityPercentChanged(double value) => OnPropertyChanged(nameof(OpacityLabel));

    /// <summary>Raises a change for every value the row's controls edit, so each control shows the stored value again after a refused edit.</summary>
    public void Resync()
    {
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(OpacityPercent));
        OnPropertyChanged(nameof(BlendName));
        OnPropertyChanged(nameof(TransitionChoice));
        OnPropertyChanged(nameof(MediaChoice));
    }
}

/// <summary>One "Default layers" picker: where a kind of content goes when a take names no layer.</summary>
public sealed partial class DefaultTargetItem : ObservableObject
{
    /// <summary>The content kind this setting is for.</summary>
    public LayerContentKinds Kind { get; init; }

    /// <summary>Plain name of the kind, such as "Media and images".</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>Stable automation id of the picker, such as "LayersDefaultTargetSlide".</summary>
    public string AutomationId => "LayersDefaultTarget" + Kind;

    [ObservableProperty]
    public partial IReadOnlyList<LayerChoice> Choices { get; set; } = [];

    [ObservableProperty]
    public partial LayerChoice? Choice { get; set; }

    /// <summary>Raises a change for the picker, so it shows the stored value again after a refused edit.</summary>
    public void Resync() => OnPropertyChanged(nameof(Choice));
}

/// <summary>
/// Settings > Screens > Layers: add, remove, rename, enable, reorder, and shape the layers of the output stack.
/// Requires: <see cref="Attach"/> runs on the UI thread before the page binds.
/// Ensures (I152, I154): every edit goes through <see cref="ILayerStackService.ApplyEditAsync"/> by way of
/// <see cref="LayerStackEditor"/>; the rows follow <see cref="ILayerStackService.Changed"/>, which may arrive on a worker
/// thread. An error shows as <see cref="ErrorMessage"/> and the rows return to the stored stack. Settings never dispatch
/// live commands.
/// </summary>
public sealed partial class LayersSettingsViewModel : ObservableObject
{
    private static readonly TimeSpan OpacityDelay = TimeSpan.FromMilliseconds(300);

    private readonly LayerStackEditor _editor;
    private readonly ILogger<LayersSettingsViewModel> _logger;
    private DispatcherQueue? _dispatcher;
    private readonly Dictionary<LayerId, PendingOpacity> _pendingOpacity = [];
    private bool _attached;

    /// <summary>Requires: all arguments are not null.</summary>
    public LayersSettingsViewModel(ILayerStackService stack, ILogger<LayersSettingsViewModel> logger)
    {
        _editor = new LayerStackEditor(stack ?? throw new ArgumentNullException(nameof(stack)));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        Transitions =
        [
            new LayerChoice(null, "Use the global default"),
            .. TransitionCatalog.All.Select(static transition => new LayerChoice(transition.Key, transition.Name)),
        ];
    }

    /// <summary>One row per layer: top of the output first, the audio lane last.</summary>
    public ObservableCollection<LayerItem> Layers { get; } = [];

    /// <summary>Blend mode names for the blend picker.</summary>
    public IReadOnlyList<string> BlendNames { get; } = Enum.GetNames<LayerBlendMode>();

    /// <summary>The kinds of custom layer the Add layer dialog offers.</summary>
    public IReadOnlyList<LayerContentChoice> ContentChoices => LayerStackEditor.ContentChoices;

    /// <summary>The default-transition choices: the global default, then every catalog transition.</summary>
    public IReadOnlyList<LayerChoice> Transitions { get; }

    /// <summary>One picker for each kind of content that has more than one layer able to receive it.</summary>
    public ObservableCollection<DefaultTargetItem> DefaultTargets { get; } = [];

    /// <summary>True when <see cref="DefaultTargets"/> has a picker.</summary>
    public bool HasDefaultTargets => DefaultTargets.Count > 0;

    /// <summary>Plain words for the stored-stack problem or the failed save the service reports; empty when none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiagnostic))]
    public partial string DiagnosticMessage { get; set; } = string.Empty;

    /// <summary>True while <see cref="DiagnosticMessage"/> has text. The page shows an error InfoBar then.</summary>
    public bool HasDiagnostic => DiagnosticMessage.Length > 0;

    /// <summary>
    /// True when the diagnostic is a stored stack that is not valid. Reset to defaults repairs that. It cannot repair a
    /// failed save, and it would remove the custom layers, so the page offers it only for an invalid stack.
    /// </summary>
    [ObservableProperty]
    public partial bool CanResetFromDiagnostic { get; set; }

    /// <summary>Plain message for the last failed edit; empty when none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = string.Empty;

    /// <summary>True while <see cref="ErrorMessage"/> has text.</summary>
    public bool HasError => ErrorMessage.Length > 0;

    /// <summary>True while the view model writes stack values into rows; the page ignores control events then.</summary>
    public bool IsRefreshing { get; private set; }

    /// <summary>Ensures: the rows show the current stack, and the view model follows <c>Changed</c> until <see cref="Detach"/>.</summary>
    public void Attach()
    {
        _dispatcher ??= DispatcherQueue.GetForCurrentThread();
        if (!_attached)
        {
            _editor.Service.Changed += OnStackChanged;
            _editor.Service.DiagnosticChanged += OnDiagnosticChanged;
            _attached = true;
        }

        Refresh();
    }

    /// <summary>Ensures: the view model stops listening. The page calls it when it unloads.</summary>
    public void Detach()
    {
        _editor.Service.Changed -= OnStackChanged;
        _editor.Service.DiagnosticChanged -= OnDiagnosticChanged;
        _attached = false;
        _ = FlushOpacityAsync();
    }

    private void OnStackChanged(object? sender, LayerStackChangedEventArgs e)
    {
        DispatcherQueue? queue = _dispatcher;
        if (queue is null || queue.HasThreadAccess)
            Refresh();
        else
            queue.TryEnqueue(() => Refresh());
    }

    private void OnDiagnosticChanged(object? sender, EventArgs e)
    {
        DispatcherQueue? queue = _dispatcher;
        if (queue is null || queue.HasThreadAccess)
            Refresh();
        else
            queue.TryEnqueue(() => Refresh());
    }

    // ── Rows ─────────────────────────────────────────────────────────────────

    /// <summary>Ensures: <see cref="Layers"/> matches the stack in order, and an existing row keeps its object.</summary>
    public void Refresh()
    {
        IReadOnlyList<LayerRow> rows = _editor.Rows();
        IsRefreshing = true;
        try
        {
            for (int index = 0; index < rows.Count; index++)
                Place(rows[index], index);

            while (Layers.Count > rows.Count)
                Layers.RemoveAt(Layers.Count - 1);

            RefreshDefaultTargets();
            LayerStackDiagnostic? diagnostic = _editor.Service.Diagnostic;
            DiagnosticMessage = diagnostic is null ? string.Empty : LayerStackEditor.Describe(diagnostic);
            CanResetFromDiagnostic = diagnostic is { Code: not LayerStackErrorCode.IoFailed };
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    // Keeps the pickers when the set of kinds is the same, so an open picker is not rebuilt under the operator.
    private void RefreshDefaultTargets()
    {
        IReadOnlyList<DefaultTargetRow> rows = _editor.DefaultTargetRows();
        if (!DefaultTargets.Select(static item => item.Kind).SequenceEqual(rows.Select(static row => row.Kind)))
        {
            DefaultTargets.Clear();
            foreach (DefaultTargetRow row in rows)
                DefaultTargets.Add(new DefaultTargetItem { Kind = row.Kind, Label = row.Label });
        }

        for (int index = 0; index < rows.Count; index++)
            FillDefaultTarget(DefaultTargets[index], rows[index]);

        OnPropertyChanged(nameof(HasDefaultTargets));
    }

    private static void FillDefaultTarget(DefaultTargetItem item, DefaultTargetRow row)
    {
        List<LayerChoice> choices = row.Candidates
            .Select(static layer => new LayerChoice(layer.Id.Value, layer.IsEnabled ? layer.Name : layer.Name + " (off)"))
            .ToList();
        bool listReplaced = !item.Choices.SequenceEqual(choices);
        if (listReplaced)
            item.Choices = choices;

        item.Choice = item.Choices.FirstOrDefault(choice => choice.Id == row.Selected.Value);

        // A new list clears the ComboBox selection, but an equal record raises no change, so the picker would show nothing.
        if (listReplaced)
            item.Resync();
    }

    private void Place(LayerRow row, int index)
    {
        int at = IndexOf(row.Id);
        if (at < 0)
        {
            // Fill before the insert: the row template selector reads IsAudio when the row is added.
            LayerItem added = new() { Id = row.Id };
            Fill(added, row);
            Layers.Insert(index, added);
            return;
        }

        if (at != index)
            Layers.Move(at, index);

        Fill(Layers[index], row);
    }

    private int IndexOf(LayerId id)
    {
        for (int i = 0; i < Layers.Count; i++)
        {
            if (Layers[i].Id == id)
                return i;
        }

        return -1;
    }

    private void Fill(LayerItem item, LayerRow row)
    {
        LayerDefinition layer = row.Layer;
        item.Name = layer.Name;
        item.Glyph = LayerGlyphs.For(layer);
        item.Summary = Describe(layer);
        item.IsEnabled = layer.IsEnabled;
        item.IsBuiltIn = layer.IsBuiltIn;
        item.IsAudio = row.IsAudio;
        item.CanDelete = row.CanDelete;
        item.CanMoveUp = row.CanMoveUp;
        item.CanMoveDown = row.CanMoveDown;
        item.ShowsMediaLink = row.ShowsMediaLink;
        if (!_pendingOpacity.ContainsKey(item.Id))
            item.OpacityPercent = Math.Round(layer.Opacity * 100);

        item.BlendName = layer.BlendMode.ToString();
        FillTransition(item, layer);
        FillMediaLink(item, row);
    }

    private void FillTransition(LayerItem item, LayerDefinition layer)
    {
        LayerChoice? known = Transitions.FirstOrDefault(choice => choice.Id == layer.DefaultTransitionId);
        if (known is null)
        {
            // A stored id the catalog does not know stays visible, so opening the page never changes it.
            known = new LayerChoice(layer.DefaultTransitionId, layer.DefaultTransitionId ?? string.Empty);
            item.TransitionChoices = [.. Transitions, known];
        }
        else if (item.TransitionChoices.Count != Transitions.Count)
        {
            item.TransitionChoices = Transitions;
        }

        item.TransitionChoice = known;
    }

    private void FillMediaLink(LayerItem item, LayerRow row)
    {
        if (!row.ShowsMediaLink)
        {
            item.MediaChoices = [];
            item.MediaChoice = null;
            return;
        }

        List<LayerChoice> choices =
        [
            new LayerChoice(null, "None (drawn on this layer)"),
            .. _editor.MediaTargets(row.Id).Select(static target => new LayerChoice(target.Id.Value, target.Name)),
        ];
        if (!item.MediaChoices.SequenceEqual(choices))
            item.MediaChoices = choices;

        item.MediaChoice = item.MediaChoices.FirstOrDefault(choice => choice.Id == row.Layer.SlideMediaLayerId?.Value) ?? item.MediaChoices[0];
    }

    private static string Describe(LayerDefinition layer)
    {
        if (!layer.IsVisual)
            return "Audio lane. Looks never route it.";

        List<string> kinds = [];
        AddKind(kinds, layer.Accepts, LayerContentKinds.Slide, "Slides");
        AddKind(kinds, layer.Accepts, LayerContentKinds.Media | LayerContentKinds.Image, "Media and images");
        AddKind(kinds, layer.Accepts, LayerContentKinds.LiveVideo, "Live video");
        AddKind(kinds, layer.Accepts, LayerContentKinds.Prop, "Props");
        AddKind(kinds, layer.Accepts, LayerContentKinds.Message, "Messages");
        AddKind(kinds, layer.Accepts, LayerContentKinds.Mask, "Masks");
        // The row header already has the layer name, so the summary says what the layer shows.
        return "Shows " + string.Join(", ", kinds).ToLowerInvariant();
    }

    private static void AddKind(List<string> kinds, LayerContentKinds accepts, LayerContentKinds kind, string label)
    {
        if ((accepts & kind) != 0)
            kinds.Add(label);
    }

    // ── Edits ────────────────────────────────────────────────────────────────

    /// <summary>Ensures: adds a custom layer directly below Mask; an error shows in <see cref="ErrorMessage"/>.</summary>
    public async Task AddAsync(string name, LayerContentChoice content, bool visibleInNewLooks) =>
        await RunAsync(() => _editor.AddAsync(name, content, visibleInNewLooks), null);

    /// <summary>Ensures: removes a custom layer. A built-in layer is refused with a message.</summary>
    public async Task RemoveAsync(LayerItem item) => await RunAsync(() => _editor.RemoveAsync(item.Id), item);

    /// <summary>Ensures: renames the layer; a blank name shows a message.</summary>
    public async Task RenameAsync(LayerItem item, string name) => await RunAsync(() => _editor.RenameAsync(item.Id, name), item);

    /// <summary>Ensures: turns the layer on or off. After a refused edit the switch returns to the stored value.</summary>
    public async Task SetEnabledAsync(LayerItem item, bool enabled) =>
        await RunAsync(() => _editor.SetEnabledAsync(item.Id, enabled), item);

    /// <summary>Ensures: moves the layer one place toward the top of the output, or toward the bottom.</summary>
    public async Task MoveAsync(LayerItem item, bool towardTop) => await RunAsync(() => _editor.MoveAsync(item.Id, towardTop), item);

    /// <summary>Ensures: sets the blend mode named <paramref name="blendName"/>; an unknown name changes nothing.</summary>
    public async Task SetBlendAsync(LayerItem item, string blendName)
    {
        if (Enum.TryParse(blendName, out LayerBlendMode blend))
            await RunAsync(() => _editor.SetBlendModeAsync(item.Id, blend), item);
    }

    /// <summary>Ensures: sets the default transition; a null id uses the global default.</summary>
    public async Task SetTransitionAsync(LayerItem item, LayerChoice choice) =>
        await RunAsync(() => _editor.SetDefaultTransitionAsync(item.Id, choice.Id), item);

    /// <summary>Ensures: sets the default layer of the kind; after a refused edit the picker returns to the stored value.</summary>
    public async Task SetDefaultTargetAsync(DefaultTargetItem item, LayerChoice choice) =>
        await RunAsync(() => _editor.SetDefaultTargetAsync(item.Kind, choice.Id is null ? null : new LayerId(choice.Id)), null, item);

    /// <summary>
    /// Ensures: replaces the stack with the standard layers (see <see cref="ILayerStackService.ResetToDefaultAsync"/>). The page asks
    /// the operator first. A write failure shows in <see cref="DiagnosticMessage"/>.
    /// </summary>
    public async Task ResetToDefaultAsync() => await RunAsync(() => _editor.ResetToDefaultAsync(), null);

    /// <summary>Ensures: sets the layer that receives the slide background media; a null id draws it on this layer.</summary>
    public async Task SetMediaLayerAsync(LayerItem item, LayerChoice choice) =>
        await RunAsync(() => _editor.SetSlideMediaLayerAsync(item.Id, choice.Id is null ? null : new LayerId(choice.Id)), item);

    /// <summary>
    /// Ensures: the opacity is written once the slider of that layer rests for a short time, so dragging does not write the
    /// file for every step. Each layer has its own wait: dragging layer B never cancels the write of layer A.
    /// </summary>
    public async Task SetOpacityAsync(LayerItem item, double percent)
    {
        if (_pendingOpacity.Remove(item.Id, out PendingOpacity? replaced))
            replaced.Source.Cancel();

        var source = new CancellationTokenSource();
        _pendingOpacity[item.Id] = new PendingOpacity(source, item, percent);
        try
        {
            await Task.Delay(OpacityDelay, source.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!_pendingOpacity.TryGetValue(item.Id, out PendingOpacity? current) || current.Source != source)
            return;

        _pendingOpacity.Remove(item.Id);
        await WriteOpacityAsync(item, percent);
    }

    /// <summary>Ensures: every opacity still waiting is written now. <see cref="Detach"/> calls it, so leaving the page loses nothing.</summary>
    public async Task FlushOpacityAsync()
    {
        List<PendingOpacity> waiting = [.. _pendingOpacity.Values];
        _pendingOpacity.Clear();
        foreach (PendingOpacity pending in waiting)
            pending.Source.Cancel();

        foreach (PendingOpacity pending in waiting)
            await WriteOpacityAsync(pending.Item, pending.Percent);
    }

    private Task WriteOpacityAsync(LayerItem item, double percent) =>
        RunAsync(() => _editor.SetOpacityAsync(item.Id, Math.Clamp(percent, 0, 100) / 100.0), item);

    private sealed record PendingOpacity(CancellationTokenSource Source, LayerItem Item, double Percent);

    // Runs one edit. On success the Changed event refreshes the rows. On an error the rows go back to the stored stack, and
    // the row's controls are told again, because a refused value leaves the stored value unchanged and so raises no change.
    private async Task RunAsync(Func<Task<LayerStackResult>> edit, LayerItem? item, DefaultTargetItem? picker = null)
    {
        bool failed;
        try
        {
            LayerStackResult result = await edit();
            failed = result.Error is not null;
            // A failed save also raises the diagnostic, which says the same thing, so one banner is enough.
            ErrorMessage = result.Error is { Code: not LayerStackErrorCode.IoFailed } error ? LayerStackEditor.Describe(error) : string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "A layer stack edit failed.");
            ErrorMessage = "The change could not be saved.";
            failed = true;
        }

        Refresh();
        if (failed && item is not null)
            Revert(item);
        if (failed && picker is not null)
            RevertPicker(picker);
    }

    private void RevertPicker(DefaultTargetItem picker)
    {
        IsRefreshing = true;
        try
        {
            picker.Resync();
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    private void Revert(LayerItem item)
    {
        IsRefreshing = true;
        try
        {
            item.Resync();
        }
        finally
        {
            IsRefreshing = false;
        }
    }
}
