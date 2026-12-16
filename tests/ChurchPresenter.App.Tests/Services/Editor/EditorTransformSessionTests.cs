using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

/// <summary>Transform session commit-or-restore (REQ-SEL-063, AC-EDT-004, I84).</summary>
[TestCategory("spec-architecture-editor-selection")]
[TestClass]
public sealed class EditorTransformSessionTests
{
    private static Dictionary<string, EditorLayerTransform> Start() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["a"] = new EditorLayerTransform(10, 20, 100, 50, 0),
        ["b"] = new EditorLayerTransform(300, 20, 100, 50, 30),
    };

    [TestMethod]
    [Ignore("Gap C414: EditorTransformSession is a stub")]
    public void TransformSession_Escape_RestoresSnapshot_REQ_SEL_063()
    {
        var session = new EditorTransformSession();
        session.Begin(Start(), EditorTransformHandle.Move);
        var live = new Dictionary<string, EditorLayerTransform>(Start())
        {
            ["a"] = new EditorLayerTransform(99, 99, 100, 50, 0),
            ["other"] = new EditorLayerTransform(1, 1, 10, 10, 0),
        };

        session.CancelRestore(live);

        Assert.AreEqual(Start()["a"], live["a"]);
        Assert.AreEqual(new EditorLayerTransform(1, 1, 10, 10, 0), live["other"]);
        Assert.IsFalse(session.IsActive);
    }

    [TestMethod]
    [Ignore("Gap C414: EditorTransformSession is a stub")]
    public void TransformSession_Commit_RoundsToWholePixels_and_ends_REQ_SEL_046()
    {
        var session = new EditorTransformSession();
        session.Begin(Start(), EditorTransformHandle.Right);

        var result = session.Commit(new Dictionary<string, EditorLayerTransform>
        {
            ["a"] = new EditorLayerTransform(10.4, 20.5, 120.49, 50, 0),
            ["b"] = Start()["b"],
        });

        Assert.AreEqual(new EditorLayerTransform(10, 21, 120, 50, 0), result["a"]);
        Assert.AreSequenceEqual(new[] { "a", "b" }, result.Keys, SequenceOrder.InAnyOrder);
        Assert.IsFalse(session.IsActive);
    }

    [TestMethod]
    [Ignore("Gap C414: EditorTransformSession is a stub")]
    public void TransformSession_snapshot_is_a_copy_AC_EDT_004()
    {
        var start = Start();
        var session = new EditorTransformSession();
        session.Begin(start, EditorTransformHandle.Move);

        start["a"] = new EditorLayerTransform(0, 0, 1, 1, 0);

        Assert.AreEqual(new EditorLayerTransform(10, 20, 100, 50, 0), session.StartTransforms["a"]);
    }

    [TestMethod]
    public void A_new_session_is_inactive_and_empty()
    {
        var session = new EditorTransformSession();

        Assert.IsFalse(session.IsActive);
        Assert.IsEmpty(session.StartTransforms);
    }
}
