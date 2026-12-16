namespace ChurchPresenter.Services.Support;

/// <summary>
/// Removes machine-local and runtime state from portable support JSON before export (cpsupport REQ-004, GUD-001, §4.5).
/// See I55. Gap: C328.
/// </summary>
internal static class SupportExportSanitizer
{
    /// <summary>
    /// Requires: <paramref name="json"/> is the UTF-8 bytes of one <c>Configurations/*.json</c> file.
    /// Ensures: returns bytes with every endpoint <c>nativeId</c> removed, every <c>mappings[].endpointIds</c> set to <c>[]</c>,
    /// and timer <c>displayValue</c>/running state removed; every other JSON value is unchanged; pure.
    /// </summary>
    public static byte[] Sanitize(string fileName, byte[] json) =>
        throw new NotImplementedException("Skeleton stub: SupportExportSanitizer.Sanitize.");
}
