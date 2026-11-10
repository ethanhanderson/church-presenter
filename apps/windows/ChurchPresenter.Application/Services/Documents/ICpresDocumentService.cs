using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Documents;

/// <summary>
/// Facade over <see cref="ChurchPresenter.Core.Cpres.CpresBundleReader"/> and <see cref="ChurchPresenter.Core.Cpres.CpresBundleWriter"/> for dependency injection and testing.
/// </summary>
public interface ICpresDocumentService
{
    /// <summary>Opens a presentation folder or <c>.cpres</c> archive from disk.</summary>
    /// <param name="path">Path to the folder or archive file.</param>
    /// <returns>Parsed JSON and theme payloads.</returns>
    ParsedBundle Open(string path);

    /// <summary>Writes a presentation folder or <c>.cpres</c> archive atomically.</summary>
    /// <param name="path">Destination folder or archive path.</param>
    /// <param name="state">Content to serialize.</param>
    void Save(string path, BundleSaveState state);

    /// <summary>Rewrites a presentation into a <c>.cpres</c> package for portable export.</summary>
    void Export(string sourcePath, string destinationPath, CpresBundleExportOptions options);

    /// <summary>Unpacks a <c>.cpres</c> archive into a presentation folder.</summary>
    void UnpackToFolder(string archivePath, string folderPath);
}

/// <summary>
/// Default implementation that delegates to the core bundle reader and writer.
/// </summary>
public sealed class CpresDocumentService(ILogger<CpresDocumentService> logger) : ICpresDocumentService
{
    private readonly ILogger<CpresDocumentService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <inheritdoc />
    public ParsedBundle Open(string path)
    {
        _logger.LogTrace("Opening presentation storage {Path}.", path);
        return CpresStorage.Open(path);
    }

    /// <inheritdoc />
    public void Save(string path, BundleSaveState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _logger.LogTrace("Saving presentation storage {Path}.", path);
        CpresStorage.Save(path, state);
    }

    /// <inheritdoc />
    public void Export(string sourcePath, string destinationPath, CpresBundleExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger.LogTrace("Exporting presentation {Source} to {Destination}.", sourcePath, destinationPath);
        CpresBundleExporter.Export(sourcePath, destinationPath, options);
    }

    /// <inheritdoc />
    public void UnpackToFolder(string archivePath, string folderPath)
    {
        _logger.LogTrace("Unpacking presentation archive {Archive} to {Folder}.", archivePath, folderPath);
        CpresStorage.UnpackArchiveToFolder(archivePath, folderPath);
    }
}