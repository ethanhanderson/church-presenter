namespace ChurchPresenter.ViewModels;

/// <summary>
/// Target Show Controls view model, injected by constructor (REQ-STG-070). Today the panels bind to <c>ShowViewModel</c>
/// through <c>IShowControlsPage.SetViewModel</c>. Gap: C606. Not registered in DI.
/// </summary>
public sealed class ShowControlsViewModel
{
    /// <summary>
    /// Feature ids in display order (the <c>featureOrder</c> UserUi preference).
    /// Ensures: always a permutation of <c>ShowControlsFeatureIds.All</c> (See I113).
    /// </summary>
    public IReadOnlyList<string> FeatureOrder =>
        throw new NotImplementedException("Skeleton stub: Show Controls feature order.");

    /// <summary>Selected feature id. Ensures: always one of <c>ShowControlsFeatureIds.All</c>.</summary>
    public string SelectedFeatureId
    {
        get => throw new NotImplementedException("Skeleton stub: Show Controls selection.");
        set => throw new NotImplementedException("Skeleton stub: Show Controls selection.");
    }

    /// <summary>
    /// Modifier-drag reorder.
    /// Ensures: persists the new order as <c>featureOrder</c>; ids do not change; the selected feature stays selected.
    /// </summary>
    public void MoveFeature(string featureId, int newIndex) =>
        throw new NotImplementedException("Skeleton stub: Show Controls reorder.");
}

/// <summary>
/// Target Diagnostics surface view model (REQ-ADM-020, REQ-ADM-072). Binds <c>IDiagnosticsSnapshotQuery</c> and
/// <c>ICommandLog</c>; recovery buttons call <c>IRecoveryCommandService</c>. Gap: C651. Not registered in DI.
/// </summary>
public sealed class DiagnosticsViewModel
{
    /// <summary>Refreshes the bound rows from the query. Ensures: never reads <c>ProgramRenderService</c> fields.</summary>
    public void Refresh() =>
        throw new NotImplementedException("Skeleton stub: Diagnostics surface.");
}
