using ChurchPresenter.Services.Output;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>Hand-written test double for <see cref="ILocalDisplayCatalogService"/> with a settable display list.</summary>
internal sealed class FakeLocalDisplayCatalogService(params MonitorInfoDto[] displays) : ILocalDisplayCatalogService
{
    /// <summary>The displays that <see cref="GetDisplays"/> returns.</summary>
    public IReadOnlyList<MonitorInfoDto> Displays { get; set; } = displays;

    public IReadOnlyList<MonitorInfoDto> GetDisplays() => Displays;

    /// <summary>Creates a monitor whose <c>DeviceKey</c> is <c>device-{index}</c>.</summary>
    public static MonitorInfoDto Monitor(int index, string? name = null, int width = 1920, int height = 1080) =>
        new(index, name ?? $"Display {index}", width, height, index * width, 0, index == 0, 60, DeviceKey: $"device-{index}");
}
