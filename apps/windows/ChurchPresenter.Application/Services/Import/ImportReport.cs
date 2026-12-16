namespace ChurchPresenter.Services.Import;

/// <summary>
/// Structured import log: warnings, skipped items, and errors with stable reason codes.
/// Ensures: entries keep insertion order; codes come from <see cref="ImportSkipCodes"/> (IMP-050).
/// Requires: code and message are not blank (throws before any change).
/// Saved as text by <see cref="ImportReportWriter.Format"/> (IMP-032).
/// </summary>
public sealed class ImportReport
{
    private readonly List<ImportReportEntry> _entries = [];

    public IReadOnlyList<ImportReportEntry> Entries => _entries;

    public int WarningCount => _entries.Count(static entry => entry.Severity == ImportReportSeverity.Warning);

    public int SkipCount => _entries.Count(static entry => entry.Severity == ImportReportSeverity.Skip);

    public int ErrorCount => _entries.Count(static entry => entry.Severity == ImportReportSeverity.Error);

    public void AddInfo(string code, string message, string? locator = null, string? sourceId = null) =>
        Add(ImportReportSeverity.Info, code, message, locator, sourceId);

    public void AddWarning(string code, string message, string? locator = null, string? sourceId = null) =>
        Add(ImportReportSeverity.Warning, code, message, locator, sourceId);

    public void AddSkip(string code, string message, string? locator = null, string? sourceId = null) =>
        Add(ImportReportSeverity.Skip, code, message, locator, sourceId);

    public void AddError(string code, string message, string? locator = null, string? sourceId = null) =>
        Add(ImportReportSeverity.Error, code, message, locator, sourceId);

    public bool HasCode(string code) =>
        _entries.Any(entry => string.Equals(entry.Code, code, StringComparison.Ordinal));

    private void Add(
        ImportReportSeverity severity,
        string code,
        string message,
        string? locator,
        string? sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        _entries.Add(new ImportReportEntry(severity, code, message, locator, sourceId));
    }
}

public enum ImportReportSeverity
{
    Info,
    Warning,
    Skip,
    Error,
}

public sealed record ImportReportEntry(
    ImportReportSeverity Severity,
    string Code,
    string Message,
    string? Locator,
    string? SourceId = null);
