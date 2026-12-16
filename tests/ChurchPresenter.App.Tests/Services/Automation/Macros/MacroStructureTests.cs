using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Show;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Source-scanning verifier for the macro folder. Enforces I167.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroStructureTests
{
    private static readonly string[] ConfigWriterTokens =
    [
        "ILayerStackService",
        "ISharedConfigService",
        "ISettingsService",
        "ICatalogService",
        "IPresentationCommitService",
        "IPresentationDocumentService",
        "ICpresDocumentService",
        "IShowControlsService",
    ];

    private static Dictionary<string, string> ReadMacroSourcesOutsideTheLibrary() =>
        ShowStructureTests.Read(".cs", Path.Combine("apps", "windows", "ChurchPresenter.Application", "Services", "Automation", "Macros"))
            .Where(source => !string.Equals(Path.GetFileName(source.Key), "MacroLibrary.cs", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(source => source.Key, source => source.Value);

    [TestMethod]
    public void I167_macro_sources_outside_the_library_write_no_configuration()
    {
        Dictionary<string, string> sources = ReadMacroSourcesOutsideTheLibrary();

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(ShowStructureTests.FindViolations(sources, ConfigWriterTokens), "only MacroLibrary.cs writes configuration (I167)");
    }

    [TestMethod]
    public void I167_detector_reports_a_config_writer_in_a_macro_handler()
    {
        var fake = new Dictionary<string, string> { ["MacroTimerHandler.cs"] = "private readonly ISharedConfigService _config;" };
        Assert.ContainsSingle(ShowStructureTests.FindViolations(fake, ConfigWriterTokens));

        // The deliberate break: a copy of the real scan input plus one injected line. The original files stay untouched.
        Dictionary<string, string> real = ReadMacroSourcesOutsideTheLibrary();
        Assert.IsEmpty(ShowStructureTests.FindViolations(real, ConfigWriterTokens), "the real input is clean before the break");
        var broken = new Dictionary<string, string>(real) { ["Injected.cs"] = "private readonly ISharedConfigService _config;" };
        Assert.ContainsSingle(ShowStructureTests.FindViolations(broken, ConfigWriterTokens));
    }
}
