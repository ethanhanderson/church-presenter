namespace ChurchPresenter.Cloud.Remote;

/// <summary>Limits of the hosted project that the clients check before a network call.</summary>
internal static class CloudLimits
{
    /// <summary>The largest blob Storage accepts: 50 MiB (hosted free plan). A larger upload throws InvalidArgument without a network call.</summary>
    public const long MaxBlobBytes = 50L * 1024 * 1024;
}
