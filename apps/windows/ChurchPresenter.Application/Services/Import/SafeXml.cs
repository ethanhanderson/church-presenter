using System.Xml;

namespace ChurchPresenter.Services.Import;

/// <summary>
/// The only XML reader factory for import (IMP-040). See I92: no other file under <c>Services/Import</c> may create an XML reader.
/// </summary>
public static class SafeXml
{
    /// <summary>
    /// Requires: <paramref name="stream"/> is readable; the caller disposes the reader.
    /// Ensures: <c>DtdProcessing.Prohibit</c>, <c>XmlResolver = null</c>, so an external entity never fetches a file or URL.
    /// Ensures: depth above <see cref="ImportLimits.MaxXmlDepth"/> throws <see cref="ImportLimitExceededException"/> with code <c>ParseDepth</c>.
    /// </summary>
    public static XmlReader Create(Stream stream, ImportLimits limits) =>
        throw new NotImplementedException("Skeleton stub: hardened XML reader (IMP-040, IMP-053).");
}

/// <summary>
/// Raised by safe readers when a source passes an <see cref="ImportLimits"/> cap. The importer turns it into one report entry.
/// </summary>
public sealed class ImportLimitExceededException(string code, string message) : Exception(message)
{
    /// <summary><c>ArchiveLimit</c>, <c>ParseDepth</c>, or <c>NestedZip</c>.</summary>
    public string Code { get; } = code;
}
