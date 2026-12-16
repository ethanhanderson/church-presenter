namespace ChurchPresenter.Cloud.Remote;

/// <summary>
/// Holds the refresh token per endpoint. The only place a credential is stored (I55, I136). Not registered in DI.
/// </summary>
/// <remarks>Ensures: never writes a token to Configurations, MachineState, or a log; one entry per endpoint name.</remarks>
public interface ICloudCredentialStore
{
    /// <summary>Saves or replaces the refresh token for the endpoint.</summary>
    Task SaveAsync(string endpointName, string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Loads the refresh token, or null when none is stored.</summary>
    Task<string?> TryLoadAsync(string endpointName, CancellationToken cancellationToken = default);

    /// <summary>Deletes the token. Ensures: no error when none exists.</summary>
    Task DeleteAsync(string endpointName, CancellationToken cancellationToken = default);
}
