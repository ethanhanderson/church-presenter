using System.Text;

using ChurchPresenter.App.Tests.Services.Media;
using ChurchPresenter.App.Tests.Structure;
using ChurchPresenter.Services.Import;

namespace ChurchPresenter.App.Tests.Services.Import;

/// <summary>
/// Import security and one-way verifiers (IMP-001..003, IMP-031, IMP-036..041; required on PR per I §6).
/// Enforces I90, I91, I92, I93 by source scan. Behavior tests for the stubs are skipped with their gap.
/// </summary>
[TestClass]
public sealed class ImportSecurityTests
{
    private static readonly string AppDir = Path.Combine(RepoLocator.Root, "apps", "windows");
    private static readonly string ImportDir = Path.Combine(AppDir, "ChurchPresenter.Application", "Services", "Import");

    private static readonly string[] ProPresenterExtensions = { "\".pro\"", "\".pro6\"", "\".pro7\"", ".proBundle", ".pro6plx", ".proPlaylist", ".proLibrary" };
    private static readonly string[] NetworkTokens = { "HttpClient", "WebClient", "WebRequest", "System.Net.Sockets", "System.Net.Http", "ClientWebSocket" };
    private static readonly string[] XmlTokens = { "XmlReader.Create(", "XDocument.Load(", "XDocument.Parse(", "XElement.Load(", "XElement.Parse(", "new XmlDocument", "new XmlTextReader", ".LoadXml(" };
    private static readonly string[] ZipAndWriteTokens =
    {
        "ZipFile.", "new ZipArchive", "ExtractToFile(", "ExtractToDirectory(", "File.Write", "File.Create", "File.Copy(", "File.Move(",
        "FileMode.Create", "FileMode.OpenOrCreate", "Directory.CreateDirectory(", "new StreamWriter(",
    };

    [TestMethod]
    public void I90_ProPresenter_extensions_appear_only_in_the_import_folder()
    {
        var sources = MediaStructureTests.EnumerateSources(AppDir, "*.cs");

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(Find(sources.Where(s => !s.Key.StartsWith(ImportDir, StringComparison.OrdinalIgnoreCase)), ProPresenterExtensions), "nothing outside the importer may name, and so write, a ProPresenter format (IMP-001, I90)");
    }

    [TestMethod]
    public void I91_import_code_has_no_network_types()
    {
        var sources = MediaStructureTests.EnumerateSources(ImportDir, "*.cs");

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(Find(sources, NetworkTokens), "import is offline and calls no external service (IMP-003, I91)");
    }

    [TestMethod]
    public void I92_only_SafeXml_creates_xml_readers_in_import()
    {
        var sources = MediaStructureTests.EnumerateSources(ImportDir, "*.cs")
            .Where(s => !s.Key.EndsWith("SafeXml.cs", StringComparison.Ordinal));

        Assert.IsEmpty(Find(sources, XmlTokens), "every import XML reader prohibits DTD and has no resolver (IMP-040, I92)");
    }

    [TestMethod]
    public void I93_only_SafeZipReader_opens_archives_or_writes_files_in_import()
    {
        var sources = MediaStructureTests.EnumerateSources(ImportDir, "*.cs")
            .Where(s => !s.Key.EndsWith("SafeZipReader.cs", StringComparison.Ordinal));

        Assert.IsEmpty(Find(sources, ZipAndWriteTokens), "archives are hostile; only the safe reader extracts, under its canonical root (IMP-036, I93)");
    }

    [TestMethod]
    public void I90_I91_I92_I93_detectors_report_forbidden_tokens()
    {
        var fake = new Dictionary<string, string>
        {
            ["Fake.cs"] = "using var c = new HttpClient(); var r = XmlReader.Create(s); ZipFile.ExtractToDirectory(a, b); var ext = \".pro6\";",
        };

        Assert.ContainsSingle(Find(fake, NetworkTokens));
        Assert.ContainsSingle(Find(fake, XmlTokens));
        Assert.IsNotEmpty(Find(fake, ZipAndWriteTokens));
        Assert.ContainsSingle(Find(fake, ProPresenterExtensions));
    }

    [TestMethod]
    [Ignore("Gap C527: ISafeZipReader has no implementation yet")]
    public void IMP_036_AC_007_zip_slip_entry_is_rejected_and_never_written()
    {
        ISafeZipReader reader = null!;

        Assert.IsFalse(reader.IsSafeEntryPath(@"C:\cache\x", @"..\..\Windows\win.ini"));
        Assert.IsFalse(reader.IsSafeEntryPath(@"C:\cache\x", @"C:\Windows\win.ini"));
        Assert.IsTrue(reader.IsSafeEntryPath(@"C:\cache\x", @"slides/slide1.xml"));
    }

    [TestMethod]
    [Ignore("Gap C527: SafeXml is a stub")]
    public void IMP_040_external_entity_in_xml_is_never_resolved()
    {
        const string xxe = "<?xml version=\"1.0\"?><!DOCTYPE t [<!ENTITY x SYSTEM \"http://example.invalid/x\">]><t>&x;</t>";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xxe));

        var act = () => { using var reader = SafeXml.Create(stream, ImportLimits.HardMaximum); while (reader.Read()) { } };

        Assert.Throws<System.Xml.XmlException>(act);
    }

    private static List<string> Find(IEnumerable<KeyValuePair<string, string>> sources, IReadOnlyList<string> tokens) =>
        sources
            .SelectMany(source => tokens
                .Where(token => source.Value.Contains(token, StringComparison.Ordinal))
                .Select(token => $"{source.Key}: {token}"))
            .ToList();
}
