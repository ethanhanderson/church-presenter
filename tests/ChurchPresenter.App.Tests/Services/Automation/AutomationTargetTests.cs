using System.Text;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.App.Tests.Services.Show;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>Automation and control (AUT). Enforces I118, I119, I120, I126.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class AutomationTargetTests
{
    private static readonly string[] EdgeForbidden = { "Microsoft.UI", "LayerRouter", "CuePipelineRuntime", "new LiveCommandExecutor", "ProgramRenderService" };

    [TestMethod]
    public void I118_automation_and_administration_services_reach_live_state_only_through_the_dispatcher()
    {
        Dictionary<string, string> sources = ShowStructureTests.Read(".cs",
            Path.Combine("apps", "windows", "ChurchPresenter.Application", "Services", "Automation"),
            Path.Combine("apps", "windows", "ChurchPresenter.Application", "Services", "Administration"));

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(ShowStructureTests.FindViolations(sources, EdgeForbidden), "automation sources enqueue commands; they are not engines (I118)");
    }

    [TestMethod]
    public void I118_detector_reports_a_direct_router_call()
    {
        var sources = new Dictionary<string, string> { ["Adapter.cs"] = "_router = new LayerRouter();" };
        Assert.ContainsSingle(ShowStructureTests.FindViolations(sources, EdgeForbidden));
    }

    [TestMethod]
    public void I119_network_link_wire_records_address_targets_by_string_id_never_by_index()
    {
        foreach (Type wire in new[] { typeof(NetworkLinkCommand), typeof(NetworkLinkHello), typeof(TcpRequest) })
        {
            Assert.IsEmpty(wire.GetProperties().Where(p => p.Name.Contains("Index", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Position", StringComparison.OrdinalIgnoreCase)), $"{wire.Name} must not carry a list index (I119)");
        }

        Assert.AreEqual(typeof(string), typeof(NetworkLinkCommand).GetProperty(nameof(NetworkLinkCommand.TargetId))!.PropertyType);
    }

    [TestMethod]
    public void I120_api_listener_is_off_and_localhost_by_default()
    {
        ApiHostOptions options = new();

        Assert.IsFalse(options.Enabled);
        Assert.AreEqual(ApiBindMode.Localhost, options.BindMode);
        Assert.AreEqual(ApiBindMode.Localhost, Enum.GetValues<ApiBindMode>()[0], "default(ApiBindMode) must be loopback");
    }

    [TestMethod]
    public void I126_nested_macro_cycle_is_a_validation_error()
    {
        var macros = new Dictionary<string, MacroDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["a"] = new() { Id = "a", Actions = [new RunMacroAction("b") { Id = "a1" }] },
            ["b"] = new() { Id = "b", Actions = [new IfAction(new MacroCondition.LookActive("x"), [], [new RunMacroAction("a") { Id = "b2" }]) { Id = "b1" }] },
        };
        var catalog = new MacroCatalog(macros, [], 1);

        Assert.AreEqual(MacroValidationError.MacroCycle, new MacroValidator(new MacroActionHandlerRegistry([]), new FakeMacroReferenceCatalog()).Validate("a", catalog).Error, "a cycle through an Else branch is still a cycle");
        Assert.AreEqual(MacroValidationError.UnknownMacroId, new MacroValidator(new MacroActionHandlerRegistry([]), new FakeMacroReferenceCatalog()).Validate("missing", catalog).Error);
    }

    [TestMethod]
    [Ignore("Gap C634: no TCP line protocol yet")]
    public void AUT_tcp_line_waits_for_crlf_and_defaults_the_method_to_get()
    {
        byte[] partial = Encoding.UTF8.GetBytes("{\"url\":\"/v1/looks\"}");
        Assert.IsFalse(TcpLineProtocol.TryReadLine(partial, out _, out int consumedPartial));
        Assert.AreEqual(0, consumedPartial);

        byte[] full = Encoding.UTF8.GetBytes("{\"url\":\"/v1/looks\"}\r\n");
        Assert.IsTrue(TcpLineProtocol.TryReadLine(full, out TcpRequest? request, out int consumed));
        Assert.AreEqual(full.Length, consumed);
        Assert.AreEqual("GET", request!.Method);
    }

    [TestMethod]
    [Ignore("Gap C633: no MIDI mapping yet")]
    public void AUT_midi_note_out_of_range_is_a_no_op()
    {
        var map = new MidiIndexMap(StartNote: 60, CollectionId: "macros", ControlIndexOrder.LiveOrder, []);
        Assert.IsNull(new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty)).ResolveMidi(map, note: 10, intensity: 127));
    }

    [TestMethod]
    public void I161_stored_macro_actions_hold_ids_and_parameters_never_a_resolved_live_command()
    {
        Type[] kinds = typeof(MacroAction).Assembly.GetTypes()
            .Where(type => type.IsSealed && typeof(MacroAction).IsAssignableFrom(type))
            .ToArray();

        Assert.IsNotEmpty(kinds);
        foreach (Type kind in kinds)
        {
            Assert.IsEmpty(
                kind.GetProperties().Where(p => p.PropertyType == typeof(LiveCommand) || p.PropertyType == typeof(IReadOnlyList<LiveCommand>)),
                $"{kind.Name} must store ids, not a resolved LiveCommand (I161)");
        }
    }
}
