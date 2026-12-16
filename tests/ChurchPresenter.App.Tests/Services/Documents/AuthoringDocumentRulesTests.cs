using System.Text.Json;

using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.App.Tests.Services.Documents;

/// <summary>Cross-service authoring document rules: adorner state (I75), Quick Edit (I73), theme apply (AUTH-032).</summary>
[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class AuthoringDocumentRulesTests
{
    [TestMethod]
    public void I75_serialized_presentation_holds_no_editor_chrome_or_viewport_keys()
    {
        TextLayer text = PresentationModelUtilities.CreateTextLayer("Hello");
        ShapeLayer shape = PresentationModelUtilities.CreateShapeLayer();
        shape.Locked = true;
        shape.EditorHidden = true;
        var project = new PresentationProject { Slides = [new PresentationSlide { Id = "s", Layers = [text, shape] }] };
        PresentationModelUtilities.ReconcileArrangement(project);

        string json = JsonSerializer.Serialize(project, PresentationJsonSerialization.CreateOptions());

        string[] forbidden = ["\"selected", "\"selection", "\"handle", "\"marquee", "\"hover", "\"zoom", "\"pan", "\"viewOffset", "\"isSelected", "\"adorner", "\"showGrid", "\"showRulers"];
        Assert.IsEmpty(forbidden.Where(token => json.Contains(token, StringComparison.OrdinalIgnoreCase)));
        Assert.Contains("\"editorHidden\"", json, "editorHidden is document state, not chrome (AUTH-016)");
    }

    [TestMethod]
    public void I73_quick_edit_service_has_no_live_dependency_AUTH_038()
    {
        Type[] forbidden = [typeof(ICueDispatcher)];
        Assert.IsEmpty(typeof(QuickEditTextLayerService).GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType).Intersect(forbidden));
    }

    [TestMethod]
    public void Theme_apply_keeps_notes_actions_and_media_cues_AUTH_032()
    {
        var theme = new ThemeTemplate
        {
            Id = "theme-1",
            Name = "Theme",
            AspectRatio = "16:9",
            BaseSize = new SlideSizeDto { Width = 1920, Height = 1080 },
            Slides = { new ThemeTemplateSlide { Id = "theme-slide", Name = "Body", LayoutType = "body", Roles = { "body" } } },
        };
        var slide = new PresentationSlide { Id = "slide-1", Notes = "Pastor note" };
        slide.Actions.Add(new SlideActionDefinition { Id = "action-1", Type = "clearLayer" });
        slide.MediaCues.Add(new SlideMediaCue { Id = "cue-1", MediaId = "media-1" });
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest { AspectRatio = "16:9", SlideSize = new SlideSizeDto { Width = 1920, Height = 1080 } },
            Slides = [slide],
        };

        new ThemeApplicationService().ApplyLinkedTheme(project, slide, theme, theme.Slides[0]);

        PresentationSlide after = project.Slides.Single();
        Assert.AreEqual("slide-1", after.Id);
        Assert.AreEqual("Pastor note", after.Notes);
        Assert.AreSequenceEqual(new string[] { "action-1" }, after.Actions.Select(action => action.Id));
        Assert.AreSequenceEqual(new string[] { "cue-1" }, after.MediaCues.Select(cue => cue.Id));
    }
}
