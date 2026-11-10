using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor")]
public sealed class EditorLivePropertySessionTests
{
    [Fact]
    public void TryConsumeFrame_PaintOnly_PublishesFrameWithoutGeometryDelta_REQ_EDT_026()
    {
        var session = new EditorLivePropertySession();
        session.Begin();
        session.Note(EditorLivePropertyKind.Paint);

        session.TryConsumeFrame(out EditorLivePropertyKind kinds).Should().BeTrue();
        kinds.Should().Be(EditorLivePropertyKind.Paint);
        EditorLivePropertySession.RequiresOverlayReraster(kinds).Should().BeTrue();
        session.HasMutated.Should().BeTrue();

        session.TryConsumeFrame(out EditorLivePropertyKind idle).Should().BeFalse();
        idle.Should().Be(EditorLivePropertyKind.None);
    }

    [Fact]
    public void Note_BeforeBegin_IsIgnored()
    {
        var session = new EditorLivePropertySession();
        session.Note(EditorLivePropertyKind.Paint);

        session.IsActive.Should().BeFalse();
        session.TryConsumeFrame(out _).Should().BeFalse();
    }

    [Fact]
    public void Classify_FillOpacity_IsPaint_StrokeWidth_IsPaint_ShadowBlur_IsEffects()
    {
        EditorLivePropertySession.Classify(InspectorLiveProperty.FillOpacity)
            .Should().Be(EditorLivePropertyKind.Paint);
        EditorLivePropertySession.Classify(InspectorLiveProperty.StrokeWidth)
            .Should().Be(EditorLivePropertyKind.Paint);
        EditorLivePropertySession.Classify(InspectorLiveProperty.ShadowRadius)
            .Should().Be(EditorLivePropertyKind.Effects);
        EditorLivePropertySession.Classify(InspectorLiveProperty.LayerOpacity)
            .Should().Be(EditorLivePropertyKind.Geometry);
        EditorLivePropertySession.Classify(InspectorLiveProperty.Typography)
            .Should().Be(EditorLivePropertyKind.Typography);
    }

    [Fact]
    public void End_ClearsPendingKinds()
    {
        var session = new EditorLivePropertySession();
        session.Begin();
        session.Note(EditorLivePropertyKind.Paint | EditorLivePropertyKind.Effects);
        session.End();

        session.IsActive.Should().BeFalse();
        session.HasMutated.Should().BeFalse();
        session.TryConsumeFrame(out _).Should().BeFalse();
    }
}
