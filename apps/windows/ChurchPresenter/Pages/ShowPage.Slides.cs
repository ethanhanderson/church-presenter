using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Pages;

/// <summary>
/// Editing on the Show page: the words of one slide, the slide menu and its keys for all selected slides, and drops on the run list.
/// The edits are in <see cref="SlideEdits"/>. What only an editor can do is one command away: "Open in the editor".
/// </summary>
public sealed partial class ShowPage
{
    /// <summary>The selected cards, in the order of the show.</summary>
    List<SlideItem> Picked => _slides.Where(_selection.Contains).ToList();

    static List<Slide> SlidesOf(IEnumerable<SlideItem> cards) => cards.Select(c => c.Slide).Distinct().ToList();

    /// <summary>Selects the slides that an edit made, and gives the first one the focus. An arrangement can play them more than once; the first time counts.</summary>
    void Pick(IReadOnlyList<Slide> slides)
    {
        if (slides.Count == 0) return;
        ClearSelection();
        foreach (var s in slides) if (_slides.Find(c => c.Slide == s) is { } card) { Select(card, true); _anchor = card; }
        FocusPicked();
    }

    /// <summary>An edit makes the cards anew, and that takes the focus from them. The next key must still find it here.</summary>
    void FocusPicked() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        if (InEditor()) return;
        var card = _slides.Find(_selection.Contains) ?? _slides.ElementAtOrDefault(_live.TakenIndex);
        ((card is null ? null : RunList.ContainerFromItem(card) as Control) ?? RunList).Focus(FocusState.Programmatic);
    });

    // ---- Words ----

    /// <summary>Ctrl+E: the selected slide that was picked last, or with no selection the slide that the operator took last.</summary>
    void EditWords()
    {
        var card = _selection.Count > 0 ? _anchor is { } last && _selection.Contains(last) ? last : Picked[0] : _slides.ElementAtOrDefault(_live.TakenIndex);
        if (card is null) _live.Announce("Select a slide with Ctrl+click first");
        else if (!card.Slide.Item.HasWords) _live.Announce($"{card.Slide.Item.Title} has no words");
        else EditWords(card);
    }

    void EditWords(SlideItem card)
    {
        if (!InView(_slides.IndexOf(card)))
        {
            RunList.ScrollIntoView(card);
            RunList.UpdateLayout();
        }
        if (RunList.ContainerFromItem(card) is FrameworkElement at) SlideWords.Open(at, card, RunList, () => OpenSlideInEditor(card.Slide));
    }

    /// <summary>Opens the slide's presentation on the Edit page with the slide picked and the Slide inspector showing. A cue has its own dialog.</summary>
    void OpenSlideInEditor(Slide slide)
    {
        if (slide.Item.Kind == ItemKind.Cue) { _ = CueDialog.EditAsync(XamlRoot, slide.Item); return; }
        Edit.SlidesEditor.PendingSlide = slide;
        EditPage.Open(slide.Item, Edit.PresentationView.Slides);
    }

    // ---- Menu ----

    /// <summary>
    /// Right-click or the menu key on a slide card. The commands are for the whole selection when the card is in it, else for this card.
    /// The card's DataContext is its SlideItem, so the source walks up to it.
    /// </summary>
    void OnSlideContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        DependencyObject? d = e.OriginalSource as DependencyObject;
        while (d is not null && !(d is FrameworkElement { DataContext: SlideItem })) d = VisualTreeHelper.GetParent(d);
        // The menu key comes from the container, and that has the card as its content.
        var card = (d as FrameworkElement)?.DataContext as SlideItem ?? (e.OriginalSource is GridViewItem row ? RunList.ItemFromContainer(row) as SlideItem : null);
        if (card is null || RunList.ContainerFromItem(card) is not FrameworkElement anchor) return;
        e.Handled = true;
        var menu = new MenuFlyout();
        FillSlideMenu(menu.Items, card, _selection.Contains(card) ? Picked : [card], anchor);
        if (e.TryGetPosition(anchor, out var at)) menu.ShowAt(anchor, new FlyoutShowOptions { Position = at });
        else menu.ShowAt(anchor);
    }

    static MenuFlyoutItem WithKey(MenuFlyoutItem item, string key) { item.KeyboardAcceleratorTextOverride = key; return item; }

    void FillSlideMenu(IList<MenuFlyoutItemBase> items, SlideItem card, List<SlideItem> cards, FrameworkElement at)
    {
        var slide = card.Slide;
        var all = SlidesOf(cards);
        var words = all.Where(s => s.Item.HasWords).ToList();
        void Changed() { foreach (var s in _slides) if (all.Contains(s.Slide)) s.RefreshActions(); }
        void Line() => items.Add(new MenuFlyoutSeparator());
        string Of(string text) => all.Count == 1 ? text : $"{text} {all.Count} slides";

        if (slide.Item.HasWords) items.Add(WithKey(MenuCommand("Edit words…", "\uE8D2", true, () => EditWords(card)), Shortcuts.KeyOf("SlideWords")));
        if (slide.Item.Kind != ItemKind.Media) items.Add(MenuCommand(slide.Item.HasWords ? "Open in the editor" : "Edit cue…", "\uE70F", true, () => OpenSlideInEditor(slide)));
        if (items.Count > 0) Line();

        if (all.Count == 1)
        {
            if (slide.Media is { } media && slide.Item.HasWords) AddSub(items, $"Media: {media.Name}", media.Glyph).Add(MenuCommand("Remove", "\uE74D", true, () => { SlideEdits.RemoveMedia(all); Changed(); }));
            foreach (var step in slide.Actions.Steps.ToList())
                SlideActionMenu.AddActionCommands(AddSub(items, SlideActions.TextOf(step), step.Glyph), slide, step, _live, at, Changed);
        }
        else if (words.Any(s => s.Media is not null)) items.Add(MenuCommand("Remove media", "\uE74D", true, () => { SlideEdits.RemoveMedia(words); Changed(); }));
        SlideActionMenu.AddChoices(AddSub(items, all.Count == 1 ? "Add action" : $"Add action to {all.Count} slides", "\uE710"), _live, chosen => SlideActionMenu.SetUp(at, chosen, step =>
        {
            var made = SlideEdits.AddAction(all, step);
            Changed();
            // A new stage message has no words yet: ask for them at once.
            if (made[0] is StageMessageStep) SlideActionMenu.EditWords(at, made.OfType<StageMessageStep>().ToList(), Changed);
        }));
        // A cue has no slide of its own that could have a group or a transition; the files that it plays have theirs.
        var shown = all.Where(s => s.Item.Kind != ItemKind.Cue).ToList();
        if (shown.Count == 0) return;

        Line();
        if (words.Count > 0)
        {
            if (words.All(s => s.Item == words[0].Item)) AddGroups(AddSub(items, "Group", "\uE8EC"), words, at);
            AddLabels(AddSub(items, "Label", "\uE932"), words, at);
            items.Add(MenuCommand(words.Count == 1 && words[0].Theme.Length > 0 ? $"Theme slide: {ThemeCatalog.TextOf(words[0].Theme)}…" : "Theme slide…", "\uE790", true, () => ThemePicker.Open(at, words, Changed)));
        }
        items.Add(MenuCommand(all.Count == 1 && slide.Transition is { } own ? $"Transition: {own.Text}…" : "Transition…", Edit.Glyphs.Transition, true, () => TransitionPicker.Open(at, TransitionPlace.Of(shown), Changed)));
        if (words.Count == 0) return;
        items.Add(MenuCommand((words.Count == 1 ? words[0].Seconds : null) switch { null => "Timing…", 0 => "Timing: waits for you…", var s => $"Timing: {s} s…" }, "\uE916", true,
            () => TimingPicker.Open(at, words.Where(w => w.Item == words[0].Item).ToList(), Changed)));

        // From here on, the text of a command counts what it changes.
        if (words.Count < all.Count) all = words;
        Line();
        var why = SlideEdits.WhyKeep(words);
        items.Add(WithKey(MenuCommand(why is null ? Of("Cut") : $"{Of("Cut")} ({why})", "\uE8C6", why is null, () => Cut(words)), "Ctrl+X"));
        items.Add(WithKey(MenuCommand(Of("Copy"), "\uE8C8", true, () => Copy(words)), "Ctrl+C"));
        items.Add(WithKey(MenuCommand("Paste after", "\uE77F", CanPaste, () => Paste(cards[^1].Slide)), "Ctrl+V"));
        items.Add(WithKey(MenuCommand(Of("Duplicate"), "\uF413", true, () => Pick(SlideEdits.Duplicate(words))), "Ctrl+D"));
        Line();
        bool on = words.Any(s => s.IsEnabled);
        items.Add(MenuCommand(Of(on ? "Disable" : "Enable"), on ? "\uE733" : "\uE73E", true, () => { SlideEdits.SetEnabled(words, !on); Changed(); }));
        // The text gives the reason, because a disabled menu item shows no tooltip.
        items.Add(WithKey(MenuCommand(why is null ? Of("Delete") : $"{Of("Delete")} ({why})", "\uE74D", why is null, () => Delete(words)), "Delete"));
    }

    void AddGroups(IList<MenuFlyoutItemBase> items, List<Slide> slides, FrameworkElement at)
    {
        void Set(string group) { SlideEdits.SetGroup(slides, group); FocusPicked(); }
        foreach (var name in GroupCatalog.Choices(slides[0].Item)) AddChoice(items, name, "slidegroup", slides.All(s => s.Group == name), () => Set(name));
        items.Add(new MenuFlyoutSeparator());
        items.Add(MenuCommand("Another name…", null, true, () => Ask.Name(at, "Group", slides[0].Group, "Use", Set)));
    }

    void AddLabels(IList<MenuFlyoutItemBase> items, List<Slide> slides, FrameworkElement at)
    {
        void Set(string label) => SlideEdits.SetLabel(slides, label);
        AddChoice(items, "No label", "slidelabel", slides.All(s => s.SlideLabel.Length == 0), () => Set(""));
        foreach (var name in LabelCatalog.All.Select(l => l.Name).Union(slides.Select(s => s.SlideLabel).Where(l => l.Length > 0)).ToList())
            AddChoice(items, name, "slidelabel", slides.All(s => s.SlideLabel == name), () => Set(name));
        items.Add(new MenuFlyoutSeparator());
        items.Add(MenuCommand("Another label…", null, true, () => Ask.Name(at, "Label", slides[0].SlideLabel, "Use", Set)));
    }

    // ---- Keys ----

    /// <summary>
    /// The keys that change slides work only from the slides, and only for a selection. The focus is often on the live card,
    /// and Delete there must not take it out of the show.
    /// </summary>
    void OnRunListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool ctrl = OnlyCtrl;
        if (e.Key == VirtualKey.V && ctrl && !e.KeyStatus.WasKeyDown) { e.Handled = true; if ((Picked.LastOrDefault() ?? _anchor)?.Slide is { } after) Paste(after); return; }
        if (_selection.Count == 0 || !(e.Key == VirtualKey.Delete && !HasModifier() || ctrl && e.Key is VirtualKey.C or VirtualKey.X or VirtualKey.D)) return;
        e.Handled = true;
        var words = SlidesOf(Picked).Where(s => s.Item.HasWords).ToList();
        if (e.KeyStatus.WasKeyDown || words.Count == 0) return; // A held key must not delete slide after slide.
        switch (e.Key)
        {
            case VirtualKey.C: Copy(words); break;
            case VirtualKey.D: Pick(SlideEdits.Duplicate(words)); break;
            case var key when SlideEdits.WhyKeep(words) is { } why: _live.Announce($"{(key == VirtualKey.X ? "Cut" : "Delete")} did nothing: {why}"); break;
            case VirtualKey.X: Cut(words); break;
            default: Delete(words); break;
        }
    }

    static bool OnlyCtrl => IsKeyDown(VirtualKey.Control) && !IsKeyDown(VirtualKey.Shift) && !IsKeyDown(VirtualKey.Menu);

    /// <summary>Selects each slide of the presentation that the last picked card is in; with no selection, that the card with the focus is in.</summary>
    void SelectPresentation(DependencyObject? focused)
    {
        var from = _selection.Count > 0 ? _anchor : null;
        from ??= (focused is GridViewItem at ? RunList.ItemFromContainer(at) as SlideItem : null) ?? _anchor ?? _slides.ElementAtOrDefault(_live.TakenIndex);
        if (from is null) return;
        foreach (var card in _slides.Where(c => c.Slide.Item == from.Slide.Item)) Select(card, true);
        _anchor = from;
    }

    void Delete(List<Slide> slides) { SlideEdits.Delete(slides); FocusPicked(); }

    // ---- The clipboard ----

    const string SlidesFormat = "ChurchPresenter slides";

    /// <summary>Another app that takes the slides gets their words. Returns false when an app holds the clipboard open.</summary>
    bool Copy(List<Slide> slides)
    {
        var data = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        data.SetData(SlidesFormat, SlideEdits.Copy(slides));
        data.SetText(string.Join("\r\n\r\n", slides.Select(s => s.Text.Replace("\n", "\r\n"))));
        try { Clipboard.SetContent(data); return true; }
        catch (System.Runtime.InteropServices.COMException) { _live.Announce("Another app uses the clipboard. Nothing was copied"); return false; }
    }

    void Cut(List<Slide> slides) { if (!Copy(slides)) return; SlideEdits.Delete(slides, "Cut"); FocusPicked(); }

    static bool CanPaste { get { try { return Clipboard.GetContent().Contains(SlidesFormat); } catch (System.Runtime.InteropServices.COMException) { return false; } } }

    async void Paste(Slide after)
    {
        if (!CanPaste || !after.Item.HasWords) return;
        // The service can change while the clipboard answers.
        try { if (await Clipboard.GetContent().GetDataAsync(SlidesFormat) is string text && after.Item.Slides.Contains(after)) Pick(SlideEdits.Paste(text, after)); }
        catch (System.Runtime.InteropServices.COMException) { /* Another app changed the clipboard. */ }
    }

    // ---- Drag ----

    /// <summary>The cards that the pointer drags: the one under it, or the selected ones of its presentation.</summary>
    List<SlideItem> _cardDrag = [];
    SlideItem? _dragCard;
    DateTime _dragStart;
    /// <summary>The pointer was outside the card where the drag began.</summary>
    bool _dragWent;

    void OnSlideDragStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items is not [SlideItem card] || !card.Slide.Item.HasWords) { e.Cancel = true; return; }
        (_dragCard, _dragStart, _dragWent) = (card, DateTime.UtcNow, false);
        _cardDrag = _selection.Contains(card) ? Picked.Where(c => c.Slide.Item == card.Slide.Item).ToList() : [card];
        e.Data.RequestedOperation = DataPackageOperation.Move;
        e.Data.SetText(string.Join("\r\n\r\n", SlidesOf(_cardDrag).Select(s => s.Text))); // The system starts no drag without data.
    }

    /// <summary>
    /// A hand that moves a little while it clicks starts a drag, and the slide would not come. So a short drag that stays on its card is a click.
    /// </summary>
    void OnSlideDragDone(ListViewBase sender, DragItemsCompletedEventArgs e)
    {
        var card = _dragCard;
        bool click = !_dragWent && DateTime.UtcNow - _dragStart < TimeSpan.FromMilliseconds(400);
        EndRunDrag();
        if (click && card is not null && _slides.Contains(card)) Click(card);
    }

    void EndRunDrag() { _cardDrag = []; _dragCard = null; LeaveRunList(); }
    void HideRunMarks() => RunLine.Visibility = RunFrame.Visibility = Visibility.Collapsed;
    void LeaveRunList() { ScrollAtEdge(0); HideRunMarks(); }
    void OnRunDragLeave(object sender, DragEventArgs e) { _dragWent = true; LeaveRunList(); }

    /// <summary>The cards that are on the page now, with their places in the run list, in the order of the show.</summary>
    List<(SlideItem Card, Rect Box)> CardBoxes() => RunList.ItemsPanelRoot is not Panel panel ? [] : panel.Children.OfType<GridViewItem>()
        .Where(c => c.Visibility == Visibility.Visible && c.ActualHeight > 0).Select(c => (Card: RunList.ItemFromContainer(c) as SlideItem, View: c)).Where(c => c.Card is not null)
        .Select(c => (Card: c.Card!, Box: c.View.TransformToVisual(RunList).TransformBounds(new Rect(0, 0, c.View.ActualWidth, c.View.ActualHeight))))
        .Where(c => c.Box.Bottom > 0 && c.Box.Top < RunList.ActualHeight).OrderBy(c => _slides.IndexOf(c.Card)).ToList();

    static SlideItem? CardAt(List<(SlideItem Card, Rect Box)> cards, Point p) => cards.Where(c => c.Box.Contains(p)).Select(c => c.Card).FirstOrDefault();

    bool IsRows => RunList.ItemsPanelRoot is ItemsStackPanel;

    /// <summary>The card beside the pointer, and the side of it. A row of cards ends with its last card, also when the pointer is far to the right of it.</summary>
    (SlideItem Card, Rect Box, bool After)? Beside(List<(SlideItem Card, Rect Box)> cards, Point p)
    {
        if (cards.Count == 0) return null;
        double top = cards.Where(c => c.Box.Top <= p.Y).Select(c => c.Box.Top).DefaultIfEmpty(cards.Min(c => c.Box.Top)).Max();
        var row = cards.Where(c => Math.Abs(c.Box.Top - top) < 1).ToList();
        if (IsRows) return (row[0].Card, row[0].Box, p.Y > row[0].Box.Top + row[0].Box.Height / 2);
        int before = row.FindIndex(c => p.X < c.Box.Left + c.Box.Width / 2);
        return before >= 0 ? (row[before].Card, row[before].Box, false) : (row[^1].Card, row[^1].Box, true);
    }

    /// <summary>What a drop of the dragged cards does here, and where its line goes; null when it does nothing.</summary>
    (SlideMove Move, Rect Line)? MoveTo(Point p)
    {
        if (Beside(CardBoxes(), p) is not { } to || _dragCard is null || to.Card.Slide.Item != _dragCard.Slide.Item) return null;
        int first = _slides.FindIndex(c => c.Slide.Item == to.Card.Slide.Item);
        if (SlideEdits.Move(to.Card.Slide.Item, _cardDrag.Select(c => _slides.IndexOf(c) - first).ToList(), _slides.IndexOf(to.Card) - first, to.After) is not { } move) return null;
        // The line is in the middle of the space between two cards.
        const double wide = 3;
        double gap = ((IsRows ? 4 : 12) + wide) / 2;
        return (move, IsRows ? new(to.Box.Left, to.After ? to.Box.Bottom + gap - wide : to.Box.Top - gap, to.Box.Width, wide)
            : new(to.After ? to.Box.Right + gap - wide : to.Box.Left - gap, to.Box.Top, wide, to.Box.Height));
    }

    static void Put(Border mark, Rect box)
    {
        mark.Margin = new(box.X, box.Y, 0, 0);
        (mark.Width, mark.Height, mark.Visibility) = (box.Width, box.Height, Visibility.Visible);
    }

    /// <summary>The slides that get the dragged media: the selected ones when the card under the pointer is one of them.</summary>
    List<Slide> MediaTargets(SlideItem card) => SlidesOf(_selection.Contains(card) ? Picked : [card]);

    /// <summary>Also for the enter event: after a fast start the list gets no other event until the pointer moves far.</summary>
    void OnRunDragOver(object sender, DragEventArgs e)
    {
        if (_cardDrag.Count == 0 && _binDrag.Count == 0) return;
        e.Handled = true;
        var p = e.GetPosition(RunList);
        if (CardAt(CardBoxes(), p) != _dragCard) _dragWent = true;
        ScrollAtEdge(EdgeAt(p));
        var text = MarkDrop(p);
        e.AcceptedOperation = text is null ? DataPackageOperation.None : DataPackageOperation.Move;
        e.DragUIOverride.IsGlyphVisible = false;
        e.DragUIOverride.IsCaptionVisible = text is not null; // The drag keeps it from one event to the next.
        if (text is not null) e.DragUIOverride.Caption = text;
    }

    /// <summary>Marks the place of a drop here. Returns what the drop does, or null when it does nothing.</summary>
    string? MarkDrop(Point p)
    {
        HideRunMarks();
        if (!InRunList(p)) return null;
        if (_cardDrag.Count > 0)
        {
            if (MoveTo(p) is not { } to) return null;
            Put(RunLine, to.Line);
            return to.Move.Text;
        }
        var cards = CardBoxes();
        if (CardAt(cards, p) is not { } under || MediaTargets(under) is var slides && !SlideEdits.CanPlay(slides, _binDrag.Select(i => i.Name).ToList())) return null;
        Put(RunFrame, cards.Find(c => c.Card == under).Box);
        return slides.Count > 1 ? $"Play with {slides.Count} slides" : slides[0].Item.HasWords ? $"Play with slide {under.Number}" : $"Add to {slides[0].Item.Title}";
    }

    bool InRunList(Point p) => p.X >= 0 && p.X < RunList.ActualWidth && p.Y >= 0 && p.Y < RunList.ActualHeight;

    /// <summary>-1 near the top of what the run list shows, 1 near its bottom, else 0. The header that stays at the top is not a place to wait on.</summary>
    int EdgeAt(Point p) => !InRunList(p) ? 0 : p.Y < Math.Max(0, StuckHeaderEdge()) + 24 ? -1 : p.Y > RunList.ActualHeight - 40 ? 1 : 0;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out Windows.Graphics.PointInt32 at);

    int _edge;
    /// <summary>How long the pointer waits at this edge, and the time of the last step.</summary>
    readonly System.Diagnostics.Stopwatch _edgeTime = new();
    double _edgeLast;
    DispatcherTimer? _edgeScroll;

    /// <summary>
    /// A drag that waits near an edge scrolls the list, so a slide can go past what is in view: -1 is up, 1 is down, 0 stops.
    /// Media comes in over the bottom edge, so the list does not move before the pointer has waited there. A timer does it, because
    /// a pointer that is still gives no drag events, and it asks the system for the pointer, because the events can come late.
    /// </summary>
    void ScrollAtEdge(int edge)
    {
        if (edge == _edge) return;
        _edge = edge;
        if (_edgeScroll is null)
        {
            _edgeScroll = new() { Interval = TimeSpan.FromMilliseconds(16) };
            _edgeScroll.Tick += (_, _) => OnEdgeTick();
        }
        _edgeTime.Restart();
        _edgeLast = 0;
        if (edge == 0) _edgeScroll.Stop(); else _edgeScroll.Start();
    }

    void OnEdgeTick()
    {
        if (_cardDrag.Count == 0 && _binDrag.Count == 0 || !GetCursorPos(out var at)) { LeaveRunList(); return; }
        var p = XamlRoot.Content.TransformToVisual(RunList).TransformPoint(XamlRoot.CoordinateConverter.ConvertScreenToLocal(at));
        if (EdgeAt(p) != _edge) { ScrollAtEdge(EdgeAt(p)); MarkDrop(p); return; }
        const double wait = 0.4, speed = 600; // Seconds, and pixels in a second.
        double now = _edgeTime.Elapsed.TotalSeconds, time = now - Math.Max(_edgeLast, wait);
        _edgeLast = now;
        if (time <= 0) return;
        _runScroll?.ChangeView(null, _runScroll.VerticalOffset + _edge * speed * time, null, disableAnimation: true);
        MarkDrop(p);
    }

    void OnRunDrop(object sender, DragEventArgs e)
    {
        if (_cardDrag.Count == 0 && _binDrag.Count == 0) return;
        e.Handled = true;
        var p = e.GetPosition(RunList);
        if (_cardDrag.Count > 0)
        {
            var move = InRunList(p) ? MoveTo(p)?.Move : null;
            LeaveRunList();
            // The change makes the cards anew, so it waits until the list has ended its drag.
            if (move is not null) DispatcherQueue.TryEnqueue(() => { move.Run(); FocusPicked(); });
            return;
        }
        var names = _binDrag.Select(i => i.Name).ToList();
        LeaveRunList();
        if (!InRunList(p) || CardAt(CardBoxes(), p) is not { } card || MediaTargets(card) is var slides && !SlideEdits.CanPlay(slides, names)) return;
        SlideEdits.Play(slides, names);
        // The media does not start now, and the card shows only a small sign of it.
        _live.Announce($"{(names.Count == 1 ? names[0] : $"{names.Count} files")} will play with {(slides.Count > 1 ? $"{slides.Count} slides" : slides[0].Item.HasWords ? $"slide {card.Number} of {slides[0].Item.Title}" : slides[0].Item.Title)}");
    }
}
