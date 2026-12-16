using System.Text.Json;

using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Schemas;

/// <summary>
/// Loads every <c>schemas/*.schema.json</c> file (the machine-readable interface contracts) into one registry so
/// cross-file <c>$ref</c> values resolve by file name.
/// </summary>
internal static class SchemaSet
{
    private static readonly Lazy<Loaded> Schemas = new(Load);

    public static string Directory => Path.Combine(RepoLocator.Root, "schemas");

    public static IReadOnlyCollection<string> FileNames => Schemas.Value.Roots.Keys.ToList();

    /// <summary>Returns the error lines for <paramref name="json"/> against one schema file; empty when valid.</summary>
    public static IReadOnlyList<string> Validate(string schemaFileName, string json)
    {
        using var document = JsonDocument.Parse(json.TrimStart('﻿'));
        return Schemas.Value.Validator.Validate(schemaFileName, document.RootElement);
    }

    private static Loaded Load()
    {
        var files = System.IO.Directory.GetFiles(Directory, "*.schema.json").OrderBy(f => f, StringComparer.Ordinal);
        var roots = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            // The documents live for the test run, because the validator keeps their elements.
            roots[Path.GetFileName(file)] = JsonDocument.Parse(File.ReadAllText(file)).RootElement;
        }

        return new Loaded(roots, new JsonSchemaValidator(roots));
    }

    private sealed record Loaded(IReadOnlyDictionary<string, JsonElement> Roots, JsonSchemaValidator Validator);
}
