using System.Text.Json;
using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Remote.SupabaseSupport;

/// <summary>Calls <c>cloud.&lt;function&gt;</c> over PostgREST with the SDK (the client sends the <c>cloud</c> schema profile headers).</summary>
internal static class CloudRpc
{
    /// <summary>Returns the JSON result; <c>default</c> (Undefined) for a void function.</summary>
    public static async Task<JsonElement> CallAsync(
        global::Supabase.Client client,
        string function,
        Dictionary<string, object>? arguments,
        CancellationToken cancellationToken)
    {
        await CloudSession.RequireAsync(client, cancellationToken).ConfigureAwait(false);
        var response = await CloudErrorMapper.GuardAsync(() => client.Rpc(function, arguments), cancellationToken).ConfigureAwait(false);
        return ParseContent(response.Content);
    }

    public static string RoleText(CloudRole role) => role switch
    {
        CloudRole.Owner => "owner",
        CloudRole.Admin => "admin",
        _ => "editor",
    };

    public static CloudRole ParseRole(string? text) => text switch
    {
        "owner" => CloudRole.Owner,
        "admin" => CloudRole.Admin,
        _ => CloudRole.Editor,
    };

    private static JsonElement ParseContent(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return default;
        using var doc = JsonDocument.Parse(content);
        return doc.RootElement.Clone();
    }
}
