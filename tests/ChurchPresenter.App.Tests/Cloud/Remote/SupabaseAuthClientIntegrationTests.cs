using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.App.Tests.Cloud.Remote;

/// <summary>Real sign-in against the hosted project (I55, I136). The credential store is a test double; the client is not.</summary>
[TestClass]
public sealed class SupabaseAuthClientIntegrationTests
{
    [TestMethod]
    public async Task Sign_in_saves_the_refresh_token_and_sign_out_deletes_it()
    {
        await using var user = await CloudTestEnvironment.CreateUserAsync();
        var auth = user.Primary.Auth;

        await auth.SignInWithPasswordAsync(user.Email, user.Password);

        var state = auth.State as CloudAccountState.SignedIn;
        Assert.IsNotNull(state);
        Assert.AreEqual(user.UserId, state.UserId);
        Assert.AreEqual(user.Email, state.Email);
        Assert.IsFalse(string.IsNullOrEmpty(await user.Store.TryLoadAsync(auth.Endpoint.Name)));
        Assert.IsFalse(string.IsNullOrEmpty(await auth.GetAccessTokenAsync()));

        await auth.SignOutAsync();

        Assert.IsInstanceOfType<CloudAccountState.SignedOut>(auth.State);
        Assert.IsNull(await user.Store.TryLoadAsync(auth.Endpoint.Name));
        await AssertFailureAsync<CloudFailure.NotSignedIn>(() => auth.GetAccessTokenAsync());
    }

    [TestMethod]
    public async Task Restore_session_from_the_stored_refresh_token_signs_in_again()
    {
        await using var user = await CloudTestEnvironment.CreateUserAsync();
        await user.SignInAsync();
        var second = user.NewStack(user.Store);

        await second.Auth.RestoreSessionAsync();

        var state = second.Auth.State as CloudAccountState.SignedIn;
        Assert.IsNotNull(state);
        Assert.AreEqual(user.UserId, state.UserId);
        Assert.IsFalse(string.IsNullOrEmpty(await second.Auth.GetAccessTokenAsync()));
    }

    [TestMethod]
    public async Task Restore_session_without_a_stored_token_is_SignedOut()
    {
        var stack = CloudTestEnvironment.NewStack();

        await stack.Auth.RestoreSessionAsync();

        Assert.IsInstanceOfType<CloudAccountState.SignedOut>(stack.Auth.State);
    }

    [TestMethod]
    public async Task Restore_session_with_a_rejected_token_is_Expired_and_clears_the_store()
    {
        CloudTestEnvironment.RequireConfigured();
        var store = new MemoryCredentialStore();
        await store.SaveAsync(CloudEndpoints.Workspaces.Name, "not-a-real-refresh-token");
        var stack = CloudTestEnvironment.NewStack(store);

        await stack.Auth.RestoreSessionAsync();

        Assert.IsInstanceOfType<CloudAccountState.Expired>(stack.Auth.State);
        Assert.IsNull(await store.TryLoadAsync(CloudEndpoints.Workspaces.Name));
    }

    [TestMethod]
    public async Task Sign_in_with_a_wrong_password_throws_NotSignedIn_and_stores_nothing()
    {
        CloudTestEnvironment.RequireConfigured();
        var store = new MemoryCredentialStore();
        var stack = CloudTestEnvironment.NewStack(store);

        await AssertFailureAsync<CloudFailure.NotSignedIn>(
            () => stack.Auth.SignInWithPasswordAsync($"cp-test-{Guid.NewGuid():N}@example.test", "wrong-password-1A!"));

        Assert.IsInstanceOfType<CloudAccountState.SignedOut>(stack.Auth.State);
        Assert.IsNull(await store.TryLoadAsync(CloudEndpoints.Workspaces.Name));
    }

    [TestMethod]
    public async Task Restore_session_with_the_network_down_is_Offline_and_keeps_the_token()
    {
        // No server is needed: the endpoint points at a closed local port.
        var endpoint = new CloudEndpoint(new Uri("http://127.0.0.1:1"), CloudEndpoints.Workspaces.PublishableKey, "unreachable");
        var store = new MemoryCredentialStore();
        await store.SaveAsync(endpoint.Name, "some-refresh-token");
        var client = SupabaseAuthClient.CreateClient(endpoint);
        var auth = new SupabaseAuthClient(endpoint, client, store);

        await auth.RestoreSessionAsync();

        Assert.IsInstanceOfType<CloudAccountState.Offline>(auth.State);
        Assert.AreEqual("some-refresh-token", await store.TryLoadAsync(endpoint.Name));
        client.Auth.Shutdown();
    }

    internal static async Task AssertFailureAsync<TFailure>(Func<Task> action) where TFailure : CloudFailure
    {
        var ex = await Assert.ThrowsAsync<CloudException>(action);
        Assert.IsInstanceOfType<TFailure>(ex.Failure);
        Assert.IsFalse(ex.Message.Contains("http", StringComparison.OrdinalIgnoreCase));
    }
}
