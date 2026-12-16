using System.IO.Compression;

using ChurchPresenter.App.Tests.Services.Content;

namespace ChurchPresenter.App.Tests.Services.Support;

/// <summary>
/// <c>.cpsupport</c> contracts (cpsupport v1, administration §4). I50, I55, I58, I62, I63. Real temp roots, no mocks of the service.
/// </summary>
[TestClass]
public sealed class SupportPackageContractTests
{
    [TestMethod]
    public async Task S_REQ_008_a_destructive_import_without_opt_in_writes_nothing()
    {
        var source = await ContentRootFixture.CreateAsync();
        await File.WriteAllTextAsync(source.Paths.GetSharedConfigPath("Stage"), """{"schemaVersion":1,"marker":"incoming"}""");
        var package = ContentRootFixture.NewTempPath(".cpsupport");
        await source.NewSupportService().ExportAsync(package);
        var target = await ContentRootFixture.CreateAsync();
        var stagePath = target.Paths.GetSharedConfigPath("Stage");
        await File.WriteAllTextAsync(stagePath, """{"schemaVersion":1,"marker":"local"}""");

        var act = () => target.NewSupportService().ImportAsync(package);

        await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Contains("local", (await File.ReadAllTextAsync(stagePath)));
        Assert.DoesNotContain(e => e.Kind == ContentChangeKind.PackageImportCompleted, target.Events);
    }

    [TestMethod]
    public async Task S_AC_004_a_file_missing_locally_is_added_under_Configurations()
    {
        var source = await ContentRootFixture.CreateAsync();
        await File.WriteAllTextAsync(source.Paths.GetSharedConfigPath("Timers"), """{"timers":[]}""");
        var package = ContentRootFixture.NewTempPath(".cpsupport");
        await source.NewSupportService().ExportAsync(package);
        var target = await ContentRootFixture.CreateAsync();

        var preview = await target.NewSupportService().PreviewImportAsync(package);
        await target.NewSupportService().ImportAsync(package, new SupportPackageImportOptions { AllowDestructiveReplace = true });

        Assert.Contains(c => c.Path == "Configurations/Timers.json" && c.Kind == SupportPackageChangeKind.Add, preview.Changes);
        Assert.IsTrue(File.Exists(target.Paths.GetSharedConfigPath("Timers")));
    }

    [TestMethod]
    public async Task I62_an_entry_that_escapes_Configurations_is_rejected_and_nothing_is_written_outside()
    {
        var source = await ContentRootFixture.CreateAsync();
        var package = ContentRootFixture.NewTempPath(".cpsupport");
        await source.NewSupportService().ExportAsync(package);
        var manifest = ContentRootFixture.ReadEntry(package, "manifest.json")
            .Replace("\"files\": [", "\"files\": [{\"path\":\"Configurations/../evil.json\",\"sha256\":\"" + new string('0', 64) + "\"},");
        var hostile = ContentRootFixture.WithReplacedEntry(package, "manifest.json", manifest);
        var target = await ContentRootFixture.CreateAsync();

        var act = () => target.NewSupportService().ImportAsync(hostile, new SupportPackageImportOptions { AllowDestructiveReplace = true });

        await Assert.ThrowsAsync<Exception>(act);
        Assert.IsFalse(File.Exists(Path.Combine(target.Root, "evil.json")));
    }

    [TestMethod]
    public async Task I50_export_holds_no_MachineState_entry_even_when_machine_state_files_exist()
    {
        var f = await ContentRootFixture.CreateAsync();
        var machine = f.NewMachineState();
        machine.UpdateOutputBinding(b => b.AudienceMonitorIds.Add("\\\\.\\DISPLAY7"));
        await machine.SaveAsync();
        var package = ContentRootFixture.NewTempPath(".cpsupport");

        await f.NewSupportService().ExportAsync(package);

        Assert.IsNotEmpty(ContentRootFixture.EntryNames(package));
        Assert.IsTrue(ContentRootFixture.EntryNames(package).All(n => n == "manifest.json" || n.StartsWith("Configurations/", StringComparison.Ordinal)));
        using var zip = ZipFile.OpenRead(package);
        foreach (var entry in zip.Entries)
            Assert.DoesNotContain("DISPLAY7", new StreamReader(entry.Open()).ReadToEnd());
    }

    [TestMethod]
    [Ignore("Gap C301 (HIGH): files[].sha256 is never compared with the entry bytes on import.")]
    public async Task S_SEC_001_a_tampered_entry_previews_as_conflict_and_is_never_applied()
    {
        var source = await ContentRootFixture.CreateAsync();
        await File.WriteAllTextAsync(source.Paths.GetSharedConfigPath("Timers"), """{"timers":[]}""");
        var package = ContentRootFixture.NewTempPath(".cpsupport");
        await source.NewSupportService().ExportAsync(package);
        var tampered = ContentRootFixture.WithReplacedEntry(package, "Configurations/Timers.json", """{"timers":["evil"]}""");
        var target = await ContentRootFixture.CreateAsync();

        var preview = await target.NewSupportService().PreviewImportAsync(tampered);
        try { await target.NewSupportService().ImportAsync(tampered, new SupportPackageImportOptions { AllowDestructiveReplace = true }); }
        catch (InvalidDataException) { }

        Assert.Contains(c => c.Path == "Configurations/Timers.json" && c.Kind == SupportPackageChangeKind.Conflict, preview.Changes);
        Assert.IsFalse(File.Exists(target.Paths.GetSharedConfigPath("Timers")));
    }

    [TestMethod]
    [Ignore("Gap C302 (HIGH): SupportPackageService.ExportAsync writes the destination in place, so a cancelled export truncates it.")]
    public async Task I63_a_failed_export_leaves_the_old_package_byte_identical()
    {
        var f = await ContentRootFixture.CreateAsync();
        await File.WriteAllTextAsync(f.Paths.GetSharedConfigPath("Timers"), """{"timers":[]}""");
        var package = ContentRootFixture.NewTempPath(".cpsupport");
        await f.NewSupportService().ExportAsync(package);
        var before = await File.ReadAllBytesAsync(package);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var act = () => f.NewSupportService().ExportAsync(package, cancellationToken: cancelled.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(act);
        Assert.AreSequenceEqual(before, (await File.ReadAllBytesAsync(package)));
    }

    [TestMethod]
    public async Task I55_export_never_contains_integration_credentials()
    {
        var f = await ContentRootFixture.CreateAsync();
        var shared = f.NewSharedConfig();
        await shared.LoadAsync();
        await File.WriteAllTextAsync(f.Paths.GetSharedConfigPath("Integrations"), """{"publishableKey":"pk-live-SECRET"}""");
        await shared.SaveAsync();
        var package = ContentRootFixture.NewTempPath(".cpsupport");

        await f.NewSupportService().ExportAsync(package);

        using var zip = ZipFile.OpenRead(package);
        foreach (var entry in zip.Entries)
            Assert.DoesNotContain("pk-live-SECRET", new StreamReader(entry.Open()).ReadToEnd());
    }

    [TestMethod]
    [Ignore("Gap C320: replaceMissingFiles deletes local Configurations files that the package does not list.")]
    public async Task S_4_2_replaceMissingFiles_never_deletes_a_local_file()
    {
        var source = await ContentRootFixture.CreateAsync();
        var package = ContentRootFixture.NewTempPath(".cpsupport");
        await source.NewSupportService().ExportAsync(package, new SupportPackageExportOptions { ReplaceMissingFilesOnImport = true });
        var target = await ContentRootFixture.CreateAsync();
        var local = target.Paths.GetSharedConfigPath("LocalOnly");
        await File.WriteAllTextAsync(local, "{}");

        await target.NewSupportService().ImportAsync(package, new SupportPackageImportOptions { AllowDestructiveReplace = true });

        Assert.IsTrue(File.Exists(local));
    }
}
