using System.Xml.Linq;
using Microsoft.Graphics.Canvas;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace ChurchPresenter.Data;

// The pictures, videos and sounds. They come out of the file into a folder, each one once.
sealed partial class PowerPointReader
{
    /// <summary>A picture in the folder, with its size in pixels.</summary>
    sealed record Still(string Key, string Path, double W, double H);

    readonly List<PowerPointMedia> _media = [];
    /// <summary>The pictures that came before, by the name of their part and their crop.</summary>
    readonly Dictionary<string, Still> _stills = [];
    readonly string _run = Guid.NewGuid().ToString("N")[..8];

    /// <summary>A name for the next file: the media bin takes its names from the files.</summary>
    string NextFile(string ending)
    {
        var clean = string.Concat((title.Length > 60 ? title[..60] : title).Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c)).Trim().TrimEnd('.');
        return System.IO.Path.Combine(folder, $"{(clean.Length > 0 ? clean : "PowerPoint")} {_media.Count + 1}{ending}");
    }

    Still Keep(string path, double w, double h, MediaKind kind = MediaKind.Image, string still = "")
    {
        // No item of a library has a name with a line in it like this one.
        var media = new PowerPointMedia($"{_run}/{_media.Count + 1}", path, kind, kind == MediaKind.Image ? path : still);
        _media.Add(media);
        return new(media.Key, path, w, h);
    }

    static string? EndingOf(byte[] head) => head switch
    {
        [0x89, 0x50, 0x4E, 0x47, ..] => ".png", [0xFF, 0xD8, 0xFF, ..] => ".jpg", [0x47, 0x49, 0x46, 0x38, ..] => ".gif", [0x42, 0x4D, ..] => ".bmp", [0x49, 0x49, 0x2A, 0, ..] or [0x4D, 0x4D, 0, 0x2A, ..] => ".tif",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => ".webp", _ => null,
    };

    /// <summary>The picture of a fill with its crop. Null when there is none that this app can read, and then a note says it.</summary>
    /// <param name="own">The color that a ready-made fill of the theme leaves open.</param>
    /// <param name="flips">Whether the picture is turned over, for a place that cannot do that itself.</param>
    Still? Picture(XElement? holder, PowerPointParts.Part part, Sheet on, Color? own = null, (bool H, bool V) flips = default)
    {
        var blip = holder.E("blip");
        if (blip.Link("embed") is not { } id || !part.Links.TryGetValue(id, out var link) || link.IsOutside)
        {
            if (blip.Link("link") is not null || blip.Link("embed") is not null) Note($"Pictures that are not in the file are {LeftOut}.");
            return null;
        }
        if (!_stills.TryGetValue(link.Target, out var still))
        {
            var made = Whole(link.Target);
            if (made is null) return null;
            still = _stills[link.Target] = made;
        }
        if (blip.Kids().Any(e => e.Name.LocalName is "biLevel" or "clrChange" or "tint" or "hsl") || blip?.Descendants().Any(e => e.Name.LocalName == "imgEffect") == true) Note($"Some color changes and effects of pictures are {LeftOut}.");
        var tones = blip.Kids().Select(e => ToneOf(e, on, own)).Where(m => m is not null).Select(m => m!.Value).ToList();
        if (holder.E("tile") is not null) Note("A picture that repeats shows once.");
        var crop = holder.E("srcRect");
        double l = crop.Part("l"), t = crop.Part("t"), r = crop.Part("r"), b = crop.Part("b");
        if (Math.Abs(l) + Math.Abs(t) + Math.Abs(r) + Math.Abs(b) < 0.002 && flips == default && tones.Count == 0 || l + r > 0.99 || t + b > 0.99) return still;
        var key = FormattableString.Invariant($"{link.Target}|{l}|{t}|{r}|{b}|{flips}|{string.Join(';', tones)}");
        if (_stills.TryGetValue(key, out var cut)) return cut;
        using var whole = Load(still.Path);
        double w = still.W * (1 - l - r), h = still.H * (1 - t - b), scale = Math.Min(1, SlideSize.Most / Math.Max(w, h));
        using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), (float)Math.Max(1, Math.Round(w * scale)), (float)Math.Max(1, Math.Round(h * scale)), 96);
        using (var ds = target.CreateDrawingSession())
        {
            ds.Clear(Color.FromArgb(0, 0, 0, 0));
            ds.Transform = System.Numerics.Matrix3x2.CreateScale(flips.H ? -1 : 1, flips.V ? -1 : 1, new((float)target.Size.Width / 2, (float)target.Size.Height / 2));
            // A crop can also be less than nothing, and then the picture has empty room around it.
            var changed = tones.Aggregate((ICanvasImage)whole, (from, m) => new Microsoft.Graphics.Canvas.Effects.ColorMatrixEffect { Source = from, ColorMatrix = m });
            ds.DrawImage(changed, new Rect(-l * still.W * scale, -t * still.H * scale, still.W * scale, still.H * scale), whole.Bounds, 1, CanvasImageInterpolation.HighQualityCubic);
        }
        return _stills[key] = Save(target, still.Path.EndsWith(".jpg", StringComparison.Ordinal) && Math.Min(Math.Min(l, r), Math.Min(t, b)) >= 0);
    }

    /// <summary>A change of all colors of a picture that a table of numbers can say, or null for another one.</summary>
    static Microsoft.Graphics.Canvas.Effects.Matrix5x4? ToneOf(XElement e, Sheet on, Color? own)
    {
        const float red = 0.299f, green = 0.587f, blue = 0.114f;
        switch (e.Name.LocalName)
        {
            case "grayscl": return Between(new(0, 0, 0), new(1, 1, 1));
            case "duotone":
                var ends = e.Kids().Select(c => ColorIn(new XElement("color", c), on, own) ?? Black).ToList();
                return ends.Count == 2 ? Between(Of(ends[0]), Of(ends[1])) : null;
            case "lum":
                float more = (float)(1 + Math.Clamp(e.Part("contrast"), -1, 4)), up = (float)(e.Part("bright") + (1 - more) / 2);
                return new() { M11 = more, M22 = more, M33 = more, M44 = 1, M51 = up, M52 = up, M53 = up };
        }
        return null;

        static System.Numerics.Vector3 Of(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);
        // Dark is the first color, light is the second one.
        static Microsoft.Graphics.Canvas.Effects.Matrix5x4 Between(System.Numerics.Vector3 dark, System.Numerics.Vector3 light)
        {
            var way = light - dark;
            return new()
            {
                M11 = red * way.X, M21 = green * way.X, M31 = blue * way.X, M51 = dark.X, M12 = red * way.Y, M22 = green * way.Y, M32 = blue * way.Y, M52 = dark.Y, M13 = red * way.Z, M23 = green * way.Z, M33 = blue * way.Z, M53 = dark.Z, M44 = 1,
            };
        }
    }

    Still? Whole(string part)
    {
        var path = NextFile(".part");
        var head = parts.Copy(part, path, cancel);
        if (head is null) { Note($"Pictures that are not in the file are {LeftOut}."); return null; }
        if (EndingOf(head) is not { } ending)
        {
            File.Delete(path);
            Note($"Pictures of the kind {Path.GetExtension(part).TrimStart('.').ToUpperInvariant()} are {LeftOut}. Save them in PowerPoint as PNG to keep them.");
            return null;
        }
        var named = Path.ChangeExtension(path, ending);
        File.Move(path, named);
        try
        {
            using var stream = File.OpenRead(named).AsRandomAccessStream();
            var facts = BitmapDecoder.CreateAsync(stream).AsTask(cancel).GetAwaiter().GetResult();
            return Keep(named, Math.Max(1, facts.PixelWidth), Math.Max(1, facts.PixelHeight));
        }
        catch (Exception e) when (e is not OperationCanceledException) { Note($"Damaged pictures are {LeftOut}."); return null; }
    }

    /// <summary>Requires: a thread that is not the one of the window.</summary>
    static CanvasBitmap Load(string path) => CanvasBitmap.LoadAsync(CanvasDevice.GetSharedDevice(), path, 96).AsTask().GetAwaiter().GetResult();

    Still Save(CanvasRenderTarget picture, bool isPhoto = false)
    {
        var path = NextFile(isPhoto ? ".jpg" : ".png");
        picture.SaveAsync(path, isPhoto ? CanvasBitmapFileFormat.Jpeg : CanvasBitmapFileFormat.Png, 0.95f).AsTask(cancel).GetAwaiter().GetResult();
        return Keep(path, picture.SizeInPixels.Width, picture.SizeInPixels.Height);
    }

    static double OpacityOf(XElement? holder) => holder.E("blip", "alphaModFix") is { } a ? Math.Clamp(a.Part("amt", 1), 0, 1) : 1;

    // ---- A picture, a video or a sound on a slide ----

    void Image(XElement e, Sheet on, Map map, string name)
    {
        var holder = e.E("nvPicPr", "nvPr", "ph");
        if (holder is not null && on.Root.Name.LocalName != "sld") return;
        var looks = (holder is null ? [] : Placeholders(holder, on).Select(a => a.E("spPr"))).Prepend(e.E("spPr")).ToList();
        if (looks.Select(l => PlaceOf(l.E("xfrm"))).FirstOrDefault(p => p is not null) is not { } raw) return;
        var place = map(raw);
        var facts = e.E("nvPicPr", "nvPr");
        if (facts.Kids().Any(k => k.Name.LocalName is "videoFile" or "audioFile" or "wavAudioFile" or "quickTimeFile") && Play(e, facts!, on, place, name)) return;

        var form = looks.Select(l => l.Kids().FirstOrDefault(k => k.Name.LocalName is "prstGeom" or "custGeom")).FirstOrDefault(g => g is not null);
        var kind = form?.Name.LocalName == "custGeom" ? "custom" : form.A("prst") ?? "rect";
        if (looks[0].E("effectLst").Kids().Any()) Note($"Shadows, glows, reflections, and 3-D effects of shapes are {LeftOut}.");
        var edge = EdgeOf(looks.Select(l => l.E("ln")).FirstOrDefault(l => l is not null), e.E("style"), on);
        bool plain = kind is "rect" or "roundRect";
        if (Picture(e.E("blipFill"), on.Part, on, null, plain ? default : (place.FlipH, place.FlipV)) is not { } still) return;
        // A picture object cuts what does not fit, so one that is stretched is a box with a picture in it.
        if (plain && Math.Abs(still.W / still.H / (place.W / Math.Max(1, place.H)) - 1) < 0.02)
        {
            var o = new CanvasObject { Kind = CanvasKind.Media, Name = name, MediaFile = still.Key, Shadow = false, Opacity = OpacityOf(e.E("blipFill")), CornerRadius = kind == "roundRect" ? Corner(form, place) : 0, Flip = (place.FlipH ? Flip.Horizontal : 0) | (place.FlipV ? Flip.Vertical : 0) };
            To(o, place);
            if (edge is { } line) (o.StrokeWidth, o.StrokeColor, o.StrokePlace) = (Math.Round(line.Width, 1), line.Color, BorderPlace.Center);
            _objects.Add(o);
            return;
        }
        if (plain && (place.FlipH || place.FlipV)) still = Picture(e.E("blipFill"), on.Part, on, null, (place.FlipH, place.FlipV)) ?? still;
        Drawn(kind, form, place with { FlipH = false, FlipV = false }, new(FillKind.Picture) { Name = still.Key, Scale = PictureScale.Stretch, Opacity = OpacityOf(e.E("blipFill")) }, edge, name);
    }

    static MediaKind? KindOf(string file) => Storage.MediaStore.Types.TryGetValue(Path.GetExtension(file), out var type) ? type switch { Storage.MediaType.Video => MediaKind.Video, Storage.MediaType.Audio => MediaKind.Audio, _ => MediaKind.Image } : null;

    readonly Dictionary<string, string> _played = [];

    /// <summary>Adds a video or a sound. Returns false when only its picture can come.</summary>
    bool Play(XElement e, XElement facts, Sheet on, Place place, string name)
    {
        // The newer form has the file in the presentation, and the older one can be only a link.
        var ids = facts.Descendants().Where(d => d.Name.LocalName is "media" or "videoFile" or "audioFile" or "wavAudioFile" or "quickTimeFile").SelectMany(d => new[] { d.Link("embed"), d.Link("link") }).Where(i => i is not null).ToList();
        var target = ids.Select(i => on.Part.Links.TryGetValue(i!, out var l) && !l.IsOutside && parts.Has(l.Target) ? l.Target : null).FirstOrDefault(t => t is not null);
        if (target is null) { Note("Videos and sounds that are links to a file or a page show only their picture."); return false; }
        var kind = KindOf(target);
        if (kind is not (MediaKind.Video or MediaKind.Audio)) { Note($"Videos and sounds of the kind {Path.GetExtension(target).TrimStart('.').ToUpperInvariant()} show only their picture."); return false; }
        if (kind == MediaKind.Audio && _slide.Media is not null) { Note("A slide starts one video or sound. The others are left out."); return true; }
        if (!_played.TryGetValue(target, out var key))
        {
            var path = NextFile(Path.GetExtension(target).ToLowerInvariant());
            if (parts.Copy(target, path, cancel) is null) return false;
            var poster = kind == MediaKind.Video ? Picture(e.E("blipFill"), on.Part, on)?.Path ?? "" : "";
            key = _played[target] = Keep(path, 0, 0, kind.Value, poster).Key;
        }
        bool whole = place.Angle % 360 == 0 && place.X * _k <= 8 && place.Y * _k <= 8 && (place.X + place.W) * _k >= _size.W - 8 && (place.Y + place.H) * _k >= _size.H - 8;
        if (kind == MediaKind.Audio || whole && _slide.Media is null)
        {
            _slide.Media = new(kind.Value, key);
            if (kind == MediaKind.Audio) { Note("Sounds start when their slide comes on."); return true; }
            // The video is behind the slide, so nothing of the slide may be under it.
            _objects.Clear();
            _slide.IsTransparent = true;
            return true;
        }
        var o = new CanvasObject { Kind = CanvasKind.Media, Name = name, MediaFile = key, Shadow = false };
        To(o, place);
        _objects.Add(o);
        Note("Videos that are smaller than the slide play without sound, again and again.");
        return true;
    }
}
