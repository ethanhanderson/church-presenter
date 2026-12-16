using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Media;

/// <summary>Builds the real machine-state service over a temporary folder; the storage under test is never mocked.</summary>
internal static class DeviceSettingsTestSupport
{
    public static string NewRoot() =>
        Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));

    public static MachineStateService CreateMachineState(string root) =>
        new(TestContentPaths.Create(root), NullLogger<MachineStateService>.Instance);

    public static string BindingsPath(string root) =>
        TestContentPaths.Create(root).GetMachineStatePath("DeviceBindings");
}
