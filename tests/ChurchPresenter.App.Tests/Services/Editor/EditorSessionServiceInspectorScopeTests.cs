using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor")]
public sealed class EditorSessionServiceInspectorScopeTests
{
    [Fact]
    public void InspectorScope_is_Slide_when_no_layers_are_selected_REQ_EDT_003()
    {
        EditorSessionService session = CreateSession();

        session.InspectorScope.Should().Be(EditorInspectorScope.Slide);
    }

    [Fact]
    public void InspectorScope_is_SlideObject_when_layers_are_selected_REQ_EDT_003()
    {
        EditorSessionService session = CreateSession();

        session.SetSelectedLayerIds(["layer-1"]);

        session.InspectorScope.Should().Be(EditorInspectorScope.SlideObject);
        session.SelectedLayerIds.Should().Equal("layer-1");
    }

    [Fact]
    public void InspectorScope_returns_to_Slide_when_layer_selection_clears_REQ_EDT_003()
    {
        EditorSessionService session = CreateSession();
        session.SetSelectedLayerIds(["layer-1"]);

        session.ClearLayerSelection();

        session.InspectorScope.Should().Be(EditorInspectorScope.Slide);
        session.SelectedLayerIds.Should().BeEmpty();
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
