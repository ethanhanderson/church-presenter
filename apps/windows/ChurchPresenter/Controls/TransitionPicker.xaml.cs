using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>What a transition belongs to: all slides or all media, or one slide, presentation, media item or prop.</summary>
/// <param name="Get">Null when the thing follows the level above it.</param>
/// <param name="Above">The transition of the level above and its name, such as "all slides"; null when there is no level above.</param>
public sealed record TransitionPlace(string Title, Func<Transition?> Get, Action<Transition?> Set, Func<(Transition Transition, string Name)>? Above = null)
{
    /// <summary>The name of the undo step; empty when the change is not a step.</summary>
    public string Step { get; init; } = "";
    /// <summary>The slides that the preview shows; null for the samples.</summary>
    public (Slide? From, Slide? To) Look { get; init; }

    /// <summary>What the thing does now, for a button: "Push 0.6 s", or "Dissolve 0.2 s, as all slides".</summary>
    public string Text => Get() is { } own ? own.Text : Above?.Invoke() is { } above ? $"{above.Transition.Text}, as {above.Name}" : "";

    static (Transition, string) AllSlides => (TransitionSettings.Of(TransitionSettings.Slides).Transition, "all slides");
    /// <summary>What the slides of an item have when neither they nor the item has one of its own.</summary>
    static (Transition, string) Usual(ServiceItem? item) => item is not null && LiveState.Current.LayerOf(item) is { Transition: { } own } layer ? (own, $"the layer {layer.Name}") : AllSlides;

    /// <summary>The usual transition of a layer. Requires: the layer has one (<see cref="Layer.HasTransition"/>).</summary>
    public static TransitionPlace Of(Layer layer) => new($"Transition of the layer {layer.Name}", () => layer.Transition, t => { layer.Transition = t; LiveState.Current.NotifyOutput(); },
        () => layer.TakesSlides ? AllSlides : AllMedia())
    { Step = "Change layer transition" };

    /// <summary>The Advanced transition of the bar. It has no cut, because the bar has a button for that.</summary>
    public static TransitionPlace All(string layer) => new($"Transition of all {layer.ToLowerInvariant()}",
        () => { var s = TransitionSettings.Of(layer); return new(s.Advanced, s.Seconds, s.Values); },
        t => TransitionSettings.Set(layer, new(2, t!.Name, t.Seconds, t.Values)));

    public static TransitionPlace Of(IReadOnlyList<Slide> slides)
    {
        var first = slides[0];
        var before = first.Item is { } item && item.Slides.IndexOf(first) is > 0 and var i ? item.Slides[i - 1] : null;
        return new(slides.Count == 1 ? $"Transition of slide {first.Number}" : $"Transition of {slides.Count} slides",
            () => first.Transition, t => { foreach (var s in slides) s.Transition = t; LiveState.Current.NotifyOutput(); },
            () => first.Item?.Transition is { } own ? (own, "the presentation") : first is { IsMedia: true, Media: { } m } && LayerCue.From(m).Cue.Transition is { } media ? (media, "the media item") : Usual(first.Item))
        { Step = "Change slide transition", Look = (before, first) };
    }

    public static TransitionPlace Of(ServiceItem item) => new($"Transition of {item.Title}",
        () => item.Transition, t => { item.Transition = t; LiveState.Current.NotifyOutput(); }, () => Usual(item))
    { Step = "Change presentation transition", Look = (item.Slides.FirstOrDefault(), item.Slides.ElementAtOrDefault(1)) };

    public static TransitionPlace Of(BinItem item) => new($"Transition of {item.Name}",
        () => MediaBin.Find(item.Name)?.Transition, t => Ask.Try("Change the transition", () => MediaBin.SetTransition(item, t)), AllMedia);

    public static TransitionPlace Of(Shader shader) => new($"Transition of {shader.Name}", () => shader.Transition, t => { shader.Transition = t; ContentLists.Publish(shader); }, AllMedia)
    { Step = "Change shader transition" };

    static (Transition, string) AllMedia() => (TransitionSettings.Of(TransitionSettings.Media).Transition, "all media");

    public static TransitionPlace Of(PropItem prop) => new($"Transition of {prop.Name}", () => prop.Move, t => prop.Move = t ?? Transition.Cut) { Step = "Change prop transition" };
}

/// <summary>
/// The gallery of the transitions. Ensures: a pick has effect at once, so the next slide shows it; the whole visit is one undo step.
/// </summary>
public sealed partial class TransitionPicker : UserControl
{
    static readonly PlanBuilder Builder = new(XamlFonts.Measure, _ => 0);

    readonly TransitionPlace _place;
    readonly Transition? _before;
    readonly DispatcherTimer _settle;
    /// <summary>What the picker shows. The place gets it when the slider rests.</summary>
    Transition? _now;
    /// <summary>The last one of its own, so the buttons Default and Cut do not lose it.</summary>
    Transition _own;
    /// <summary>True until the first Load, because the XAML itself raises ValueChanged when it sets a minimum.</summary>
    bool _loading = true;
    bool _changed;

    TransitionPicker(TransitionPlace place, Action hide)
    {
        InitializeComponent();
        _place = place;
        _hide = hide;
        _before = _now = place.Get();
        _own = Usable(_now) ?? Usable(place.Above?.Invoke().Transition) ?? new(Transition.DissolveName, Transition.Usual);
        TitleText.Text = place.Title;
        // A prop has no level above, and the bar has its own button for the cut.
        KindGroup.Visibility = Ui.Vis(place.Above is not null || place.Step.Length > 0);
        KindGroup.Children[0].Visibility = Ui.Vis(place.Above is not null);
        _settle = Ui.Pause(200, Give);
        Gallery.Fill();
        Load();
    }

    readonly Action _hide;

    static Transition? Usable(Transition? t) => t is { IsCut: false } ? t : null;

    /// <summary>Opens the picker beside this element.</summary>
    /// <param name="closed">Runs after the picker closes, for a button that shows the transition.</param>
    public static void Open(FrameworkElement at, TransitionPlace place, Action? closed = null, FlyoutPlacementMode side = FlyoutPlacementMode.Right)
    {
        Flyout flyout = null!;
        var picker = new TransitionPicker(place, () => WideFlyout.Leave(flyout));
        flyout = WideFlyout.Make(picker, side, () => picker.Gallery.Focus(FocusState.Programmatic));
        flyout.Closed += (_, _) => { picker.Finish(); closed?.Invoke(); };
        // A menu item asks: the menu closes first, or it would take this flyout down with it.
        at.DispatcherQueue.TryEnqueue(() => { if (at.XamlRoot is not null) flyout.ShowAt(at); });
    }

    void Finish()
    {
        _settle.Stop();
        Give();
        var (before, after) = (_before, _place.Get());
        if (before == after) return;
        if (after is { IsCut: false }) TransitionSettings.Used(after.Name);
        if (_place.Step.Length > 0) UndoStack.Edit.Record(_place.Step, () => _place.Set(after), () => _place.Set(before));
    }

    /// <summary>Gives a change of the user to the place. Without one it writes nothing, because something else can have changed the place.</summary>
    void Give()
    {
        if (!_changed) return;
        _changed = false;
        if (_now != _place.Get()) _place.Set(_now);
    }

    /// <summary>Changes the transition. A slider waits until it rests, because each change is stored.</summary>
    void Change(Transition? to, bool rest = false)
    {
        (_now, _changed) = (to, true);
        if (Usable(to) is { } own) _own = own;
        _settle.Stop();
        if (rest) _settle.Start(); else Give();
        Load();
    }

    void Load()
    {
        _loading = true;
        var shown = _now ?? _place.Above?.Invoke().Transition ?? Transition.Cut;
        var effect = shown.IsCut ? null : ShaderCatalog.FindEffect(ShaderUse.Transition, shown.Name);
        KindGroup.SelectedIndex = _now is null ? 0 : _now.IsCut ? 1 : 2;
        Gallery.Selected = _now is null || _now.IsCut ? "" : _now.Name;
        NameText.Text = shown.IsCut ? Transition.CutName : shown.Name;
        NoteText.Text = _now is null ? $"{(shown.IsCut ? "" : $"{shown.Seconds:0.0#} s. ")}It follows {_place.Above!().Name}."
            : shown.IsCut ? "The new picture is there at once." : effect is null ? "This one is not in the library any more, so the screens dissolve." : effect.Note;
        NoteText.Visibility = Ui.Has(NoteText.Text);
        Star.Visibility = Ui.Vis(effect is not null);
        Star.IsChecked = TransitionSettings.Favorites.Contains(shown.Name);
        StarIcon.Glyph = Star.IsChecked == true ? "\uE735" : "\uE734";
        Settings.Visibility = Ui.Vis(_now is not null && effect is not null);
        Seconds.Value = shown.Seconds;
        SecondsBox.Value = shown.Seconds;
        Fields.Show(effect?.Inputs ?? [], shown.Values);
        EditCode.Content = effect?.Category == ShaderCatalog.Mine ? "Edit this transition" : "Make my own copy";
        Preview.Show(ItemPicture.Whole(Builder.Loop(shown, _place.Look.From, _place.Look.To)));
        _loading = false;
    }

    void OnKind(object? sender, EventArgs e) => Change(KindGroup.SelectedIndex switch { 0 => null, 1 => Transition.Cut, _ => _own });

    /// <summary>The length stays, because the operator found it for the room. The values are those of the new effect.</summary>
    void OnPicked(EffectTile tile) => Change(new(tile.Name, _own.Seconds));

    void OnSeconds(object sender, RangeBaseValueChangedEventArgs e) { if (!_loading) Change(_own with { Seconds = Math.Round(e.NewValue, 1) }, rest: true); }

    void OnSecondsBox(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_loading) return;
        if (double.IsNaN(e.NewValue)) Load(); else Change(_own with { Seconds = Math.Round(e.NewValue, 2) }, rest: true);
    }

    void OnValues(ShaderValues values) { if (!_loading) Change(_own with { Values = values.Count > 0 ? values : null }, rest: true); }

    void OnStar(object sender, RoutedEventArgs e)
    {
        var name = NameText.Text;
        if (!TransitionSettings.Favorites.Remove(name)) TransitionSettings.Favorites.Add(name);
        Library.RaiseChanged();
        Gallery.Fill();
        Load();
    }

    /// <summary>Opens the code in the editor. A transition of the app cannot change, so the library gets a copy, and this place uses it.</summary>
    void OnEditCode(object sender, RoutedEventArgs e)
    {
        if (ShaderCatalog.FindEffect(ShaderUse.Transition, _own.Name) is not { } effect) return;
        var shader = ShaderCatalog.All.FirstOrDefault(s => s.Use == ShaderUse.Transition && s.Name == effect.Name) ?? ShaderCatalog.CopyOf(effect);
        Change(_own with { Name = shader.Name });
        _hide();
        EditPage.Open(shader);
    }
}

/// <summary>A heading and a button that says which transition a thing has. The button opens the picker.</summary>
public sealed partial class TransitionField : StackPanel
{
    readonly TextBlock _text = new() { TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
    readonly DropDownButton _button = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };

    public TransitionField()
    {
        Spacing = 4;
        _button.Content = _text;
        AutomationProperties.SetAutomationId(_button, "TransitionField");
        Children.Add(new TextBlock { Text = "Transition" });
        Children.Add(_button);
        _button.Click += (_, _) => { if (Place is { } place) TransitionPicker.Open(_button, place, Refresh, FlyoutPlacementMode.Left); };
    }

    public TransitionPlace? Place { get; set { field = value; Refresh(); } }

    public void Refresh()
    {
        _text.Text = Place?.Text ?? "";
        AutomationProperties.SetName(_button, $"Transition, {_text.Text}");
        ToolTipService.SetToolTip(_button, _text.Text);
    }
}
