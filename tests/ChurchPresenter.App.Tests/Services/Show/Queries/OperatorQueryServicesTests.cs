using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;

namespace ChurchPresenter.App.Tests.Services.Show.Queries;

[TestClass]
public sealed class OperatorQueryServicesTests
{
    [TestMethod]
    public void LiveDiagnosticsRecoveryQueryService_projects_diagnostics_and_clear_group_actions()
    {
        LiveProductionQuerySnapshot query = new()
        {
            Version = 42,
            ActiveLookId = "default",
            Screens =
            [
                new LiveOutputScreenQuery
                {
                    ScreenId = "main",
                    ScreenName = "Main",
                    Health = EndpointHealth.Connected,
                    DiagnosticsMessage = "Main connected.",
                    HasResolvedFrame = true,
                    ActiveLookName = "Default",
                },
                new LiveOutputScreenQuery
                {
                    ScreenId = "stage",
                    ScreenName = "Stage",
                    Health = EndpointHealth.Missing,
                    DiagnosticsMessage = "Stage display is missing.",
                    HasResolvedFrame = false,
                    ActiveLookName = "Default",
                },
            ],
            Selection = new LiveSelectionStateQuery
            {
                SelectedSlideId = "s2",
                LiveSlideId = "s1",
                UserOverrideSelection = true,
            },
            ActiveLayers =
            [
                new LiveLayerStateQuery
                {
                    Layer = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Messages),
                    Role = ChurchPresenter.Backend.Rendering.OutputLayerKind.Messages,
                    Id = "messages",
                    DisplayName = "Messages",
                    IsLive = true,
                    PayloadId = "welcome",
                    PayloadName = "Welcome",
                },
            ],
            FrameHealth =
            [
                new LiveFrameHealthQuery
                {
                    ScreenId = "stage",
                    ResolvedSequence = 12,
                    AppliedSequence = 10,
                    IsStale = true,
                    DroppedFrameCount = 1,
                },
            ],
            MediaIssues =
            [
                new LiveMediaIssueQuery
                {
                    Id = "missing-media:walk-in",
                    Kind = "missing-media",
                    SubjectId = "walk-in",
                    Message = "Walk-in media is missing.",
                    RecoveryActionType = "relink-media",
                },
            ],
            Generated = new LiveGeneratedSystemsQuery
            {
                ClearGroupIds = ["overlays"],
                ClearGroups =
                [
                    new LiveClearGroupQuery
                    {
                        Id = "overlays",
                        Name = "Overlays",
                        Layers =
                        [
                            BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Messages),
                            BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Props),
                        ],
                    },
                ],
                Timers =
                [
                    new TimerSnapshot
                    {
                        Id = "service",
                        Name = "Service",
                        Status = GeneratedTimerStatus.Running,
                    },
                ],
                StageMessageText = "Stand by",
                StageLayoutsByScreenId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["stage"] = "confidence",
                },
            },
        };

        LiveDiagnosticsRecoverySnapshot snapshot = LiveDiagnosticsRecoveryQueryService.BuildSnapshot(query);

        Assert.AreEqual<long>(42, snapshot.Version);
        Assert.Contains("1/2", snapshot.OutputSummary);
        Assert.Contains("Timers: 1 active", snapshot.GeneratedSystemsSummary);
        Assert.Contains("Stand by", snapshot.StageSummary);
        Assert.ContainsSingle(item => item.Title == "Main" && item.Severity == "healthy", snapshot.Diagnostics);
        Assert.Contains(item => item.Title == "Selection" && item.Message.Contains("differs"), snapshot.Diagnostics);
        Assert.Contains(item => item.Title == "missing-media" && item.Severity == "error", snapshot.Diagnostics);
        Assert.ContainsSingle(action =>
            action.Id == "clear-group:overlays" &&
            action.ActionType == "clear-group", snapshot.RecoveryActions);
        Assert.Contains(action =>
            action.Id == "clear-layer:messages" &&
            action.ActionType == "clear-layer", snapshot.RecoveryActions);
        Assert.Contains(action =>
            action.Id == "reconnect-endpoint:stage" &&
            action.ActionType == "reconnect-endpoint", snapshot.RecoveryActions);
        Assert.Contains(action =>
            action.Id == "resync-host:stage" &&
            action.ActionType == "resync-host", snapshot.RecoveryActions);
        Assert.Contains(action =>
            action.Id == "relink-media:walk-in" &&
            action.ActionType == "relink-media", snapshot.RecoveryActions);
    }

    [TestMethod]
    public void LiveMediaQueryService_projects_active_capture_sessions()
    {
        LiveProductionQuerySnapshot query = new()
        {
            Generated = new LiveGeneratedSystemsQuery
            {
                ActiveCaptureSessions =
                [
                    new CaptureSessionState
                    {
                        Metadata = new CaptureSessionMetadata
                        {
                            Id = "stream",
                            Name = "Main Stream",
                        },
                        IsActive = true,
                    },
                ],
            },
        };

        LiveMediaQuerySnapshot snapshot = LiveMediaQueryService.BuildSnapshot(query);

        Assert.ContainsSingle(session => session.Metadata.Id == "stream", snapshot.ActiveCaptureSessions);
        Assert.Contains("Main Stream", snapshot.Summary);
    }

    [TestMethod]
    public async Task ContentSupportQueryService_projects_audit_and_support_preview()
    {
        FakeContentAuditService audit = new();
        var runAuditAsyncResult = new ContentAuditResult
            {
                ContentRootPath = "C:\\content",
                AuditedAt = "2026-05-02T00:00:00Z",
                Issues = [new AuditIssue { Severity = AuditIssueSeverity.Warning, Code = "missing", Message = "Missing." }],
                BrokenReferences = [new BrokenContentReference { ReferenceKind = "media" }],
                RecoveryActions = [new ContentRecoveryAction { ActionId = "repair" }],
                CleanupCandidates = [new MediaCleanupCandidate { AssetId = "asset", EligibleForCleanup = true }],
            };
        audit.RunAuditAsyncHandler = _ => Task.FromResult<ContentAuditResult>(runAuditAsyncResult);

        FakeSupportPackageService support = new();
        var previewImportAsyncResult = new SupportPackagePreview
            {
                Changes =
                [
                    new SupportPackagePreviewChange
                    {
                        Kind = SupportPackageChangeKind.Replace,
                        Path = "Configurations/Show.json",
                        IsDestructive = true,
                    },
                ],
            };
        support.PreviewImportAsyncHandler = (packagePathArg, _) => Equals(packagePathArg, "C:\\support.cpsupport") ? Task.FromResult<SupportPackagePreview>(previewImportAsyncResult) : Task.FromResult<SupportPackagePreview>(default!);

        ContentSupportQueryService service = new(audit, support);

        ContentAuditProjection auditProjection = await service.RunAuditAsync();
        SupportPackageImportProjection supportProjection = await service.PreviewSupportPackageImportAsync("C:\\support.cpsupport");

        Assert.Contains("1 issue", auditProjection.Summary);
        Assert.AreEqual(1, auditProjection.BrokenReferenceCount);
        Assert.AreEqual(1, auditProjection.RecoveryActionCount);
        Assert.AreEqual(1, auditProjection.CleanupCandidateCount);
        Assert.IsTrue(supportProjection.HasDestructiveChanges);
        Assert.Contains("1 replace", supportProjection.Summary);
    }
}
