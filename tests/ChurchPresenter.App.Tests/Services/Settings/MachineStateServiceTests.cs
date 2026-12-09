using System.Text.Json;

using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Settings;

[TestClass]
public sealed class MachineStateServiceTests
{
    [TestMethod]
    public async Task SaveAsync_excludes_portable_looks_from_machine_local_output_binding()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        var service = new MachineStateService(paths, NullLogger<MachineStateService>.Instance);

        service.UpdateOutputBinding(binding =>
        {
            binding.AudienceMonitorIds.Add("1");
            binding.ActiveLookId = OutputLookIds.Custom;
            binding.Looks.Add(new OutputLookDefinition { Id = OutputLookIds.Custom, Name = "Custom" });
        });

        await service.SaveAsync();

        string json = await File.ReadAllTextAsync(paths.GetMachineStatePath("OutputBinding"));
        using JsonDocument document = JsonDocument.Parse(json);

        Assert.IsTrue(document.RootElement.TryGetProperty("audienceMonitorIds", out _));
        Assert.IsTrue(document.RootElement.TryGetProperty("activeLookId", out _));
        Assert.IsFalse(document.RootElement.TryGetProperty("looks", out _), "Looks are portable support settings stored in Configurations/Output.json");
    }

    [TestMethod]
    public async Task SaveAsync_persists_machine_local_bindings_credentials_caches_and_diagnostics()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        var service = new MachineStateService(paths, NullLogger<MachineStateService>.Instance);

        service.UpdateDeviceBindings(bindings =>
        {
            bindings.AudioOutputDevices["main"] = "speakers-1";
            bindings.InspectorAudioOutputDeviceId = "headphones-1";
            bindings.VideoInputs.Add(new VideoInputBinding { InputId = "input-" + new string('a', 32), Name = "Camera 1", DeviceId = "camera-1" });
            bindings.CommunicationDeviceBindings["atem"] = "usb-1";
        });
        service.UpdateCredentials(credentials => credentials.CredentialRefsByIntegration["planning-center"] = "windows-credential://planning-center");
        service.UpdateCaches(caches =>
        {
            caches.MediaSearchRoots.Add("D:\\Media");
            caches.RecentRelinkHints.Add("D:\\Media\\song.mp4");
        });
        service.UpdateDiagnostics(diagnostics =>
        {
            diagnostics.LastKnownMonitorIds.Add("monitor-1");
            diagnostics.LastMessages.Add("Endpoint missing");
        });

        await service.SaveAsync();

        Assert.IsTrue(File.Exists(paths.GetMachineStatePath("DeviceBindings")));
        Assert.IsTrue(File.Exists(paths.GetMachineStatePath("Credentials")));
        Assert.IsTrue(File.Exists(paths.GetMachineStatePath("Caches")));
        Assert.IsTrue(File.Exists(paths.GetMachineStatePath("Diagnostics")));

        var loaded = new MachineStateService(paths, NullLogger<MachineStateService>.Instance);
        await loaded.LoadAsync();
        Assert.AreEqual("speakers-1", loaded.DeviceBindings.AudioOutputDevices["main"]);
        Assert.AreEqual("headphones-1", loaded.DeviceBindings.InspectorAudioOutputDeviceId);
        Assert.ContainsSingle(input => input.DeviceId == "camera-1" && input.Name == "Camera 1", loaded.DeviceBindings.VideoInputs);
        Assert.IsTrue(loaded.Credentials.CredentialRefsByIntegration.ContainsKey("planning-center"));
        Assert.ContainsSingle(rootPath => rootPath == "D:\\Media", loaded.Caches.MediaSearchRoots);
        Assert.ContainsSingle(id => id == "monitor-1", loaded.Diagnostics.LastKnownMonitorIds);
    }
}