using System.Text.Json;

using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestClass]
public sealed class LayerEffectStackTests
{
    [TestMethod]
    public void CanAdd_rejects_a_ninth_drop_shadow_AC_OBJ_016()
    {
        List<LayerEffectModel> effects = [];
        for (int i = 0; i < 8; i++)
            effects.Add(LayerEffectStack.CreateDefault(LayerEffectStack.DropShadow));

        Assert.IsFalse(LayerEffectStack.CanAdd(effects, LayerEffectStack.DropShadow));
        Assert.IsTrue(LayerEffectStack.CanAdd(effects, LayerEffectStack.InnerShadow));
        Assert.IsTrue(LayerEffectStack.CanChangeKind(effects, 0, LayerEffectStack.DropShadow));
        Assert.IsTrue(LayerEffectStack.CanChangeKind(effects, 0, LayerEffectStack.LayerBlur));
    }

    [TestMethod]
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

        Assert.AreEqual("legacy", drop.Id);
        Assert.AreEqual(10, drop.OffsetX, 1e-6);
        Assert.AreEqual(0, drop.OffsetY, 1e-6);
        Assert.AreEqual<double>(6, drop.Blur);
        Assert.AreEqual<double>(0, drop.Spread);
        Assert.AreEqual("#112233", drop.Color);
    }

    [TestMethod]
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
        Assert.AreEqual("keep", inner.Id);
        Assert.IsFalse(inner.Enabled);
        Assert.AreEqual<double>(3, inner.OffsetX);
        Assert.AreEqual<double>(8, inner.OffsetY);
        Assert.AreEqual<double>(5, inner.Blur);
        Assert.AreEqual<double>(1, inner.Spread);

        var noise = new NoiseEffectModel { SizeX = 1.5, SizeY = 2.5 };
        var texture = (TextureEffectModel)LayerEffectStack.ChangeKind(noise, LayerEffectStack.Texture);
        Assert.AreEqual(1.5, texture.SizeX);
        Assert.AreEqual(2.5, texture.SizeY);

        var glass = (GlassEffectModel)LayerEffectStack.ChangeKind(
            new TextureEffectModel { Radius = 18.4 },
            LayerEffectStack.Glass);
        Assert.AreEqual(18.4, glass.Frost);
    }

    [TestMethod]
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

        DropShadowEffectModel drop = Assert.IsExactInstanceOfType<DropShadowEffectModel>(Assert.ContainsSingle(effects));
        Assert.AreEqual(0, drop.OffsetX, 1e-6);
        Assert.AreEqual(4, drop.OffsetY, 1e-6);
        Assert.AreEqual<double>(2, drop.Blur);

        layer.Effects!.Insert(0, new LayerBlurEffectModel { Id = "blur", Enabled = true });
        Assert.HasCount(2, PresentationModelUtilities.EnsureObjectEffects(layer));
    }

    [TestMethod]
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

        Assert.ContainsSingle(layer.Shadows!);
        Assert.AreEqual(4, layer.Shadows![0].Offset, 1e-6);
        Assert.AreEqual(90, layer.Shadows[0].Angle, 1e-6);
        Assert.AreEqual<double>(4, layer.Shadows[0].Radius);
        Assert.AreSame(layer.Shadows[0], layer.Shadow);
    }

    [TestMethod]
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
            Assert.IsExactInstanceOfType(clone, effect.GetType());
            Assert.AreEqual(effect.Id, clone!.Id);
        }

        string glassJson = JsonSerializer.Serialize(effects[6], options);
        var glass = Assert.IsExactInstanceOfType<GlassEffectModel>(JsonSerializer.Deserialize<LayerEffectModel>(glassJson, options));
        Assert.AreEqual<double>(88, glass.Splay);
        Assert.AreEqual(18.4, glass.Frost);
        Assert.AreEqual<double>(-45, glass.LightAngle);
    }
}
