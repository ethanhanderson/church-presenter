namespace ChurchPresenter.Services.Import;

/// <summary>
/// Saves an <see cref="ImportReport"/> for the operator (IMP-032).
/// </summary>
public static class ImportReportWriter
{
    /// <summary>
    /// Ensures: one line per entry in entry order: severity literal (<c>info</c>/<c>warning</c>/<c>skip</c>/<c>error</c>), code, message, locator.
    /// Ensures: the text has no source full path unless an entry locator holds one; output is UTF-8 when written to a file.
    /// </summary>
    public static string Format(ImportReport report) =>
        throw new NotImplementedException("Skeleton stub: import report text format (IMP-032).");
}
