using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class EditorLivePropertySessionTests
{
    [TestMethod]
    public void TryConsumeFrame_PaintOnly_PublishesFrameWithoutGeometryDelta_REQ_EDT_026()
    {
        var session = new EditorLivePropertySession();
        session.Begin();
        session.Note(EditorLivePropertyKind.Paint);

        Assert.IsTrue(session.TryConsumeFrame(out EditorLivePropertyKind kinds));
        Assert.AreEqual(EditorLivePropertyKind.Paint, kinds);
        Assert.IsTrue(EditorLivePropertySession.RequiresOverlayReraster(kinds));
        Assert.IsTrue(session.HasMutated);

        Assert.IsFalse(session.TryConsumeFrame(out EditorLivePropertyKind idle));
        Assert.AreEqual(EditorLivePropertyKind.None, idle);
    }

    [TestMethod]
    public void Note_BeforeBegin_IsIgnored()
    {
        var session = new EditorLivePropertySession();
        session.Note(EditorLivePropertyKind.Paint);

        Assert.IsFalse(session.IsActive);
        Assert.IsFalse(session.TryConsumeFrame(out _));
    }

    [TestMethod]
    public void Classify_FillOpacity_IsPaint_StrokeWidth_IsPaint_ShadowBlur_IsEffects()
    {
        Assert.AreEqual(EditorLivePropertyKind.Paint, EditorLivePropertySession.Classify(InspectorLiveProperty.FillOpacity));
        Assert.AreEqual(EditorLivePropertyKind.Paint, EditorLivePropertySession.Classify(InspectorLiveProperty.StrokeWidth));
        Assert.AreEqual(EditorLivePropertyKind.Effects, EditorLivePropertySession.Classify(InspectorLiveProperty.ShadowRadius));
        Assert.AreEqual(EditorLivePropertyKind.Geometry, EditorLivePropertySession.Classify(InspectorLiveProperty.LayerOpacity));
        Assert.AreEqual(EditorLivePropertyKind.Typography, EditorLivePropertySession.Classify(InspectorLiveProperty.Typography));
    }

    [TestMethod]
    public void End_ClearsPendingKinds()
    {
        var session = new EditorLivePropertySession();
        session.Begin();
        session.Note(EditorLivePropertyKind.Paint | EditorLivePropertyKind.Effects);
        session.End();

        Assert.IsFalse(session.IsActive);
        Assert.IsFalse(session.HasMutated);
        Assert.IsFalse(session.TryConsumeFrame(out _));
    }
}
