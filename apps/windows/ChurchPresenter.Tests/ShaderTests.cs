using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Tests;

[TestClass]
public sealed class ShaderTests
{
    static readonly Rect All = new(0, 0, 1920, 1080);
    static readonly Color Red = Color.FromArgb(255, 200, 0, 0), Blue = Color.FromArgb(255, 0, 0, 200);

    [TestMethod]
    public void EveryShaderOfTheAppCompiles()
    {
        var bad = Enum.GetValues<ShaderUse>().SelectMany(ShaderCatalog.Effects).Append(ShaderCatalog.PlainShape).Select(e => (Name: $"{e.Use} {e.Name}", e.Code))
            .Concat(ShaderCatalog.Samples().SelectMany(s => s.Layers.Where(l => l.Code.Length > 0).Select(l => (Name: $"{s.Name}/{l.Name}", l.Code))))
            .Concat(Enum.GetValues<ShaderUse>().Select(u => (Name: $"new {u}", Code: ShaderCatalog.StarterCode(u))))
            .AsParallel().Select(x => (x.Name, Problem: ShaderCode.Problem(x.Code))).Where(x => x.Problem is not null).ToList();
        Assert.IsEmpty(bad, string.Join("\n", bad));
    }

    /// <summary>A name is how content finds an effect. The filters, transitions and shapes of the library share one list of names.</summary>
    [TestMethod]
    public void EveryEffectHasItsOwnNameAndANote()
    {
        foreach (var use in Enum.GetValues<ShaderUse>())
        {
            var all = ShaderCatalog.Effects(use).Where(e => ShaderCatalog.IsKept(e.Code)).ToList();
            Assert.IsNotEmpty(all);
            Assert.HasCount(all.Count, all.Select(e => e.Name.ToUpperInvariant()).Distinct(), $"{use}: {string.Join(", ", all.GroupBy(e => e.Name.ToUpperInvariant()).Where(g => g.Count() > 1).Select(g => g.Key))}");
            foreach (var e in all) Assert.IsTrue(e.Note.Length > 0 && e.Category.Length > 0, e.Name);
        }
    }

    /// <summary>A shape of glass shows a blur of what is behind it, and leaves the rest of the picture as it is.</summary>
    [TestMethod]
    public void GlassShowsWhatIsBehindIt()
    {
        using var device = new CanvasDevice();
        var glass = ShaderCatalog.FindEffect(ShaderUse.Shape, "Frosted glass")!.Code;
        ShaderCode.Compile(glass).Wait();
        Color At(Color left, int x, int y)
        {
            Rect box = new(660, 290, 600, 500);
            var shape = new EffectStep(new(560, 190, 800, 700), null, glass, ShaderValues.None) { Box = box, Shape = new(ShapeForm.Ellipse, 5, 0.5, 0, 0), Sees = true, HoldsEdge = true };
            return Draw(device, new EffectItem(All, All, [new(All, [new BoxItem(All, new(left)), new BoxItem(new(960, 0, 960, 1080), new(Blue))], "", ShaderValues.None), shape]))(x, y);
        }
        Assert.IsLessThan(3, Off(At(Red, 20, 54), Red), "outside of the shape");
        Assert.IsLessThan(3, Off(At(Red, 170, 54), Blue), "outside of the shape");
        var (withRed, withGreen) = (At(Red, 97, 54), At(Color.FromArgb(255, 0, 200, 0), 97, 54));
        Assert.IsGreaterThan(20, withRed.R - withGreen.R, $"the blur brings the left color over the middle: {withRed} and {withGreen}");
    }

    /// <summary>The form of a shape without a material: the corners of the box of a star are clear, and its middle has the color.</summary>
    [TestMethod]
    public void AFormFillsOnlyItself()
    {
        using var device = new CanvasDevice();
        ShaderCode.Compile(ShaderCatalog.PlainShape.Code).Wait();
        foreach (var form in Enum.GetValues<ShapeForm>().Where(f => f is not (ShapeForm.Box or ShapeForm.Ring or ShapeForm.Arc or ShapeForm.Crescent)))
        {
            var slide = new ThemeSlide { Background = Blue };
            slide.Objects.Add(new CanvasObject { Kind = CanvasKind.Shape, Form = form, X = 560, Y = 140, W = 800, H = 800, Fill = Red });
            var pixel = Draw(device, new PlanBuilder(_ => new(1.33, 1.08), _ => 0).OnScreen(slide));
            Assert.IsLessThan(4, Off(pixel(96, 54), Red), $"{form}: {pixel(96, 54)}");
            Assert.IsLessThan(4, Off(pixel(57, 15), Blue), $"{form}: {pixel(57, 15)}");
        }
    }

    [TestMethod]
    public void AnErrorHasTheLineOfTheUser()
    {
        Assert.StartsWith("Line 3:", ShaderCode.Problem("input float Speed = 1 (0 to 2);\nfloat4 Draw(float2 uv) {\n    return Sped;\n}"));
        Assert.StartsWith("Line 1:", ShaderCode.Problem("input float Speed = 3 (0 to 2);\nfloat4 Draw(float2 uv) { return Speed; }"));
        Assert.IsNotNull(ShaderCode.Problem("float4 Main() { return 1; }"));
    }

    /// <summary>Every transition starts with the old picture and ends with the new one, or it would jump at its two ends.</summary>
    [TestMethod]
    public void ATransitionStartsWithTheOldPictureAndEndsWithTheNewOne()
    {
        using var device = new CanvasDevice();
        var bad = new List<string>();
        foreach (var e in ShaderCatalog.Effects(ShaderUse.Transition))
            foreach (var (at, want) in new[] { (0.0, Red), (1.0, Blue) })
            {
                ShaderCode.Compile(e.Code).Wait();
                var pixel = Draw(device, new MixItem(All, [new BoxItem(All, new(Red))], [new BoxItem(All, new(Blue))], new(e.Code, ShaderValues.None, 1), at));
                foreach (var (x, y) in new[] { (3, 3), (96, 54), (150, 30), (188, 104) })
                    if (Off(pixel(x, y), want) > 3) { bad.Add($"{e.Name} at {at}: {pixel(x, y)} at {x},{y}"); break; }
            }
        Assert.IsEmpty(bad, string.Join("\n", bad));
    }

    [TestMethod]
    public void AFilterChangesOnlyItsArea()
    {
        using var device = new CanvasDevice();
        var invert = ShaderCatalog.FindEffect(ShaderUse.Filter, "Invert")!.Code;
        ShaderCode.Compile(invert).Wait();
        var pixel = Draw(device, new EffectItem(All, All, [new(All, [new BoxItem(All, new(Red))], "", ShaderValues.None), new(new(0, 0, 960, 1080), null, invert, ShaderValues.None) { Changes = true }]));
        Assert.IsLessThan(4, Off(pixel(40, 50), Color.FromArgb(255, 55, 255, 255)), $"{pixel(40, 50)}");
        Assert.IsLessThan(4, Off(pixel(150, 50), Red), $"{pixel(150, 50)}");
    }

    static int Off(Color a, Color b) => Math.Max(Math.Max(Math.Abs(a.R - b.R), Math.Abs(a.G - b.G)), Math.Abs(a.B - b.B));

    static Func<int, int, Color> Draw(CanvasDevice device, PlanItem item) => Draw(device, new FramePlan(1920, 1080, 1920, 1080, PictureFit.Fill, Colors.Black, [new("a", 1, 0, [item])], 0));

    static Func<int, int, Color> Draw(CanvasDevice device, FramePlan plan, int w = 192, int h = 108)
    {
        using var painter = new PlanPainter(device);
        using var target = new CanvasRenderTarget(device, w, h, 96);
        painter.Set(new(plan, new(PictureSlice.Normal), false, 1, null, null), w, h);
        using (var ds = target.CreateDrawingSession()) painter.Paint(ds, 10);
        var pixels = target.GetPixelColors();
        return (x, y) => pixels[y * w + x];
    }
}
