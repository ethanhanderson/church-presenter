using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Audio;

/// <summary>Rules and edits of the audio routing definition (I161).</summary>
[TestClass]
public sealed class AudioRoutingDefinitionTests
{
    private static readonly AudioOutputId Stage = new("output-stage");
    private static readonly LayerId Media = new(BuiltInLayerIds.Media);

    private static AudioOutputDefinition Out(string id, string name, double volume = 1d) =>
        new() { Id = new AudioOutputId(id), Name = name, Volume = volume };

    private static AudioOutputDefinition MainOut => Out("main", "Main");

    private static AudioRoutingDefinition WithStage()
    {
        AudioRoutingResult added = AudioRoutingEdits.AddOutput(AudioRoutingDefinition.CreateDefault(), "Stage");
        Assert.IsTrue(added.IsSuccess);
        return added.Routing!;
    }

    private static void AssertError(AudioRoutingResult result, AudioRoutingErrorCode code)
    {
        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual(code, result.Error!.Code);
    }

    [TestMethod]
    public void I161_the_default_is_Main_only_with_the_audio_bin_on_Main()
    {
        AudioRoutingDefinition routing = AudioRoutingDefinition.CreateDefault();

        Assert.AreEqual(1, routing.Version);
        Assert.AreEqual("Main", Assert.ContainsSingle(routing.Outputs).Name);
        Assert.AreEqual(1d, routing.Outputs[0].Volume);
        Assert.AreEqual(AudioOutputId.Main, routing.AudioBin);
        Assert.IsEmpty(routing.LayerRoutes);
        Assert.IsNotNull(routing.Find(AudioOutputId.Main));
        Assert.IsNull(routing.Find(Stage));
    }

    [TestMethod]
    public void I161_TryCreate_accepts_a_valid_definition_and_trims_names()
    {
        AudioRoutingResult result = AudioRoutingDefinition.TryCreate(
            3,
            [MainOut, Out("output-stage", "  Stage  ", 0.5)],
            Stage,
            new Dictionary<LayerId, AudioOutputId?> { [Media] = null });

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("Stage", result.Routing!.Outputs[1].Name);
        Assert.AreEqual(Stage, result.Routing.AudioBin);
        Assert.IsNull(result.Routing.LayerRoutes[Media]);
    }

    [TestMethod]
    public void I161_TryCreate_copies_its_arguments()
    {
        var outputs = new List<AudioOutputDefinition> { MainOut };
        var routes = new Dictionary<LayerId, AudioOutputId?>();
        AudioRoutingDefinition routing = AudioRoutingDefinition.TryCreate(1, outputs, AudioOutputId.Main, routes).Routing!;

        outputs.Add(Out("output-x", "X"));
        routes[Media] = null;

        Assert.HasCount(1, routing.Outputs);
        Assert.IsEmpty(routing.LayerRoutes);
    }

    [TestMethod]
    public void I161_a_version_below_1_gives_InvalidDocument() =>
        AssertError(AudioRoutingDefinition.TryCreate(0, [MainOut], null), AudioRoutingErrorCode.InvalidDocument);

    [TestMethod]
    public void I161_a_missing_or_late_Main_gives_MissingMain()
    {
        AssertError(AudioRoutingDefinition.TryCreate(1, [], null), AudioRoutingErrorCode.MissingMain);
        AssertError(AudioRoutingDefinition.TryCreate(1, [Out("output-a", "A"), MainOut], null), AudioRoutingErrorCode.MissingMain);
    }

    [TestMethod]
    [DataRow("output-")]
    [DataRow("Output-a")]
    [DataRow("speakers")]
    [DataRow("output-a b")]
    public void I161_a_bad_output_id_gives_InvalidId(string id) =>
        AssertError(AudioRoutingDefinition.TryCreate(1, [MainOut, Out(id, "A")], null), AudioRoutingErrorCode.InvalidId);

    [TestMethod]
    public void I161_a_repeated_id_gives_DuplicateId() =>
        AssertError(
            AudioRoutingDefinition.TryCreate(1, [MainOut, Out("output-a", "A"), Out("output-a", "B")], null),
            AudioRoutingErrorCode.DuplicateId);

    [TestMethod]
    public void I161_more_than_eight_outputs_gives_TooManyOutputs()
    {
        List<AudioOutputDefinition> outputs = [MainOut];
        for (int i = 1; i <= AudioRoutingDefinition.MaxOutputs; i++)
            outputs.Add(Out("output-" + i, "Out " + i));

        AssertError(AudioRoutingDefinition.TryCreate(1, outputs, null), AudioRoutingErrorCode.TooManyOutputs);
        outputs.RemoveAt(outputs.Count - 1);
        Assert.IsTrue(AudioRoutingDefinition.TryCreate(1, outputs, null).IsSuccess);
    }

    [TestMethod]
    public void I161_name_rules_give_EmptyName_NameTooLong_and_DuplicateName()
    {
        AssertError(AudioRoutingDefinition.TryCreate(1, [MainOut, Out("output-a", "   ")], null), AudioRoutingErrorCode.EmptyName);
        AssertError(AudioRoutingDefinition.TryCreate(1, [MainOut, Out("output-a", new string('x', 41))], null), AudioRoutingErrorCode.NameTooLong);
        Assert.IsTrue(AudioRoutingDefinition.TryCreate(1, [MainOut, Out("output-a", new string('x', 40))], null).IsSuccess);
        AssertError(AudioRoutingDefinition.TryCreate(1, [MainOut, Out("output-a", "MAIN")], null), AudioRoutingErrorCode.DuplicateName);
    }

    [TestMethod]
    [DataRow(-0.01)]
    [DataRow(1.01)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void I161_a_bad_volume_gives_VolumeOutOfRange(double volume) =>
        AssertError(AudioRoutingDefinition.TryCreate(1, [Out("main", "Main", volume)], null), AudioRoutingErrorCode.VolumeOutOfRange);

    [TestMethod]
    public void I161_a_route_to_an_unlisted_output_gives_UnknownOutput()
    {
        AssertError(AudioRoutingDefinition.TryCreate(1, [MainOut], Stage), AudioRoutingErrorCode.UnknownOutput);
        AssertError(
            AudioRoutingDefinition.TryCreate(1, [MainOut], null, new Dictionary<LayerId, AudioOutputId?> { [Media] = Stage }),
            AudioRoutingErrorCode.UnknownOutput);
    }

    [TestMethod]
    public void I161_a_layer_route_for_the_audio_lane_gives_InvalidLayerRoute() =>
        AssertError(
            AudioRoutingDefinition.TryCreate(1, [MainOut], null, new Dictionary<LayerId, AudioOutputId?> { [new LayerId(BuiltInLayerIds.Audio)] = null }),
            AudioRoutingErrorCode.InvalidLayerRoute);

    [TestMethod]
    public void I161_when_several_rules_fail_the_first_code_in_order_wins()
    {
        // Empty name (6th) and bad volume (9th) and unknown route (10th) together: the empty name wins.
        AudioRoutingResult result = AudioRoutingDefinition.TryCreate(1, [Out("main", " ", 5d)], Stage);
        AssertError(result, AudioRoutingErrorCode.EmptyName);

        // Bad volume, unknown route and the audio lane key together: the volume wins.
        result = AudioRoutingDefinition.TryCreate(
            1,
            [Out("main", "Main", 5d)],
            Stage,
            new Dictionary<LayerId, AudioOutputId?> { [new LayerId(BuiltInLayerIds.Audio)] = null });
        AssertError(result, AudioRoutingErrorCode.VolumeOutOfRange);

        // Unknown route and the audio lane key together: the unknown output wins.
        result = AudioRoutingDefinition.TryCreate(
            1,
            [MainOut],
            Stage,
            new Dictionary<LayerId, AudioOutputId?> { [new LayerId(BuiltInLayerIds.Audio)] = null });
        AssertError(result, AudioRoutingErrorCode.UnknownOutput);

        // Version below 1 wins over everything.
        AssertError(AudioRoutingDefinition.TryCreate(0, [], Stage), AudioRoutingErrorCode.InvalidDocument);
    }

    // ── Edits ────────────────────────────────────────────────────────────────

    [TestMethod]
    public void I161_AddOutput_makes_an_id_from_the_name_and_raises_the_version()
    {
        AudioRoutingDefinition before = AudioRoutingDefinition.CreateDefault();

        AudioRoutingResult result = AudioRoutingEdits.AddOutput(before, "  Stage Left!  ");

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(2, result.Routing!.Version);
        Assert.AreEqual("output-stage-left", result.Routing.Outputs[1].Id.Value);
        Assert.AreEqual("Stage Left!", result.Routing.Outputs[1].Name);
        Assert.AreEqual(1d, result.Routing.Outputs[1].Volume);
        Assert.HasCount(1, before.Outputs, "the input is unchanged");
        Assert.AreEqual(1, before.Version);
    }

    [TestMethod]
    public void I161_AddOutput_keeps_ids_unique_with_a_number_suffix()
    {
        AudioRoutingDefinition routing = WithStage();
        routing = AudioRoutingEdits.RenameOutput(routing, Stage, "Hall").Routing!;
        routing = AudioRoutingEdits.AddOutput(routing, "Stage").Routing!;
        Assert.AreEqual("output-stage-2", routing.Outputs[^1].Id.Value, "the first id stays taken after the rename");

        routing = AudioRoutingEdits.AddOutput(routing, "stage!").Routing!;
        Assert.AreEqual("output-stage-3", routing.Outputs[^1].Id.Value);
    }

    [TestMethod]
    public void I161_AddOutput_with_a_name_that_has_no_slug_characters_uses_numbers()
    {
        AudioRoutingDefinition routing = AudioRoutingDefinition.CreateDefault();

        routing = AudioRoutingEdits.AddOutput(routing, "***").Routing!;
        routing = AudioRoutingEdits.AddOutput(routing, "???").Routing!;

        Assert.AreEqual("output-1", routing.Outputs[1].Id.Value);
        Assert.AreEqual("output-2", routing.Outputs[2].Id.Value);
    }

    [TestMethod]
    public void I161_AddOutput_does_not_repeat_the_output_prefix()
    {
        AudioRoutingDefinition routing = AudioRoutingDefinition.CreateDefault();

        routing = AudioRoutingEdits.AddOutput(routing, "Output 2").Routing!;
        routing = AudioRoutingEdits.AddOutput(routing, "Output").Routing!;

        Assert.AreEqual("output-2", routing.Outputs[1].Id.Value);
        Assert.AreEqual("output-1", routing.Outputs[2].Id.Value);
    }

    [TestMethod]
    public void I161_AddOutput_with_a_long_name_keeps_a_valid_id()
    {
        AudioRoutingResult result = AudioRoutingEdits.AddOutput(AudioRoutingDefinition.CreateDefault(), new string('a', 40));

        Assert.IsTrue(result.IsSuccess);
        Assert.IsTrue(AudioOutputId.TryNormalize(result.Routing!.Outputs[1].Id.Value, out _));
    }

    [TestMethod]
    public void I161_AddOutput_on_a_full_list_gives_TooManyOutputs_and_a_bad_name_gives_its_code()
    {
        AudioRoutingDefinition routing = AudioRoutingDefinition.CreateDefault();
        AssertError(AudioRoutingEdits.AddOutput(routing, " "), AudioRoutingErrorCode.EmptyName);
        AssertError(AudioRoutingEdits.AddOutput(routing, "main"), AudioRoutingErrorCode.DuplicateName);

        for (int i = 1; i < AudioRoutingDefinition.MaxOutputs; i++)
            routing = AudioRoutingEdits.AddOutput(routing, "Out " + i).Routing!;

        AssertError(AudioRoutingEdits.AddOutput(routing, "One more"), AudioRoutingErrorCode.TooManyOutputs);
    }

    [TestMethod]
    public void I161_RenameOutput_may_rename_Main_and_never_changes_its_id()
    {
        AudioRoutingResult result = AudioRoutingEdits.RenameOutput(AudioRoutingDefinition.CreateDefault(), AudioOutputId.Main, "House");

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("House", result.Routing!.Outputs[0].Name);
        Assert.AreEqual(AudioOutputId.Main, result.Routing.Outputs[0].Id);
        Assert.AreEqual(2, result.Routing.Version);
    }

    [TestMethod]
    public void I161_edits_on_an_unknown_output_give_UnknownOutputEdit()
    {
        AudioRoutingDefinition routing = AudioRoutingDefinition.CreateDefault();

        AssertError(AudioRoutingEdits.RenameOutput(routing, Stage, "X"), AudioRoutingErrorCode.UnknownOutputEdit);
        AssertError(AudioRoutingEdits.SetVolume(routing, Stage, 0.5), AudioRoutingErrorCode.UnknownOutputEdit);
        AssertError(AudioRoutingEdits.RemoveOutput(routing, Stage), AudioRoutingErrorCode.UnknownOutputEdit);
    }

    [TestMethod]
    public void I161_SetVolume_sets_the_volume_and_refuses_a_value_outside_0_to_1()
    {
        AudioRoutingDefinition routing = WithStage();

        AudioRoutingResult result = AudioRoutingEdits.SetVolume(routing, Stage, 0.25);

        Assert.AreEqual(0.25, result.Routing!.Find(Stage)!.Volume);
        AssertError(AudioRoutingEdits.SetVolume(routing, Stage, 1.2), AudioRoutingErrorCode.VolumeOutOfRange);
        AssertError(AudioRoutingEdits.SetVolume(routing, Stage, double.NaN), AudioRoutingErrorCode.VolumeOutOfRange);
    }

    [TestMethod]
    public void I161_RemoveOutput_refuses_Main()
    {
        AssertError(AudioRoutingEdits.RemoveOutput(AudioRoutingDefinition.CreateDefault(), AudioOutputId.Main), AudioRoutingErrorCode.MainChanged);
    }

    [TestMethod]
    public void I161_RemoveOutput_moves_the_audio_bin_and_layer_routes_to_Main_and_drops_their_keys()
    {
        AudioRoutingDefinition routing = WithStage();
        routing = AudioRoutingEdits.SetAudioBin(routing, Stage).Routing!;
        routing = AudioRoutingEdits.SetLayerRoute(routing, Media, Stage).Routing!;
        routing = AudioRoutingEdits.SetLayerRoute(routing, new LayerId("live-video"), null).Routing!;

        AudioRoutingResult result = AudioRoutingEdits.RemoveOutput(routing, Stage);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(AudioOutputId.Main, result.Routing!.AudioBin);
        Assert.IsFalse(result.Routing.LayerRoutes.ContainsKey(Media), "a route that moves to Main loses its key");
        Assert.IsNull(result.Routing.LayerRoutes[new LayerId("live-video")], "an off route stays off");
        Assert.HasCount(1, result.Routing.Outputs);
        Assert.AreEqual(routing.Version + 1, result.Routing.Version);
    }

    [TestMethod]
    public void I161_SetAudioBin_sets_an_output_or_off_and_refuses_an_unknown_output()
    {
        AudioRoutingDefinition routing = WithStage();

        Assert.AreEqual(Stage, AudioRoutingEdits.SetAudioBin(routing, Stage).Routing!.AudioBin);
        Assert.IsNull(AudioRoutingEdits.SetAudioBin(routing, null).Routing!.AudioBin);
        AssertError(AudioRoutingEdits.SetAudioBin(AudioRoutingDefinition.CreateDefault(), Stage), AudioRoutingErrorCode.UnknownOutput);
    }

    [TestMethod]
    public void I161_SetLayerRoute_to_Main_removes_the_key_and_to_off_stores_null()
    {
        AudioRoutingDefinition routing = WithStage();
        routing = AudioRoutingEdits.SetLayerRoute(routing, Media, Stage).Routing!;
        Assert.AreEqual(Stage, routing.LayerRoutes[Media]);

        AudioRoutingDefinition off = AudioRoutingEdits.SetLayerRoute(routing, Media, null).Routing!;
        Assert.IsTrue(off.LayerRoutes.ContainsKey(Media));
        Assert.IsNull(off.LayerRoutes[Media]);

        AudioRoutingDefinition main = AudioRoutingEdits.SetLayerRoute(routing, Media, AudioOutputId.Main).Routing!;
        Assert.IsFalse(main.LayerRoutes.ContainsKey(Media));
    }

    [TestMethod]
    public void I161_SetLayerRoute_refuses_the_audio_lane_and_an_unknown_output()
    {
        AudioRoutingDefinition routing = AudioRoutingDefinition.CreateDefault();

        AssertError(AudioRoutingEdits.SetLayerRoute(routing, new LayerId(BuiltInLayerIds.Audio), AudioOutputId.Main), AudioRoutingErrorCode.InvalidLayerRoute);
        AssertError(AudioRoutingEdits.SetLayerRoute(routing, Media, Stage), AudioRoutingErrorCode.UnknownOutput);
    }
}
