using ChurchPresenter.Cloud.Remote;
using Windows.Security.Credentials;

namespace ChurchPresenter.Features.Cloud;

/// <summary>
/// Windows PasswordVault implementation of <see cref="ICloudCredentialStore"/>: the only place a cloud refresh token is stored (I55, I136).
/// Registered as a singleton in <c>CloudRegistration</c>. Gap: C712 (not yet proven in the packaged app with a live sign-in).
/// </summary>
/// <remarks>Ensures: resource name is <c>ChurchPresenter.Cloud/&lt;endpointName&gt;</c>, user name is the endpoint name; the vault is per Windows user.</remarks>
public sealed class PasswordVaultCredentialStore : ICloudCredentialStore
{
    private const string ResourcePrefix = "ChurchPresenter.Cloud/";

    // 0x80070490: the vault reports "Element not found" this way when no credential matches.
    private const int ElementNotFound = unchecked((int)0x80070490);

    public Task SaveAsync(string endpointName, string refreshToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var vault = new PasswordVault();
        RemoveIfPresent(vault, endpointName);
        vault.Add(new PasswordCredential(ResourceOf(endpointName), endpointName, refreshToken));
        return Task.CompletedTask;
    }

    public Task<string?> TryLoadAsync(string endpointName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var credential = TryFind(new PasswordVault(), endpointName);
        if (credential is null)
            return Task.FromResult<string?>(null);

        credential.RetrievePassword();
        return Task.FromResult<string?>(credential.Password);
    }

    public Task DeleteAsync(string endpointName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RemoveIfPresent(new PasswordVault(), endpointName);
        return Task.CompletedTask;
    }

    private static string ResourceOf(string endpointName) => ResourcePrefix + endpointName;

    private static void RemoveIfPresent(PasswordVault vault, string endpointName)
    {
        var existing = TryFind(vault, endpointName);
        if (existing is not null)
            vault.Remove(existing);
    }

    private static PasswordCredential? TryFind(PasswordVault vault, string endpointName)
    {
        try
        {
            return vault.Retrieve(ResourceOf(endpointName), endpointName);
        }
        catch (Exception ex) when (ex.HResult == ElementNotFound)
        {
            return null;
        }
    }
}
