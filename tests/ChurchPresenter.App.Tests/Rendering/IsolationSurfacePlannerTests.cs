using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
public sealed class IsolationSurfacePlannerTests
{
    [Fact]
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

        IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(group).Should().BeFalse();
        IsolationSurfacePlanner.NeedsDirect2DOpacityLayer(group).Should().BeFalse();
    }

    [Fact]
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

        IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(group).Should().BeTrue();
        IsolationSurfacePlanner.NeedsDirect2DOpacityLayer(group).Should().BeTrue();
    }

    [Fact]
    public void EnabledObjectShadow_NeedsIsolationSurface()
    {
        var shape = new ShapeSceneNode
        {
            Id = "shadowed",
            Shadow = new SceneShadow { Enabled = true, Radius = 12, Offset = 8 },
        };

        IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(shape).Should().BeTrue();
    }

    [Fact]
    public void EnabledShadowsStack_NeedsIsolationSurface()
    {
        var shape = new ShapeSceneNode
        {
            Id = "shadowed-stack",
            Shadows = [new SceneShadow { Enabled = true, Radius = 8, Offset = 6 }],
        };

        IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(shape).Should().BeTrue();
    }

    [Fact]
    public void ClipOnly_NeedsDirect2DLayer_ButNotOffscreenBitmap()
    {
        var shape = new ShapeSceneNode
        {
            Id = "clipped",
            Transform = new SceneNodeTransform { ClipContent = true, Width = 100, Height = 100, Opacity = 1 },
        };

        IsolationSurfacePlanner.NeedsDirect2DOpacityLayer(shape).Should().BeTrue();
        IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(shape).Should().BeFalse();
    }
}
