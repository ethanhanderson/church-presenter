using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Services.Output.Screens;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.TestSupport;

/// <summary>
/// Real <see cref="ScreenConfigurationService"/> and <see cref="OutputTopologyService"/> over temp-dir settings services
/// and a settable display list. The legacy monitor ids seed Main and Stage on first read, like a first launch.
/// </summary>
internal sealed class TopologyFixture
{
    public TopologyFixture(IReadOnlyList<MonitorInfoDto> displays, IEnumerable<string>? legacyAudienceIds = null, IEnumerable<string>? legacyStageIds = null)
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Configurations"));
        IContentDirectoryService paths = TestContentPaths.Create(root);
        Shared = new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance);
        Machine = new MachineStateService(paths, NullLogger<MachineStateService>.Instance);
        Machine.UpdateOutputBinding(binding =>
        {
            binding.AudienceMonitorIds = [.. legacyAudienceIds ?? []];
            binding.StageMonitorIds = [.. legacyStageIds ?? []];
        });
        Displays = new FakeLocalDisplayCatalogService([.. displays]);
        Screens = new ScreenConfigurationService(Shared, Machine, Displays);
        Topology = new OutputTopologyService(Screens, Displays);
    }

    public SharedConfigService Shared { get; }

    public MachineStateService Machine { get; }

    public FakeLocalDisplayCatalogService Displays { get; }

    public ScreenConfigurationService Screens { get; }

    public OutputTopologyService Topology { get; }
}
