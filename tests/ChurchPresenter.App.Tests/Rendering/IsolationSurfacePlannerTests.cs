using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class IsolationSurfacePlannerTests
{
    [TestMethod]
    public void AC_RND_019_OpaqueNormalBlendGroup_DoesNotNeedIsolationSurface()
    {
        var group = new GroupSceneNode
        {
            Id = "group-opaque",
            Transform = new SceneNodeTransform { Opacity = 1, Width = 800, Height = 400 },
            Blend = BlendModeKind.Normal,
            Children =
            [
                new ShapeSceneNode
                {
                    Id = "rect-a",
                    Transform = new SceneNodeTransform { Opacity = 1, Width = 200, Height = 100 },
                },
                new ShapeSceneNode
                {
                    Id = "rect-b",
                    Transform = new SceneNodeTransform { Opacity = 1, X = 220, Width = 200, Height = 100 },
                },
            ],
        };

        Assert.IsFalse(IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(group));
        Assert.IsFalse(IsolationSurfacePlanner.NeedsDirect2DOpacityLayer(group));
    }

    [TestMethod]
    public void GroupOpacityBelowOne_WithTwoChildren_NeedsIsolationSurface()
    {
        var group = new GroupSceneNode
        {
            Id = "group-fade",
            Transform = new SceneNodeTransform { Opacity = 0.5, Width = 800, Height = 400 },
            Children =
            [
                new ShapeSceneNode { Id = "a" },
                new ShapeSceneNode { Id = "b" },
            ],
        };

        Assert.IsTrue(IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(group));
        Assert.IsTrue(IsolationSurfacePlanner.NeedsDirect2DOpacityLayer(group));
    }

    [TestMethod]
    public void EnabledObjectShadow_NeedsIsolationSurface()
    {
        var shape = new ShapeSceneNode
        {
            Id = "shadowed",
            Shadow = new SceneShadow { Enabled = true, Radius = 12, Offset = 8 },
        };

        Assert.IsTrue(IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(shape));
    }

    [TestMethod]
    public void EnabledShadowsStack_NeedsIsolationSurface()
    {
        var shape = new ShapeSceneNode
        {
            Id = "shadowed-stack",
            Shadows = [new SceneShadow { Enabled = true, Radius = 8, Offset = 6 }],
        };

        Assert.IsTrue(IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(shape));
    }

    [TestMethod]
    public void ClipOnly_NeedsDirect2DLayer_ButNotOffscreenBitmap()
    {
        var shape = new ShapeSceneNode
        {
            Id = "clipped",
            Transform = new SceneNodeTransform { ClipContent = true, Width = 100, Height = 100, Opacity = 1 },
        };

        Assert.IsTrue(IsolationSurfacePlanner.NeedsDirect2DOpacityLayer(shape));
        Assert.IsFalse(IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(shape));
    }
}
