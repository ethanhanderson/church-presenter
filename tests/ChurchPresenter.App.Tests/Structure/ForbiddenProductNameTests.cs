
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// I8: no identifier, string literal, XAML value, or file name in <c>apps/windows</c> names a forbidden product
/// concept (see I8 in INVARIANTS.md). Comments are not scanned.
/// Matching is by whole words after camel-case splitting, so "Resize" never matches "Resi" and
/// "PlaylistItemActivationService" never matches a license-activation rule.
/// </summary>
[TestClass]
public sealed class ForbiddenProductNameTests
{
    /// <summary>One forbidden concept, as one or more word sequences. A word ending in '*' matches by prefix.</summary>
    private sealed record Rule(string Concept, string[][] Sequences);

    private static readonly Rule[] Rules =
    {
        new("SongSelect", new[] { new[] { "song", "select" }, new[] { "songselect" } }),
        new("Planning Center", new[] { new[] { "planning", "center" }, new[] { "planningcenter" } }),
        new("CCLI reporting", new[] { new[] { "ccli", "report*" }, new[] { "cclireport*" } }),
        new("MultiTracks", new[] { new[] { "multi", "tracks" }, new[] { "multitracks" }, new[] { "multitrack" } }),
        new("ProContent", new[] { new[] { "pro", "content" }, new[] { "procontent" } }),
        new("Resi", new[] { new[] { "resi" } }),
        new("Syphon", new[] { new[] { "syphon" } }),
        new("Licensing", new[]
        {
            new[] { "licensing" }, new[] { "licencing" },
            new[] { "license", "key*" }, new[] { "license", "server*" }, new[] { "license", "check*" },
            new[] { "license", "manager*" }, new[] { "license", "service*" }, new[] { "license", "validat*" },
            new[] { "license", "status" }, new[] { "license", "state" }, new[] { "license", "tier*" },
            new[] { "entitlement*" }, new[] { "seat" }, new[] { "seats" },
            new[] { "activation", "key*" }, new[] { "activation", "code*" }, new[] { "activation", "server*" },
            new[] { "product", "key*" }, new[] { "unlock", "code*" },
        }),
        new("macOS host", new[] { new[] { "macos" }, new[] { "mac", "os" }, new[] { "osx" }, new[] { "cocoa" }, new[] { "appkit" } }),
        new("External plan", new[] { new[] { "external", "plan*" }, new[] { "externalplan*" } }),
        new("Remote credential service", new[] { new[] { "music", "manager" }, new[] { "musicmanager" }, new[] { "supabase" } }),
    };

    /// <summary>
    /// Permanent exemptions: places that name a forbidden concept in order to refuse it.
    /// Key = relative file path; value = variable whose initializer is exempt.
    /// </summary>
    private static readonly (string File, string Variable)[] RefusalLists =
    {
        // The ProPresenter importer drops partner data-link elements by these tokens (IMP, AGENTS "no Planning Center ...").
        ("apps/windows/ChurchPresenter.Application/Services/Import/ProPresenterElementMapper.cs", "PartnerDataLinkTokens"),
    };

    /// <summary>Folders where the Supabase token is allowed (I8 amendment, I133). Repo-relative, forward slashes.</summary>
    private static readonly string[] CloudAllowedFolders =
    {
        "apps/windows/ChurchPresenter.Cloud/",
        "apps/windows/ChurchPresenter/Features/Cloud/",
    };

    /// <summary>
    /// Known violations at the time the verifier was written (CAVEATS C701–C702). Format: <c>path|concept|token</c>.
    /// Remove a line when the code is fixed. Do not add lines: a new hit is a regression.
    /// </summary>
    private static readonly HashSet<string> Baseline = new(StringComparer.Ordinal)
    {
        // C701: ExternalPlanReference playlist kind.
        "apps/windows/ChurchPresenter.Application/Backend/Content/ContentModels.cs|External plan|ExternalPlanReference",
        "apps/windows/ChurchPresenter.Application/Backend/Media/MediaPlaylistContracts.cs|External plan|ExternalPlan",
        // C702: Syphon transport and the Planning Center Live timer kind.
        "apps/windows/ChurchPresenter.Application/Backend/Media/MediaContracts.cs|Syphon|Syphon",
        "apps/windows/ChurchPresenter.Application/Backend/Overlays/OverlayModels.cs|Planning Center|PlanningCenterLive",
    };

    [TestMethod]
    public void I8_app_sources_name_no_forbidden_product_concept_beyond_the_baseline()
    {
        var hits = ScanApp();
        Assert.IsNotEmpty(hits, "the scan must see the baseline hits, or it proves nothing");

        Assert.IsEmpty(string.Join(Environment.NewLine, hits.Where(hit => !Baseline.Contains(hit))), "ChurchPresenter has no SongSelect, Planning Center, CCLI reporting, MultiTracks, ProContent, Resi, Syphon, " +
            "licensing, macOS host, external plan, or remote credential service (I8)");
    }

    [TestMethod]
    public void I8_detector_reports_identifiers_literals_and_xaml_values()
    {
        const string source = """
            enum TransportKind { Ndi, Syphon }
            class LicenseKeyValidator { string Url = "https://api.planningcenteronline.com"; string Name = "SongSelect import"; }
            """;
        var hits = ScanCSharp("Fake.cs", source);
        Assert.Contains("Fake.cs|Syphon|Syphon", hits);
        Assert.Contains("Fake.cs|Licensing|LicenseKeyValidator", hits);
        Assert.Contains("Fake.cs|SongSelect|SongSelect import", hits);

        Assert.AreEqual("Fake.xaml|MultiTracks|Sign in to MultiTracks", Assert.ContainsSingle(ScanXaml("Fake.xaml", """<Page xmlns="urn:x"><TextBlock Text="Sign in to MultiTracks" /></Page>""")));
    }

    [TestMethod]
    public void I8_detector_ignores_comments_and_unrelated_words_that_share_letters()
    {
        const string source = """
            // SongSelect and Syphon in a comment are fine.
            class PlaylistItemActivationService { void Resize() { } string LicenseText = "License or credit line"; string CcliNumber = "123"; }
            """;
        Assert.IsEmpty(ScanCSharp("Fake.cs", source));
    }

    [TestMethod]
    public void I8_detector_reports_a_forbidden_file_name()
    {
        Assert.AreEqual("apps/windows/X/SyphonOutputAdapter.cs|Syphon|SyphonOutputAdapter.cs", Assert.ContainsSingle(ScanFileName("apps/windows/X/SyphonOutputAdapter.cs")));
    }

    [TestMethod]
    public void I8_detector_allows_a_supabase_token_only_under_the_cloud_folders()
    {
        const string source = "class SupabaseThing { string Url = \"https://x.supabase.co\"; }";
        var outside = FilterCloudAllowance(ScanCSharp("apps/windows/ChurchPresenter.Application/Services/X.cs", source));
        Assert.Contains("apps/windows/ChurchPresenter.Application/Services/X.cs|Remote credential service|SupabaseThing", outside);

        Assert.IsEmpty(FilterCloudAllowance(ScanCSharp("apps/windows/ChurchPresenter.Cloud/Remote/X.cs", source)));
        Assert.IsEmpty(FilterCloudAllowance(ScanCSharp("apps/windows/ChurchPresenter/Features/Cloud/X.cs", source)));

        var musicManagerInCloud = FilterCloudAllowance(ScanCSharp("apps/windows/ChurchPresenter.Cloud/Remote/X.cs", "class MusicManagerClient { }"));
        Assert.ContainsSingle(musicManagerInCloud);
    }

    private static List<string> ScanApp()
    {
        var hits = new List<string>();
        foreach (var file in StructureSources.EnumerateAppSources(".cs", ".xaml"))
        {
            var relative = StructureSources.Relative(file);
            var text = File.ReadAllText(file);
            hits.AddRange(file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) ? ScanXaml(relative, text) : ScanCSharp(relative, text));
            hits.AddRange(ScanFileName(relative));
        }

        return FilterCloudAllowance(hits).Distinct(StringComparer.Ordinal).OrderBy(hit => hit, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// I8 amendment (I133): the Supabase token is allowed only in files under the two cloud folders. Every other hit, and
    /// every Music Manager token even under those folders, still counts.
    /// </summary>
    private static List<string> FilterCloudAllowance(IEnumerable<string> hits) =>
        hits.Where(hit => !IsAllowedCloudHit(hit)).ToList();

    private static bool IsAllowedCloudHit(string hit)
    {
        var parts = hit.Split('|', 3);
        if (parts.Length != 3 || parts[1] != "Remote credential service")
            return false;

        var underCloudFolder = CloudAllowedFolders.Any(folder => parts[0].StartsWith(folder, StringComparison.Ordinal));
        var words = StructureSources.Words(parts[2]);
        var isMusicManager = words.Contains("musicmanager") || (words.Contains("music") && words.Contains("manager"));
        return underCloudFolder && words.Contains("supabase") && !isMusicManager;
    }

    private static List<string> ScanCSharp(string relativePath, string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var exemptVariables = RefusalLists.Where(entry => entry.File == relativePath).Select(entry => entry.Variable).ToHashSet(StringComparer.Ordinal);

        return root.DescendantTokens()
            .Where(token => token.IsKind(SyntaxKind.IdentifierToken) || IsStringToken(token))
            .Where(token => !IsInsideExemptVariable(token, exemptVariables))
            .SelectMany(token => Match(relativePath, token.ValueText))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static List<string> ScanXaml(string relativePath, string xaml) =>
        StructureSources.XamlValues(xaml).SelectMany(value => Match(relativePath, value)).Distinct(StringComparer.Ordinal).ToList();

    private static List<string> ScanFileName(string relativePath) =>
        Match(relativePath, Path.GetFileName(relativePath)).ToList();

    private static bool IsStringToken(SyntaxToken token) =>
        token.IsKind(SyntaxKind.StringLiteralToken)
        || token.IsKind(SyntaxKind.InterpolatedStringTextToken)
        || token.IsKind(SyntaxKind.Utf8StringLiteralToken)
        || token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken)
        || token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken);

    private static bool IsInsideExemptVariable(SyntaxToken token, HashSet<string> exemptVariables) =>
        exemptVariables.Count > 0
        && token.Parent?.AncestorsAndSelf().OfType<VariableDeclaratorSyntax>()
            .Any(declarator => exemptVariables.Contains(declarator.Identifier.ValueText)) == true;

    private static IEnumerable<string> Match(string relativePath, string text)
    {
        var words = StructureSources.Words(text);
        if (words.Count == 0)
            yield break;

        foreach (var rule in Rules)
        {
            if (rule.Sequences.Any(sequence => ContainsSequence(words, sequence)))
                yield return $"{relativePath}|{rule.Concept}|{text}";
        }
    }

    private static bool ContainsSequence(IReadOnlyList<string> words, string[] sequence)
    {
        for (var start = 0; start + sequence.Length <= words.Count; start++)
        {
            var all = true;
            for (var i = 0; i < sequence.Length && all; i++)
            {
                var pattern = sequence[i];
                all = pattern.EndsWith('*')
                    ? words[start + i].StartsWith(pattern[..^1], StringComparison.Ordinal)
                    : words[start + i] == pattern;
            }

            if (all)
                return true;
        }

        return false;
    }
}
