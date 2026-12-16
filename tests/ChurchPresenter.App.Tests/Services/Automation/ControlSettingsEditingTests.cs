using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The Settings › Control editing rules (C822). Pure: no store, no UI.</summary>
[TestClass]
public sealed class ControlSettingsEditingTests
{
    private const string Token = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static ControlSettings WithToken() =>
        ControlSettings.Default with { RemoteApi = new ApiHostOptions { RemoteApiToken = Token } };

    private static MacroCatalog Catalog(bool hardwareEnabled = true)
    {
        var macros = new Dictionary<string, MacroDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["m1"] = new() { Id = "m1", Name = "Bravo", CollectionIds = ["c1"] },
            ["m2"] = new() { Id = "m2", Name = "Alpha", CollectionIds = ["c1"] },
        };
        return new MacroCatalog(macros, [new MacroCollection { Id = "c1", Name = "Main", Order = ["m1", "m2"], HardwareEnabled = hardwareEnabled }], 1);
    }

    [TestMethod]
    public void C822_enabling_the_api_keeps_the_token_and_the_ports()
    {
        ControlSettingsEdit edit = ControlSettingsEditing.SetApiEnabled(WithToken(), true);

        Assert.IsTrue(edit.IsValid);
        Assert.IsTrue(edit.Settings!.RemoteApi.Enabled);
        Assert.AreEqual(Token, edit.Settings.RemoteApi.RemoteApiToken);
        Assert.AreEqual(50001, edit.Settings.RemoteApi.HttpPort);
        Assert.AreEqual(50002, edit.Settings.RemoteApi.TcpPort);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("abc")]
    [DataRow("0")]
    [DataRow("65536")]
    [DataRow("-5")]
    [DataRow("80.5")]
    public void C822_a_port_outside_the_range_is_refused_with_a_message(string text)
    {
        ControlSettingsEdit edit = ControlSettingsEditing.SetHttpPort(ControlSettings.Default, text);

        Assert.IsFalse(edit.IsValid);
        StringAssert.Contains(edit.Error, "65535");
    }

    [TestMethod]
    public void C822_the_http_port_must_differ_from_the_tcp_port()
    {
        ControlSettingsEdit edit = ControlSettingsEditing.SetHttpPort(ControlSettings.Default, "50002");

        Assert.IsFalse(edit.IsValid);
        StringAssert.Contains(edit.Error, "TCP");
    }

    [TestMethod]
    public void C822_a_valid_port_is_saved_and_white_space_is_ignored()
    {
        ControlSettingsEdit edit = ControlSettingsEditing.SetHttpPort(ControlSettings.Default, " 8080 ");

        Assert.AreEqual(8080, edit.Settings!.RemoteApi.HttpPort);
    }

    [TestMethod]
    public void C822_an_unknown_bind_mode_is_refused()
    {
        Assert.IsTrue(ControlSettingsEditing.SetBindMode(ControlSettings.Default, ApiBindMode.Lan).IsValid);
        Assert.IsFalse(ControlSettingsEditing.SetBindMode(ControlSettings.Default, (ApiBindMode)9).IsValid);
    }

    [TestMethod]
    public void C822_an_input_is_listed_once_with_its_name_and_removed_case_insensitively()
    {
        ControlSettings on = ControlSettingsEditing.SetInputEnabled(ControlSettings.Default, "dev-A", true, "Pad").Settings!;
        on = ControlSettingsEditing.SetInputEnabled(on, "DEV-a", true, "Pad 2").Settings!;
        Assert.AreEqual(1, on.MidiInputDeviceIds.Count);
        Assert.AreEqual("Pad 2", Assert.ContainsSingle(on.MidiInputDeviceNames).Value);

        ControlSettings off = ControlSettingsEditing.SetInputEnabled(on, "dev-a", false).Settings!;
        Assert.AreEqual(0, off.MidiInputDeviceIds.Count);
        Assert.AreEqual(0, off.MidiInputDeviceNames.Count);
        Assert.AreEqual(0, ControlSettingsEditing.SetInputEnabled(ControlSettings.Default, "x", true, " ").Settings!.MidiInputDeviceNames.Count);
    }

    [TestMethod]
    public void C822_bindings_add_replace_and_remove_by_index_and_out_of_range_is_refused()
    {
        ControlSettings added = ControlSettingsEditing.AddBinding(ControlSettings.Default, "m1").Settings!;
        Assert.AreEqual(new MidiMacroBinding(null, 1, MidiInputKind.NoteOn, 60, "m1"), added.MidiBindings[0]);

        var cc = new MidiMacroBinding("dev", 16, MidiInputKind.ControlChange, 127, "m2");
        ControlSettings replaced = ControlSettingsEditing.ReplaceBinding(added, 0, cc).Settings!;
        Assert.AreEqual(cc, replaced.MidiBindings[0]);

        Assert.IsFalse(ControlSettingsEditing.ReplaceBinding(added, 1, cc).IsValid);
        Assert.IsFalse(ControlSettingsEditing.RemoveBinding(added, -1).IsValid);
        Assert.AreEqual(0, ControlSettingsEditing.RemoveBinding(replaced, 0).Settings!.MidiBindings.Count);
    }

    [TestMethod]
    public void C822_a_binding_that_breaks_a_store_rule_is_refused()
    {
        ControlSettings added = ControlSettingsEditing.AddBinding(ControlSettings.Default, "m1").Settings!;

        Assert.IsFalse(ControlSettingsEditing.ReplaceBinding(added, 0, added.MidiBindings[0] with { Channel = 17 }).IsValid);
        Assert.IsFalse(ControlSettingsEditing.ReplaceBinding(added, 0, added.MidiBindings[0] with { Number = 128 }).IsValid);
        Assert.IsFalse(ControlSettingsEditing.ReplaceBinding(added, 0, added.MidiBindings[0] with { MacroId = " " }).IsValid);
        Assert.IsTrue(ControlSettingsEditing.ReplaceBinding(added, 0, added.MidiBindings[0] with { Channel = null }).IsValid);
        Assert.IsTrue(ControlSettingsEditing.ReplaceBinding(added, 0, added.MidiBindings[0] with { Kind = MidiInputKind.ProgramChange, Number = 5 }).IsValid);
    }

    [TestMethod]
    public void C822_a_binding_input_keeps_its_name_and_any_input_has_none()
    {
        var binding = new MidiMacroBinding(null, 1, MidiInputKind.NoteOn, 60, "m1");

        Assert.AreEqual(binding with { DeviceId = "pad", DeviceName = "Pad" }, ControlSettingsEditing.WithInput(binding, "pad", "Pad"));
        Assert.AreEqual(binding with { DeviceId = "pad" }, ControlSettingsEditing.WithInput(binding, "pad", " "));
        Assert.AreEqual(binding, ControlSettingsEditing.WithInput(binding with { DeviceId = "pad", DeviceName = "Pad" }, null, "Pad"));
    }

    [TestMethod]
    public void C822_learn_takes_device_name_channel_kind_and_number_and_keeps_the_macro()
    {
        var binding = new MidiMacroBinding(null, 1, MidiInputKind.NoteOn, 60, "m1");
        var learned = new MidiLearnResult(new MidiInputMessage("pad", MidiInputKind.ProgramChange, 10, 7, 0), "Pad");

        Assert.AreEqual(new MidiMacroBinding("pad", 10, MidiInputKind.ProgramChange, 7, "m1", "Pad"), ControlSettingsEditing.Learn(binding, learned));
    }

    [TestMethod]
    public void C822_learn_fills_the_target_binding_by_value_after_the_list_moved()
    {
        var first = new MidiMacroBinding(null, 1, MidiInputKind.NoteOn, 60, "m1");
        var target = new MidiMacroBinding(null, 2, MidiInputKind.NoteOn, 61, "m2");
        var learned = new MidiLearnResult(new MidiInputMessage("pad", MidiInputKind.NoteOn, 3, 40, 100), "Pad");

        // The first binding was removed while Learn waited, so the target moved from place 1 to place 0.
        ControlSettings moved = ControlSettings.Default with { MidiBindings = [target, first] };
        ControlSettingsEdit edit = ControlSettingsEditing.ApplyLearned(moved, target, learned);

        Assert.IsTrue(edit.IsValid, edit.Error);
        Assert.AreEqual(new MidiMacroBinding("pad", 3, MidiInputKind.NoteOn, 40, "m2", "Pad"), edit.Settings!.MidiBindings[0]);
        Assert.AreEqual(first, edit.Settings.MidiBindings[1]);
        Assert.AreEqual(1, ControlSettingsEditing.IndexOfBinding(moved, first));
    }

    [TestMethod]
    public void C822_learn_is_refused_when_the_target_binding_is_gone()
    {
        var target = new MidiMacroBinding(null, 2, MidiInputKind.NoteOn, 61, "m2");
        var learned = new MidiLearnResult(new MidiInputMessage("pad", MidiInputKind.NoteOn, 3, 40, 100), "Pad");
        ControlSettings changed = ControlSettings.Default with { MidiBindings = [target with { Number = 62 }] };

        ControlSettingsEdit edit = ControlSettingsEditing.ApplyLearned(changed, target, learned);

        Assert.IsFalse(edit.IsValid);
        Assert.IsNull(edit.Settings);
        Assert.AreEqual(-1, ControlSettingsEditing.IndexOfBinding(changed, target));
    }

    [TestMethod]
    public void C822_snapshot_at_edit_captures_the_collection_order_and_live_order_captures_none()
    {
        ControlSettings added = ControlSettingsEditing.AddIndexMap(ControlSettings.Default, "c1").Settings!;
        MidiIndexMap map = added.MidiIndexMaps[0];

        ControlSettings snapshot = ControlSettingsEditing.ReplaceIndexMap(added, 0, map with { Order = ControlIndexOrder.SnapshotAtEdit }, Catalog()).Settings!;
        CollectionAssert.AreEqual(new[] { "m1", "m2" }, snapshot.MidiIndexMaps[0].SnapshotTargetIds.ToArray());

        ControlSettings live = ControlSettingsEditing.ReplaceIndexMap(snapshot, 0, snapshot.MidiIndexMaps[0] with { Order = ControlIndexOrder.LiveOrder }, Catalog()).Settings!;
        Assert.AreEqual(0, live.MidiIndexMaps[0].SnapshotTargetIds.Count);
        Assert.IsFalse(ControlSettingsEditing.ReplaceIndexMap(live, 3, map, Catalog()).IsValid);
        Assert.AreEqual(0, ControlSettingsEditing.RemoveIndexMap(live, 0).Settings!.MidiIndexMaps.Count);
    }

    [TestMethod]
    public void C822_a_collection_off_for_hardware_or_missing_gives_a_note()
    {
        Assert.IsNull(ControlSettingsEditing.HardwareNote(Catalog(), "c1"));
        Assert.IsNotNull(ControlSettingsEditing.HardwareNote(Catalog(hardwareEnabled: false), "c1"));
        Assert.IsNotNull(ControlSettingsEditing.HardwareNote(Catalog(), "nope"));
    }

    [TestMethod]
    public void C822_hardware_enabled_is_set_on_the_collection_and_a_no_change_or_missing_collection_gives_null()
    {
        MacroCollection? off = ControlSettingsEditing.WithHardwareEnabled(Catalog(), "C1", false);

        Assert.IsNotNull(off);
        Assert.IsFalse(off.HardwareEnabled);
        Assert.AreEqual("Main", off.Name);
        Assert.IsNull(ControlSettingsEditing.WithHardwareEnabled(Catalog(), "c1", true));
        Assert.IsNull(ControlSettingsEditing.WithHardwareEnabled(Catalog(), "nope", false));
        Assert.IsTrue(ControlSettingsEditing.IsHardwareEnabled(Catalog(), "c1"));
        Assert.IsFalse(ControlSettingsEditing.IsHardwareEnabled(Catalog(hardwareEnabled: false), "c1"));
        Assert.IsFalse(ControlSettingsEditing.IsHardwareEnabled(Catalog(), "nope"));
    }

    [TestMethod]
    public void C822_device_rows_keep_a_saved_input_that_is_not_connected_by_its_saved_name()
    {
        ControlSettings settings = ControlSettings.Default with
        {
            MidiInputDeviceIds = ["in-b", "gone"],
            MidiInputDeviceNames = new Dictionary<string, string> { ["gone"] = "Old pad" },
        };
        (string, string, bool)[] devices = [("out-1", "Out", false), ("in-b", "Beta", true), ("in-a", "alpha", true)];

        IReadOnlyList<MidiDeviceRow> rows = ControlSettingsEditing.DeviceRows(settings, devices);

        CollectionAssert.AreEqual(new[] { "in-a", "in-b", "gone", "out-1" }, rows.Select(r => r.DeviceId).ToArray());
        Assert.IsFalse(rows[0].IsEnabled);
        Assert.IsTrue(rows[1].IsEnabled);
        Assert.IsFalse(rows[2].IsPresent);
        Assert.IsTrue(rows[2].IsEnabled);
        Assert.AreEqual("Old pad", rows[2].Name);
        Assert.IsFalse(rows[3].IsInput);
    }

    [TestMethod]
    public void C822_the_default_output_is_none_or_an_output_with_its_name()
    {
        ControlSettings chosen = ControlSettingsEditing.SetMidiOutDefault(ControlSettings.Default, "out-1", "Out").Settings!;
        Assert.AreEqual("out-1", chosen.MidiOutDefaultDeviceId);
        Assert.AreEqual("Out", chosen.MidiOutDefaultDeviceName);

        ControlSettings none = ControlSettingsEditing.SetMidiOutDefault(chosen, "", "Out").Settings!;
        Assert.IsNull(none.MidiOutDefaultDeviceId);
        Assert.IsNull(none.MidiOutDefaultDeviceName);
    }

    [TestMethod]
    public void C822_output_choices_start_with_none_and_keep_a_saved_output_that_is_not_connected()
    {
        ControlSettings settings = ControlSettings.Default with { MidiOutDefaultDeviceId = "gone", MidiOutDefaultDeviceName = "Old synth" };
        (string, string, bool)[] devices = [("out-b", "Beta", false), ("in-a", "In", true), ("out-a", "alpha", false)];

        IReadOnlyList<MidiDeviceRow> choices = ControlSettingsEditing.OutputChoices(settings, devices);

        CollectionAssert.AreEqual(new[] { "", "out-a", "out-b", "gone" }, choices.Select(c => c.DeviceId).ToArray());
        Assert.AreEqual("None", choices[0].Name);
        StringAssert.StartsWith(choices[3].Name, "Old synth");
        Assert.IsFalse(choices[3].IsPresent);
    }

    [TestMethod]
    public void C822_macro_choices_list_the_library_by_name_then_missing_saved_ids()
    {
        IReadOnlyList<ControlMacroChoice> choices = ControlSettingsEditing.MacroChoices(Catalog(), ["m1", "lost", "LOST"]);

        CollectionAssert.AreEqual(new[] { "m2", "m1", "lost" }, choices.Select(c => c.MacroId).ToArray());
        Assert.IsTrue(choices[2].IsMissing);
    }

    [TestMethod]
    public void C822_the_status_line_follows_the_host_listener_status()
    {
        var on = new ApiHostOptions { Enabled = true, HttpPort = 8080 };

        Assert.AreEqual("Off.", ControlSettingsEditing.DescribeApi(on, false, RemoteApiStatusSnapshot.Off));
        StringAssert.Contains(ControlSettingsEditing.DescribeApi(on, true, new RemoteApiStatusSnapshot(RemoteApiState.Listening, "127.0.0.1:8080")), "did not read");
        Assert.AreEqual("Starting…", ControlSettingsEditing.DescribeApi(on, false, new RemoteApiStatusSnapshot(RemoteApiState.Starting)));
        Assert.AreEqual("Listening on 127.0.0.1:8080.", ControlSettingsEditing.DescribeApi(on, false, new RemoteApiStatusSnapshot(RemoteApiState.Listening, "127.0.0.1:8080")));
        StringAssert.Contains(ControlSettingsEditing.DescribeApi(on, false, new RemoteApiStatusSnapshot(RemoteApiState.Listening, "0.0.0.0:8080")), "every network address");
        StringAssert.Contains(
            ControlSettingsEditing.DescribeApi(on, false, new RemoteApiStatusSnapshot(RemoteApiState.Failed, null, RemoteApiStatusSnapshot.PortInUse)),
            "another program uses port 8080");
        Assert.AreEqual(
            "Failed: IOException. The remote API is off.",
            ControlSettingsEditing.DescribeApi(on, false, new RemoteApiStatusSnapshot(RemoteApiState.Failed, null, "IOException")));
    }

    [TestMethod]
    public void C822_the_token_is_masked_until_revealed()
    {
        Assert.AreEqual(ControlSettingsEditing.MaskedToken, ControlSettingsEditing.TokenText(Token, revealed: false));
        Assert.AreEqual(Token, ControlSettingsEditing.TokenText(Token, revealed: true));
        Assert.AreEqual("Not created yet", ControlSettingsEditing.TokenText(null, revealed: true));
    }

    [TestMethod]
    public void C822_the_token_accessible_name_never_reads_the_mask()
    {
        Assert.AreEqual("Access token, hidden", ControlSettingsEditing.TokenAccessibleName(Token, revealed: false));
        Assert.AreEqual("Access token", ControlSettingsEditing.TokenAccessibleName(Token, revealed: true));
        Assert.AreEqual("Access token, not created yet", ControlSettingsEditing.TokenAccessibleName(null, revealed: false));
        StringAssert.DoesNotMatch(ControlSettingsEditing.TokenAccessibleName(Token, revealed: false), new System.Text.RegularExpressions.Regex("•"));
    }

    [TestMethod]
    public void C822_the_lan_warning_says_the_token_travels_unencrypted_over_http()
    {
        StringAssert.Contains(ControlSettingsEditing.LanWarning, "plain HTTP");
        StringAssert.Contains(ControlSettingsEditing.LanWarning, "unencrypted");
        StringAssert.Contains(ControlSettingsEditing.LanWarning, "Every route needs the access token");
        Assert.IsFalse(ControlSettingsEditing.LanWarning.Contains("need no token", StringComparison.Ordinal));
    }

    [TestMethod]
    public void C822_note_names_use_middle_c_as_c4()
    {
        Assert.AreEqual("C4 (60)", ControlSettingsEditing.NoteName(60));
        Assert.AreEqual("C-1 (0)", ControlSettingsEditing.NoteName(0));
        Assert.AreEqual("G9 (127)", ControlSettingsEditing.NoteName(127));
        Assert.AreEqual("200", ControlSettingsEditing.NoteName(200));
    }

    [TestMethod]
    public void C822_a_store_that_cannot_fail_reports_read_failed_false_by_default()
    {
        IControlSettingsStore store = new NeverFailingStore();

        Assert.IsFalse(store.ReadFailed);
    }

    private sealed class NeverFailingStore : IControlSettingsStore
    {
        public ControlSettings Current => ControlSettings.Default;

        public event EventHandler<ControlSettings>? Changed { add { } remove { } }

        public Task<ControlSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(ControlSettings settings, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<string> GetOrCreateApiTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token);

        public Task<string> RegenerateApiTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token);
    }
}
