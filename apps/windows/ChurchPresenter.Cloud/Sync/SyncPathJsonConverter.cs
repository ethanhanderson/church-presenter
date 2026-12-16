using System.Text.Json;
using System.Text.Json.Serialization;

using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>
/// JSON converter for <see cref="SyncPath"/>, used as value and as dictionary key in <see cref="SyncState.Baseline"/>.
/// </summary>
/// <remarks>
/// Requires: <c>ISyncStateStore</c> registers it in its <c>JsonSerializerOptions</c>.
/// Ensures: writes <see cref="SyncPath.Value"/> as a string; reads through <see cref="SyncPath.Parse"/>, so an invalid stored path throws
/// <see cref="JsonException"/> and the store treats the file as damaged (no state). The dictionary uses OrdinalIgnoreCase keys.
/// </remarks>
public sealed class SyncPathJsonConverter : JsonConverter<SyncPath>
{
    public override SyncPath Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("A sync path must be a JSON string.");

        return ParseOrThrow(reader.GetString());
    }

    public override void Write(Utf8JsonWriter writer, SyncPath value, JsonSerializerOptions options) =>
        writer.WriteStringValue(RequireValid(value));

    public override SyncPath ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ParseOrThrow(reader.GetString());

    public override void WriteAsPropertyName(Utf8JsonWriter writer, SyncPath value, JsonSerializerOptions options) =>
        writer.WritePropertyName(RequireValid(value));

    private static SyncPath ParseOrThrow(string? text)
    {
        try
        {
            return SyncPath.Parse(text!);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    private static string RequireValid(SyncPath value) =>
        value.Value ?? throw new JsonException("default(SyncPath) cannot be written.");
}
