using System.Xml;
using System.Xml.Linq;

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// I131: project dependency direction is Core ← Application ← Cloud ← host. Core references no project and no UI stack;
/// Application references only Core; Cloud references Core and Application; the host references Cloud, Application, and Core.
/// Test projects may reference anything. I133: only the Cloud project references the Supabase package.
/// </summary>
[TestClass]
public sealed class ProjectDependencyStructureTests
{
    private static readonly Dictionary<string, string[]> AllowedProjectReferences = new(StringComparer.Ordinal)
    {
        ["ChurchPresenter.Core"] = Array.Empty<string>(),
        ["ChurchPresenter.Application"] = new[] { "ChurchPresenter.Core" },
        ["ChurchPresenter.Cloud"] = new[] { "ChurchPresenter.Core", "ChurchPresenter.Application" },
        ["ChurchPresenter.Onboarding"] = new[] { "ChurchPresenter.Core", "ChurchPresenter.Application", "ChurchPresenter.Cloud" },
        ["ChurchPresenter"] = new[] { "ChurchPresenter.Onboarding", "ChurchPresenter.Cloud", "ChurchPresenter.Application", "ChurchPresenter.Core" },
    };

    private static readonly string[] UiNamespaces = { "Microsoft.UI", "Windows.UI.Xaml", "Microsoft.WindowsAppSDK" };

    [TestMethod]
    public void I131_app_projects_reference_only_lower_layers()
    {
        var violations = new List<string>();
        foreach (var (project, allowed) in AllowedProjectReferences)
        {
            var csproj = Path.Combine(StructureSources.AppsWindows, project, project + ".csproj");
            Assert.IsTrue(File.Exists(csproj), $"{project}.csproj must exist, or this check proves nothing");
            violations.AddRange(FindReferenceViolations(project, File.ReadAllText(csproj), allowed));
        }

        Assert.IsEmpty(string.Join(Environment.NewLine, violations), "Core ← Application ← host is the only allowed direction (I131, I2)");
    }

    [TestMethod]
    public void I133_only_the_cloud_project_references_the_Supabase_package()
    {
        var violations = new List<string>();
        foreach (var project in AllowedProjectReferences.Keys.Where(name => name != "ChurchPresenter.Cloud"))
        {
            var csproj = Path.Combine(StructureSources.AppsWindows, project, project + ".csproj");
            violations.AddRange(FindSupabasePackageViolations(project, File.ReadAllText(csproj)));
        }

        var cloud = File.ReadAllText(Path.Combine(StructureSources.AppsWindows, "ChurchPresenter.Cloud", "ChurchPresenter.Cloud.csproj"));
        Assert.IsNotEmpty(FindSupabasePackageViolations("ChurchPresenter.Cloud", cloud), "the Cloud project must hold the Supabase package, or this check proves nothing");
        Assert.IsEmpty(string.Join(Environment.NewLine, violations), "only ChurchPresenter.Cloud references the Supabase package (I133)");
    }

    [TestMethod]
    public void I133_detector_reports_a_Supabase_package_reference()
    {
        const string csproj = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><PackageReference Include="Supabase" Version="8.5.1" /><PackageReference Include="Other" Version="1.0.0" /></ItemGroup>
            </Project>
            """;
        Assert.AreEqual("ChurchPresenter.Application → Supabase", Assert.ContainsSingle(FindSupabasePackageViolations("ChurchPresenter.Application", csproj)));
    }

    [TestMethod]
    public void I131_core_sources_and_project_do_not_use_the_UI_stack()
    {
        var coreDir = Path.Combine(StructureSources.AppsWindows, "ChurchPresenter.Core");
        var violations = StructureSources.EnumerateAppSources(".cs")
            .Where(file => file.StartsWith(coreDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .SelectMany(file => FindUiUsings(StructureSources.Relative(file), File.ReadAllText(file)))
            .ToList();

        var csproj = File.ReadAllText(Path.Combine(coreDir, "ChurchPresenter.Core.csproj"));
        violations.AddRange(UiNamespaces.Where(ns => csproj.Contains(ns, StringComparison.Ordinal)).Select(ns => $"ChurchPresenter.Core.csproj|{ns}"));

        Assert.IsEmpty(string.Join(Environment.NewLine, violations), "ChurchPresenter.Core is a portable format library with no UI dependency (I131)");
    }

    [TestMethod]
    public void I131_cloud_sources_and_project_do_not_use_the_UI_stack() => AssertNoUiStack("ChurchPresenter.Cloud");

    [TestMethod]
    public void I142_onboarding_sources_and_project_do_not_use_the_UI_stack() => AssertNoUiStack("ChurchPresenter.Onboarding");

    private static void AssertNoUiStack(string project)
    {
        var projectDir = Path.Combine(StructureSources.AppsWindows, project);
        var sources = StructureSources.EnumerateAppSources(".cs")
            .Where(file => file.StartsWith(projectDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.IsNotEmpty(sources, $"the {project} project must have sources, or this check proves nothing");

        var violations = sources
            .SelectMany(file => FindUiUsings(StructureSources.Relative(file), File.ReadAllText(file)))
            .ToList();
        var csproj = File.ReadAllText(Path.Combine(projectDir, project + ".csproj"));
        violations.AddRange(UiNamespaces.Where(ns => csproj.Contains(ns, StringComparison.Ordinal)).Select(ns => $"{project}.csproj|{ns}"));

        Assert.IsEmpty(string.Join(Environment.NewLine, violations), $"{project} has no UI dependency (I131, I142)");
    }

    [TestMethod]
    public void I131_detector_reports_an_upward_project_reference_and_a_UI_using()
    {
        const string csproj = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><ProjectReference Include="..\ChurchPresenter.Application\ChurchPresenter.Application.csproj" /></ItemGroup>
            </Project>
            """;
        Assert.AreEqual("ChurchPresenter.Core → ChurchPresenter.Application", Assert.ContainsSingle(FindReferenceViolations("ChurchPresenter.Core", csproj, Array.Empty<string>())));

        Assert.AreEqual("Fake.cs|Microsoft.UI.Xaml", Assert.ContainsSingle(FindUiUsings("Fake.cs", "using Microsoft.UI.Xaml; using System.Text; namespace X; class Y { }")));
    }

    private static IEnumerable<string> FindReferenceViolations(string project, string csprojText, string[] allowed)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(csprojText), settings);
        var document = XDocument.Load(reader);

        return document.Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => Path.GetFileNameWithoutExtension(((string?)element.Attribute("Include") ?? "").Replace('\\', '/')))
            .Where(referenced => !allowed.Contains(referenced, StringComparer.Ordinal))
            .Select(referenced => $"{project} → {referenced}")
            .ToList();
    }

    private static IEnumerable<string> FindSupabasePackageViolations(string project, string csprojText)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(csprojText), settings);
        var document = XDocument.Load(reader);

        return document.Descendants()
            .Where(element => element.Name.LocalName == "PackageReference")
            .Select(element => (string?)element.Attribute("Include") ?? "")
            .Where(package => package.StartsWith("Supabase", StringComparison.OrdinalIgnoreCase))
            .Select(package => $"{project} → {package}")
            .ToList();
    }

    private static IEnumerable<string> FindUiUsings(string relativePath, string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>()
            .Select(directive => directive.NamespaceOrType.ToString())
            .Where(name => UiNamespaces.Any(ns => name == ns || name.StartsWith(ns + ".", StringComparison.Ordinal)))
            .Select(name => $"{relativePath}|{name}")
            .ToList();
}
