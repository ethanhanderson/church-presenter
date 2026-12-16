using System.Reflection;

using ChurchPresenter.App.Tests.Services.Content;

namespace ChurchPresenter.App.Tests.Services.Settings;

/// <summary>
/// Settings storage classes and repository contracts (administration REQ-ADM-001..006). I50, I65, I66, I67.
/// </summary>
[TestClass]
public sealed class SettingsStorageContractTests
{
    /// <summary>Records stored as <c>Configurations/{Name}.json</c> by <see cref="SharedConfigService"/>.</summary>
    private static readonly Type[] ConfigurationsRecords =
    {
        typeof(OutputConfig), typeof(ShowConfig), typeof(StageConfig), typeof(EditorConfig), typeof(ReflowConfig),
        typeof(AppearanceConfig), typeof(LibraryManagementConfig), typeof(SupportConfig),
    };

    /// <summary>Records stored under <c>MachineState/</c> by <see cref="MachineStateService"/> and the content-root binding.</summary>
    private static readonly Type[] MachineStateRecords =
    {
        typeof(ContentRootBinding), typeof(OutputBinding), typeof(RecentFilesState), typeof(UpdatesState), typeof(DeviceBindingsState),
        typeof(CredentialsState), typeof(CacheState), typeof(DiagnosticsState), typeof(SettingsHealthSnapshot),
    };

    [TestMethod]
    public void I66_every_persisted_settings_record_declares_exactly_one_portability_class()
    {
        var records = ConfigurationsRecords.Concat(MachineStateRecords).Append(typeof(WorkspaceDto));

        Assert.IsEmpty(records.Where(t => t.GetCustomAttributes<PortabilityAttribute>(inherit: false).Count() != 1), "every settings file record declares one PortabilityClass (REQ-ADM-001)");
    }

    [TestMethod]
    public void I66_detector_reports_a_record_without_a_class()
    {
        Assert.IsEmpty(typeof(MigrationLastRun).GetCustomAttributes<PortabilityAttribute>(inherit: false), "the check above must be able to fail: this record is not in the declared set");
    }

    [TestMethod]
    public void I50_MachineState_records_are_machine_bindings_or_caches_only()
    {
        Assert.IsNotEmpty(MachineStateRecords.Select(t => t.GetCustomAttribute<PortabilityAttribute>()!.Value));
        Assert.IsTrue(MachineStateRecords.Select(t => t.GetCustomAttribute<PortabilityAttribute>()!.Value).All(c => c == PortabilityClass.MachineBinding || c == PortabilityClass.Cache));
    }

    [TestMethod]
    [Ignore("Gap C329: Configurations/ (exported in .cpsupport) still stores Editor and Appearance (UserUi).")]
    public void I66_Configurations_holds_only_PortableShow_records()
    {
        Assert.IsEmpty(ConfigurationsRecords.Where(t => t.GetCustomAttribute<PortabilityAttribute>()!.Value != PortabilityClass.PortableShow));
    }

    [TestMethod]
    public async Task I67_shared_config_save_is_visible_to_a_fresh_instance_and_writes_no_MachineState()
    {
        var f = await ContentRootFixture.CreateAsync();
        var shared = f.NewSharedConfig();
        await shared.LoadAsync();
        shared.UpdateOutput(o => o.LogicalScreens.Add(new LogicalScreenDefinition { Id = "screen-a", Name = "Main", Kind = "audience" }));
        var machineDir = f.Paths.GetMachineStateDirectory();
        var machineFilesBefore = Directory.Exists(machineDir) ? Directory.GetFiles(machineDir).Length : 0;

        await shared.SaveAsync();

        var fresh = f.NewSharedConfig();
        await fresh.LoadAsync();
        Assert.ContainsSingle(s => s.Id == "screen-a" && s.Name == "Main", fresh.Output.LogicalScreens);
        Assert.AreEqual(machineFilesBefore, (Directory.Exists(machineDir) ? Directory.GetFiles(machineDir).Length : 0));
    }

    [TestMethod]
    public async Task I67_machine_state_save_is_visible_to_a_fresh_instance_and_stays_out_of_the_content_root()
    {
        var f = await ContentRootFixture.CreateAsync();
        var machine = f.NewMachineState();
        await machine.LoadAsync();
        machine.UpdateOutputBinding(b => b.AudienceMonitorIds.Add("monitor-9"));

        await machine.SaveAsync();

        var fresh = f.NewMachineState();
        await fresh.LoadAsync();
        Assert.Contains("monitor-9", fresh.OutputBinding.AudienceMonitorIds);
        Assert.DoesNotContain(p => File.ReadAllText(p).Contains("monitor-9"), Directory.GetFiles(f.Root, "*.json", SearchOption.AllDirectories)
            .Where(p => !p.StartsWith(f.Paths.GetAppDataDirectory(), StringComparison.OrdinalIgnoreCase)), "I50: no machine binding under the content root");
    }

    [TestMethod]
    public void I65_the_Configurations_folder_takes_no_library_parameter()
    {
        Assert.IsEmpty(typeof(IContentDirectoryService).GetMethod(nameof(IContentDirectoryService.GetConfigurationsDirectory))!
            .GetParameters(), "support configuration is workspace-global (P-H-7)");
        Assert.DoesNotContain(p => p.Name != null && p.Name.Contains("library", StringComparison.OrdinalIgnoreCase), typeof(ISharedConfigService).GetMethods().SelectMany(m => m.GetParameters()));
    }
}
