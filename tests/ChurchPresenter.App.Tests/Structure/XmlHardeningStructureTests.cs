
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// I130: app code reads XML only through a reader with DTD processing prohibited and no resolver (IMP-040).
/// Heuristic, per file: a file that loads XML must contain both <c>DtdProcessing.Prohibit</c> and
/// <c>XmlResolver = null</c>. <c>XDocument.Parse</c> / <c>XElement.Parse</c> take no settings, so they always count.
/// </summary>
[TestClass]
public sealed class XmlHardeningStructureTests
{
    /// <summary>Calls that load XML and accept a hardened <c>XmlReader</c> or settings.</summary>
    private static readonly HashSet<string> LoadCalls = new(StringComparer.Ordinal)
    {
        "XmlReader.Create", "XDocument.Load", "XElement.Load", "XDocument.LoadAsync", "XElement.LoadAsync",
    };

    /// <summary>Calls that parse XML with LINQ-to-XML defaults (DTDs parsed), which no settings can harden.</summary>
    private static readonly HashSet<string> UnhardenableCalls = new(StringComparer.Ordinal) { "XDocument.Parse", "XElement.Parse" };

    private static readonly HashSet<string> LoaderTypes = new(StringComparer.Ordinal)
    {
        "XmlDocument", "XmlTextReader", "XPathDocument",
    };

    /// <summary>Known violations (CAVEATS C705). Format: <c>path|api</c>.</summary>
    private static readonly HashSet<string> Baseline = new(StringComparer.Ordinal)
    {
        // C705: bundled Nucleo SVG icons are parsed with XDocument.Parse.
        "apps/windows/ChurchPresenter.Application/Services/Icons/NucleoUiSvgParser.cs|XDocument.Parse",
    };

    [TestMethod]
    public void I130_app_xml_readers_prohibit_DTDs_and_have_no_resolver()
    {
        var violations = StructureSources.EnumerateAppSources(".cs")
            .SelectMany(file => FindViolations(StructureSources.Relative(file), File.ReadAllText(file)))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.IsEmpty(string.Join(Environment.NewLine, violations.Where(violation => !Baseline.Contains(violation))), "every XML reader must set DtdProcessing.Prohibit and XmlResolver = null (I130, IMP-040)");
    }

    [TestMethod]
    public void I130_detector_reports_unhardened_readers_and_accepts_a_hardened_one()
    {
        const string bad = """
            class Pptx { void Read(Stream s) { var d = new XmlDocument(); d.Load(s); var x = XDocument.Parse(text); } }
            """;
        Assert.AreSequenceEqual(new[] { "Pptx.cs|XmlDocument", "Pptx.cs|XDocument.Parse" }, FindViolations("Pptx.cs", bad), SequenceOrder.InAnyOrder);

        const string good = """
            class Pptx
            {
                XDocument Read(Stream s)
                {
                    var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                    using var reader = XmlReader.Create(s, settings);
                    return XDocument.Load(reader);
                }
            }
            """;
        Assert.IsEmpty(FindViolations("Pptx.cs", good));
    }

    private static IEnumerable<string> FindViolations(string relativePath, string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var hardened = source.Contains("DtdProcessing.Prohibit", StringComparison.Ordinal)
            && source.Replace(" ", "", StringComparison.Ordinal).Contains("XmlResolver=null", StringComparison.Ordinal);

        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax member)
                continue;

            var call = $"{member.Expression}.{member.Name.Identifier.ValueText}";
            if (UnhardenableCalls.Contains(call) || (LoadCalls.Contains(call) && !hardened))
                yield return $"{relativePath}|{call}";
        }

        foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            var typeName = creation.Type is QualifiedNameSyntax qualified ? qualified.Right.Identifier.ValueText : creation.Type.ToString();
            if (LoaderTypes.Contains(typeName) && !hardened)
                yield return $"{relativePath}|{typeName}";
        }
    }
}
