using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>
/// A media file that a cue or a slide of ProPresenter uses, with the way it plays there. Steps, slides and objects name it by its <see cref="Key"/> until
/// it has a name in the library.
/// </summary>
/// <param name="Path">The path of the file as ProPresenter wrote it.</param>
/// <param name="Crop">What ProPresenter cuts off a picture, in pixels. The file that comes in is the rest, because an item here has no crop.</param>
public sealed record ProPresenterMedia(string Path, MediaKind Kind, EndAction AtEnd = EndAction.Hold, bool Foreground = false, double Start = 0, double End = 0, double Volume = 1, string Scale = "Fill",
    double Speed = 1, Flip Flip = Flip.None, (double Left, double Top, double Right, double Bottom) Crop = default)
{
    public string FileName => Crop == default ? Path[(Path.LastIndexOf('/') + 1)..] : Name + ".png";
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path[(Path.LastIndexOf('/') + 1)..]);
    /// <summary>Two uses that play in the same way have the same key. No item of the library has such a name.</summary>
    public string Key => $"{Mark}{Name}{Mark}{Path}|{Kind}|{AtEnd}|{Foreground}|{Start}|{End}|{Volume}|{Scale}|{Speed}|{Flip}|{Crop}";
    internal const char Mark = '\u0001';
}

/// <summary>The actions of cues and slides. Only a playlist file brings the media with it, so only its reader uses this.</summary>
sealed partial class ProPresenterReader
{
    /// <summary>The media that the steps and the slides name; null for a song file, which cannot bring them.</summary>
    readonly List<ProPresenterMedia>? _media;

    /// <param name="media">Gets the media that the steps and the slides name.</param>
    public ProPresenterReader(List<ProPresenterMedia>? media = null) => _media = media;

    ProPresenterMedia Use(ProPresenterMedia media)
    {
        if (!_media!.Contains(media)) _media.Add(media);
        return media;
    }

    /// <summary>
    /// The cue of a playlist, as a cue item with its actions in their order, and what of it is left out. A cue that puts a picture over its background is a
    /// presentation of one slide, because a picture on the media layer takes the place of the background.
    /// </summary>
    public (ServiceItem Item, IReadOnlyList<ImportNote> Notes) Cue(ProtoMessage cue, string name)
    {
        var actions = cue.All(10).ToList();
        ServiceItem item;
        if (actions.Any(a => a.Bool(6) && a.Message(20).Int(10) == 1 && a.Message(20).Message(5).Has(5)))
        {
            item = new() { Title = name, Kind = ItemKind.Presentation, Section = Library.SectionName };
            var slide = new Slide { Item = item, Number = 1, Group = "Slide", GroupColor = GroupCatalog.ColorOf("Slide"), BgA = Top, BgB = Bottom, IsTransparent = true };
            var pictures = new List<CanvasObject>();
            foreach (var a in actions) Act(slide, a, actions, pictures);
            slide.StoredObjects = [.. pictures, CanvasObject.SlideText(slide)];
            item.Slides.Add(slide);
        }
        else
        {
            var steps = new List<MacroStep>();
            foreach (var a in actions)
                if (!a.Has(20)) steps.AddRange(Steps(a, actions));
                else if (MediaOf(a) is { } media) steps.Add(On(a, new CueStep { Source = Use(media).Key }));
            item = LiveState.CueItem(name, [.. steps]);
        }
        item.Slides[0].IsEnabled = cue.Bool(12);
        item.Slides[0].HotKey = KeyOf(cue.Message(8).Int(1));
        if (cue.Int(3) != 0) Note($"What comes after it by itself is {LeftOut}.");
        return (item, _notes.Select(n => new ImportNote(n.Text, [])).ToList());
    }

    static MacroStep On(ProtoMessage action, MacroStep step) { step.IsEnabled = action.Bool(6); return step; }

    /// <summary>The steps of an action with no file. An action that has no step here is in the notes.</summary>
    /// <param name="all">The actions of the same cue. A message shows a timer that one of them can start already.</param>
    IEnumerable<MacroStep> Steps(ProtoMessage action, IReadOnlyList<ProtoMessage> all)
    {
        static string Named(ProtoMessage m) => m.Text(2).Trim();
        MacroStep? made = null;
        if (action.Has(26))
        {
            var clear = action.Message(26);
            // The numbers of the layers: all, audio, background, live video, props, slide, logo, messages and audio effects.
            string[]? layers = clear.Int(4) == 1 ? ["ann"] : clear.Int(2) switch { 0 => ["msg", "props", "ann", "slide", "media", "audio"], 1 => ["audio"], 2 => ["media"], 4 => ["props"], 5 => ["slide"], 7 => ["msg"], _ => null };
            if (layers is not null) made = new ClearStep { Layers = layers };
            else Note($"An action that clears {clear.Int(2) switch { 3 => "the live video", 6 => "the logo", _ => "the audio effects" }} is {LeftOut}.");
        }
        else if (action.Has(25))
        {
            var (timer, config) = (action.Message(25), action.Message(25).Message(10));
            TimerOp? op = timer.Int(2) switch { 0 => TimerOp.Start, 1 => TimerOp.Stop, 2 or 4 => TimerOp.Reset, 3 => TimerOp.Restart, _ => null };
            if (op is { } does) made = Timed(new() { Timer = Named(timer.Message(4)), Op = does }, config);
            else Note($"An action that changes the time of the timer {Named(timer.Message(4))} is {LeftOut}.");
        }
        else if (action.Has(30))
        {
            var message = action.Message(30);
            foreach (var token in message.All(3))
            {
                var name = token.Text(5).Trim();
                // There a message starts its timer. Here a step does that.
                if (token.Has(3) && !all.Any(a => a.Has(25) && Named(a.Message(25).Message(4)) == name)) yield return On(action, Timed(new() { Timer = name, Op = TimerOp.Start }, token.Message(3).Message(1)));
                else if (token.Message(2).Text(1).Trim() is { Length: > 0 } text) Note($"The message {Named(message.Message(1))} shows what its field {name} has. The text of the cue is {LeftOut}: {text}");
            }
            made = new MessageStep { Message = Named(message.Message(1)) };
        }
        else if (action.Has(28))
        {
            var prop = action.Message(28);
            made = new PropStep { Prop = Named(prop.Message(3)), Mode = prop.Has(5) ? PropMode.Clear : PropMode.Show };
            if (prop.Message(4) is var shown && shown.Bool(1) && !shown.Bool(2) && shown.Double(3) > 0) Note($"The prop {Named(prop.Message(3))} clears after {shown.Double(3):0.#} s there. Here the prop has that time.");
        }
        else if (action.Has(37)) made = new LookStep { Look = Named(action.Message(37).Message(1)) };
        else if (action.Has(40)) made = new RunMacroStep { Macro = Named(action.Message(40).Message(1)) };
        else if (action.Has(41)) made = new ClearGroupStep { Group = Named(action.Message(41).Message(1)) };
        else if (action.Message(43).Has(1)) made = new CaptureStep { Capture = Named(action.Message(43).Message(1).Message(1)) };
        else Note($"An action is {LeftOut}: {(Named(action) is { Length: > 0 } name ? name : NameOf(action.Int(9)))}.");
        if (made is not null) yield return On(action, made);
    }

    static string NameOf(int type) => type switch { 1 => "stage layout", 4 => "communication", 7 => "mask", 19 => "audio input", 25 => "stop of a recording or a stream", _ => $"type {type}" };

    static TimerStep Timed(TimerStep step, ProtoMessage config)
    {
        if (config.Message(1).Double(1) is > 0 and < 100 * 3600 and var length) step.Length = length;
        else if (config.Has(2) && config.Message(2) is var to && to.Double(1) is >= 0 and < 24 * 3600 and var time)
            step.Until = TimeSpan.FromSeconds(time < 12 * 3600 && to.Int(2) == 1 ? time + 12 * 3600 : time);
        return step;
    }

    /// <summary>What a slide has besides its words: its media, the picture over its background, and its steps.</summary>
    void Act(Slide slide, ProtoMessage action, IReadOnlyList<ProtoMessage> all, List<CanvasObject> pictures)
    {
        if (!action.Has(20)) { foreach (var step in Steps(action, all)) slide.Actions.InsertExisting(slide.Actions.Count, step); return; }
        if (!action.Bool(6)) { Note($"The media {MediaName(action)} is off there, so it is {LeftOut}."); return; }
        if (MediaOf(action) is not { } media) return;
        if (media is { Kind: MediaKind.Image, Foreground: true })
        {
            // It is a part of the slide, so the slide shows it in the list and in the editor too.
            var drawing = action.Message(20).Message(5).Message(5).Message(1);
            var (w, h) = (drawing.Message(5).Double(1) - media.Crop.Left - media.Crop.Right, drawing.Message(5).Double(2) - media.Crop.Top - media.Crop.Bottom);
            var (size, box) = (slide.Size, new CanvasObject { Kind = CanvasKind.Media, Name = "Picture", Shadow = false, Flip = media.Flip });
            double k = media.Scale == "Fit" && w > 0 && h > 0 ? Math.Min(size.W / w, size.H / h) : 0;
            (box.W, box.H) = k > 0 ? (Math.Round(w * k), Math.Round(h * k)) : (size.W, size.H);
            (box.X, box.Y) = (Math.Round((size.W - box.W) / 2), Math.Round((size.H - box.H) / 2));
            box.MediaFile = Use(new(media.Path, MediaKind.Image, Crop: media.Crop)).Key;
            pictures.Add(box);
        }
        else if (media.Kind == MediaKind.Audio) slide.Actions.Insert(slide.Actions.Count, new CueStep { Source = Use(media).Key });
        else if (slide.Media is null) slide.Media = new(media.Kind, Use(media).Key);
        else Note($"A slide has one background, so the media {media.Name} is {LeftOut}.");
    }

    /// <summary>The file of a media action and the way it plays, or null when it is no file.</summary>
    ProPresenterMedia? MediaOf(ProtoMessage action)
    {
        var (play, element) = (action.Message(20), action.Message(20).Message(5));
        if (PathOf(element) is not { Length: > 0 } path || !(element.Has(4) || element.Has(5) || element.Has(6)))
        {
            Note($"{(element.Has(7) ? $"The live video {element.Message(7).Message(3).Message(1).Text(2)}" : $"The media {MediaName(action)}")} is {LeftOut}.");
            return null;
        }
        var (drawing, sound, transport) = element.Has(6) ? (element.Message(6).Message(1), element.Message(6).Message(2), element.Message(6).Message(3))
            : element.Has(5) ? (element.Message(5).Message(1), ProtoMessage.Empty, ProtoMessage.Empty) : (ProtoMessage.Empty, element.Message(4).Message(1), element.Message(4).Message(2));
        if (drawing.All(12).Any(e => e.Bool(2))) Note($"The effects of the media {NameIn(path)} are {LeftOut}.");
        var (edges, size) = (drawing.Message(14), drawing.Message(5));
        var crop = drawing.Bool(13) ? (Left: edges.Double(1), Top: edges.Double(3), Right: edges.Double(2), Bottom: edges.Double(4)) : default;
        if (crop != default && (!element.Has(5) || Math.Min(Math.Min(crop.Left, crop.Top), Math.Min(crop.Right, crop.Bottom)) < 0 || crop.Left + crop.Right >= size.Double(1) - 1 || crop.Top + crop.Bottom >= size.Double(2) - 1))
        {
            Note($"The crop of the media {NameIn(path)} is {LeftOut}.");
            crop = default;
        }
        var flip = (drawing.Bool(3) ? Flip.Horizontal : 0) | (drawing.Bool(4) ? Flip.Vertical : 0);
        var scale = drawing.Int(1) switch { 1 => "Fill", 2 => "Stretch", _ => "Fit" };
        if (element.Has(5)) return new(path, MediaKind.Image, Foreground: play.Int(10) == 1, Scale: scale, Flip: flip, Crop: crop);

        bool isSound = element.Has(4);
        int repeats = transport.Int(12);
        if (repeats is 2 or 3) Note($"The media {NameIn(path)} plays a number of times there. Here it plays without an end.");
        // A video that stops keeps its last picture, and the other ways to end take it off.
        var end = repeats > 0 ? EndAction.Loop : isSound || element.Message(6).Message(4).Int(4) != 0 ? EndAction.Stop : EndAction.Hold;
        double from = Math.Max(0, transport.Double(2)), to = transport.Double(3), whole = transport.Double(11), speed = transport.Double(1);
        if (to <= from || to >= whole - 0.05) to = 0;
        return new(path, isSound ? MediaKind.Audio : MediaKind.Video, end, !isSound && play.Int(10) == 1, Math.Round(from, 3), Math.Round(to, 3), sound.Has(1) ? Math.Round(Math.Clamp(sound.Double(1), 0, 1), 3) : 1,
            isSound ? "Fill" : scale, isSound || speed <= 0 ? 1 : Math.Clamp(speed, BinItem.Slowest, BinItem.Fastest), flip);
    }

    static string NameIn(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>The path of a file in a URL of ProPresenter, with / between its parts; empty when it has none.</summary>
    internal static string PathOfUrl(ProtoMessage url)
    {
        // The whole URL, the path in one of the folders that ProPresenter knows, or the path on another disk.
        var path = url.Text(1) is { Length: > 0 } whole ? whole : url.Text(2) is { Length: > 0 } relative ? relative : url.Message(4).Text(2) is { Length: > 0 } local ? local : url.Message(5).Text(3);
        bool isUrl = path.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
        return (isUrl ? Uri.UnescapeDataString(path["file:".Length..]) : path).Replace('\\', '/').TrimStart('/');
    }

    /// <summary>A video, a picture or a sound has two places for its file, a newer and an older one. The oldest files have one for all of them.</summary>
    static string PathOf(ProtoMessage element)
    {
        var (video, picture, sound) = (element.Message(6), element.Message(5), element.Message(4));
        return new[] { video.Message(6).Message(1).Message(1), video.Message(5).Message(1), picture.Message(3).Message(1).Message(1), picture.Message(2).Message(1), sound.Message(4).Message(1).Message(1), sound.Message(3).Message(1), element.Message(2) }
            .Select(PathOfUrl).FirstOrDefault(p => p.Length > 0) ?? "";
    }

    static string MediaName(ProtoMessage action) => NameIn(PathOf(action.Message(20).Message(5))) is { Length: > 0 } file ? file : action.Text(2).Trim() is { Length: > 0 } name ? name : "item";
}
