using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Cloud.Remote;

/// <summary>
/// Reads the hosted test project settings and makes throwaway users with the Auth admin API. The secret key is used only here, to create and
/// delete users; every client under test uses the publishable key from <see cref="CloudEndpoints.Workspaces"/> and a password sign-in.
/// </summary>
/// <remarks>Settings: env vars <c>CP_CLOUD_TEST_URL</c> and <c>CP_CLOUD_TEST_SECRET_KEY</c>, else the gitignored <c>.env.supabase.local</c> at the repo root.</remarks>
internal static class CloudTestEnvironment
{
    private static readonly HttpClient Http = new();
    private static readonly Lazy<(string Url, string Key)?> Settings = new(LoadSettings);

    /// <summary>Marks the test inconclusive when no settings exist. Call first in every integration test.</summary>
    public static void RequireConfigured()
    {
        if (Settings.Value is null)
            Assert.Inconclusive("Set CP_CLOUD_TEST_URL and CP_CLOUD_TEST_SECRET_KEY, or add .env.supabase.local at the repo root.");
    }

    public static async Task<CloudTestUser> CreateUserAsync()
    {
        RequireConfigured();
        var (url, key) = Settings.Value!.Value;
        var email = $"cp-test-{Guid.NewGuid():N}@example.test";
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) + "aA1!";

        using var request = AdminRequest(HttpMethod.Post, url, key, "/auth/v1/admin/users");
        request.Content = JsonContent.Create(new { email, password, email_confirm = true });
        using var response = await Http.SendAsync(request);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            Assert.Inconclusive("The test project rejected the secret key (HTTP " + (int)response.StatusCode + "): check CP_CLOUD_TEST_SECRET_KEY.");
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var id = doc.RootElement.GetProperty("id").GetGuid();
        return new CloudTestUser(email, password, id);
    }

    /// <summary>
    /// Hard-deletes the user. A user that created a workspace is refused (no cascade on <c>cloud.workspaces.created_by</c>, and the soft-deleted
    /// workspace row stays); that user is soft-deleted instead, so no live test user is left.
    /// </summary>
    public static async Task DeleteUserAsync(Guid userId)
    {
        if (!await SendDeleteAsync(userId, softDelete: false))
            await SendDeleteAsync(userId, softDelete: true);
    }

    private static async Task<bool> SendDeleteAsync(Guid userId, bool softDelete)
    {
        var (url, key) = Settings.Value!.Value;
        using var request = AdminRequest(HttpMethod.Delete, url, key, $"/auth/v1/admin/users/{userId}");
        request.Content = JsonContent.Create(new { should_soft_delete = softDelete });
        using var response = await Http.SendAsync(request);
        return response.IsSuccessStatusCode;
    }

    /// <summary>A client stack that is not signed in and needs no throwaway user.</summary>
    public static CloudStack NewStack(ICloudCredentialStore? store = null)
    {
        var client = SupabaseAuthClient.CreateClient(CloudEndpoints.Workspaces);
        return new CloudStack(
            client,
            new SupabaseAuthClient(CloudEndpoints.Workspaces, client, store ?? new MemoryCredentialStore()),
            new SupabaseWorkspaceApi(client),
            new SupabaseFileApi(client),
            new SupabaseChangeFeed(client));
    }

    public static byte[] RandomBlob(int length = 256) => RandomNumberGenerator.GetBytes(length);

    public static string Sha256Of(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static HttpRequestMessage AdminRequest(HttpMethod method, string url, string key, string path)
    {
        var request = new HttpRequestMessage(method, url.TrimEnd('/') + path);
        request.Headers.Add("apikey", key);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return request;
    }

    private static (string Url, string Key)? LoadSettings()
    {
        var file = ReadEnvFile(Path.Combine(RepoLocator.Root, ".env.supabase.local"));
        var url = Environment.GetEnvironmentVariable("CP_CLOUD_TEST_URL") ?? file.GetValueOrDefault("CP_CLOUD_TEST_URL");
        var key = Environment.GetEnvironmentVariable("CP_CLOUD_TEST_SECRET_KEY") ?? file.GetValueOrDefault("CP_CLOUD_TEST_SECRET_KEY");
        return string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key) ? null : (url.Trim(), key.Trim());
    }

    private static Dictionary<string, string> ReadEnvFile(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path))
            return values;

        foreach (var line in File.ReadAllLines(path))
        {
            var split = line.IndexOf('=');
            if (split > 0 && !line.StartsWith('#'))
                values[line[..split].Trim()] = line[(split + 1)..].Trim().Trim('"');
        }

        return values;
    }
}

/// <summary>An in-memory <see cref="ICloudCredentialStore"/>: a test double for the store, not for the client under test.</summary>
internal sealed class MemoryCredentialStore : ICloudCredentialStore
{
    private readonly Dictionary<string, string> _tokens = new(StringComparer.Ordinal);

    public Task SaveAsync(string endpointName, string refreshToken, CancellationToken cancellationToken = default)
    {
        _tokens[endpointName] = refreshToken;
        return Task.CompletedTask;
    }

    public Task<string?> TryLoadAsync(string endpointName, CancellationToken cancellationToken = default) =>
        Task.FromResult(_tokens.GetValueOrDefault(endpointName));

    public Task DeleteAsync(string endpointName, CancellationToken cancellationToken = default)
    {
        _tokens.Remove(endpointName);
        return Task.CompletedTask;
    }
}

/// <summary>A throwaway user with one real client stack against the hosted project. Dispose deletes its workspaces and soft-deletes the user.</summary>
internal sealed class CloudTestUser : IAsyncDisposable
{
    private readonly List<Guid> _workspaces = [];
    private readonly List<global::Supabase.Client> _clients = [];

    public CloudTestUser(string email, string password, Guid userId)
    {
        Email = email;
        Password = password;
        UserId = userId;
        Store = new MemoryCredentialStore();
        Primary = NewStack(Store);
    }

    public string Email { get; }

    public string Password { get; }

    public Guid UserId { get; }

    public MemoryCredentialStore Store { get; }

    public CloudStack Primary { get; }

    public CloudStack NewStack(ICloudCredentialStore? store = null)
    {
        var client = SupabaseAuthClient.CreateClient(CloudEndpoints.Workspaces);
        _clients.Add(client);
        return new CloudStack(
            client,
            new SupabaseAuthClient(CloudEndpoints.Workspaces, client, store ?? new MemoryCredentialStore()),
            new SupabaseWorkspaceApi(client),
            new SupabaseFileApi(client),
            new SupabaseChangeFeed(client));
    }

    public async Task<CloudStack> SignInNewStackAsync()
    {
        var stack = NewStack();
        await stack.Auth.SignInWithPasswordAsync(Email, Password);
        return stack;
    }

    public async Task SignInAsync() => await Primary.Auth.SignInWithPasswordAsync(Email, Password);

    /// <summary>Remembers a workspace for cleanup.</summary>
    public void Track(Guid workspaceId) => _workspaces.Add(workspaceId);

    public async ValueTask DisposeAsync()
    {
        try
        {
            foreach (var id in _workspaces)
                await TryAsync(() => Primary.Workspaces.DeleteWorkspaceAsync(id));
        }
        finally
        {
            foreach (var client in _clients)
                TryShutdown(client);
            await TryAsync(() => CloudTestEnvironment.DeleteUserAsync(UserId));
        }
    }

    private static async Task TryAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception)
        {
            // Cleanup is best effort: a leftover soft-deleted row is acceptable.
        }
    }

    private static void TryShutdown(global::Supabase.Client client)
    {
        try
        {
            client.Auth.Shutdown();
        }
        catch (Exception)
        {
            // Best effort.
        }
    }
}

internal sealed record CloudStack(
    global::Supabase.Client Client,
    SupabaseAuthClient Auth,
    SupabaseWorkspaceApi Workspaces,
    SupabaseFileApi Files,
    SupabaseChangeFeed Feed);
