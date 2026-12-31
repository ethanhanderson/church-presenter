namespace ChurchPresenter.Data;

/// <summary>
/// The size of the slides of a presentation, in the units of its objects. Themes, props, masks and stage layouts are always on
/// <see cref="Normal"/>. A screen shows a slide of any size as large as it can, in its own shape.
/// </summary>
public readonly record struct SlideSize(double W, double H)
{
    public const double Least = 240, Most = 7680;
    public static readonly SlideSize Normal = new(1920, 1080);
    /// <summary>The sizes that a user picks by name.</summary>
    public static readonly (string Name, SlideSize Size)[] Known =
    [
        ("Widescreen (16:9)", Normal), ("Standard (4:3)", new(1440, 1080)), ("Widescreen (16:10)", new(1728, 1080)), ("Square (1:1)", new(1080, 1080)),
        ("Portrait (9:16)", new(1080, 1920)), ("Two screens wide (32:9)", new(3840, 1080)),
    ];

    /// <summary>A size that slides can have: whole numbers between the least and the most.</summary>
    public static SlideSize Of(double w, double h) => new(Side(w, Normal.W), Side(h, Normal.H));
    internal static double Side(double v, double usual) => double.IsFinite(v) ? Math.Clamp(Math.Round(v), Least, Most) : usual;

    public bool IsNormal => this == Normal;
    public string Name { get { var me = this; return Array.Find(Known, k => k.Size == me).Name ?? $"Custom ({Text})"; } }
    public string Text => $"{W:0} × {H:0}";
    /// <summary>The name that a guide keeps; empty for the normal size.</summary>
    internal string Key => IsNormal ? "" : FormattableString.Invariant($"{W:0}x{H:0}");
    internal static SlideSize? Parse(string key) => key.Length == 0 ? Normal : key.Split('x') is [var w, var h] && int.TryParse(w, out int a) && int.TryParse(h, out int b) && new SlideSize(a, b) is var size && size == Of(a, b) ? size : null;

    internal TurnedBox Box => new(0, 0, W, H);
    /// <summary>A box that is not turned and that has all of the slide in it.</summary>
    internal bool IsCoveredBy(TurnedBox b) => b.Angle == 0 && b.X <= 0 && b.Y <= 0 && b.Right >= W && b.Bottom >= H;

    // ---- From one size to another ----

    /// <summary>
    /// Puts an object of a slide of one size on a slide of another size. Words, boxes and all that covers the slide get the new
    /// proportions; pictures, other forms and turned objects keep their shape. Ensures: text has the same lines when the width decides.
    /// </summary>
    /// <returns>The same object.</returns>
    internal static CanvasObject Fit(CanvasObject o, SlideSize from, SlideSize to)
    {
        if (from == to) return o;
        double k = Math.Min(to.W / from.W, to.H / from.H);
        var box = Map(o, TurnedBox.Of(o), from, to);
        var versions = o.Versions.Count == 0 ? o.Versions : o.Versions.Mapped(set => set, (own, name, value) =>
        {
            double Now(string part, double whole) => own.TryGetValue(part, out var v) && v is double d ? d : whole;
            var mine = Map(o, new(Now(nameof(o.X), o.X), Now(nameof(o.Y), o.Y), Now(nameof(o.W), o.W), Now(nameof(o.H), o.H), Now(nameof(o.Rotation), o.Rotation)), from, to);
            return name switch
            {
                nameof(o.X) => mine.X, nameof(o.Y) => mine.Y, nameof(o.W) => mine.W, nameof(o.H) => mine.H,
                _ => value is double size && Scales(o, name) ? Round(size * k) : value,
            };
        });
        box.To(o);
        o.FontSize = Round(o.FontSize * k);
        o.CornerRadius = Round(o.CornerRadius * k);
        o.Inset = Round(o.Inset * k);
        o.Gap = Round(o.Gap * k);
        if (Scales(o, nameof(o.StrokeWidth))) o.StrokeWidth = Round(o.StrokeWidth * k);
        o.Versions = versions;
        return o;
    }

    static double Round(double v) => Math.Round(v, 1);

    /// <summary>The outline of words follows their size already.</summary>
    static bool Scales(CanvasObject o, string name) => name is nameof(o.FontSize) or nameof(o.CornerRadius) or nameof(o.Inset) or nameof(o.Gap) || name == nameof(o.StrokeWidth) && o.Kind != CanvasKind.Text;

    static TurnedBox Map(CanvasObject o, TurnedBox b, SlideSize from, SlideSize to)
    {
        double sx = to.W / from.W, sy = to.H / from.H, k = Math.Min(sx, sy);
        bool pulls = b.Angle == 0 && (o.Kind is CanvasKind.Text or CanvasKind.Group || o.Kind == CanvasKind.Shape && o.Form == ShapeForm.Box || from.IsCoveredBy(b));
        double w = b.W * (pulls ? sx : k), h = b.H * (pulls ? sy : k);
        return new(Round(b.CenterX * sx - w / 2), Round(b.CenterY * sy - h / 2), Round(w), Round(h), b.Angle);
    }

    // A slide whose objects nobody made has the usual words, and those come with the size.
    static List<CanvasObject> Made(ServiceItem item) => item.Slides.Where(s => s.HasObjects).SelectMany(s => s.Objects).ToList();

    /// <summary>The same for a copy that nothing else uses yet, so it is no step.</summary>
    internal static void Put(ServiceItem copy, SlideSize to)
    {
        var from = copy.Size;
        copy.Size = to = Of(to.W, to.H);
        foreach (var o in Made(copy)) Fit(o, from, to);
    }

    /// <summary>All of an object that <see cref="Fit"/> changes.</summary>
    readonly record struct Form(TurnedBox Box, double Text, double Corner, double Inset, double Gap, double Stroke, ObjectVersions Versions)
    {
        public static Form Of(CanvasObject o) => new(TurnedBox.Of(o), o.FontSize, o.CornerRadius, o.Inset, o.Gap, o.StrokeWidth, o.Versions);
        public void To(CanvasObject o) { Box.To(o); (o.FontSize, o.CornerRadius, o.Inset, o.Gap, o.StrokeWidth, o.Versions) = (Text, Corner, Inset, Gap, Stroke, Versions); }
    }

    /// <summary>How an object was before the first of several changes of the size, and what the last one made of it.</summary>
    sealed record Origin(SlideSize Size, Form Was, Form Now);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CanvasObject, Origin> Origins = [];

    /// <summary>
    /// Gives a presentation slides of another size, as one undo step. Its objects go to where they were, in the new proportions.
    /// Ensures: a user can try sizes one after the other. While nobody edits an object, each size starts from what it was at first, so
    /// it does not get smaller each time, and the first size brings it back as it was.
    /// </summary>
    public static void Change(ServiceItem item, SlideSize to)
    {
        var from = item.Size;
        to = Of(to.W, to.H);
        if (from == to) return;
        Dictionary<CanvasObject, (Form Form, Origin? Origin)> before = [];
        UndoStack.Edit.Do("Change slide size", () =>
        {
            var objects = Made(item);
            before = objects.ToDictionary(o => o, o => (Form.Of(o), Origins.TryGetValue(o, out var origin) ? origin : null));
            var usual = item.Slides.Where(s => s.HasObjects && s.StoredObjects is null).ToList();
            item.Size = to;
            foreach (var o in objects)
            {
                var (now, known) = before[o];
                var (size, was) = known is not null && known.Now == now ? (known.Size, known.Was) : (from, now);
                was.To(o);
                Fit(o, size, to);
                Origins.AddOrUpdate(o, new(size, was, Form.Of(o)));
            }
            // Words that nobody changed are the usual ones of the new size too.
            foreach (var s in usual) { Form.Of(CanvasObject.SlideText(s)).To(s.Objects[0]); Origins.Remove(s.Objects[0]); }
            Show();
        }, () =>
        {
            item.Size = from;
            // A picture of a slide can make its usual words after the change.
            foreach (var o in Made(item))
            {
                Origins.Remove(o);
                if (!before.TryGetValue(o, out var was)) { Fit(o, to, from); continue; }
                was.Form.To(o);
                if (was.Origin is { } origin) Origins.Add(o, origin);
            }
            Show();
        });

        void Show() { item.RaiseSlidesChanged(); LiveState.Current.NotifyOutput(); }
    }
}
