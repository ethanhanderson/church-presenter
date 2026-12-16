using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.App.Tests.Services.Media;

[TestClass]
public sealed class ConfiguredVideoInputCatalogTests
{
    private sealed class FakeCaptureDevices(params string[] ids) : IVideoCaptureDeviceCatalog
    {
        public Task<IReadOnlyList<DeviceOption>> GetCaptureDevicesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<DeviceOption>>([.. ids.Select(id => new DeviceOption(id, "Device " + id, false))]);
    }

    private static VideoInputSettingsService NewSettings() =>
        new(DeviceSettingsTestSupport.CreateMachineState(DeviceSettingsTestSupport.NewRoot()));

    private static async Task<VideoInputSettingsService> CreateSettingsAsync()
    {
        var settings = NewSettings();
        await settings.LoadAsync(CancellationToken.None);
        return settings;
    }

    [TestMethod]
    public async Task No_configured_inputs_gives_an_empty_list()
    {
        var catalog = new ConfiguredVideoInputCatalog(await CreateSettingsAsync(), new FakeCaptureDevices("usb-1"));

        Assert.IsEmpty(await catalog.GetInputsAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Each_input_maps_in_configured_order_with_Ready_when_the_device_is_present()
    {
        var settings = await CreateSettingsAsync();
        var a = await settings.AddAsync("Front", CancellationToken.None);
        var b = await settings.AddAsync("Back", CancellationToken.None);
        await settings.SetDeviceAsync(a.InputId, "usb-1", CancellationToken.None);
        await settings.SetDeviceAsync(b.InputId, "usb-2", CancellationToken.None);
        var catalog = new ConfiguredVideoInputCatalog(settings, new FakeCaptureDevices("usb-2", "usb-1"));

        var inputs = await catalog.GetInputsAsync(CancellationToken.None);

        Assert.HasCount(2, inputs);
        Assert.AreEqual(a.InputId, inputs[0].InputId);
        Assert.AreEqual("Front", inputs[0].DisplayName);
        Assert.AreEqual("usb-1", inputs[0].SourceIdentifier);
        Assert.AreEqual(LiveVideoTransportKind.UsbCapture, inputs[0].TransportKind);
        Assert.AreEqual(LiveVideoInputHealth.Ready, inputs[0].Health);
        Assert.AreEqual(b.InputId, inputs[1].InputId);
        Assert.AreEqual(LiveVideoInputHealth.Ready, inputs[1].Health);
    }

    [TestMethod]
    public async Task A_null_device_is_Missing_and_stays_listed()
    {
        var settings = await CreateSettingsAsync();
        var added = await settings.AddAsync("Cam", CancellationToken.None);
        var catalog = new ConfiguredVideoInputCatalog(settings, new FakeCaptureDevices("usb-1"));

        var input = Assert.ContainsSingle(await catalog.GetInputsAsync(CancellationToken.None));

        Assert.AreEqual(added.InputId, input.InputId);
        Assert.IsNull(input.SourceIdentifier);
        Assert.AreEqual(LiveVideoInputHealth.Missing, input.Health);
    }

    [TestMethod]
    public async Task A_device_that_is_not_present_is_Missing_and_keeps_its_id()
    {
        var settings = await CreateSettingsAsync();
        var added = await settings.AddAsync("Cam", CancellationToken.None);
        await settings.SetDeviceAsync(added.InputId, "gone", CancellationToken.None);
        var catalog = new ConfiguredVideoInputCatalog(settings, new FakeCaptureDevices());

        var input = Assert.ContainsSingle(await catalog.GetInputsAsync(CancellationToken.None));

        Assert.AreEqual("gone", input.SourceIdentifier);
        Assert.AreEqual(LiveVideoInputHealth.Missing, input.Health);
    }

    [TestMethod]
    public void Null_arguments_are_rejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ConfiguredVideoInputCatalog(null!, new FakeCaptureDevices()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ConfiguredVideoInputCatalog(NewSettings(), null!));
    }
}
