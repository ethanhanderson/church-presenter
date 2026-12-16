using System.Text.RegularExpressions;

namespace ChurchPresenter.App.Tests.Services.Media;

[TestClass]
public sealed class VideoInputSettingsServiceTests
{
    private static VideoInputSettingsService Create(string root) =>
        new(DeviceSettingsTestSupport.CreateMachineState(root));

    private static async Task<VideoInputSettingsService> CreateLoadedAsync(string root)
    {
        var svc = Create(root);
        await svc.LoadAsync(CancellationToken.None);
        return svc;
    }

    [TestMethod]
    public async Task Inputs_is_empty_before_and_after_loading_a_missing_file()
    {
        var svc = Create(DeviceSettingsTestSupport.NewRoot());
        Assert.IsEmpty(svc.Inputs);

        await svc.LoadAsync(CancellationToken.None);

        Assert.IsEmpty(svc.Inputs);
    }

    [TestMethod]
    public async Task AddAsync_creates_a_logical_id_with_no_device_and_persists_it()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = await CreateLoadedAsync(root);

        var added = await svc.AddAsync("  Camera 1  ", CancellationToken.None);

        Assert.IsTrue(Regex.IsMatch(added.InputId, "^input-[0-9a-f]{32}$"), added.InputId);
        Assert.AreEqual("Camera 1", added.Name);
        Assert.IsNull(added.DeviceId);
        var reloaded = await CreateLoadedAsync(root);
        var stored = Assert.ContainsSingle(reloaded.Inputs);
        Assert.AreEqual(added.InputId, stored.InputId);
        Assert.AreEqual("Camera 1", stored.Name);
    }

    [TestMethod]
    public async Task AddAsync_gives_each_input_a_new_id_and_keeps_the_order_added()
    {
        var svc = await CreateLoadedAsync(DeviceSettingsTestSupport.NewRoot());

        var a = await svc.AddAsync("B", CancellationToken.None);
        var b = await svc.AddAsync("A", CancellationToken.None);

        Assert.AreNotEqual(a.InputId, b.InputId);
        CollectionAssert.AreEqual(new[] { a.InputId, b.InputId }, svc.Inputs.Select(i => i.InputId).ToArray());
    }

    [TestMethod]
    public async Task AddAsync_with_a_blank_name_uses_the_first_unused_Input_number()
    {
        var svc = await CreateLoadedAsync(DeviceSettingsTestSupport.NewRoot());

        var first = await svc.AddAsync("", CancellationToken.None);
        var second = await svc.AddAsync("   ", CancellationToken.None);
        await svc.AddAsync("Input 4", CancellationToken.None);
        var third = await svc.AddAsync("", CancellationToken.None);
        await svc.RemoveAsync(first.InputId, CancellationToken.None);
        var reused = await svc.AddAsync("", CancellationToken.None);

        Assert.AreEqual("Input 1", first.Name);
        Assert.AreEqual("Input 2", second.Name);
        Assert.AreEqual("Input 3", third.Name);
        Assert.AreEqual("Input 1", reused.Name);
    }

    [TestMethod]
    public async Task RenameAsync_trims_keeps_the_id_and_persists()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = await CreateLoadedAsync(root);
        var added = await svc.AddAsync("Old", CancellationToken.None);

        await svc.RenameAsync(added.InputId, "  Stage Cam ", CancellationToken.None);

        var reloaded = await CreateLoadedAsync(root);
        var stored = Assert.ContainsSingle(reloaded.Inputs);
        Assert.AreEqual(added.InputId, stored.InputId);
        Assert.AreEqual("Stage Cam", stored.Name);
    }

    [TestMethod]
    public async Task RenameAsync_with_a_blank_name_becomes_Input_N()
    {
        var svc = await CreateLoadedAsync(DeviceSettingsTestSupport.NewRoot());
        await svc.AddAsync("Input 1", CancellationToken.None);
        var second = await svc.AddAsync("Other", CancellationToken.None);

        await svc.RenameAsync(second.InputId, " ", CancellationToken.None);

        Assert.AreEqual("Input 2", svc.Inputs[1].Name);
    }

    [TestMethod]
    public async Task SetDeviceAsync_stores_the_device_and_null_clears_it()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = await CreateLoadedAsync(root);
        var added = await svc.AddAsync("Cam", CancellationToken.None);

        await svc.SetDeviceAsync(added.InputId, "usb-1", CancellationToken.None);
        Assert.AreEqual("usb-1", (await CreateLoadedAsync(root)).Inputs[0].DeviceId);

        await svc.SetDeviceAsync(added.InputId, null, CancellationToken.None);
        Assert.IsNull((await CreateLoadedAsync(root)).Inputs[0].DeviceId);
    }

    [TestMethod]
    public async Task RemoveAsync_removes_only_that_input()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = await CreateLoadedAsync(root);
        var a = await svc.AddAsync("A", CancellationToken.None);
        var b = await svc.AddAsync("B", CancellationToken.None);

        await svc.RemoveAsync(a.InputId, CancellationToken.None);

        var reloaded = await CreateLoadedAsync(root);
        Assert.AreEqual(b.InputId, Assert.ContainsSingle(reloaded.Inputs).InputId);
    }

    [TestMethod]
    public async Task An_unknown_input_id_is_a_no_op_and_raises_nothing()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = await CreateLoadedAsync(root);
        await svc.AddAsync("A", CancellationToken.None);
        int raised = 0;
        svc.Changed += (_, _) => raised++;

        await svc.RenameAsync("input-unknown", "X", CancellationToken.None);
        await svc.SetDeviceAsync("input-unknown", "usb-1", CancellationToken.None);
        await svc.RemoveAsync("input-unknown", CancellationToken.None);

        Assert.AreEqual(0, raised);
        Assert.AreEqual("A", Assert.ContainsSingle(svc.Inputs).Name);
    }

    [TestMethod]
    public async Task Changed_is_raised_after_each_save_and_not_by_LoadAsync()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = Create(root);
        int raised = 0;
        svc.Changed += (_, _) => raised++;

        await svc.LoadAsync(CancellationToken.None);
        Assert.AreEqual(0, raised);

        var added = await svc.AddAsync("A", CancellationToken.None);
        await svc.RenameAsync(added.InputId, "B", CancellationToken.None);
        await svc.SetDeviceAsync(added.InputId, "usb-1", CancellationToken.None);
        await svc.RemoveAsync(added.InputId, CancellationToken.None);

        Assert.AreEqual(4, raised);
    }

    [TestMethod]
    public async Task A_returned_input_is_a_copy_so_a_caller_edit_does_not_change_the_stored_input()
    {
        var svc = await CreateLoadedAsync(DeviceSettingsTestSupport.NewRoot());
        var added = await svc.AddAsync("A", CancellationToken.None);

        added.Name = "Hacked";
        added.DeviceId = "x";

        Assert.AreEqual("A", svc.Inputs[0].Name);
        Assert.IsNull(svc.Inputs[0].DeviceId);
    }

    [TestMethod]
    public async Task Device_ids_are_stored_in_DeviceBindings_only()
    {
        string root = DeviceSettingsTestSupport.NewRoot();
        var svc = await CreateLoadedAsync(root);
        var added = await svc.AddAsync("A", CancellationToken.None);
        await svc.SetDeviceAsync(added.InputId, "usb-unique-id", CancellationToken.None);

        string[] holders = [.. Directory.GetFiles(root, "*.json", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("usb-unique-id"))];

        Assert.AreEqual(DeviceSettingsTestSupport.BindingsPath(root), Assert.ContainsSingle(holders));
    }
}
