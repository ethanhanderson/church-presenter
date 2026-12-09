using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Audio;

/// <summary>The rule that maps a playing layer to its audio output (I161).</summary>
[TestClass]
public sealed class AudioRouteResolverTests
{
    private static readonly AudioOutputId Stage = new("output-stage");
    private static readonly LayerId Audio = new(BuiltInLayerIds.Audio);
    private static readonly LayerId Media = new(BuiltInLayerIds.Media);
    private static readonly IReadOnlySet<AudioOutputId> NoMute = new HashSet<AudioOutputId>();

    private static AudioRoutingDefinition Routing(Func<AudioRoutingDefinition, AudioRoutingDefinition> change)
    {
        AudioRoutingDefinition routing = AudioRoutingEdits.AddOutput(AudioRoutingDefinition.CreateDefault(), "Stage").Routing!;
        return change(routing);
    }

    [TestMethod]
    public void I161_the_audio_lane_uses_the_audio_bin()
    {
        AudioRoutingDefinition routing = Routing(r => AudioRoutingEdits.SetAudioBin(r, Stage).Routing!);

        ResolvedAudioRoute route = AudioRouteResolver.Resolve(routing, NoMute, Audio);

        Assert.AreEqual(Stage, route.Output);
        Assert.AreEqual(1d, route.Gain);
    }

    [TestMethod]
    public void I161_a_layer_with_no_key_and_an_unknown_layer_play_on_Main()
    {
        AudioRoutingDefinition routing = Routing(r => r);

        Assert.AreEqual(AudioOutputId.Main, AudioRouteResolver.Resolve(routing, NoMute, Media).Output);
        Assert.AreEqual(AudioOutputId.Main, AudioRouteResolver.Resolve(routing, NoMute, new LayerId("custom-later")).Output);
    }

    [TestMethod]
    public void I161_a_layer_route_wins_over_Main_and_does_not_change_the_audio_bin()
    {
        AudioRoutingDefinition routing = Routing(r => AudioRoutingEdits.SetLayerRoute(r, Media, Stage).Routing!);

        Assert.AreEqual(Stage, AudioRouteResolver.Resolve(routing, NoMute, Media).Output);
        Assert.AreEqual(AudioOutputId.Main, AudioRouteResolver.Resolve(routing, NoMute, Audio).Output);
    }

    [TestMethod]
    public void I161_off_gives_no_output_and_gain_0()
    {
        AudioRoutingDefinition routing = Routing(r =>
            AudioRoutingEdits.SetLayerRoute(AudioRoutingEdits.SetAudioBin(r, null).Routing!, Media, null).Routing!);

        Assert.AreEqual(new ResolvedAudioRoute(null, 0d), AudioRouteResolver.Resolve(routing, NoMute, Audio));
        Assert.AreEqual(new ResolvedAudioRoute(null, 0d), AudioRouteResolver.Resolve(routing, NoMute, Media));
    }

    [TestMethod]
    public void I161_gain_is_the_output_volume_and_a_muted_output_gives_gain_0_with_its_output_kept()
    {
        AudioRoutingDefinition routing = Routing(r =>
            AudioRoutingEdits.SetLayerRoute(AudioRoutingEdits.SetVolume(r, Stage, 0.4).Routing!, Media, Stage).Routing!);

        Assert.AreEqual(0.4, AudioRouteResolver.Resolve(routing, NoMute, Media).Gain);

        ResolvedAudioRoute muted = AudioRouteResolver.Resolve(routing, new HashSet<AudioOutputId> { Stage }, Media);
        Assert.AreEqual(Stage, muted.Output);
        Assert.AreEqual(0d, muted.Gain);
        Assert.AreEqual(1d, AudioRouteResolver.Resolve(routing, new HashSet<AudioOutputId> { Stage }, Audio).Gain, "Main is not muted");
    }
}
