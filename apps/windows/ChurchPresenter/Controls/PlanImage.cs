using System.Buffers;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices.WindowsRuntime;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;

namespace ChurchPresenter.Controls;

/// <summary>
/// A picture that stands still, drawn by <see cref="StillPictures"/> in the pixels of the display. Ensures: it draws again when its
/// size or the scale of the display changes, and it shows the old picture until the new one is there.
/// </summary>
public partial class PlanImage : Grid
{
    readonly Image _image = new();
    readonly double _shape;
    OutputPlan? _plan;
    (OutputPlan Plan, int W, int H)? _asked;
    StillPictures.Request? _request;
    XamlRoot? _root;

    public PlanImage() : this(0) { }

    /// <param name="shape">
    /// Width divided by height. The picture has this shape and covers its place, also when a list makes the place some pixels wider.
    /// 0 takes the shape of the place.
    /// </param>
    protected PlanImage(double shape)
    {
        _shape = shape;
        if (shape > 0) (_image.HorizontalAlignment, _image.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(_image);
        SizeChanged += (_, _) => Draw();
        Loaded += (_, _) => Follow();
        Unloaded += (_, _) => Follow();
    }

    /// <summary>The events can come in the other order when an element moves, so only its state now counts.</summary>
    void Follow()
    {
        if (_root is not null) _root.Changed -= OnRoot;
        _root = IsLoaded ? XamlRoot : null;
        if (_root is not null) { _root.Changed += OnRoot; Draw(); }
        else Stop();
    }

    void OnRoot(XamlRoot sender, XamlRootChangedEventArgs e) => Draw();

    void Stop() { if (_request is not null) _request.IsGone = true; (_request, _asked) = (null, null); }

    /// <summary>The next picture draws also when the plan is the same, because its files can be different.</summary>
    protected void Again() { Stop(); _plan = null; }

    /// <summary>Shows this plan. Keep says that it is the same thing with a change, so the old picture can stay until the new one is there.</summary>
    internal void Show(OutputPlan? plan, bool keep)
    {
        if (plan is not null && plan.Equals(_plan)) return;
        _plan = plan;
        if (!keep || plan is null) { Stop(); _image.Source = null; }
        Draw();
    }

    void Draw()
    {
        if (_plan is not { } plan || _root is null || ActualWidth < 1 || ActualHeight < 1) return;
        double scale = _root.RasterizationScale, wide = ActualWidth, high = ActualHeight;
        if (_shape > 0) (_image.Width, _image.Height) = (wide, high) = (Math.Max(wide, high * _shape), Math.Max(high, wide / _shape));
        int w = Math.Max(1, (int)Math.Round(wide * scale)), h = Math.Max(1, (int)Math.Round(high * scale));
        if (_asked == (plan, w, h)) return;
        Stop();
        _asked = (plan, w, h);
        if (PictureCache.Find(plan, w, h) is { } known) { _image.Source = known; return; }
        StillPictures.Request request = null!;
        request = new(plan, w, h, pixels => DispatcherQueue.TryEnqueue(() =>
        {
            if (pixels is null) return;
            if (!request.IsGone)
            {
                var bitmap = new WriteableBitmap(w, h);
                pixels.CopyTo(0, bitmap.PixelBuffer, 0, request.Bytes);
                PictureCache.Add(plan, w, h, bitmap);
                _image.Source = bitmap;
            }
            ArrayPool<byte>.Shared.Return(pixels);
        }));
        StillPictures.Ask(_request = request);
    }

    /// <summary>The largest size of a shape that fits, as a Viewbox has it.</summary>
    public static Size Fit(Size room, double shape)
    {
        double w = double.IsInfinity(room.Width) ? double.IsInfinity(room.Height) ? 320 : room.Height * shape : room.Width;
        if (w / shape > room.Height) w = room.Height * shape;
        return new(w, w / shape);
    }

    /// <summary>The last pictures, so a card that comes back on the page has its picture at once. Requires: the UI thread.</summary>
    static class PictureCache
    {
        const long Most = 64 << 20;
        static readonly Dictionary<(OutputPlan, int, int), LinkedListNode<((OutputPlan, int, int) Key, WriteableBitmap Picture)>> _known = [];
        static readonly LinkedList<((OutputPlan, int, int) Key, WriteableBitmap Picture)> _byUse = [];
        static long _bytes;

        // A file behind a picture can change and keep its name.
        static PictureCache() => SourceCatalog.Changed += () => { _known.Clear(); _byUse.Clear(); _bytes = 0; StillPictures.ReadAgain(); };

        public static WriteableBitmap? Find(OutputPlan plan, int w, int h)
        {
            if (!_known.TryGetValue((plan, w, h), out var node)) return null;
            _byUse.Remove(node);
            _byUse.AddFirst(node);
            return node.Value.Picture;
        }

        public static void Add(OutputPlan plan, int w, int h, WriteableBitmap picture)
        {
            if (_known.ContainsKey((plan, w, h))) return;
            _known[(plan, w, h)] = _byUse.AddFirst(((plan, w, h), picture));
            _bytes += 4L * w * h;
            while (_bytes > Most && _byUse.Last is { } old)
            {
                _byUse.RemoveLast();
                _known.Remove(old.Value.Key);
                _bytes -= 4L * old.Value.Key.Item2 * old.Value.Key.Item3;
            }
        }
    }
}

/// <summary>
/// The picture of one item: a slide, a theme slide, a prop, a stage layout or a test pattern. It is 16:9 at any width. Ensures: it
/// draws again when the item or an object on it changes.
/// </summary>
public sealed partial class ItemImage : PlanImage
{
    static readonly PlanBuilder Builder = new(XamlFonts.Measure, _ => 0);

    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(object), typeof(ItemImage), new PropertyMetadata(null, (d, _) => ((ItemImage)d).OnItem()));

    public object? Item { get => GetValue(ItemProperty); set => SetValue(ItemProperty, value); }

    /// <summary>The layer set of the screens that the picture is about; null for all screens.</summary>
    public Look? Set { get; set { field = value; Later(); } }

    readonly ObjectWatch _objects;
    readonly List<INotifyPropertyChanged> _heard = [];
    bool _waiting, _loaded;

    public ItemImage() : base(PictureSlice.Normal)
    {
        _objects = new(Later);
        Loaded += (_, _) => Follow();
        Unloaded += (_, _) => Follow();
    }

    void Follow()
    {
        if (IsLoaded == _loaded) return;
        _loaded = IsLoaded;
        if (_loaded) { SourceCatalog.Changed += OnFiles; ThumbView.Changed += Later; Hear(); Refresh(); }
        else { SourceCatalog.Changed -= OnFiles; ThumbView.Changed -= Later; Unhear(); }
    }

    void OnItem()
    {
        // The next picture must not come after the one of another item.
        if (!_loaded) { Show(null, keep: false); return; }
        Hear();
        Show(Plan(), keep: false);
    }

    void Hear()
    {
        Unhear();
        // The text size of a slide belongs to its presentation.
        foreach (var o in new[] { Item, (Item as Slide)?.Item }) if (o is INotifyPropertyChanged n) { n.PropertyChanged += OnChanged; _heard.Add(n); }
        _objects.Objects = (Item as Slide)?.Objects ?? (Item as ThemeSlide)?.Objects ?? (Item as Shader)?.Layers ?? (Item as Mask)?.Objects ?? (Item as PropItem)?.Objects ?? (Item as StageLayout)?.Objects;
    }

    void Unhear()
    {
        foreach (var n in _heard) n.PropertyChanged -= OnChanged;
        _heard.Clear();
        _objects.Objects = null;
    }

    void OnChanged(object? sender, PropertyChangedEventArgs e) => Later();

    void OnFiles() { _files = true; Later(); }
    bool _files;

    /// <summary>One edit changes many values, and the picture draws once after the last one.</summary>
    void Later()
    {
        if (_waiting) return;
        _waiting = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => { _waiting = false; if (_loaded) Refresh(); });
    }

    /// <summary>Draws again. Call this after a change that the item does not tell.</summary>
    public void Refresh()
    {
        if (_files) Again();
        _files = false;
        Show(Plan(), keep: true);
    }

    OutputPlan? Plan() => Builder.Card(Item, Set) is { } frame ? ItemPicture.Whole(frame) : null;

    protected override Size MeasureOverride(Size room)
    {
        var size = Fit(room, PictureSlice.Normal);
        base.MeasureOverride(size);
        return size;
    }
}

/// <summary>Tells when a list of canvas objects changes, or a value of one of them. Set Objects to null to stop, or the list keeps its listener.</summary>
sealed class ObjectWatch(Action changed)
{
    INotifyCollectionChanged? _list;
    readonly List<CanvasObject> _hooked = [];

    public IList<CanvasObject>? Objects
    {
        get;
        set
        {
            if (_list is not null) _list.CollectionChanged -= OnList;
            field = value;
            _list = value as INotifyCollectionChanged;
            if (_list is not null) _list.CollectionChanged += OnList;
            Hook();
        }
    }

    void Hook()
    {
        foreach (var o in _hooked) o.PropertyChanged -= OnObject;
        _hooked.Clear();
        foreach (var o in Objects ?? []) { o.PropertyChanged += OnObject; _hooked.Add(o); }
    }

    void OnList(object? sender, NotifyCollectionChangedEventArgs e) { Hook(); changed(); }
    void OnObject(object? sender, PropertyChangedEventArgs e) => changed();
}
