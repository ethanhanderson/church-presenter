using System.Text.Json;

using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Audio;

/// <summary>JSON shape of Configurations/Audio.json and its conversion (I180).</summary>
[TestClass]
public sealed class AudioRoutingDocumentTests
{
    private static readonly AudioOutputId Stage = new("output-stage");
    private static readonly LayerId Media = new(BuiltInLayerIds.Media);

    private static AudioRoutingDocument Valid() => new()
    {
        Version = 2,
        Outputs = [new() { Id = "main", Name = "Main", Volume = 1d }, new() { Id = "output-stage", Name = "Stage", Volume = 0.5 }],
        AudioBin = "output-stage",
        LayerRoutes = new() { ["media"] = "off", ["live-video"] = "output-stage" },
    };

    [TestMethod]
    public void I180_a_definition_round_trips_through_the_document_and_JSON()
    {
        AudioRoutingDefinition routing = AudioRoutingDocument.ToDefinition(Valid()).Routing!;

        string json = JsonSerializer.Serialize(AudioRoutingDocument.FromDefinition(routing));
        AudioRoutingDocument parsed = JsonSerializer.Deserialize<AudioRoutingDocument>(json)!;
        AudioRoutingDefinition back = AudioRoutingDocument.ToDefinition(parsed).Routing!;

        Assert.AreEqual(routing.Version, back.Version);
        CollectionAssert.AreEqual(routing.Outputs.ToList(), back.Outputs.ToList());
        Assert.AreEqual(routing.AudioBin, back.AudioBin);
        Assert.AreEqual(2, back.LayerRoutes.Count);
        Assert.IsNull(back.LayerRoutes[Media]);
        Assert.AreEqual(Stage, back.LayerRoutes[new LayerId("live-video")]);
    }

    [TestMethod]
    public void I180_off_is_written_as_off_and_no_routes_is_null()
    {
        AudioRoutingDefinition off = AudioRoutingEdits.SetAudioBin(AudioRoutingDefinition.CreateDefault(), null).Routing!;

        AudioRoutingDocument doc = AudioRoutingDocument.FromDefinition(off);

        Assert.AreEqual(AudioRoutingDocument.Off, doc.AudioBin);
        Assert.IsNull(doc.LayerRoutes);
        Assert.IsNull(AudioRoutingDocument.ToDefinition(doc).Routing!.AudioBin);
    }

    [TestMethod]
    public void I180_a_missing_audioBin_is_Main()
    {
        AudioRoutingDocument doc = Valid();
        doc.AudioBin = null;

        Assert.AreEqual(AudioOutputId.Main, AudioRoutingDocument.ToDefinition(doc).Routing!.AudioBin);
    }

    [TestMethod]
    public void I180_the_JSON_uses_the_documented_property_names()
    {
        string json = JsonSerializer.Serialize(AudioRoutingDocument.FromDefinition(AudioRoutingDefinition.CreateDefault()));

        StringAssert.Contains(json, "\"version\":1");
        StringAssert.Contains(json, "\"outputs\":[{\"id\":\"main\",\"name\":\"Main\",\"volume\":1}]");
        StringAssert.Contains(json, "\"audioBin\":\"main\"");
    }

    [TestMethod]
    public void I180_a_bad_output_id_layer_id_or_route_gives_InvalidDocument()
    {
        AudioRoutingDocument badOutput = Valid();
        badOutput.Outputs[1].Id = "speakers";
        AudioRoutingDocument badBin = Valid();
        badBin.AudioBin = "speakers";
        AudioRoutingDocument badLayer = Valid();
        badLayer.LayerRoutes!["Lower Third"] = "main";
        AudioRoutingDocument badRoute = Valid();
        badRoute.LayerRoutes!["media"] = "speakers";

        foreach (AudioRoutingDocument doc in new[] { badOutput, badBin, badLayer, badRoute })
        {
            AudioRoutingResult result = AudioRoutingDocument.ToDefinition(doc);
            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(AudioRoutingErrorCode.InvalidDocument, result.Error!.Code);
        }
    }

    [TestMethod]
    public void I180_a_TryCreate_failure_is_InvalidDocument_and_names_its_code()
    {
        AudioRoutingDocument version0 = Valid();
        version0.Version = 0;
        AudioRoutingDocument audioKey = Valid();
        audioKey.LayerRoutes!["audio"] = "main";
        AudioRoutingDocument noMain = Valid();
        noMain.Outputs.RemoveAt(0);

        AudioRoutingResult a = AudioRoutingDocument.ToDefinition(version0);
        AudioRoutingResult b = AudioRoutingDocument.ToDefinition(audioKey);
        AudioRoutingResult c = AudioRoutingDocument.ToDefinition(noMain);

        Assert.AreEqual(AudioRoutingErrorCode.InvalidDocument, a.Error!.Code);
        Assert.AreEqual(AudioRoutingErrorCode.InvalidDocument, b.Error!.Code);
        StringAssert.Contains(b.Error.Message, nameof(AudioRoutingErrorCode.InvalidLayerRoute));
        StringAssert.Contains(c.Error!.Message, nameof(AudioRoutingErrorCode.MissingMain));
    }
}
