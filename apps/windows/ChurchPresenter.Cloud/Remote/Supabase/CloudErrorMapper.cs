using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using Supabase.Gotrue.Exceptions;
using Supabase.Postgrest.Exceptions;
using Supabase.Storage.Exceptions;

namespace ChurchPresenter.Cloud.Remote.SupabaseSupport;

/// <summary>
/// Turns an SDK or transport exception into a <see cref="CloudException"/> (I136, I141). The result holds only the failure case:
/// no server message, token, key, or URL.
/// </summary>
internal static class CloudErrorMapper
{
    private static readonly Dictionary<string, Func<CloudFailure>> SqlStates = new()
    {
        ["28000"] = () => new CloudFailure.NotSignedIn(),
        ["42501"] = () => new CloudFailure.Forbidden(),
        ["22023"] = () => new CloudFailure.InvalidArgument(),
        ["55000"] = () => new CloudFailure.StateConflict(),
        ["P0002"] = () => new CloudFailure.BlobMissing(),
        ["PGRST301"] = () => new CloudFailure.NotSignedIn(),
        ["PGRST303"] = () => new CloudFailure.NotSignedIn(),
    };

    /// <summary>Runs <paramref name="operation"/>; maps a known SDK or transport failure to <see cref="CloudException"/>.</summary>
    public static async Task<T> GuardAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await operation().WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (TryMap(ex, out var mapped))
        {
            throw mapped;
        }
    }

    public static async Task GuardAsync(Func<Task> operation, CancellationToken cancellationToken) =>
        await GuardAsync(async () =>
        {
            await operation().ConfigureAwait(false);
            return 0;
        }, cancellationToken).ConfigureAwait(false);

    /// <summary>Maps a recognised exception; false for a programming error, which must not be disguised.</summary>
    public static bool TryMap(Exception exception, out CloudException mapped)
    {
        var failure = FindFailure(exception);
        mapped = failure is null ? null! : new CloudException(failure);
        return failure is not null;
    }

    public static bool IsStorageDuplicate(SupabaseStorageException exception) =>
        StorageStatus(exception) == 409 || (exception.Content?.Contains("Duplicate", StringComparison.OrdinalIgnoreCase) ?? false);

    private static CloudFailure? FindFailure(Exception exception)
    {
        if (exception is CloudException cloud)
            return cloud.Failure;
        if (IsTransport(exception))
            return new CloudFailure.Offline();

        return exception switch
        {
            PostgrestException p => FromPostgrest(p),
            GotrueException g => FromAuthStatus(g.StatusCode),
            SupabaseStorageException s => FromStorageStatus(StorageStatus(s)),
            _ => exception.InnerException is null ? null : FindFailure(exception.InnerException),
        };
    }

    private static bool IsTransport(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is HttpRequestException or IOException or SocketException or WebSocketException or TimeoutException or TaskCanceledException)
                return true;
        }

        return false;
    }

    private static CloudFailure FromPostgrest(PostgrestException exception)
    {
        var code = ReadString(exception.Content, "code");
        if (code is not null && SqlStates.TryGetValue(code, out var known))
            return known();
        if (code is not null && (code.StartsWith("22", StringComparison.Ordinal) || code.StartsWith("23", StringComparison.Ordinal)))
            return new CloudFailure.InvalidArgument();

        return exception.StatusCode switch
        {
            401 => new CloudFailure.NotSignedIn(),
            403 => new CloudFailure.Forbidden(),
            >= 500 or 0 => new CloudFailure.Offline(),
            _ => new CloudFailure.InvalidArgument(),
        };
    }

    private static CloudFailure FromAuthStatus(int status) => status switch
    {
        400 or 401 or 403 or 422 => new CloudFailure.NotSignedIn(),
        _ => new CloudFailure.Offline(),
    };

    private static int StorageStatus(SupabaseStorageException exception) => StorageStatus(exception.StatusCode, exception.Content);

    private static int StorageStatus(int status, string? body)
    {
        var inner = ReadString(body, "statusCode");
        return int.TryParse(inner, out var parsed) ? parsed : status;
    }

    /// <summary>Maps a Storage REST error response (HTTP status and JSON body) to a failure case.</summary>
    public static CloudFailure StorageFailure(int httpStatus, string? body) => FromStorageStatus(StorageStatus(httpStatus, body));

    private static CloudFailure FromStorageStatus(int status) => status switch
    {
        401 => new CloudFailure.NotSignedIn(),
        403 => new CloudFailure.Forbidden(),
        404 => new CloudFailure.BlobMissing(),
        409 => new CloudFailure.StateConflict(),
        413 => new CloudFailure.InvalidArgument(), // EntityTooLarge: the file is larger than the cloud limit.
        >= 500 or 0 => new CloudFailure.Offline(),
        _ => new CloudFailure.InvalidArgument(),
    };

    private static string? ReadString(string? json, string property)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty(property, out var value))
                return null;
            return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
