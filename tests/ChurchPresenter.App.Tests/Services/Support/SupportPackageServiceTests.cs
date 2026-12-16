using System.IO.Compression;

using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Support;

[TestClass]
public sealed class SupportPackageServiceTests
{
    [TestMethod]
    public async Task ExportAsync_packages_configurations_without_machine_state()
    {
        string root = CreateRoot();
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        var sharedConfig = new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance);
        sharedConfig.UpdateOutput(output =>
        {
            output.Looks.Add(new OutputLookDefinition { Id = OutputLookIds.Custom, Name = "Custom" });
        });
        await sharedConfig.SaveAsync();

        var machineState = new MachineStateService(paths, NullLogger<MachineStateService>.Instance);
        machineState.UpdateOutputBinding(binding => binding.AudienceMonitorIds.Add("monitor-1"));
        await machineState.SaveAsync();

        string packagePath = Path.Combine(root, "support.cpsupport");
        var service = new SupportPackageService(paths);
        await service.ExportAsync(packagePath);

        using var archive = ZipFile.OpenRead(packagePath);
        Assert.IsNotNull(archive.GetEntry("Configurations/Output.json"));
        Assert.IsNotNull(archive.GetEntry("Configurations/Show.json"));
        Assert.DoesNotContain(entry => entry.FullName.StartsWith("MachineState/", StringComparison.OrdinalIgnoreCase), archive.Entries);
    }

    [TestMethod]
    public async Task PreviewImportAsync_reports_destructive_replaces_and_import_requires_opt_in()
    {
        string sourceRoot = CreateRoot();
        var sourcePaths = TestContentPaths.Create(sourceRoot);
        await sourcePaths.EnsureDocumentsLayoutAsync();
        await File.WriteAllTextAsync(sourcePaths.GetSharedConfigPath("Show"), """{"schemaVersion":3,"defaultCenterView":"media"}""");
        string packagePath = Path.Combine(sourceRoot, "support.cpsupport");
        await new SupportPackageService(sourcePaths).ExportAsync(packagePath);

        string importRoot = CreateRoot();
        var importPaths = TestContentPaths.Create(importRoot);
        await importPaths.EnsureDocumentsLayoutAsync();
        await File.WriteAllTextAsync(importPaths.GetSharedConfigPath("Show"), """{"schemaVersion":3,"defaultCenterView":"slides"}""");
        var importer = new SupportPackageService(importPaths);

        SupportPackagePreview preview = await importer.PreviewImportAsync(packagePath);

        Assert.Contains(change =>
            change.Kind == SupportPackageChangeKind.Replace
            && change.Path == "Configurations/Show.json"
            && change.IsDestructive, preview.Changes);
        Func<Task> blockedImport = () => importer.ImportAsync(packagePath);
        await Assert.ThrowsAsync<InvalidOperationException>(blockedImport);

        await importer.ImportAsync(packagePath, new SupportPackageImportOptions { AllowDestructiveReplace = true });

        string importedShow = await File.ReadAllTextAsync(importPaths.GetSharedConfigPath("Show"));
        Assert.Contains("media", importedShow);
    }

    [TestMethod]
    public async Task PreviewImportAsync_warns_and_skips_machine_state_entries()
    {
        string root = CreateRoot();
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        await File.WriteAllTextAsync(paths.GetSharedConfigPath("Show"), """{"schemaVersion":3}""");
        string packagePath = Path.Combine(root, "support.cpsupport");
        var service = new SupportPackageService(paths);
        await service.ExportAsync(packagePath);

        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Update))
        {
            var entry = archive.CreateEntry("MachineState/OutputBinding.json");
            await using var stream = entry.Open();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync("""{"audienceMonitorIds":["not-portable"]}""");
        }

        SupportPackagePreview preview = await service.PreviewImportAsync(packagePath);

        Assert.Contains(change =>
            change.Kind == SupportPackageChangeKind.Warning
            && change.Path == "MachineState/OutputBinding.json"
            && !change.IsDestructive, preview.Changes);
    }

    private static string CreateRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}