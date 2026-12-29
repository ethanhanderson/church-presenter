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

    // ---- Fills ----

    static readonly Color Green = Color.FromArgb(255, 0, 200, 0), Clear = Color.FromArgb(0, 200, 0, 0);
    static FillUse Across(Color from, Color to) => new(FillKind.Linear) { Stops = new[] { new ColorStop(0, from), new ColorStop(1, to) } };

    /// <summary>One object on a blue slide.</summary>
    static Func<int, int, Color> Show(CanvasObject o)
    {
        ShaderCode.Compile(ShaderCatalog.PlainShape.Code).Wait();
        foreach (var use in ShaderCatalog.CodesOf(new[] { o })) ShaderCode.Compile(use.Code).Wait();
        using var device = new CanvasDevice();
        var slide = new ThemeSlide { Background = Blue };
        slide.Objects.Add(o);
        return Draw(device, new PlanBuilder(_ => new(1.33, 1.08), _ => 0).OnScreen(slide));
    }

    static CanvasObject Box(ShapeForm form = ShapeForm.Box) => new() { Kind = CanvasKind.Shape, Form = form, X = 560, Y = 140, W = 800, H = 800, Fill = Red };

    /// <summary>How many of the pixels in the middle row and the rows beside it have about this color.</summary>
    static int Count(Func<int, int, Color> pixel, Color color, int near = 12) => Enumerable.Range(0, 192 * 60).Count(i => Off(pixel(i % 192, 24 + i / 192), color) < near);

    [TestMethod]
    public void AGradientGoesFromEdgeToEdgeInItsForm()
    {
        foreach (var form in new[] { ShapeForm.Box, ShapeForm.Ellipse, ShapeForm.Star })
        {
            var box = Box(form);
            (box.Fill, box.Fills) = (Clear, new[] { Across(Red, Green) });
            var pixel = Show(box);
            var (left, right) = (pixel(80, 54), pixel(112, 54));
            Assert.IsGreaterThan(right.R + 30, left.R, $"{form}: {left} {right}");
            Assert.IsGreaterThan(left.G + 30, right.G, $"{form}: {left} {right}");
            Assert.IsLessThan(4, Off(pixel(57, 15), form == ShapeForm.Box ? pixel(57, 60) : Blue), $"{form}: {pixel(57, 15)}");
        }
        var down = Box();
        down.Fills = new[] { Across(Red, Green) with { Angle = 90, Opacity = 0.5 } };
        Assert.IsGreaterThan(Show(down)(96, 20).G + 60, Show(down)(96, 88).G, "down, half over the red");
    }

    [TestMethod]
    public void AFillMixesOnlyWithTheFillsBelowIt()
    {
        var box = Box();
        box.Fills = new[] { FillUse.Of(Color.FromArgb(255, 0, 0, 255)) with { Blend = PictureBlend.Add } };
        Assert.IsLessThan(4, Off(Show(box)(96, 54), Color.FromArgb(255, 200, 0, 255)));
        box.Fills = new[] { FillUse.Of(Green) with { IsOn = false } };
        Assert.IsLessThan(4, Off(Show(box)(96, 54), Red));
    }

    [TestMethod]
    public void ABorderCanBeOutsideAndHaveDashes()
    {
        foreach (var form in new[] { ShapeForm.Box, ShapeForm.Ellipse })
        {
            var box = Box(form);
            (box.StrokeWidth, box.StrokeColor, box.StrokePlace) = (24, Green, BorderPlace.Outside);
            var pixel = Show(box);
            Assert.IsLessThan(4, Off(pixel(96, 15), Red), $"{form}: {pixel(96, 15)}");
            Assert.IsLessThan(8, Off(pixel(96, 12), Green), $"{form}: {pixel(96, 12)}");
        }
        var dashed = Box();
        (dashed.StrokeWidth, dashed.StrokeColor, dashed.StrokeDash) = (24, Green, 100);
        var row = Show(dashed);
        int greens = Enumerable.Range(56, 80).Count(x => Off(row(x, 15), Green) < 8);
        Assert.IsTrue(greens is > 25 and < 55, $"{greens} of 80");
    }

    /// <summary>Words are never missing on a screen: a fill that cannot draw leaves them in their color.</summary>
    [TestMethod]
    public void WordsHaveEachKindOfFill()
    {
        CanvasObject Words() => new() { Kind = CanvasKind.Text, Text = "MMMM", X = 160, Y = 240, W = 1600, H = 600, FontSize = 400, TextColor = Red };
        var solid = Show(Words());
        int plain = Count(solid, Red);
        Assert.IsGreaterThan(800, plain);
        var gone = Words();
        (gone.TextColor, gone.TextFills) = (Clear, new[] { new FillUse(FillKind.Shader) { Name = "No such background" } });
        Assert.IsLessThan(60, Math.Abs(Count(Show(gone), Red) - plain), "a background that is not there");
        var name = ShaderCatalog.Effects(ShaderUse.Background).First(e => e.Name == "Aurora").Name;
        var lit = Words();
        (lit.TextColor, lit.TextFills) = (Clear, new[] { new FillUse(FillKind.Shader) { Name = name } });
        var pixel = Show(lit);
        Assert.IsLessThan(plain / 4, Count(pixel, Red), "the shader is in the letters");
        Assert.IsLessThan(4, Off(pixel(10, 54), Blue), "and only there");
        Assert.IsGreaterThan(plain / 2, 192 * 60 - Count(pixel, Blue));
        var hollow = Words();
        (hollow.TextColor, hollow.StrokeWidth, hollow.StrokeColor) = (Clear, 6, Green);
        pixel = Show(hollow);
        Assert.AreEqual(0, Count(pixel, Red));
        Assert.IsGreaterThan(100, 192 * 60 - Count(pixel, Blue), "the outline is there");
        int Inside(Func<int, int, Color> of) => Enumerable.Range(0, 192 * 60).Count(i => Off(solid(i % 192, 24 + i / 192), Red) < 4 && Off(of(i % 192, 24 + i / 192), Green) < 60);
        Assert.IsLessThan(plain / 20, Inside(pixel), "the outline is not on the letters");
        hollow.StrokePlace = BorderPlace.Inside;
        Assert.IsGreaterThan(plain / 20, Inside(Show(hollow)), "the outline is on the letters");
    }

    [TestMethod]
    public void AnObjectStoresAPlainFillInItsOwnPlace()
    {
        var box = Box();
        box.Material = "Glass";
        Assert.AreEqual(FillKind.Material, box.Paints(PaintPart.Box).Single().Kind);
        var half = FillUse.Of(Green) with { Opacity = 0.5 };
        foreach (var rows in new[] { new[] { FillUse.Of(Red) }, new[] { FillUse.Of(Red), half }, new[] { half, FillUse.Of(Red) }, new[] { new FillUse(FillKind.Material) { Name = "Glass" }, half }, new[] { half }, Array.Empty<FillUse>() })
            foreach (var part in Enum.GetValues<PaintPart>().Where(p => p == PaintPart.Box || rows.All(r => r.Kind != FillKind.Material)))
            {
                box.Restore(part, box.With(part, rows, box.StateOf(part)));
                CollectionAssert.AreEqual(rows, box.Paints(part).ToArray(), $"{part}: {string.Join(", ", rows.Select(r => r.Title))}");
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

    /// <summary>
    /// The check sees after a few pixels that a code is too slow, so the check itself is short. A screen then shows its picture without the
    /// code and says which code that was. A code that is fast enough draws, and has no note.
    /// </summary>
    [TestMethod]
    public async Task AShaderThatCanStopTheGraphicsCardIsLeftOut()
    {
        const string fast = "float4 Draw(float2 uv) { return float4(0, 0.5, 0, 1); }";
        const string slow = "float4 Draw(float2 uv) { float a = uv.x; for (int i = 0; i < 15000; i++) { [unroll] for (int j = 0; j < 40; j++) a = frac(sin(a * 91.7 + i) * 437.5 + cos(a + uv.y)); } return float4(a, a, a, 1); }";
        Assert.IsNull(await ShaderSpeed.NoteAsync([new(fast)]));
        Assert.StartsWith("Much too slow", await ShaderSpeed.NoteAsync([new(slow)]));
        Assert.AreEqual(ShaderPace.Runs, ShaderSpeed.Of(fast, ShaderValues.None, 3840, 2160));
        Assert.AreEqual(ShaderPace.Stops, ShaderSpeed.Of(slow, ShaderValues.None, 1920, 1080));

        using var device = new CanvasDevice();
        var left = new List<string>();
        var picture = new EffectStep(All, [new BoxItem(All, new(Red))], "", ShaderValues.None);
        Assert.IsLessThan(4, Off(Draw(device, Whole(new EffectItem(All, All, [picture, new(All, null, slow, ShaderValues.None)])), 1920, 1080, left.Add)(900, 500), Red));
        Assert.Contains(slow, left);
        left.Clear();
        Assert.IsLessThan(4, Off(Draw(device, Whole(new EffectItem(All, All, [picture, new(All, null, fast, ShaderValues.None)])), 1920, 1080, left.Add)(900, 500), Color.FromArgb(255, 0, 128, 0)));
        Assert.IsEmpty(left);
    }

    /// <summary>
    /// The mark of a code counts the size that the plan really gives it: 1080 lines for code that only makes light, and all lines of the
    /// output for code that works on a picture with media, words or a shape. So the marks and the plan must agree for each kind of layer.
    /// </summary>
    [TestMethod]
    public void TheMarkCountsTheRealSizeOfABackground()
    {
        const string light = "float4 Draw(float2 uv) { return float4(0, 0.5, 0, 1); }", code = "float4 Draw(float2 uv) { return Picture(uv) * 0.5; }";
        CanvasObject Code() => ShaderCatalog.CodeLayer("Code", code);
        CanvasObject Of(CanvasKind kind) => new() { Kind = kind, Name = "Other", Text = "Words", W = 400, H = 200, FontSize = 40, Fill = Red };
        var glass = Of(CanvasKind.Shape);
        glass.Material = ShaderCatalog.Effects(ShaderUse.Shape).First().Name;
        var turned = Code();
        turned.Rotation = 10;
        (string Name, CanvasObject[] Layers, bool Background, bool Slide)[] cases =
        [
            ("code", [Code()], false, false),
            ("code and a filter", [Code(), ShaderCatalog.FilterLayer("Invert")], false, false),
            ("media", [Code(), Of(CanvasKind.Media)], true, true),
            ("words", [Code(), Of(CanvasKind.Text)], true, true),
            ("a shape", [Code(), Of(CanvasKind.Shape)], true, true),
            ("glass", [Code(), glass], true, true),
            ("words and a filter", [Code(), Of(CanvasKind.Text), ShaderCatalog.FilterLayer("Invert")], true, true),
            ("turned code and words", [turned, Of(CanvasKind.Text)], false, false),
        ];
        // Whether the plan draws the code itself, and not something around it, with all lines.
        static bool IsFull(FramePlan plan, string code) => plan.Layers.SelectMany(l => l.Items).OfType<EffectItem>().Any(e => e.IsFull && e.Steps.Any(s => s.Code == code && s.IsFull));
        var plans = new PlanBuilder(_ => new(1.33, 1.08), _ => 0);
        foreach (var (name, layers, background, slide) in cases)
        {
            var shader = new Shader { Name = "Test", Use = ShaderUse.Background };
            var theme = new ThemeSlide { Name = "Test" };
            foreach (var o in layers) { shader.Layers.Add(o); theme.Objects.Add(o); }
            Assert.AreEqual(background, IsFull(plans.Card(shader)!, code), $"plan of a background with {name}");
            Assert.AreEqual(background, ShaderCatalog.CodesOf(shader).Contains(new(code, true)), $"mark of a background with {name}");
            Assert.AreEqual(slide, IsFull(plans.OnScreen(theme), code), $"plan of a slide with {name}");
            Assert.AreEqual(slide, ShaderCatalog.CodesOf(theme.Objects).Contains(new(code, true)), $"mark of a slide with {name}");
            // Code that only makes light has 1080 lines with each of them.
            foreach (var o in layers.Where(o => o.Code == code)) o.Code = light;
            Assert.IsFalse(IsFull(plans.Card(shader)!, light), $"plan of light with {name}");
            Assert.IsFalse(ShaderCatalog.CodesOf(shader).Contains(new(light, true)), $"mark of light with {name}");
        }
    }

    /// <summary>The marks count the size of the screens that are set up, before one of them shows a picture, and follow when they change.</summary>
    [TestMethod]
    public void TheMarksKnowTheSizeOfTheScreens()
    {
        static (int, int) Size(OutputKind kind, int w, int h)
        {
            var screen = new Screen { Key = "test", Name = "Test", Outputs = [new ScreenOutput(Guid.NewGuid(), kind, "one", Shape: 16 / 9.0)] };
            var output = screen.Outputs[0];
            return PlanPainter.SizeOf(OutputWindows.PlanOf(screen, output, PlanBuilder.Blank(screen, OutputWindows.ShapeOf(screen, output, (double)w / h))), w, h);
        }
        Assert.AreEqual((3840, 2160), Size(OutputKind.Display, 3840, 2160));
        Assert.AreEqual((960, 540), Size(OutputKind.Window, 960, 540));
        try
        {
            ShaderSpeed.Outputs([(960, 540), (3840, 2160)]);
            Assert.AreEqual(2.0736, ShaderSpeed.Usual(new("light")), 1e-6);
            Assert.AreEqual(8.2944, ShaderSpeed.Usual(new("filter", true)), 1e-6);
            Assert.AreEqual(8.2944 / 3, ShaderSpeed.Usual(new("Shape(uv)", true)), 1e-6);
        }
        finally { ShaderSpeed.Outputs([]); }
        // A small window does not hide that the code is slow on a normal screen.
        Assert.AreEqual(2.0736, ShaderSpeed.Usual(new("filter", true)), 1e-6);
    }

    /// <summary>A transition can mix both pictures before the blur. The blur is then new in each frame, and at both ends it is the picture itself.</summary>
    [TestMethod]
    public async Task ATransitionBlursTheMixOfBothPictures()
    {
        using var device = new CanvasDevice();
        const string code = "float4 Soften(float2 uv) { return lerp(From(uv), To(uv), Progress); } float4 Draw(float2 uv) { return Soft(uv, 40); }";
        Assert.IsNull(ShaderCode.Problem(code));
        // The painter leaves out code of a user until its time is there.
        await ShaderSpeed.NoteAsync([new(code)]);
        foreach (var (at, wanted) in new[] { (0.0, Red), (1.0, Blue), (0.5, Color.FromArgb(255, 100, 0, 100)) })
        {
            var mix = new MixItem(All, [new BoxItem(All, new(Red))], [new BoxItem(All, new(Blue))], new(code, ShaderValues.None, 1), at);
            var pixel = Draw(device, mix)(90, 50);
            Assert.IsLessThan(5, Off(pixel, wanted), $"at {at}: {pixel}");
        }
    }

    /// <summary>A new background of a theme hides no words, and shows over the background that was there.</summary>
    [TestMethod]
    public void ANewBackgroundOfAThemeGoesBelowTheWords()
    {
        var slide = new ThemeSlide { Name = "Full" };
        Assert.AreEqual(0, slide.BackgroundPlace);
        slide.Objects.Add(new CanvasObject { Kind = CanvasKind.Shape, Name = "Bar" });
        slide.Objects.Add(new CanvasObject { Kind = CanvasKind.Text, Name = "Text" });
        Assert.AreEqual(0, slide.BackgroundPlace);
        slide.Objects.Insert(slide.BackgroundPlace, ShaderCatalog.CodeLayer("Sky", ShaderCatalog.StarterCode(ShaderUse.Background)));
        Assert.AreEqual(1, slide.BackgroundPlace);
    }

    /// <summary>A loop that never ends would stop the graphics card already in the smallest picture. The line of an error stays the same.</summary>
    [TestMethod]
    public void ALoopHasAnEnd()
    {
        Assert.Contains("_steps++", ShaderCode.Bounded("float4 Draw(float2 uv) { float a = 0; while (a < 1) a -= uv.x; return a; }"));
        Assert.Contains("_steps++", ShaderCode.Bounded("input float N = 5 (1 to 9);\nfloat4 Draw(float2 uv) { float a = 0; for (int i = 0; i < N; i++) a += i; return a; }"));
        Assert.IsNull(ShaderCode.Problem("float4 Draw(float2 uv) { float a = 0; while (a < 1) a -= 0.001; return a; }"));
        Assert.StartsWith("Line 2:", ShaderCode.Problem("float4 Draw(float2 uv) { float a = 0; for (int i = 0; i < 900; i++) a += i;\n return b; }"));
    }

    /// <summary>A prop without filters is drawn and stored as before.</summary>
    [TestMethod]
    public void AFilterChangesAProp()
    {
        using var device = new CanvasDevice();
        ShaderCode.Compile(ShaderCatalog.FindEffect(ShaderUse.Filter, "Invert")!.Code).Wait();
        var prop = PropCatalog.Box("Box", "", Red, 480, 270, 960, 540, Microsoft.UI.Xaml.HorizontalAlignment.Center, Microsoft.UI.Xaml.VerticalAlignment.Center);
        Color Middle() => Draw(device, new PlanBuilder(_ => new(1.33, 1.08), _ => 0).Card(prop)!)(96, 54);
        Assert.IsLessThan(4, Off(Middle(), Red));
        Assert.DoesNotContain("Filters", ContentJson.Write(prop));
        prop.Objects[0].Filters = [new("Invert")];
        Assert.IsLessThan(4, Off(Middle(), Color.FromArgb(255, 55, 255, 255)), $"{Middle()}");
        Assert.HasCount(1, ContentJson.Read<PropItem>(ContentJson.Write(prop)).Objects[0].Filters);
    }

    /// <summary>The layers of a theme are below and above the words as in the theme, and the slide's own objects stay. Another theme takes the place of the first one.</summary>
    [TestMethod]
    public void AThemeBringsItsLayers()
    {
        Theme Make(string name, params CanvasObject[] objects) { var t = new Theme { Name = name }; var s = new ThemeSlide { Name = "Full" }; foreach (var o in objects) s.Objects.Add(o); t.Slides.Add(s); return t; }
        CanvasObject Words() => new() { Kind = CanvasKind.Text, Name = "Text", X = 100, Y = 100, W = 500, H = 300, FontSize = 40 };
        var one = Make("One", ShaderCatalog.CodeLayer("Sky", ShaderCatalog.StarterCode(ShaderUse.Background)), Words(), ShaderCatalog.FilterLayer("Invert"));
        var two = Make("Two", Words());
        var item = LiveState.Make("Song", ItemKind.Presentation, "", "", [("Slide", "Amazing grace")]);
        var slide = item.Slides[0];
        slide.Objects.Add(new CanvasObject { Kind = CanvasKind.Shape, Name = "Own" });
        string Names() => string.Join(", ", slide.Objects.Select(o => o.IsSlideText ? "words" : o.Name));
        string before = Names();

        var (apply, back) = ThemeCatalog.Steps(one, one.Slides[0], item.Slides);
        apply();
        Assert.AreEqual("Sky, words, Invert, Own", Names());
        Assert.AreEqual("One/Full", item.Theme);
        var layers = slide.Objects.ToList();
        back();
        Assert.AreEqual(before, Names());
        apply();
        CollectionAssert.AreEqual(layers, slide.Objects, "a later undo step knows these objects");
        ThemeCatalog.Apply(two, two.Slides[0], item.Slides);
        Assert.AreEqual("words, Own", Names());
    }

    [TestMethod]
    public void ANumberCanChangeByItself()
    {
        foreach (var text in new[] { "0.2 to 1 with time 4", "0 to 1 with loop 10", "0.3 to 0.8 with sound", "0 to 1 with timer Service countdown", "1 to -2 with live 1.5" })
            Assert.AreEqual(text, Follow.Of(text)?.ToString());
        foreach (var text in new[] { "0.5", "", "0 to 1", "0 to 1 with", "0 to 1 with wind", "0 to 1 with time", "0 to 1 with time 0", "0 to 1 with sound 3", "0 to 1 with timer", "0 to 1 with 3", "a to 1 with time 4" })
            Assert.IsNull(Follow.Of(text), text);

        var time = Follow.Of("2 to 4 with time 10")!;
        Assert.AreEqual(2, time.At(0), 1e-9);
        Assert.AreEqual(4, time.At(5), 1e-9);
        Assert.AreEqual(2, time.At(20), 1e-9);
        Assert.AreEqual(3, Follow.Of("2 to 4 with loop 10")!.At(25), 1e-9);
        var live = Follow.Of("0 to 1 with live 2")!;
        Assert.AreEqual(1, live.At(0), "a picture that is not live shows the end");
        var values = ShaderValues.None.With("Amount", live.ToString()).With("Speed", "0.5");
        Assert.AreSame(values, values.From(null));
        var began = Follow.Of(values.From(100)["Amount"])!;
        Assert.AreEqual((0.0, 0.5, 1.0), (began.At(99), began.At(101), began.At(200)));
        Assert.AreEqual(("1", "0.5"), (values.Highest["Amount"], values.Highest["Speed"]));

        ShaderInput[] inputs = [ShaderCode.InputsOf("input float Amount = 1 (0 to 2);\nfloat4 Draw(float2 uv) { return Amount; }").Single()];
        Assert.IsNull(ShaderCode.Problem(inputs, ShaderValues.None.With("Amount", "0 to 2 with sound")));
        Assert.IsNotNull(ShaderCode.Problem(inputs, ShaderValues.None.With("Amount", "0 to 3 with sound")), "over the end of the input");
        Assert.IsNotNull(ShaderCode.Problem(inputs, ShaderValues.None.With("Amount", "0 to 1 with wind 3")));
        Assert.IsNotNull(ShaderCode.Problem(inputs, ShaderValues.None.With("Amount", "0 to 1 with live 2 at 7")), "the time of a plan is not for content");
    }

    /// <summary>One plan draws a number that moves: the painter reads it for each frame.</summary>
    [TestMethod]
    public async Task AnOutputDrawsANumberThatMoves()
    {
        using var device = new CanvasDevice();
        const string code = "input float Amount = 0 (0 to 1);\nfloat4 Draw(float2 uv) { return float4(Amount, 0, 0, 1); }";
        Assert.IsNull(await ShaderSpeed.NoteAsync([new(code)]));
        // The picture is at second 10.
        byte At(string amount) => Draw(device, new EffectItem(All, All, [new(All, null, code, ShaderValues.None.With("Amount", amount))]))(96, 54).R;
        Assert.IsGreaterThan(250, At("1"), "fixed");
        Assert.IsGreaterThan(250, At("0 to 1 with time 20"));
        Assert.IsLessThan(5, At("0 to 1 with time 10"));
        Assert.AreEqual(64, At("0 to 1 with loop 8"), 3.0);
        Assert.IsLessThan(5, At("0 to 1 with timer Nobody knows it"));
        Assert.IsLessThan(5, At("0 to 1 with live 5 at 10"));
        Assert.AreEqual(128, At("0 to 1 with live 5 at 7.5"), 3.0);
    }

    static int Off(Color a, Color b) => Math.Max(Math.Max(Math.Abs(a.R - b.R), Math.Abs(a.G - b.G)), Math.Abs(a.B - b.B));

    static FramePlan Whole(PlanItem item) => new(1920, 1080, 1920, 1080, PictureFit.Fill, Colors.Black, [new("a", 1, 0, [item])], 0);
    static Func<int, int, Color> Draw(CanvasDevice device, PlanItem item) => Draw(device, Whole(item));

    static Func<int, int, Color> Draw(CanvasDevice device, FramePlan plan, int w = 192, int h = 108, Action<string>? leaves = null)
    {
        using var painter = new PlanPainter(device, leaves: leaves);
        using var target = new CanvasRenderTarget(device, w, h, 96);
        painter.Set(new(plan, new(PictureSlice.Normal), false, 1, null, null), w, h);
        using (var ds = target.CreateDrawingSession()) painter.Paint(ds, 10);
        var pixels = target.GetPixelColors();
        return (x, y) => pixels[y * w + x];
    }
}
