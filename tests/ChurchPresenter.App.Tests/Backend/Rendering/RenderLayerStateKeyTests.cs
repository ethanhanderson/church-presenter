using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.App.Tests.Backend.Rendering;

/// <summary>The key a host uses to skip a redraw (C743 per-layer mask, I159 take id).</summary>
[TestClass]
public sealed class RenderLayerStateKeyTests
{
    private static RenderLayerDescriptor Slide(string? maskId = null) => new()
    {
        Layer = new LayerId(BuiltInLayerIds.Slide),
        Role = OutputLayerKind.Slide,
        Payload = new RenderPayloadDescriptor { Id = "song", Kind = RenderPayloadKind.Presentation },
        IsVisible = true,
        MaskId = maskId,
    };

    private static RenderLayerDescriptor Video(long take) => new()
    {
        Layer = new LayerId("custom-lobby-media"),
        Role = OutputLayerKind.Media,
        Payload = new RenderPayloadDescriptor
        {
            Id = "lobby",
            Kind = RenderPayloadKind.Video,
            TakeId = take,
            Detail = new MediaRenderPayload { Media = new OutputLayerMedia { MediaId = "lobby.mp4", ResolvedSourcePath = "lobby.mp4" } },
        },
        IsVisible = true,
    };

    [TestMethod]
    public void C743_a_mask_change_on_a_layer_changes_its_key_so_the_host_redraws()
    {
        PixelSize size = PixelSize.FullHd;

        string none = RenderLayerStateKey.Build(Slide(), size);
        string masked = RenderLayerStateKey.Build(Slide("mask:full-frame"), size);
        string other = RenderLayerStateKey.Build(Slide("mask:other"), size);

        Assert.AreNotEqual(none, masked);
        Assert.AreNotEqual(masked, other);
        Assert.AreEqual(masked, RenderLayerStateKey.Build(Slide("mask:full-frame"), size), "the same mask gives the same key");
    }

    [TestMethod]
    public void C743_a_missing_mask_id_and_an_empty_one_give_the_same_key()
    {
        Assert.AreEqual(RenderLayerStateKey.Build(Slide(null), PixelSize.FullHd), RenderLayerStateKey.Build(Slide(null) with { MaskId = string.Empty }, PixelSize.FullHd));
    }

    [TestMethod]
    public void C735_a_retake_of_the_same_media_has_a_new_key_but_the_same_take_has_the_same_key()
    {
        Assert.AreNotEqual(RenderLayerStateKey.Build(Video(1), PixelSize.FullHd), RenderLayerStateKey.Build(Video(2), PixelSize.FullHd));
        Assert.AreEqual(RenderLayerStateKey.Build(Video(2), PixelSize.FullHd), RenderLayerStateKey.Build(Video(2), PixelSize.FullHd));
    }

    [TestMethod]
    public void The_render_size_is_part_of_the_key()
    {
        Assert.AreNotEqual(RenderLayerStateKey.Build(Slide(), PixelSize.FullHd), RenderLayerStateKey.Build(Slide(), new PixelSize(1280, 720)));
    }
}

/// <summary>The content stamp a shared raster is keyed by (I159).</summary>
[TestClass]
public sealed class RenderLayerContentStampTests
{
    private static RenderLayerDescriptor Slide(int buildIndex, string? maskId = null) => new()
    {
        Layer = new LayerId(BuiltInLayerIds.Slide),
        Role = OutputLayerKind.Slide,
        Payload = new RenderPayloadDescriptor
        {
            Id = "song",
            Kind = RenderPayloadKind.Presentation,
            TakeId = 7,
            Detail = new PresentationRenderPayload { Scene = SlideScene.Empty, BuildIndex = buildIndex },
        },
        IsVisible = true,
        MaskId = maskId,
    };

    [TestMethod]
    public void C735_a_build_step_keeps_the_take_id_and_changes_the_stamp()
    {
        Assert.AreNotEqual(RenderLayerStateKey.BuildContentStamp(Slide(0)), RenderLayerStateKey.BuildContentStamp(Slide(1)));
    }

    [TestMethod]
    public void C735_the_stamp_ignores_the_mask_so_screens_with_other_masks_share_one_raster()
    {
        Assert.AreEqual(RenderLayerStateKey.BuildContentStamp(Slide(0)), RenderLayerStateKey.BuildContentStamp(Slide(0, "mask:a")));
    }
}
