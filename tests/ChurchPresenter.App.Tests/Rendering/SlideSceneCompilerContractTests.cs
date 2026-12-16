using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

using static ChurchPresenter.App.Tests.Rendering.RenderingFixtures;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Contract tests for <see cref="ISlideSceneCompiler.Compile"/> (rendering spec REQ-RND-005, slide-objects spec REQ-OBJ-*).
/// Covers I39, I42, I43, and the compile-side classification rules.
/// </summary>
[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class SlideSceneCompilerContractTests
{
    private static readonly RenderIntent[] AllIntents = Enum.GetValues<RenderIntent>();

    [TestMethod]
    public void REQ_RND_005_unchanged_inputs_give_the_same_version_for_every_fixture()
    {
        foreach (PresentationSlide slide in new[] { LyricOnly(), ShapeWithGradient(), VideoFill(), TimerBinding(), ThemeAndSlideTextBinding(), GroupWithTwoChildren() })
        {
            Assert.AreEqual(Compile(slide).Scene.Version, Compile(slide).Scene.Version, $"fixture {slide.Id} must compile deterministically");
        }
    }

    [TestMethod]
    public void I39_intent_never_changes_node_coordinates_or_scene_size()
    {
        PresentationSlide slide = TimerBinding();
        SlideScene editor = Compile(slide, RenderIntent.Editor).Scene;

        foreach (RenderIntent intent in AllIntents)
        {
            SlideScene scene = Compile(slide, intent).Scene;
            Assert.AreEqual(editor.RenderSize, scene.RenderSize, $"{intent} compiles at document slide size");
            Assert.AreSequenceEqual(editor.Nodes.Select(static node => (node.Id, node.Transform.X, node.Transform.Y, node.Transform.Width, node.Transform.Height)), scene.Nodes.Select(static node => (node.Id, node.Transform.X, node.Transform.Y, node.Transform.Width, node.Transform.Height)), $"{intent} changes the profile, not scene coordinates");
        }
    }

    [TestMethod]
    public void REQ_OBJ_005_off_artboard_object_is_kept_in_the_editor_and_omitted_from_output()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-off-artboard",
            Layers = [Text("on", "On stage"), Text("off", "Parked note", Box(2500, 100))],
        };

        Assert.AreSequenceEqual(new string[] { "on", "off" }, Compile(slide, RenderIntent.Editor).Scene.Nodes.Select(static node => node.Id));
        Assert.AreSequenceEqual(new string[] { "on", "off" }, Compile(slide, RenderIntent.Thumbnail).Scene.Nodes.Select(static node => node.Id));
        foreach (RenderIntent intent in new[] { RenderIntent.AudienceOutput, RenderIntent.StagePreview, RenderIntent.Export })
            Assert.AreSequenceEqual(new[] { "on" }, Compile(slide, intent).Scene.Nodes.Select(static node => node.Id), $"{intent} omits off-artboard objects");
    }

    [TestMethod]
    public void I43_editor_hidden_never_omits_a_node_for_any_intent()
    {
        TextLayer hidden = Text("hidden", "Hidden in editor");
        hidden.EditorHidden = true;
        PresentationSlide slide = new() { Id = "slide-editor-hidden", Layers = [hidden] };

        foreach (RenderIntent intent in AllIntents)
            Assert.ContainsSingle(node => node.Id == "hidden", Compile(slide, intent).Scene.Nodes, $"{intent} keeps editorHidden objects");
    }

    [TestMethod]
    public void REQ_OBJ_021_media_and_cut_out_glyph_fills_classify_as_live_surface()
    {
        foreach ((string kind, ScenePaintClass expected) in new[]
                 {
                     ("video", ScenePaintClass.LiveSurface),
                     ("cutOut", ScenePaintClass.LiveSurface),
                     ("solid", ScenePaintClass.StaticVector),
                     ("linearGradient", ScenePaintClass.StaticVector),
                 })
        {
            TextLayer text = Text("glyphs", "Live letters");
            text.Style!.GlyphFill = new TextGlyphFillModel { Kind = kind, MediaId = "asset-video" };
            PresentationSlide slide = new() { Id = $"slide-glyph-{kind}", Layers = [text] };

            Assert.AreEqual(expected, Compile(slide).Scene.Nodes.OfType<TextSceneNode>().Single().PaintClass, $"glyph fill kind {kind}");
        }
    }

    [TestMethod]
    public void C217_top_enabled_live_or_image_fill_decides_the_node_class()
    {
        ShapeLayer shape = new()
        {
            Id = "mixed",
            ShapeType = "rectangle",
            Transform = Box(),
            Fills =
            [
                new LayerFillModel { Id = "top-image", Kind = "image", MediaId = "asset-image", Enabled = true },
                new LayerFillModel { Id = "under-video", Kind = "video", MediaId = "asset-video", Enabled = true },
            ],
        };
        PresentationSlide slide = new() { Id = "slide-mixed", Layers = [shape] };

        Assert.AreEqual(ScenePaintClass.CachedRaster, Compile(slide).Scene.Nodes.Single().PaintClass);

        shape.Fills[0].Enabled = false;
        Assert.AreEqual(ScenePaintClass.LiveSurface, Compile(slide).Scene.Nodes.Single().PaintClass, "a disabled top fill does not decide");
    }

    [TestMethod]
    public void REQ_OBJ_032_group_compiles_its_children_in_child_id_order()
    {
        GroupSceneNode group = Assert.ContainsSingle(Compile(GroupWithTwoChildren()).Scene.Nodes.OfType<GroupSceneNode>());

        Assert.AreSequenceEqual(new string[] { "child-left", "child-right" }, group.Children.Select(static child => child.Id));
        Assert.AreSequenceEqual(new int[] { 0, 1 }, group.Children.Select(static child => child.ZOrder));
    }

    [TestMethod]
    [Ignore("Gap C234: a layer in a group's childIds also compiles at top level, so it draws twice")]
    public void REQ_OBJ_032_group_children_compile_once_inside_the_group()
    {
        SlideScene scene = Compile(GroupWithTwoChildren()).Scene;

        Assert.AreEqual(1, SlidePaintRunPlanner.EnumerateNodes(scene).Count(static node => node.Id == "child-left"));
        Assert.AreSequenceEqual(new[] { "group" }, scene.Nodes.Select(static node => node.Id));
    }

    // Do not remove the Skip until C200 is fixed: running this body today overflows the stack and stops the test host.
    [TestMethod]
    [Ignore("Gap C200: objectRef cycle recurses without bound (stack overflow); no visited set, no warning")]
    public void SEC_OBJ_001_object_ref_cycle_compiles_with_a_warning_and_a_solid_fallback()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-object-ref-cycle",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "a",
                    Transform = Box(),
                    Fills = [new LayerFillModel { Id = "a-ref", Kind = "objectRef", ObjectId = "b", Enabled = true }],
                },
                new ShapeLayer
                {
                    Id = "b",
                    Transform = Box(),
                    Fills = [new LayerFillModel { Id = "b-ref", Kind = "objectRef", ObjectId = "a", Enabled = true }],
                },
            ],
        };

        SceneCompileResult result = Compile(slide);

        Assert.HasCount(2, result.Scene.Nodes);
        Assert.IsNotEmpty(result.Scene.Nodes);
        Assert.IsTrue(result.Scene.Nodes.All(node => node.PaintClass == ScenePaintClass.StaticVector));
        Assert.Contains(warning => warning.Contains("a", StringComparison.Ordinal) && warning.Contains("b", StringComparison.Ordinal), result.Diagnostics.Warnings);
    }

    [TestMethod]
    [Ignore("Gap C201: an unknown blend mode paints Normal but adds no compile warning")]
    public void REQ_OBJ_016_unknown_blend_mode_paints_normal_with_a_warning()
    {
        ShapeLayer shape = new() { Id = "odd-blend", ShapeType = "rectangle", Transform = Box(), BlendMode = "colorDodge" };
        SceneCompileResult result = Compile(new PresentationSlide { Id = "slide-blend", Layers = [shape] });

        Assert.AreEqual(BlendModeKind.Normal, result.Scene.Nodes.Single().Blend);
        Assert.ContainsSingle(warning => warning.Contains("colorDodge", StringComparison.Ordinal), result.Diagnostics.Warnings);
    }

    [TestMethod]
    [Ignore("Gap C202: an unknown shape type persists and draws a rectangle but adds no compile warning")]
    public void REQ_OBJ_030_unknown_shape_type_adds_a_warning()
    {
        ShapeLayer shape = new() { Id = "odd-shape", ShapeType = "heptagram", Transform = Box() };
        SceneCompileResult result = Compile(new PresentationSlide { Id = "slide-shape", Layers = [shape] });

        Assert.AreEqual("heptagram", result.Scene.Nodes.OfType<ShapeSceneNode>().Single().ShapeType, "unknown types persist");
        Assert.ContainsSingle(warning => warning.Contains("heptagram", StringComparison.Ordinal), result.Diagnostics.Warnings);
    }

    [TestMethod]
    public void REQ_OBJ_002_only_a_runtime_binding_makes_dynamic_text()
    {
        Assert.DoesNotContain(static node => node is DynamicTextSceneNode, Compile(ThemeAndSlideTextBinding()).Scene.Nodes);
        Assert.AreEqual("timer.main", Assert.ContainsSingle(Compile(TimerBinding()).Scene.Nodes.OfType<DynamicTextSceneNode>()).Binding.ProviderId);
    }
}
