using System.Net.Http.Headers;

namespace ChurchPresenter.Cloud.Remote.SupabaseSupport;

/// <summary>
/// Streams one blob from Storage into a destination stream with the REST endpoint <c>GET /storage/v1/object/authenticated/&lt;bucket&gt;/&lt;object&gt;</c>.
/// The SDK download buffers the whole object in a byte array; this does not.
/// </summary>
internal static class BlobDownloader
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task DownloadAsync(
        global::Supabase.Client client, string bucket, string objectName, Stream destination, CancellationToken cancellationToken)
    {
        var accessToken = await CloudSession.RequireAsync(client, cancellationToken).ConfigureAwait(false);
        var origin = client.Postgrest.BaseUrl.Replace("/rest/v1", string.Empty, StringComparison.Ordinal).TrimEnd('/');
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{origin}/storage/v1/object/authenticated/{bucket}/{objectName}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (client.Storage.GetHeaders?.Invoke() is { } headers && headers.TryGetValue("apiKey", out var apiKey))
            request.Headers.Add("apikey", apiKey);

        await CloudErrorMapper.GuardAsync(() => SendAsync(request, destination, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendAsync(HttpRequestMessage request, Stream destination, CancellationToken cancellationToken)
    {
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new CloudException(CloudErrorMapper.StorageFailure((int)response.StatusCode, body));
        }

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
    }
}
