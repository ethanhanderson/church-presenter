using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Remote;

/// <summary>The two Supabase projects the app knows.</summary>
/// <remarks>
/// Ensures: holds public values only (project URL, publishable key); never a secret key (I136). Publishable keys are safe in a
/// shipped client because row level security on the server decides every read and write.
/// </remarks>
public static class CloudEndpoints
{
    /// <summary>The project that holds cloud workspaces (schema <c>cloud</c>, project <c>church-presenter</c>).</summary>
    public static CloudEndpoint Workspaces { get; } =
        new(new Uri("https://ykefwvyhthmcerdyqwri.supabase.co"), "sb_publishable_SXmPwXu0fphyXRp9F5evmg_a8HNww0J", "workspaces");

    /// <summary>The Sunday Manager project (schema <c>music</c>), with its own sign-in.</summary>
    public static CloudEndpoint SundayManager { get; } =
        new(new Uri("https://hutqukkwlyyfjswxucqd.supabase.co"), "sb_publishable_D79lnaEIueQkxHzuLsAYww_RmYrbGqE", "sunday-manager");
}
