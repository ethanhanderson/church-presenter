namespace ChurchPresenter.Cloud.Remote;

/// <summary>The one exception the cloud API clients throw for a server or transport failure.</summary>
/// <remarks>Ensures: <see cref="Failure"/> names the case; the message holds no token, key, or URL (I136).</remarks>
public sealed class CloudException : Exception
{
    public CloudException(CloudFailure failure)
        : base($"Cloud call failed: {failure.GetType().Name}.") => Failure = failure;

    /// <summary>What went wrong.</summary>
    public CloudFailure Failure { get; }
}
