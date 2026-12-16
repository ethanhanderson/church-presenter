using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ChurchPresenter.App.Tests.Schemas;

/// <summary>
/// Validates JSON against the repo's draft 2020-12 schemas with System.Text.Json only. It implements the keyword
/// subset that <c>schemas/*.schema.json</c> uses, so the format contracts need no third-party validator.
/// </summary>
/// <remarks>
/// Requires: every schema file is loaded by file name, and a <c>$ref</c> is either <c>#/json/pointer</c> or
/// <c>other.schema.json#/json/pointer</c>.
/// Ensures: an unknown keyword throws <see cref="NotSupportedException"/>, so a schema edit can not pass by being
/// silently ignored. Extend <see cref="Keywords"/> when a schema starts to use a new keyword.
/// </remarks>
internal sealed class JsonSchemaValidator
{
    private static readonly HashSet<string> Annotations = new(StringComparer.Ordinal)
    {
        "$schema", "$id", "$comment", "$defs", "title", "description", "default", "examples", "deprecated", "readOnly",
    };

    private static readonly Dictionary<string, Action<JsonSchemaValidator, Scope, JsonElement>> Keywords = new(StringComparer.Ordinal)
    {
        ["$ref"] = (v, s, k) => v.CheckRef(s, k),
        ["type"] = static (_, s, k) => CheckType(s, k),
        ["enum"] = static (_, s, k) => CheckEnum(s, k),
        ["const"] = static (_, s, k) => CheckConst(s, k),
        ["pattern"] = static (_, s, k) => CheckPattern(s, k),
        ["minLength"] = static (_, s, k) => CheckMinLength(s, k),
        ["minimum"] = static (_, s, k) => CheckBound(s, k, "minimum", static (value, bound) => value >= bound),
        ["maximum"] = static (_, s, k) => CheckBound(s, k, "maximum", static (value, bound) => value <= bound),
        ["required"] = static (_, s, k) => CheckRequired(s, k),
        ["properties"] = (v, s, k) => v.CheckProperties(s, k),
        ["additionalProperties"] = (v, s, k) => v.CheckAdditionalProperties(s, k),
        ["minItems"] = static (_, s, k) => CheckMinItems(s, k),
        ["items"] = (v, s, k) => v.CheckItems(s, k),
        ["allOf"] = (v, s, k) => v.CheckAllOf(s, k),
        ["anyOf"] = (v, s, k) => v.CheckCount(s, k, "anyOf", static matches => matches >= 1),
        ["oneOf"] = (v, s, k) => v.CheckCount(s, k, "oneOf", static matches => matches == 1),
        ["not"] = (v, s, k) => v.CheckNot(s, k),
    };

    private readonly IReadOnlyDictionary<string, JsonElement> _schemas;

    /// <summary>Creates a validator over loaded schema roots keyed by file name.</summary>
    /// <remarks>Requires: the <see cref="JsonDocument"/> behind each element stays alive while the validator is used.</remarks>
    public JsonSchemaValidator(IReadOnlyDictionary<string, JsonElement> schemas) => _schemas = schemas;

    /// <summary>Returns one line per failed keyword for <paramref name="instance"/>; empty when valid.</summary>
    public IReadOnlyList<string> Validate(string schemaFileName, JsonElement instance)
    {
        var errors = new List<string>();
        Evaluate(new Scope(schemaFileName, string.Empty, instance, string.Empty, errors), _schemas[schemaFileName]);
        return errors;
    }

    private void Evaluate(Scope scope, JsonElement schema)
    {
        if (schema.ValueKind == JsonValueKind.True)
            return;
        if (schema.ValueKind == JsonValueKind.False)
        {
            scope.Fail("false", "schema 'false' accepts no value");
            return;
        }

        foreach (var keyword in schema.EnumerateObject())
            EvaluateKeyword(scope, schema, keyword);
    }

    private void EvaluateKeyword(Scope scope, JsonElement schema, JsonProperty keyword)
    {
        // "x-" keywords are repo annotations (for example x-gaps), which JSON Schema does not evaluate.
        if (Annotations.Contains(keyword.Name) || keyword.Name.StartsWith("x-", StringComparison.Ordinal))
            return;
        if (!Keywords.TryGetValue(keyword.Name, out var check))
            throw new NotSupportedException($"Keyword '{keyword.Name}' at {scope.File}#{scope.SchemaPath} is not supported by {nameof(JsonSchemaValidator)}.");

        check(this, scope with { SchemaPath = $"{scope.SchemaPath}/{keyword.Name}", Parent = schema }, keyword.Value);
    }

    private bool IsValid(Scope scope, JsonElement schema)
    {
        var probe = scope with { Errors = [] };
        Evaluate(probe, schema);
        return probe.Errors.Count == 0;
    }

    private void CheckRef(Scope scope, JsonElement keyword)
    {
        var reference = keyword.GetString()!;
        var hash = reference.IndexOf('#', StringComparison.Ordinal);
        var file = hash <= 0 ? scope.File : reference[..hash];
        var pointer = hash < 0 ? string.Empty : reference[(hash + 1)..];
        Evaluate(scope with { File = file, SchemaPath = pointer }, ResolvePointer(_schemas[file], pointer));
    }

    private static JsonElement ResolvePointer(JsonElement root, string pointer)
    {
        var current = root;
        foreach (var token in pointer.Split('/', StringSplitOptions.RemoveEmptyEntries))
            current = current.GetProperty(token.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal));

        return current;
    }

    private static void CheckType(Scope scope, JsonElement keyword)
    {
        var allowed = keyword.ValueKind == JsonValueKind.Array
            ? keyword.EnumerateArray().Select(t => t.GetString()!).ToList()
            : [keyword.GetString()!];
        if (!allowed.Any(type => HasType(scope.Instance, type)))
            scope.Fail("type", $"expected {string.Join(" or ", allowed)}, found {scope.Instance.ValueKind}");
    }

    private static bool HasType(JsonElement instance, string type) => type switch
    {
        "object" => instance.ValueKind == JsonValueKind.Object,
        "array" => instance.ValueKind == JsonValueKind.Array,
        "string" => instance.ValueKind == JsonValueKind.String,
        "boolean" => instance.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => instance.ValueKind == JsonValueKind.Null,
        "number" => instance.ValueKind == JsonValueKind.Number,
        "integer" => instance.ValueKind == JsonValueKind.Number && IsWhole(instance),
        _ => throw new NotSupportedException($"Type '{type}' is not a JSON Schema type."),
    };

    private static bool IsWhole(JsonElement number) =>
        number.TryGetDecimal(out var value) ? decimal.Truncate(value) == value : Math.Truncate(number.GetDouble()) == number.GetDouble();

    private static void CheckEnum(Scope scope, JsonElement keyword)
    {
        if (!keyword.EnumerateArray().Any(option => JsonElement.DeepEquals(option, scope.Instance)))
            scope.Fail("enum", $"value {scope.Instance.GetRawText()} is not one of {keyword.GetRawText()}");
    }

    private static void CheckConst(Scope scope, JsonElement keyword)
    {
        if (!JsonElement.DeepEquals(keyword, scope.Instance))
            scope.Fail("const", $"expected {keyword.GetRawText()}, found {scope.Instance.GetRawText()}");
    }

    private static void CheckPattern(Scope scope, JsonElement keyword)
    {
        if (scope.Instance.ValueKind == JsonValueKind.String && !Regex.IsMatch(scope.Instance.GetString()!, keyword.GetString()!, RegexOptions.CultureInvariant))
            scope.Fail("pattern", $"'{scope.Instance.GetString()}' does not match {keyword.GetString()}");
    }

    private static void CheckMinLength(Scope scope, JsonElement keyword)
    {
        // JSON Schema counts code points, not UTF-16 units.
        if (scope.Instance.ValueKind == JsonValueKind.String && scope.Instance.GetString()!.EnumerateRunes().Count() < keyword.GetInt32())
            scope.Fail("minLength", $"shorter than {keyword.GetInt32()}");
    }

    private static void CheckMinItems(Scope scope, JsonElement keyword)
    {
        if (scope.Instance.ValueKind == JsonValueKind.Array && scope.Instance.GetArrayLength() < keyword.GetInt32())
            scope.Fail("minItems", $"fewer than {keyword.GetInt32()} items");
    }

    private static void CheckBound(Scope scope, JsonElement keyword, string name, Func<double, double, bool> holds)
    {
        if (scope.Instance.ValueKind == JsonValueKind.Number && !holds(scope.Instance.GetDouble(), keyword.GetDouble()))
            scope.Fail(name, string.Create(CultureInfo.InvariantCulture, $"{scope.Instance.GetDouble()} violates {name} {keyword.GetDouble()}"));
    }

    private static void CheckRequired(Scope scope, JsonElement keyword)
    {
        if (scope.Instance.ValueKind != JsonValueKind.Object)
            return;
        foreach (var name in keyword.EnumerateArray().Select(n => n.GetString()!))
        {
            if (!scope.Instance.TryGetProperty(name, out _))
                scope.Fail("required", $"missing property '{name}'");
        }
    }

    private void CheckProperties(Scope scope, JsonElement keyword)
    {
        if (scope.Instance.ValueKind != JsonValueKind.Object)
            return;
        foreach (var property in scope.Instance.EnumerateObject())
        {
            if (keyword.TryGetProperty(property.Name, out var subschema))
                Evaluate(scope.Child(property.Name, property.Value, $"/{property.Name}"), subschema);
        }
    }

    private void CheckAdditionalProperties(Scope scope, JsonElement keyword)
    {
        if (scope.Instance.ValueKind != JsonValueKind.Object)
            return;
        var declared = scope.Parent.TryGetProperty("properties", out var properties) ? properties : default;
        foreach (var property in scope.Instance.EnumerateObject())
        {
            if (declared.ValueKind != JsonValueKind.Object || !declared.TryGetProperty(property.Name, out _))
                Evaluate(scope.Child(property.Name, property.Value, string.Empty), keyword);
        }
    }

    private void CheckItems(Scope scope, JsonElement keyword)
    {
        if (scope.Instance.ValueKind != JsonValueKind.Array)
            return;
        var index = 0;
        foreach (var item in scope.Instance.EnumerateArray())
            Evaluate(scope.Child(index++.ToString(CultureInfo.InvariantCulture), item, string.Empty), keyword);
    }

    private void CheckAllOf(Scope scope, JsonElement keyword)
    {
        var index = 0;
        foreach (var subschema in keyword.EnumerateArray())
            Evaluate(scope with { SchemaPath = $"{scope.SchemaPath}/{index++}" }, subschema);
    }

    private void CheckCount(Scope scope, JsonElement keyword, string name, Func<int, bool> accepts)
    {
        var matches = keyword.EnumerateArray().Count(subschema => IsValid(scope, subschema));
        if (!accepts(matches))
            scope.Fail(name, $"{matches} subschemas match");
    }

    private void CheckNot(Scope scope, JsonElement keyword)
    {
        if (IsValid(scope, keyword))
            scope.Fail("not", "value matches the 'not' subschema");
    }

    /// <summary>The position of one evaluation step in the schema and in the instance.</summary>
    private sealed record Scope(string File, string SchemaPath, JsonElement Instance, string InstancePath, List<string> Errors)
    {
        public JsonElement Parent { get; init; }

        public Scope Child(string instanceToken, JsonElement value, string schemaSuffix) =>
            this with { Instance = value, InstancePath = $"{InstancePath}/{instanceToken}", SchemaPath = SchemaPath + schemaSuffix };

        public void Fail(string keyword, string message) =>
            Errors.Add($"{(InstancePath.Length == 0 ? "/" : InstancePath)} ({File}#{SchemaPath}): {keyword} {message}");
    }
}
