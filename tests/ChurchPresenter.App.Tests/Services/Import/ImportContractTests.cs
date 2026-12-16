using System.Reflection;
using System.Text;

using ChurchPresenter.Services.Import;
using ChurchPresenter.Services.Import.Text;

namespace ChurchPresenter.App.Tests.Services.Import;

/// <summary>
/// Import contracts from spec-design-import: limits (IMP-037), stable codes (IMP-050), sniffing (IMP-035), text/lyrics (IMP-010..015, IMP-042).
/// </summary>
[TestClass]
public sealed class ImportContractTests
{
    [TestMethod]
    public void IMP_037_hard_maximums_match_the_spec()
    {
        var max = ImportLimits.HardMaximum;

        Assert.AreEqual(512L * 1024 * 1024, max.MaxArchiveBytes);
        Assert.AreEqual(2L * 1024 * 1024 * 1024, max.MaxUncompressedBytes);
        Assert.AreEqual(10_000, max.MaxEntries);
        Assert.AreEqual(512L * 1024 * 1024, max.MaxEntryBytes);
        Assert.AreEqual(100, max.MaxCompressionRatio);
        Assert.AreEqual(64, max.MaxXmlDepth);
    }

    [TestMethod]
    public void IMP_050_report_codes_are_stable_strings_equal_to_their_names()
    {
        string[] required =
        [
            "EmptySource", "RtfNotSupported", "ChordsStripped", "LegacyPptNotSupported", "MissingPptxImage", "UnsupportedAnimation",
            "EncryptedOffice", "UnsupportedProPresenterVersion", "ZipSlip", "ArchiveLimit", "BlockedFileType", "UnknownFormat", "NestedZip",
            "BinStructurePartial", "MacroMatchedByName", "EncodingFallback", "UnsupportedTable", "RtfImageSkipped", "UnsupportedEffect",
            "SkippedPartnerDataLink", "SkippedNetworkFeed",
        ];

        var constants = typeof(ImportSkipCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);

        Assert.ContainsAll(required, constants.Keys);
        Assert.IsNotEmpty(constants);
        Assert.IsTrue(constants.All(pair => pair.Key == pair.Value));
    }

    [TestMethod]
    public void IMP_032_report_keeps_entry_order_and_counts_by_severity()
    {
        var report = new ImportReport();
        report.AddWarning(ImportSkipCodes.UnsupportedAnimation, "Fly-in", "slide 2");
        report.AddSkip(ImportSkipCodes.BlockedFileType, "setup.exe", "media/setup.exe");
        report.AddError(ImportSkipCodes.UnknownFormat, "bad", "slide 12");

        Assert.AreSequenceEqual(new string[] { ImportSkipCodes.UnsupportedAnimation, ImportSkipCodes.BlockedFileType, ImportSkipCodes.UnknownFormat }, report.Entries.Select(e => e.Code));
        Assert.AreEqual<(int WarningCount, int SkipCount, int ErrorCount)>((1, 1, 1), (report.WarningCount, report.SkipCount, report.ErrorCount));
    }

    [TestMethod]
    public void IMP_012_group_labels_cover_the_spec_list()
    {
        Assert.ContainsAll(["Verse", "V", "Chorus", "C", "Bridge", "Pre-Chorus", "Prechorus", "Tag", "Intro",
            "Ending", "Refrain", "Interlude", "Instrumental", "Reading", "Vamp"], TextLyricsImporter.GroupLabels);
    }

    [TestMethod]
    [Ignore("Gap C529: ImportLimits.Clamp is a stub")]
    public void IMP_037_settings_may_lower_a_cap_but_never_raise_it()
    {
        var requested = ImportLimits.HardMaximum with { MaxEntries = 50_000, MaxXmlDepth = 16 };

        var clamped = ImportLimits.Clamp(requested);

        Assert.AreEqual(10_000, clamped.MaxEntries);
        Assert.AreEqual(16, clamped.MaxXmlDepth);
    }

    [TestMethod]
    [Ignore("Gap C529: ImportSniffer is a stub")]
    [DataRow("song.txt", ImportKind.Text)]
    [DataRow("deck.ppt", ImportKind.OfficePptx)]
    [DataRow("Sunday.cpres", ImportKind.NativeHandOff)]
    [DataRow("thing.foo", ImportKind.Unknown)]
    public void IMP_035_sniffer_classifies_by_extension_and_signature(string path, ImportKind expected)
    {
        Assert.AreEqual(expected, ImportSniffer.Classify(path, ReadOnlySpan<byte>.Empty));
    }

    [TestMethod]
    [Ignore("Gap C529: ImportSniffer is a stub")]
    public void IMP_035_pptx_name_without_zip_content_types_is_not_office()
    {
        Assert.AreEqual(ImportKind.Unknown, ImportSniffer.Classify("fake.pptx", "hello"u8));
    }

    [TestMethod]
    [Ignore("Gap C528: TextLyricsImporter is a stub")]
    public void IMP_011_012_AC_002_blank_lines_split_slides_and_labels_start_groups()
    {
        var report = new ImportReport();
        var doc = TextLyricsImporter.Parse("Title: Holy\n\nChorus\nHoly, holy\nLord God\n\nVerse 1\nEarly in the morning\n", report);

        Assert.AreEqual("Holy", doc.Title);
        Assert.AreSequenceEqual(new string[] { "Chorus", "Verse" }, doc.Groups.Select(g => g.Name));
        Assert.AreSequenceEqual(new string[] { "Holy, holy", "Lord God" }, Assert.ContainsSingle(doc.Groups[0].Slides).Lines);
        Assert.IsEmpty(doc.Groups.SelectMany(g => g.Slides).SelectMany(s => s.Lines).Intersect(["Chorus", "Verse 1"]));
    }

    [TestMethod]
    [Ignore("Gap C528: TextLyricsImporter is a stub")]
    public void IMP_012_AC_003_unlabeled_lyrics_give_one_default_group()
    {
        var doc = TextLyricsImporter.Parse("Line one\n\nLine two\n", new ImportReport());

        Assert.AreEqual("Default", Assert.ContainsSingle(doc.Groups).Name);
        Assert.HasCount(2, doc.Groups[0].Slides);
    }

    [TestMethod]
    [Ignore("Gap C528: TextLyricsImporter is a stub")]
    public void IMP_015_empty_text_reports_EmptySource_and_no_groups()
    {
        var report = new ImportReport();

        Assert.IsEmpty(TextLyricsImporter.Parse("  \n\n ", report).Groups);
        Assert.IsTrue(report.HasCode(ImportSkipCodes.EmptySource));
    }

    [TestMethod]
    [Ignore("Gap C528: TextLyricsImporter is a stub")]
    public void IMP_042_AC_014_utf16_with_bom_decodes_without_fallback()
    {
        var report = new ImportReport();
        byte[] bytes = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Amazing grace")];

        Assert.AreEqual("Amazing grace", TextLyricsImporter.Decode(bytes, report));
        Assert.IsFalse(report.HasCode(ImportSkipCodes.EncodingFallback));
    }
}
