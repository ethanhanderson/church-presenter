using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// Shared file discovery and word splitting for the structural verifiers (I8, I9, I130–I132).
/// The verifiers read source text only, so they run without WinUI.
/// </summary>
internal static partial class StructureSources
{
    /// <summary>The app source root that the verifiers scan.</summary>
    public static string AppsWindows { get; } = Path.Combine(RepoLocator.Root, "apps", "windows");

    /// <summary>
    /// Every hand-written source file under <c>apps/windows</c> with one of the given extensions.
    /// Build output (<c>obj</c>, <c>bin</c>, <c>bin_*</c>) and generated <c>*.g.cs</c> / <c>*.g.i.cs</c> files are left out,
    /// because a verifier must judge only code that a person or agent edits.
    /// </summary>
    public static IReadOnlyList<string> EnumerateAppSources(params string[] extensions) =>
        Directory.EnumerateFiles(AppsWindows, "*.*", SearchOption.AllDirectories)
            .Where(file => extensions.Any(ext => file.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
            .Where(file => !IsBuildOutput(Relative(file)))
            .Where(file => !file.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
                && !file.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToList();

    /// <summary>Repo-relative path with forward slashes, so baselines are the same on every machine.</summary>
    public static string Relative(string fullPath) =>
        Path.GetRelativePath(RepoLocator.Root, fullPath).Replace('\\', '/');

    private static bool IsBuildOutput(string relativePath) =>
        relativePath.Split('/').Any(segment =>
            segment.Equals("obj", StringComparison.OrdinalIgnoreCase)
            || segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
            || segment.StartsWith("bin_", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Splits an identifier, literal, or path into lower-case words: camel case, acronyms, digits, and any
    /// non-alphanumeric separator all start a new word ("CCLIReport" → ccli, report; "planning-center" → planning, center).
    /// </summary>
    public static IReadOnlyList<string> Words(string text) =>
        WordPattern().Matches(text).Select(match => match.Value.ToLowerInvariant()).ToList();

    [GeneratedRegex("[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+")]
    private static partial Regex WordPattern();

    /// <summary>
    /// Reads XAML as XML with DTD processing off and no resolver (the same hardening that I130 asks of app code).
    /// Returns every attribute value and text node, without comments.
    /// </summary>
    public static IEnumerable<string> XamlValues(string xamlText)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xamlText), settings);
        var document = XDocument.Load(reader);
        foreach (var element in document.Descendants())
        {
            foreach (var attribute in element.Attributes())
                yield return attribute.Value;

            foreach (var text in element.Nodes().OfType<XText>())
                yield return text.Value;
        }
    }
}
