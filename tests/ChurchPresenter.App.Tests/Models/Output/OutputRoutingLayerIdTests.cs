using ChurchPresenter.Backend.Output;
using System.Text.Json;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;

namespace ChurchPresenter.App.Tests.Models.Output;

/// <summary>Route model changes of C740: one key, Audio not routable, routes by layer id for custom layers.</summary>
[TestClass]
public sealed class OutputRoutingLayerIdTests
{
    [TestMethod]
    public void C740_Audio_is_not_routable_but_stays_clearable()
    {
        OutputLayerDefinition audio = OutputRoutingDefaults.GetLayerDefinition(OutputLayerKind.Audio);

        Assert.IsFalse(audio.IsRoutable);
        Assert.IsTrue(audio.IsClearable);
        Assert.DoesNotContain(OutputLayerKind.Audio, OutputRoutingDefaults.RoutableLayers);
        Assert.DoesNotContain(static state => state.Kind == OutputLayerKind.Audio, OutputRoutingDefaults.CreateRouteStates(new OutputLookFeedRouting()));
    }

    [TestMethod]
    public void C740_a_default_look_has_no_audio_route()
    {
        OutputLookDefinition look = OutputRoutingDefaults.CreateDefaultLook();

        Assert.IsFalse(look.Routes.SelectMany(static route => route.Layers).Any(static route => route.Layer == "audio"));
    }

    [TestMethod]
    public void C740_SetRoute_Media_writes_no_audio_route()
    {
        var routing = new OutputLookFeedRouting { FeedId = "stream" };

        routing.SetRoute(OutputLayerKind.Media, false);

        Assert.IsFalse(routing.Media);
        Assert.IsNull(routing.ResolveLayerRoute(OutputLayerKind.Audio));
        Assert.AreEqual("media", routing.Layers.Single().Layer);
    }

    [TestMethod]
    public void C740_SetRoute_Audio_changes_nothing()
    {
        var routing = new OutputLookFeedRouting { FeedId = "stream" };

        routing.SetRoute(OutputLayerKind.Audio, false);
        routing.SetRoute(new LayerId(BuiltInLayerIds.Audio), false);

        Assert.IsEmpty(routing.Layers);
    }

    [TestMethod]
    public void C740_a_custom_layer_route_is_keyed_by_its_id_and_found_again()
    {
        var routing = new OutputLookFeedRouting { FeedId = "audience" };
        var lobby = new LayerId("custom-lobby-1");

        routing.SetRoute(lobby, false);
        routing.SetRoute(lobby, true);

        OutputLayerRouteDefinition route = routing.Layers.Single();
        Assert.AreEqual("custom-lobby-1", route.Layer);
        Assert.IsTrue(route.Enabled);
        Assert.AreSame(route, routing.ResolveLayerRoute(lobby));
    }

    [TestMethod]
    public void C740_a_legacy_spelling_finds_the_route_and_is_not_duplicated()
    {
        var routing = new OutputLookFeedRouting
        {
            FeedId = "audience",
            Layers = [new OutputLayerRouteDefinition { Layer = "LiveVideo", Enabled = true }],
        };

        routing.SetRoute(OutputLayerKind.LiveVideo, false);

        Assert.ContainsSingle(routing.Layers);
        Assert.IsFalse(routing.Layers[0].Enabled);
    }

    [TestMethod]
    public void C740_SetRoute_keeps_the_legacy_slide_and_media_flags_in_step()
    {
        var routing = new OutputLookFeedRouting { FeedId = "audience" };

        routing.SetRoute(new LayerId(BuiltInLayerIds.Slide), false);
        routing.SetRoute(new LayerId(BuiltInLayerIds.Media), false);

        Assert.IsFalse(routing.Slide);
        Assert.IsFalse(routing.Media);
        Assert.IsFalse(routing.Routes(OutputLayerKind.Slide));
    }

    [TestMethod]
    public void C740_Clone_keeps_every_route_field_and_the_class_has_no_LayerId_property()
    {
        var route = new OutputLayerRouteDefinition { Layer = "slide", Enabled = false, ThemeVariantId = "t", MaskId = "m" };

        OutputLayerRouteDefinition clone = route.Clone();

        Assert.AreEqual("slide", clone.Layer);
        Assert.IsFalse(clone.Enabled);
        Assert.AreEqual("t", clone.ThemeVariantId);
        Assert.AreEqual("m", clone.MaskId);
        Assert.IsNull(typeof(OutputLayerRouteDefinition).GetProperty("LayerId"));
    }

    [TestMethod]
    public void C743_ScreenLayerRouting_finds_a_route_by_layer_id_only()
    {
        LayerId lobby = new("custom-lobby");
        ScreenLayerRouting routing = new()
        {
            ScreenId = "audience",
            Layers =
            [
                new LayerRoute { Layer = lobby, IsEnabled = false, MaskId = "m" },
                new LayerRoute { Layer = new LayerId(BuiltInLayerIds.Slide), IsEnabled = true },
            ],
        };

        Assert.IsFalse(routing.Routes(lobby));
        Assert.AreEqual("m", routing.Find(lobby)!.MaskId);
        Assert.IsTrue(routing.Routes(new LayerId(BuiltInLayerIds.Slide)));
        Assert.IsTrue(routing.Routes(new LayerId("custom-other")));
        Assert.IsNull(routing.Find(new LayerId("custom-other")));
    }

    [TestMethod]
    public void C740_Routes_Audio_ignores_the_Media_flag_and_a_stored_audio_route()
    {
        var routing = new OutputLookFeedRouting { FeedId = "audience", Media = true };
        routing.Layers.Add(new OutputLayerRouteDefinition { Layer = "audio", Enabled = true });

        Assert.IsFalse(routing.Routes(OutputLayerKind.Audio));
    }

    [TestMethod]
    public void C740_an_old_file_with_a_layerId_field_still_loads()
    {
        const string json = """{ "feedId": "stream", "layers": [ { "layer": "media", "enabled": false, "layerId": "slide" } ] }""";

        OutputLookFeedRouting? routing = JsonSerializer.Deserialize<OutputLookFeedRouting>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.IsNotNull(routing);
        Assert.AreEqual("media", routing.Layers.Single().Layer);
        Assert.IsFalse(routing.Layers.Single().Enabled);
    }

    [TestMethod]
    public void C740_TryParseLayerKind_reads_legacy_spellings_through_LayerId()
    {
        Assert.IsTrue(OutputRoutingDefaults.TryParseLayerKind("Live_Video", out OutputLayerKind kind));
        Assert.AreEqual(OutputLayerKind.LiveVideo, kind);
        Assert.IsFalse(OutputRoutingDefaults.TryParseLayerKind("custom-lobby-1", out _));
        Assert.IsFalse(OutputRoutingDefaults.TryParseLayerKind(null, out _));
        Assert.IsTrue(OutputRoutingDefaults.LayerIdEquals(" SLIDE ", OutputLayerKind.Slide));
    }
}
