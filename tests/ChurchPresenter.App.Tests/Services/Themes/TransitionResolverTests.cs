using ChurchPresenter.App.Tests.Reference;

using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Services.Themes;

/// <summary>
/// Verifies transition precedence, normalization, and round-trip persistence.
/// </summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class TransitionResolverTests
{
    // ── Normalize ────────────────────────────────────────────────────────────

    [TestMethod]
    public void Normalize_returns_null_for_null_input()
    {
        Assert.IsNull(TransitionResolver.Normalize(null));
    }

    [TestMethod]
    public void Normalize_returns_null_for_empty_type()
    {
        var t = new SlideTransition { Type = "   ", Duration = 300 };
        Assert.IsNull(TransitionResolver.Normalize(t));
    }

    [TestMethod]
    public void Normalize_passes_cut_through_regardless_of_duration()
    {
        var t = new SlideTransition { Type = "cut", Duration = 0 };
        Assert.AreSame(t, TransitionResolver.Normalize(t));
    }

    [TestMethod]
    public void Normalize_returns_null_for_non_cut_with_zero_duration()
    {
        var t = new SlideTransition { Type = "fade", Duration = 0 };
        Assert.IsNull(TransitionResolver.Normalize(t));
    }

    [TestMethod]
    public void Normalize_returns_transition_for_non_cut_with_positive_duration()
    {
        var t = new SlideTransition { Type = "fade", Duration = 400 };
        Assert.AreSame(t, TransitionResolver.Normalize(t));
    }

    // ── Resolve – null propagation ───────────────────────────────────────────

    [TestMethod]
    public void Resolve_returns_null_when_slide_and_arrangement_are_null()
    {
        Assert.IsNull(TransitionResolver.Resolve(null, null));
    }

    [TestMethod]
    public void Resolve_returns_null_when_arrangement_has_no_default()
    {
        var arrangement = new PresentationArrangement();
        Assert.IsNull(TransitionResolver.Resolve(null, arrangement));
    }

    // ── Resolve – presentation default ──────────────────────────────────────

    [TestMethod]
    public void Resolve_uses_presentation_default_when_slide_has_no_override()
    {
        var defaultTransition = new SlideTransition { Type = "fade", Duration = 500 };
        var arrangement = new PresentationArrangement { DefaultTransition = defaultTransition };

        var result = TransitionResolver.Resolve(null, arrangement);

        Assert.IsNotNull(result);
        Assert.AreEqual("fade", result!.Type);
    }

    [TestMethod]
    public void Resolve_uses_presentation_default_when_slide_animations_is_null()
    {
        var defaultTransition = new SlideTransition { Type = "wipe", Duration = 600 };
        var arrangement = new PresentationArrangement { DefaultTransition = defaultTransition };
        var slide = new PresentationSlide { Id = "s1", Animations = null };

        var result = TransitionResolver.Resolve(slide, arrangement);

        Assert.IsNotNull(result);
        Assert.AreEqual("wipe", result!.Type);
    }

    [TestMethod]
    public void Resolve_uses_presentation_default_when_slide_has_null_transition()
    {
        var defaultTransition = new SlideTransition { Type = "slide", Duration = 300 };
        var arrangement = new PresentationArrangement { DefaultTransition = defaultTransition };
        var slide = new PresentationSlide
        {
            Id = "s1",
            Animations = new SlideAnimations { Transition = null },
        };

        var result = TransitionResolver.Resolve(slide, arrangement);

        Assert.IsNotNull(result);
        Assert.AreEqual("slide", result!.Type);
    }

    // ── Resolve – slide override takes precedence ─────────────────────────────

    [TestMethod]
    public void Resolve_prefers_slide_override_over_presentation_default()
    {
        var presentationDefault = new SlideTransition { Type = "fade", Duration = 400 };
        var slideOverride = new SlideTransition { Type = "zoom-in", Duration = 600 };
        var arrangement = new PresentationArrangement { DefaultTransition = presentationDefault };
        var slide = new PresentationSlide
        {
            Id = "s1",
            Animations = new SlideAnimations { Transition = slideOverride },
        };

        var result = TransitionResolver.Resolve(slide, arrangement);

        Assert.IsNotNull(result);
        Assert.AreEqual("zoom-in", result!.Type);
    }

    [TestMethod]
    public void Resolve_slide_override_wins_even_when_presentation_default_exists()
    {
        var presentationDefault = new SlideTransition { Type = "wipe", Duration = 500 };
        var slideOverride = new SlideTransition { Type = "cut", Duration = 0 };
        var arrangement = new PresentationArrangement { DefaultTransition = presentationDefault };
        var slide = new PresentationSlide
        {
            Id = "s1",
            Animations = new SlideAnimations { Transition = slideOverride },
        };

        var result = TransitionResolver.Resolve(slide, arrangement);

        Assert.IsNotNull(result);
        Assert.AreEqual("cut", result!.Type);
    }

    // ── Resolve – cut behaviour ───────────────────────────────────────────────

    [TestMethod]
    public void Resolve_returns_cut_when_presentation_default_is_cut()
    {
        var cutTransition = new SlideTransition { Type = "cut", Duration = 0 };
        var arrangement = new PresentationArrangement { DefaultTransition = cutTransition };

        var result = TransitionResolver.Resolve(null, arrangement);

        Assert.IsNotNull(result);
        Assert.AreEqual("cut", result!.Type);
    }

    // ── Resolve – easing and parameters pass through ─────────────────────────

    [TestMethod]
    public void Resolve_preserves_easing_from_slide_override()
    {
        var slideOverride = new SlideTransition { Type = "fade", Duration = 400, Easing = "ease-out" };
        var slide = new PresentationSlide
        {
            Id = "s1",
            Animations = new SlideAnimations { Transition = slideOverride },
        };

        var result = TransitionResolver.Resolve(slide, null);

        Assert.IsNotNull(result);
        Assert.AreEqual("ease-out", result!.Easing);
    }

    [TestMethod]
    public void Resolve_preserves_direction_parameter_from_presentation_default()
    {
        var defaultTransition = new SlideTransition
        {
            Type = "wipe",
            Duration = 400,
            Parameters = new Dictionary<string, string> { ["direction"] = "fromRight" },
        };
        var arrangement = new PresentationArrangement { DefaultTransition = defaultTransition };

        var result = TransitionResolver.Resolve(null, arrangement);

        Assert.IsNotNull(result);
        Assert.AreEqual("fromRight", result!.GetParameter("direction"));
    }

    [TestMethod]
    public void Resolve_uses_global_fallback_when_slide_and_arrangement_have_no_transition()
    {
        var global = new SlideTransition { Type = "fade", Duration = 222 };
        var arrangement = new PresentationArrangement();
        var slide = new PresentationSlide { Id = "s1", Animations = new SlideAnimations { Transition = null } };

        var result = TransitionResolver.Resolve(slide, arrangement, global);

        Assert.IsNotNull(result);
        Assert.AreEqual(222, result!.Duration);
    }

    [TestMethod]
    public void Resolve_global_fallback_does_not_override_slide_or_arrangement()
    {
        var global = new SlideTransition { Type = "zoom-in", Duration = 900 };
        var arrangement = new PresentationArrangement
        {
            DefaultTransition = new SlideTransition { Type = "fade", Duration = 100 },
        };
        var slide = new PresentationSlide
        {
            Id = "s1",
            Animations = new SlideAnimations { Transition = new SlideTransition { Type = "cut", Duration = 0 } },
        };

        Assert.AreEqual("cut", TransitionResolver.Resolve(slide, arrangement, global)!.Type);
        Assert.AreEqual("fade", TransitionResolver.Resolve(
            new PresentationSlide { Id = "s2", Animations = new SlideAnimations { Transition = null } },
            arrangement,
            global)!.Type);
    }

    [TestMethod]
    public void ToLayerTransition_preserves_transition_metadata_for_host_diffing()
    {
        var transition = new SlideTransition
        {
            Type = "Wipe",
            Duration = 450,
            Easing = "ease-out",
            Parameters = new Dictionary<string, string> { ["direction"] = "fromRight" },
        };

        var result = TransitionResolver.ToLayerTransition(transition);

        Assert.AreEqual("wipe", result.Type);
        Assert.AreEqual(TimeSpan.FromMilliseconds(450), result.Duration);
        Assert.AreEqual("ease-out", result.Easing);
        Assert.IsTrue(result.Parameters.TryGetValue("direction", out var direction));
        Assert.AreEqual("fromRight", direction);
        Assert.AreEqual(LayerTransitionPhase.Pending, result.Phase);
    }

    // ── Typed transition descriptor ───────────────────────────────────────────

    [TestMethod]
    public void ToLayerTransition_populates_typed_kind_and_direction()
    {
        var transition = new SlideTransition
        {
            Type = "Slide",
            Duration = 400,
            Parameters = new Dictionary<string, string> { ["direction"] = "fromBottom" },
        };

        var result = TransitionResolver.ToLayerTransition(transition);

        Assert.AreEqual(TransitionKind.Slide, result.Kind);
        Assert.AreEqual(TransitionDirection.FromBottom, result.Direction);
    }

    [TestMethod]
    public void ToLayerTransition_maps_zoom_keys_to_distinct_kinds()
    {
        Assert.AreEqual(TransitionKind.ZoomIn, TransitionResolver.ToLayerTransition(new SlideTransition { Type = "zoom-in", Duration = 300 })
            .Kind);
        Assert.AreEqual(TransitionKind.ZoomOut, TransitionResolver.ToLayerTransition(new SlideTransition { Type = "zoom-out", Duration = 300 })
            .Kind);
    }

    [TestMethod]
    public void None_transition_has_no_typed_kind_or_direction()
    {
        Assert.AreEqual(TransitionKind.None, LayerTransitionState.None.Kind);
        Assert.AreEqual(TransitionDirection.None, LayerTransitionState.None.Direction);
    }

    [TestMethod]
    [DataRow("cut", TransitionKind.Cut)]
    [DataRow("fade", TransitionKind.Fade)]
    [DataRow("wipe", TransitionKind.Wipe)]
    [DataRow("slide", TransitionKind.Slide)]
    [DataRow("push", TransitionKind.Slide)]
    [DataRow("zoom-in", TransitionKind.ZoomIn)]
    [DataRow("zoom-out", TransitionKind.ZoomOut)]
    [DataRow("", TransitionKind.None)]
    [DataRow("unknown", TransitionKind.Fade)]
    public void TransitionContract_parses_kind(string type, TransitionKind expected)
    {
        Assert.AreEqual(expected, TransitionContract.ParseKind(type));
    }

    [TestMethod]
    [DataRow("fromLeft", TransitionDirection.FromLeft)]
    [DataRow("fromRight", TransitionDirection.FromRight)]
    [DataRow("fromTop", TransitionDirection.FromTop)]
    [DataRow("fromBottom", TransitionDirection.FromBottom)]
    [DataRow("", TransitionDirection.None)]
    public void TransitionContract_parses_direction(string direction, TransitionDirection expected)
    {
        Assert.AreEqual(expected, TransitionContract.ParseDirection(direction));
    }
}