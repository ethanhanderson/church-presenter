namespace ChurchPresenter.Services.Import;

/// <summary>
/// Stable import report codes (IMP-050). See the media and import area of <c>REPO_MAP.md</c> and I90.
/// </summary>
public static class ImportSkipCodes
{
    public const string EmptySource = "EmptySource";
    public const string RtfNotSupported = "RtfNotSupported";
    public const string ChordsStripped = "ChordsStripped";
    public const string LegacyPptNotSupported = "LegacyPptNotSupported";
    public const string MissingPptxImage = "MissingPptxImage";
    public const string UnsupportedAnimation = "UnsupportedAnimation";
    public const string EncryptedOffice = "EncryptedOffice";
    public const string UnsupportedProPresenterVersion = "UnsupportedProPresenterVersion";
    public const string ZipSlip = "ZipSlip";
    public const string ArchiveLimit = "ArchiveLimit";
    public const string BlockedFileType = "BlockedFileType";
    public const string UnknownFormat = "UnknownFormat";
    public const string NestedZip = "NestedZip";
    public const string BinStructurePartial = "BinStructurePartial";
    public const string MacroMatchedByName = "MacroMatchedByName";
    public const string EncodingFallback = "EncodingFallback";
    public const string UnsupportedTable = "UnsupportedTable";
    public const string RtfImageSkipped = "RtfImageSkipped";
    public const string UnsupportedEffect = "UnsupportedEffect";
    public const string SkippedPartnerDataLink = "SkippedPartnerDataLink";
    public const string SkippedNetworkFeed = "SkippedNetworkFeed";
    public const string ParseDepth = "ParseDepth";
    public const string SizeEstimate = "SizeEstimate";
}
