using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class EditorSessionServiceInspectorScopeTests
{
    [TestMethod]
    public void InspectorScope_is_Slide_when_no_layers_are_selected_REQ_EDT_003()
    {
        EditorSessionService session = CreateSession();

        Assert.AreEqual(EditorInspectorScope.Slide, session.InspectorScope);
    }

    [TestMethod]
    public void InspectorScope_is_SlideObject_when_layers_are_selected_REQ_EDT_003()
    {
        EditorSessionService session = CreateSession();

        session.SetSelectedLayerIds(["layer-1"]);

        Assert.AreEqual(EditorInspectorScope.SlideObject, session.InspectorScope);
        Assert.AreSequenceEqual(new string[] { "layer-1" }, session.SelectedLayerIds);
    }

    [TestMethod]
    public void InspectorScope_returns_to_Slide_when_layer_selection_clears_REQ_EDT_003()
    {
        EditorSessionService session = CreateSession();
        session.SetSelectedLayerIds(["layer-1"]);

        session.ClearLayerSelection();

        Assert.AreEqual(EditorInspectorScope.Slide, session.InspectorScope);
        Assert.IsEmpty(session.SelectedLayerIds);
    }

    private static EditorSessionService CreateSession()
    {
        var slide = new PresentationSlide
        {
            Id = "slide-1",
            Layers =
            [
                new TextLayer { Id = "layer-1", Name = "Title" },
            ],
        };
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest { PresentationId = "pres-1", Title = "Welcome" },
            Slides = [slide],
        };
        var session = new EditorSessionService();
        session.Load(project, @"C:\tmp\inspector-scope.cpres", slide.Id);
        return session;
    }
}
