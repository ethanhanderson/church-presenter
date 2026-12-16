namespace ChurchPresenter.Services.Output;

/// <summary>
/// Coordinates the audience-output and stage-output window lifecycles.
/// </summary>
/// <remarks>
/// Ensures: enabling a role opens one window per connected (screen, slot) of every configured screen of that role
/// and keeps them in step with display and arrangement changes until the role is closed (I148, I151).
/// </remarks>
public interface IOutputWindowService
{
    /// <summary>Opens the windows of all configured audience screens.</summary>
    void OpenAudience();

    /// <summary>Opens the windows of all configured audience screens and waits until they are placed.</summary>
    Task OpenAudienceAsync(CancellationToken cancellationToken = default);

    /// <summary>Hides all active audience-output windows while keeping them warm for reuse.</summary>
    /// <remarks>
    /// Ensures: affects local-display endpoints only (NDI, SDI, capture keep running); composition continues;
    /// no media player is disposed or rebound (I19); live slots are unchanged.
    /// </remarks>
    void CloseAll();

    /// <summary>Opens the windows of all configured stage screens.</summary>
    void OpenStage();

    /// <summary>Opens the windows of all configured stage screens and waits until they are placed.</summary>
    Task OpenStageAsync(CancellationToken cancellationToken = default);

    /// <summary>Hides all active stage-output windows while keeping them warm for reuse.</summary>
    void CloseStage();
}
