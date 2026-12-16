using ChurchPresenter.Core.Cpres;
using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="ICpresDocumentService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeCpresDocumentService : ICpresDocumentService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<string, ParsedBundle>? OpenHandler { get; set; }

    public List<string> OpenCalls { get; } = [];

    public ParsedBundle Open(string path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Open));
            OpenCalls.Add(path);
        }

        return OpenHandler is { } handler ? handler(path) : default!;
    }

    public Action<string, BundleSaveState>? SaveHandler { get; set; }

    public List<(string Path, BundleSaveState State)> SaveCalls { get; } = [];

    public void Save(string path, BundleSaveState state)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Save));
            SaveCalls.Add((path, state));
        }

        SaveHandler?.Invoke(path, state);
    }

    public Action<string, string, CpresBundleExportOptions>? ExportHandler { get; set; }

    public List<(string SourcePath, string DestinationPath, CpresBundleExportOptions Options)> ExportCalls { get; } = [];

    public void Export(string sourcePath, string destinationPath, CpresBundleExportOptions options)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Export));
            ExportCalls.Add((sourcePath, destinationPath, options));
        }

        ExportHandler?.Invoke(sourcePath, destinationPath, options);
    }

    public Action<string, string>? UnpackToFolderHandler { get; set; }

    public List<(string ArchivePath, string FolderPath)> UnpackToFolderCalls { get; } = [];

    public void UnpackToFolder(string archivePath, string folderPath)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UnpackToFolder));
            UnpackToFolderCalls.Add((archivePath, folderPath));
        }

        UnpackToFolderHandler?.Invoke(archivePath, folderPath);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            OpenCalls.Clear();
            SaveCalls.Clear();
            ExportCalls.Clear();
            UnpackToFolderCalls.Clear();
        }
    }
}
