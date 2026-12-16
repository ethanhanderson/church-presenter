using ChurchPresenter.Models.Support;
using ChurchPresenter.Services.Support;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="ISupportPackageService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeSupportPackageService : ISupportPackageService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<string, SupportPackageExportOptions?, CancellationToken, Task>? ExportAsyncHandler { get; set; }

    public List<(string DestinationPath, SupportPackageExportOptions? Options, CancellationToken CancellationToken)> ExportAsyncCalls { get; } = [];

    public Task ExportAsync(string destinationPath, SupportPackageExportOptions? options = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ExportAsync));
            ExportAsyncCalls.Add((destinationPath, options, cancellationToken));
        }

        return ExportAsyncHandler is { } handler ? handler(destinationPath, options, cancellationToken) : Task.CompletedTask;
    }

    public Func<string, CancellationToken, Task<SupportPackagePreview>>? PreviewImportAsyncHandler { get; set; }

    public List<(string PackagePath, CancellationToken CancellationToken)> PreviewImportAsyncCalls { get; } = [];

    public Task<SupportPackagePreview> PreviewImportAsync(string packagePath, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(PreviewImportAsync));
            PreviewImportAsyncCalls.Add((packagePath, cancellationToken));
        }

        return PreviewImportAsyncHandler is { } handler ? handler(packagePath, cancellationToken) : Task.FromResult<SupportPackagePreview>(default!);
    }

    public Func<string, SupportPackageImportOptions?, CancellationToken, Task<SupportPackagePreview>>? ImportAsyncHandler { get; set; }

    public List<(string PackagePath, SupportPackageImportOptions? Options, CancellationToken CancellationToken)> ImportAsyncCalls { get; } = [];

    public Task<SupportPackagePreview> ImportAsync(string packagePath, SupportPackageImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ImportAsync));
            ImportAsyncCalls.Add((packagePath, options, cancellationToken));
        }

        return ImportAsyncHandler is { } handler ? handler(packagePath, options, cancellationToken) : Task.FromResult<SupportPackagePreview>(default!);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            ExportAsyncCalls.Clear();
            PreviewImportAsyncCalls.Clear();
            ImportAsyncCalls.Clear();
        }
    }
}
