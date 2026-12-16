using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Workspaces;
using ChurchPresenter.Onboarding.Model;

namespace ChurchPresenter.Onboarding.Apply;

/// <summary>
/// The effects that only the WinUI host can do. The host implements it in <c>Features/Onboarding/OnboardingHost.cs</c>;
/// tests use a recording fake. Every member runs on the UI thread.
/// </summary>
public interface IOnboardingHost
{
    /// <summary>The connected displays, sorted as the output settings sort them. Empty on failure.</summary>
    IReadOnlyList<OnboardingDisplay> GetDisplays();

    /// <summary>Shows or hides the identify label on one display. Never changes output or a Look.</summary>
    void ToggleIdentify(int displayIndex);

    /// <summary>Hides every identify label.</summary>
    void HideIdentify();

    /// <summary>Applies a theme to the open windows now, as a preview. Writes no setting.</summary>
    void PreviewTheme(OnboardingTheme theme);

    /// <summary>Moves the library to <paramref name="path"/> by the same path as Settings → Library location (root binding, then maintenance).</summary>
    /// <remarks>Ensures: on return the active root is <paramref name="path"/>; otherwise it throws, so setup never records Completed or
    /// converts the old folder after a failed move.</remarks>
    /// <exception cref="IOException">The library folder did not change.</exception>
    Task ChangeLibraryRootAsync(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Saves settings by the app's own save path: mutate, save, reload the Settings page view model so a stale copy cannot write over the
    /// result, then apply the theme and the output-window side effects.
    /// </summary>
    Task SaveSettingsAsync(Action<ChurchPresenter.Models.Settings.AppSettingsDto> mutate, CancellationToken cancellationToken);
}

/// <summary>The cloud services setup uses. Two sign-in clients: the workspaces account and the Sunday Manager account (I136).</summary>
public sealed record OnboardingCloud(
    ICloudAuthClient WorkspacesAuth,
    ICloudAuthClient SundayManagerAuth,
    ICloudWorkspaceApi WorkspaceApi,
    ICloudWorkspaceService WorkspaceService,
    IWorkspaceCatalog Catalog);
