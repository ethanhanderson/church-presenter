namespace ChurchPresenter.App.Tests.Services.Media;

[TestClass]
public sealed class AudioOutputSettingsServiceTests
{
    [TestMethod]
    public void Current_is_the_Windows_default_for_both_before_LoadAsync()
    {
        var svc = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(DeviceSettingsTestSupport.NewRoot()));

        Assert.IsNotNull(svc.Current);
        Assert.IsNull(svc.Current.MainDeviceId);
        Assert.IsNull(svc.Current.InspectorDeviceId);
    }

    [TestMethod]
    public async Task LoadAsync_with_a_missing_file_gives_the_Windows_default_for_both()
    {
        var svc = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(DeviceSettingsTestSupport.NewRoot()));

        await svc.LoadAsync(CancellationToken.None);

        Assert.IsNull(svc.Current.MainDeviceId);
        Assert.IsNull(svc.Current.InspectorDeviceId);
    }

    [TestMethod]
    public async Task SetMainDeviceAsync_persists_to_DeviceBindings_and_a_new_service_loads_it()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));

        await svc.SetMainDeviceAsync("speakers-1", CancellationToken.None);

        Assert.AreEqual("speakers-1", svc.Current.MainDeviceId);
        Assert.IsTrue(File.Exists(DeviceSettingsTestSupport.BindingsPath(root)));
        var reloaded = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));
        await reloaded.LoadAsync(CancellationToken.None);
        Assert.AreEqual("speakers-1", reloaded.Current.MainDeviceId);
        Assert.IsNull(reloaded.Current.InspectorDeviceId);
    }

    [TestMethod]
    public async Task SetInspectorDeviceAsync_persists_only_the_inspector_id()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));

        await svc.SetInspectorDeviceAsync("headphones-1", CancellationToken.None);

        var reloaded = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));
        await reloaded.LoadAsync(CancellationToken.None);
        Assert.IsNull(reloaded.Current.MainDeviceId);
        Assert.AreEqual("headphones-1", reloaded.Current.InspectorDeviceId);
    }

    [TestMethod]
    public async Task A_null_device_id_returns_to_the_Windows_default()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));
        await svc.SetMainDeviceAsync("speakers-1", CancellationToken.None);

        await svc.SetMainDeviceAsync(null, CancellationToken.None);

        var reloaded = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));
        await reloaded.LoadAsync(CancellationToken.None);
        Assert.IsNull(reloaded.Current.MainDeviceId);
    }

    [TestMethod]
    public async Task A_stored_device_that_is_no_longer_present_is_kept_on_load()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var first = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));
        await first.SetMainDeviceAsync("unplugged-device", CancellationToken.None);

        var second = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));
        await second.LoadAsync(CancellationToken.None);
        await second.SetInspectorDeviceAsync("headphones-1", CancellationToken.None);

        Assert.AreEqual("unplugged-device", second.Current.MainDeviceId);
    }

    [TestMethod]
    public async Task Changed_is_raised_after_a_save_of_a_changed_selection_and_not_by_LoadAsync()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));
        int raised = 0;
        bool fileExistedWhenRaised = false;
        svc.Changed += (_, _) =>
        {
            raised++;
            fileExistedWhenRaised = File.Exists(DeviceSettingsTestSupport.BindingsPath(root));
        };

        await svc.LoadAsync(CancellationToken.None);
        Assert.AreEqual(0, raised, "LoadAsync does not raise Changed");

        await svc.SetMainDeviceAsync("speakers-1", CancellationToken.None);
        Assert.AreEqual(1, raised);
        Assert.IsTrue(fileExistedWhenRaised, "Changed is raised after the save, never before");

        await svc.SetMainDeviceAsync("speakers-1", CancellationToken.None);
        Assert.AreEqual(1, raised, "an unchanged selection does not raise Changed");

        await svc.SetInspectorDeviceAsync("headphones-1", CancellationToken.None);
        Assert.AreEqual(2, raised);
    }

    [TestMethod]
    public async Task Audio_ids_are_not_written_into_any_other_machine_state_file()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = new AudioOutputSettingsService(DeviceSettingsTestSupport.CreateMachineState(root));

        await svc.SetMainDeviceAsync("speakers-unique-id", CancellationToken.None);

        string[] holders = [.. Directory.GetFiles(root, "*.json", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("speakers-unique-id"))];
        Assert.AreEqual(DeviceSettingsTestSupport.BindingsPath(root), Assert.ContainsSingle(holders));
    }
}
