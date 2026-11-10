using System.Text.Json;

using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

public sealed class LayerEffectStackTests
{
    [Fact]
    public void CanAdd_rejects_a_ninth_drop_shadow_AC_OBJ_016()
    {
        List<LayerEffectModel> effects = [];
        for (int i = 0; i < 8; i++)
            effects.Add(LayerEffectStack.CreateDefault(LayerEffectStack.DropShadow));

        LayerEffectStack.CanAdd(effects, LayerEffectStack.DropShadow).Should().BeFalse();
        LayerEffectStack.CanAdd(effects, LayerEffectStack.InnerShadow).Should().BeTrue();
        LayerEffectStack.CanChangeKind(effects, 0, LayerEffectStack.DropShadow).Should().BeTrue();
        LayerEffectStack.CanChangeKind(effects, 0, LayerEffectStack.LayerBlur).Should().BeTrue();
    }

    [Fact]
    public void FromLegacyShadow_converts_angle_and_offset()
    {
        DropShadowEffectModel drop = LayerEffectStack.FromLegacyShadow(new LayerShadowModel
        {
            Id = "legacy",
            Enabled = true,
            Color = "#112233",
            Opacity = 0.4,
            Angle = 0,
            Offset = 10,
            Radius = 6,
        });

        drop.Id.Should().Be("legacy");
        drop.OffsetX.Should().BeApproximately(10, 1e-6);
        drop.OffsetY.Should().BeApproximately(0, 1e-6);
        drop.Blur.Should().Be(6);
        drop.Spread.Should().Be(0);
        drop.Color.Should().Be("#112233");
    }

    [Fact]
    public void ChangeKind_carries_shared_fields()
    {
        var shadow = new DropShadowEffectModel
        {
            Id = "keep",
            Enabled = false,
            OffsetX = 3,
            OffsetY = 8,
            Blur = 5,
            Spread = 1,
            Color = "#ABCDEF",
            Opacity = 0.3,
        };

        var inner = (InnerShadowEffectModel)LayerEffectStack.ChangeKind(shadow, LayerEffectStack.InnerShadow);
        inner.Id.Should().Be("keep");
        inner.Enabled.Should().BeFalse();
        inner.OffsetX.Should().Be(3);
        inner.OffsetY.Should().Be(8);
        inner.Blur.Should().Be(5);
        inner.Spread.Should().Be(1);

        var noise = new NoiseEffectModel { SizeX = 1.5, SizeY = 2.5 };
        var texture = (TextureEffectModel)LayerEffectStack.ChangeKind(noise, LayerEffectStack.Texture);
        texture.SizeX.Should().Be(1.5);
        texture.SizeY.Should().Be(2.5);

        var glass = (GlassEffectModel)LayerEffectStack.ChangeKind(
            new TextureEffectModel { Radius = 18.4 },
            LayerEffectStack.Glass);
        glass.Frost.Should().Be(18.4);
    }

    [Fact]
    public void EnsureObjectEffects_appends_legacy_shadows_when_no_drop_shadow_exists()
    {
        var layer = new ShapeLayer
        {
            Shadows =
            [
                new LayerShadowModel
                {
                    Id = "s1",
                    Enabled = true,
                    Angle = 90,
                    Offset = 4,
                    Radius = 2,
                    Opacity = 0.25,
                    Color = "#000000",
                },
            ],
        };

        List<LayerEffectModel> effects = PresentationModelUtilities.EnsureObjectEffects(layer);

        DropShadowEffectModel drop = effects.Should().ContainSingle().Which.Should().BeOfType<DropShadowEffectModel>().Subject;
        drop.OffsetX.Should().BeApproximately(0, 1e-6);
        drop.OffsetY.Should().BeApproximately(4, 1e-6);
        drop.Blur.Should().Be(2);

        layer.Effects!.Insert(0, new LayerBlurEffectModel { Id = "blur", Enabled = true });
        PresentationModelUtilities.EnsureObjectEffects(layer).Should().HaveCount(2);
    }

    [Fact]
    public void ProjectDropShadows_writes_angle_offset_radius()
    {
        var layer = new ShapeLayer
        {
            Effects =
            [
                new DropShadowEffectModel
                {
                    Id = "drop",
                    Enabled = true,
                    OffsetX = 0,
                    OffsetY = 4,
                    Blur = 4,
                    Opacity = 0.25,
                    Color = "#000000",
                },
                new LayerBlurEffectModel { Id = "blur", Enabled = true },
            ],
        };

        LayerEffectStack.ProjectDropShadows(layer);

        layer.Shadows.Should().ContainSingle();
        layer.Shadows![0].Offset.Should().BeApproximately(4, 1e-6);
        layer.Shadows[0].Angle.Should().BeApproximately(90, 1e-6);
        layer.Shadows[0].Radius.Should().Be(4);
        layer.Shadow.Should().BeSameAs(layer.Shadows[0]);
    }

    [Fact]
    public void Effect_json_round_trips_every_kind()
    {
        JsonSerializerOptions options = PresentationJsonSerialization.CreateOptions();
        LayerEffectModel[] effects =
        [
            new DropShadowEffectModel { Id = "d", Spread = 2, OffsetY = 4 },
            new InnerShadowEffectModel { Id = "i" },
            new LayerBlurEffectModel { Id = "lb", BlurType = "progressive", Radius = 8, StartRadius = 1 },
            new BackgroundBlurEffectModel { Id = "bb" },
            new NoiseEffectModel { Id = "n", NoiseType = "duo", SecondaryOpacity = 0.4 },
            new TextureEffectModel { Id = "t", Radius = 15, ClipToShape = true },
            new GlassEffectModel { Id = "g", Splay = 88, Frost = 18.4, LightAngle = -45 },
        ];

        foreach (LayerEffectModel effect in effects)
        {
            string json = JsonSerializer.Serialize(effect, options);
            LayerEffectModel? clone = JsonSerializer.Deserialize<LayerEffectModel>(json, options);
            clone.Should().BeOfType(effect.GetType());
            clone!.Id.Should().Be(effect.Id);
        }

        string glassJson = JsonSerializer.Serialize(effects[6], options);
        var glass = JsonSerializer.Deserialize<LayerEffectModel>(glassJson, options).Should().BeOfType<GlassEffectModel>().Subject;
        glass.Splay.Should().Be(88);
        glass.Frost.Should().Be(18.4);
        glass.LightAngle.Should().Be(-45);
    }
}
