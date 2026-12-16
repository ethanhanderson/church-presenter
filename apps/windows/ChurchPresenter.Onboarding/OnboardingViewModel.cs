using System.Collections.ObjectModel;
using System.Globalization;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Onboarding.Apply;
using ChurchPresenter.Onboarding.Flow;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Settings;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.Onboarding;

/// <summary>A cloud workspace the user can join.</summary>
public sealed record JoinableWorkspace(Guid Id, string Name, string Detail);

/// <summary>The setup dialog's state. No WinUI types, so tests drive it without a UI thread (I2, I142).</summary>
/// <remarks>
/// Requires: <see cref="LoadAsync"/> runs once before the dialog binds; every member runs on the UI thread.
/// Ensures:
/// <list type="bullet">
/// <item>Steps holds <c>OnboardingFlow.StepsFor(Workspace)</c> and is rebuilt when Workspace changes; CurrentStep is always in it.</item>
/// <item>LoadAsync reads the active root's binding (<c>IWorkspaceCatalog.ListLocalAsync</c>, path compared full and case-insensitive).
/// When bound: <see cref="IsActiveRootBound"/> is true, <see cref="BoundWorkspaceName"/> is the binding's name, Workspace starts as
/// CurrentCloud, and the Review line reads "Cloud workspace — {name}". A catalog failure counts as not bound.</item>
/// <item>Next validates the current step with <c>OnboardingFlow.Validate</c>; a failure sets IssueText and stays; Back always moves and clears IssueText.
/// Every command is disabled while a step check or an apply runs, so Back and Next cannot start in that window.</item>
/// <item>Setup cannot be skipped: there is no skip or cancel command. Every step after Library is optional (each has defaults), so
/// the user can press Next through them. <see cref="ReportCloseBlocked"/> explains why a close attempt did nothing.</item>
/// <item>No setting, root, or cloud workspace changes before Finish, except: sign-in and sign-out of either account, an accepted
/// invite, and the theme preview (<see cref="IOnboardingHost.PreviewTheme"/>; it is not saved, so a crash before Finish leaves the
/// saved theme).</item>
/// <item>Finish calls <see cref="OnboardingApplier.ApplyAsync"/> once; while it runs IsApplying is true and every command is disabled.
/// After every attempt ActiveRoot is read again. A cloud failure (<see cref="IsCloudFailure"/> true) keeps the dialog open on Review with
/// ApplyError set and offers retry or <see cref="FinishLocalCommand"/>. A generic failure (IsCloudFailure false) sets a text that does not
/// say what changed and offers retry only.</item>
/// <item>Identify labels hide when the user leaves the Displays step and on close.</item>
/// <item><see cref="CloseRequested"/> fires exactly once, with Completed: after a Completed apply or after FinishLocal. Nothing else
/// closes setup.</item>
/// <item>Errors from a cloud call show as text (<c>CloudFailureMessages</c>); no exception escapes a command.</item>
/// </list>
/// </remarks>
public sealed partial class OnboardingViewModel : ObservableObject
{
    private const string CloseBlockedText = "Finish setup to continue.";
    private const string FailureText = "Setup could not finish. Check the library folder and try again.";

    private readonly IOnboardingHost _host;
    private readonly OnboardingCloud _cloud;
    private readonly OnboardingApplier _applier;
    private readonly ISettingsService _settings;
    private readonly IContentDirectoryService _directories;
    private bool _loading;
    private bool _closed;
    private bool _navigating;
    private OnboardingStep _previousStep;
    private string _lastSuggestedJoinFolder = string.Empty;

    public OnboardingViewModel(
        IOnboardingHost host,
        OnboardingCloud cloud,
        OnboardingApplier applier,
        ISettingsService settings,
        IContentDirectoryService directories)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _cloud = cloud ?? throw new ArgumentNullException(nameof(cloud));
        _applier = applier ?? throw new ArgumentNullException(nameof(applier));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _directories = directories ?? throw new ArgumentNullException(nameof(directories));
    }

    /// <summary>Raised once when the dialog must close. The argument is how setup ended.</summary>
    public event EventHandler<OnboardingOutcome>? CloseRequested;

    // ---- Navigation --------------------------------------------------------------------------------------------

    public ObservableCollection<OnboardingStepItem> Steps { get; } = new();

    [ObservableProperty]
    public partial OnboardingStep CurrentStep { get; set; }

    [ObservableProperty]
    public partial string IssueText { get; set; } = string.Empty;

    /// <summary>"Next", or "Finish setup" on Review.</summary>
    public string NextText => CurrentStep switch
    {
        OnboardingStep.Welcome => "Get started",
        OnboardingStep.Review => "Finish setup",
        _ => "Next",
    };

    public bool CanGoBack => CurrentStep != OnboardingStep.Welcome && CanRun();

    // ---- Workspace ---------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial WorkspaceChoice Workspace { get; set; }

    [ObservableProperty]
    public partial string LocalRoot { get; set; } = string.Empty;

    /// <summary>The library folder the app uses today, for the "current" hint.</summary>
    [ObservableProperty]
    public partial string ActiveRoot { get; set; } = string.Empty;

    /// <summary>The active library is bound to a cloud workspace. The workspace step then offers CurrentCloud and CloudJoin only.</summary>
    [ObservableProperty]
    public partial bool IsActiveRootBound { get; set; }

    /// <summary>The bound workspace's name, or empty when <see cref="IsActiveRootBound"/> is false.</summary>
    [ObservableProperty]
    public partial string BoundWorkspaceName { get; set; } = string.Empty;

    // ---- Cloud account -----------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool IsSignedIn { get; set; }

    [ObservableProperty]
    public partial string AccountEmail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCodeSent { get; set; }

    [ObservableProperty]
    public partial string CloudWorkspaceName { get; set; } = string.Empty;

    public ObservableCollection<JoinableWorkspace> JoinableWorkspaces { get; } = new();

    [ObservableProperty]
    public partial JoinableWorkspace? SelectedJoinWorkspace { get; set; }

    [ObservableProperty]
    public partial string JoinFolder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AccountMessage { get; set; } = string.Empty;

    // ---- Displays ----------------------------------------------------------------------------------------------

    public ObservableCollection<OnboardingDisplay> Displays { get; } = new();

    [ObservableProperty]
    public partial int? AudienceDisplay { get; set; }

    [ObservableProperty]
    public partial int? StageDisplay { get; set; }

    // ---- Preferences -------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial OnboardingTheme Theme { get; set; }

    [ObservableProperty]
    public partial bool ManageMediaAutomatically { get; set; } = true;

    [ObservableProperty]
    public partial bool AutoSave { get; set; } = true;

    [ObservableProperty]
    public partial bool AutoCheckUpdates { get; set; } = true;

    /// <summary>True for a join: the shared preferences come from the workspace, so the page shows them read-only with a note.</summary>
    public bool SharedPreferencesComeFromWorkspace => Workspace == WorkspaceChoice.CloudJoin;

    // ---- Set lists ---------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool IsSundayManagerSignedIn { get; set; }

    [ObservableProperty]
    public partial string SundayManagerEmail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SundayManagerMessage { get; set; } = string.Empty;

    // ---- Apply -------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsApplying { get; set; }

    [ObservableProperty]
    public partial string ApplyText { get; set; } = string.Empty;

    /// <summary>0 to 100, or -1 while the size is unknown.</summary>
    [ObservableProperty]
    public partial double ApplyPercent { get; set; } = -1;

    [ObservableProperty]
    public partial string ApplyError { get; set; } = string.Empty;

    /// <summary>True when the last apply failed in the cloud step; false for any other failure. Review shows "Finish without the cloud step" only for true.</summary>
    [ObservableProperty]
    public partial bool IsCloudFailure { get; set; }

    /// <summary>One line for each choice, for the Review page.</summary>
    public ObservableCollection<OnboardingSummaryLine> Summary { get; } = new();

    // ---- Life cycle --------------------------------------------------------------------------------------------

    /// <summary>Reads settings, the active root, displays, and both sign-in states; builds Steps; sets CurrentStep to Welcome.</summary>
    public async Task LoadAsync()
    {
        _loading = true;
        try
        {
            // At launch the dialog can open while startup still loads settings; load first so the prefill is the saved values.
            await _settings.LoadAsync().ConfigureAwait(true);
            ReadSettingsAndDisplays();
            await ReadBindingAsync().ConfigureAwait(true);
            ReadSignInStates();
            await RefreshJoinableAsync().ConfigureAwait(true);
            RebuildSteps();
            CurrentStep = OnboardingStep.Welcome;
            UpdateStepStates();
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Builds the immutable choices from the current properties.</summary>
    public OnboardingChoices BuildChoices() => new(
        Workspace,
        LocalRoot.Trim(),
        CloudWorkspaceName.Trim(),
        SelectedJoinWorkspace?.Id,
        JoinFolder.Trim(),
        AudienceDisplay,
        StageDisplay,
        Theme,
        ManageMediaAutomatically,
        AutoSave,
        AutoCheckUpdates);

    internal static string Describe(CloudFailure failure, bool isFileTransfer) =>
        CloudFailureMessages.Describe(failure, isFileTransfer);

    private void ReadSettingsAndDisplays()
    {
        Displays.Clear();
        foreach (var display in _host.GetDisplays())
            Displays.Add(display);

        ActiveRoot = _directories.GetDocumentsDataDirectory();
        var initial = OnboardingSettingsMapper.FromSettings(_settings.Settings, ActiveRoot, Displays.ToList());
        Workspace = initial.Workspace;
        LocalRoot = initial.LocalRoot;
        CloudWorkspaceName = initial.CloudWorkspaceName;
        JoinFolder = initial.JoinFolder;
        AudienceDisplay = initial.AudienceDisplay;
        StageDisplay = initial.StageDisplay;
        Theme = initial.Theme;
        ManageMediaAutomatically = initial.ManageMediaAutomatically;
        AutoSave = initial.AutoSave;
        AutoCheckUpdates = initial.AutoCheckUpdates;
        _lastSuggestedJoinFolder = string.Empty;
    }

    private async Task ReadBindingAsync()
    {
        IsActiveRootBound = false;
        BoundWorkspaceName = string.Empty;
        try
        {
            var active = NormalizeRoot(ActiveRoot);
            var local = await _cloud.Catalog.ListLocalAsync().ConfigureAwait(true);
            var bound = local.FirstOrDefault(l => l.Binding is not null
                && string.Equals(NormalizeRoot(l.ContentRootPath), active, StringComparison.OrdinalIgnoreCase));
            if (bound?.Binding is { } binding)
            {
                IsActiveRootBound = true;
                BoundWorkspaceName = binding.WorkspaceName;
                LocalRoot = ActiveRoot;
                Workspace = WorkspaceChoice.CurrentCloud;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A catalog failure counts as not bound; the library then shows as local.
        }
    }

    private static string NormalizeRoot(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private void ReadSignInStates()
    {
        ReadWorkspacesState();
        var state = _cloud.SundayManagerAuth.State;
        IsSundayManagerSignedIn = IsLive(state);
        SundayManagerEmail = EmailOf(state) ?? SundayManagerEmail;
    }

    private void ReadWorkspacesState()
    {
        var state = _cloud.WorkspacesAuth.State;
        IsSignedIn = IsLive(state);
        AccountEmail = EmailOf(state) ?? AccountEmail;
    }

    private static bool IsLive(CloudAccountState state) => state is CloudAccountState.SignedIn or CloudAccountState.Offline;

    private static string? EmailOf(CloudAccountState state) => state switch
    {
        CloudAccountState.SignedIn s => s.Email,
        CloudAccountState.Offline o => o.Email,
        CloudAccountState.Expired e => e.Email,
        _ => null,
    };

    private async Task RefreshJoinableAsync()
    {
        JoinableWorkspaces.Clear();
        SelectedJoinWorkspace = null;
        if (!IsSignedIn)
            return;

        try
        {
            var onThisPc = await KnownBindingsAsync().ConfigureAwait(true);
            var all = await _cloud.WorkspaceApi.ListWorkspacesAsync().ConfigureAwait(true);
            foreach (var workspace in all.Where(w => !onThisPc.Contains(w.Id)))
                JoinableWorkspaces.Add(new JoinableWorkspace(workspace.Id, workspace.Name, DetailOf(workspace)));
        }
        catch (CloudException ex)
        {
            AccountMessage = Describe(ex.Failure, isFileTransfer: false);
        }
    }

    private async Task<HashSet<Guid>> KnownBindingsAsync()
    {
        var local = await _cloud.Catalog.ListLocalAsync().ConfigureAwait(true);
        return local.Where(l => l.Binding is not null).Select(l => l.Binding!.WorkspaceId).ToHashSet();
    }

    private static string DetailOf(CloudWorkspaceSummary workspace)
    {
        var devices = workspace.DeviceCount == 1 ? "1 device" : $"{workspace.DeviceCount} devices";
        return $"{workspace.Role} · {devices} · {SizeText(workspace.SizeBytes)}";
    }

    private static string SizeText(long bytes) => bytes < 1024 * 1024
        ? $"{bytes / 1024} KB"
        : $"{(bytes / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture)} MB";

    // ---- Steps -------------------------------------------------------------------------------------------------

    private void RebuildSteps()
    {
        Steps.Clear();
        foreach (var step in OnboardingFlow.StepsFor(Workspace))
            Steps.Add(new OnboardingStepItem(step, TitleOf(step)));

        if (Steps.All(i => i.Step != CurrentStep))
            CurrentStep = OnboardingStep.Workspace;

        UpdateStepStates();
    }

    private void UpdateStepStates()
    {
        var number = 1;
        var seenCurrent = false;
        foreach (var item in Steps)
        {
            item.Number = number++;
            if (item.Step == CurrentStep)
            {
                seenCurrent = true;
                item.State = OnboardingStepState.Current;
            }
            else
            {
                item.State = seenCurrent ? OnboardingStepState.Upcoming : OnboardingStepState.Done;
            }
        }
    }

    private static string TitleOf(OnboardingStep step) => step switch
    {
        OnboardingStep.Welcome => "Welcome",
        OnboardingStep.Workspace => "Library",
        OnboardingStep.CloudAccount => "Cloud account",
        OnboardingStep.Displays => "Screens",
        OnboardingStep.Preferences => "Preferences",
        OnboardingStep.SetLists => "Sunday Manager",
        _ => "Review",
    };

    partial void OnCurrentStepChanged(OnboardingStep value)
    {
        UpdateStepStates();
        OnPropertyChanged(nameof(NextText));
        OnPropertyChanged(nameof(CanGoBack));
        BackCommand.NotifyCanExecuteChanged();
        if (_previousStep == OnboardingStep.Displays && value != OnboardingStep.Displays)
            _host.HideIdentify();

        _previousStep = value;
        if (value == OnboardingStep.Review)
            RebuildSummary();
    }

    partial void OnWorkspaceChanged(WorkspaceChoice value)
    {
        OnPropertyChanged(nameof(SharedPreferencesComeFromWorkspace));
        RebuildSteps();
        if (_loading)
            return;

        if (value == WorkspaceChoice.CloudJoin && string.IsNullOrWhiteSpace(JoinFolder))
            SuggestJoinFolder();
        else if (value == WorkspaceChoice.CloudNew && string.IsNullOrWhiteSpace(CloudWorkspaceName))
            CloudWorkspaceName = Path.GetFileName(Path.TrimEndingDirectorySeparator(LocalRoot));
    }

    partial void OnSelectedJoinWorkspaceChanged(JoinableWorkspace? value)
    {
        if (_loading || value is null)
            return;

        if (string.IsNullOrWhiteSpace(JoinFolder) || JoinFolder == _lastSuggestedJoinFolder)
            SuggestJoinFolder();
    }

    partial void OnThemeChanged(OnboardingTheme value)
    {
        if (!_loading)
            _host.PreviewTheme(value);
    }

    partial void OnIsApplyingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanGoBack));
        foreach (var command in AllCommands())
            command.NotifyCanExecuteChanged();
    }

    private IEnumerable<IRelayCommand> AllCommands() =>
    [
        NextCommand, BackCommand, GoToCommand, FinishLocalCommand, SignInCommand, SendCodeCommand,
        VerifyCodeCommand, SignOutCommand, AcceptInviteCommand, SundayManagerSignInCommand, SundayManagerSignOutCommand,
        AssignAudienceCommand, AssignStageCommand, IdentifyCommand,
    ];

    private bool CanRun() => !IsApplying && !_navigating;

    private void SetNavigating(bool value)
    {
        _navigating = value;
        OnPropertyChanged(nameof(CanGoBack));
        foreach (var command in AllCommands())
            command.NotifyCanExecuteChanged();
    }

    private void RefreshActiveRoot()
    {
        try
        {
            ActiveRoot = _directories.GetDocumentsDataDirectory();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Keep the last known root; the next attempt reads it again.
        }
    }

    private void SuggestJoinFolder()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!Path.IsPathRooted(documents))
            return;

        var suggestion = OnboardingFolders.SuggestJoinFolder(documents, SelectedJoinWorkspace?.Name ?? string.Empty, ActiveRoot);
        _lastSuggestedJoinFolder = suggestion;
        JoinFolder = suggestion;
    }

    // ---- Navigation commands -----------------------------------------------------------------------------------

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task NextAsync()
    {
        if (!CanRun())
            return;

        SetNavigating(true);
        try
        {
            await NextCoreAsync().ConfigureAwait(true);
        }
        finally
        {
            SetNavigating(false);
        }
    }

    private async Task NextCoreAsync()
    {
        if (CurrentStep == OnboardingStep.Review)
        {
            await FinishAsync().ConfigureAwait(true);
            return;
        }

        var choices = BuildChoices();
        var issue = OnboardingFlow.Validate(CurrentStep, choices, await BuildFactsAsync(choices).ConfigureAwait(true));
        if (issue is not null)
        {
            IssueText = issue.Message;
            return;
        }

        IssueText = string.Empty;
        MoveTo(OnboardingFlow.Next(CurrentStep, Workspace));
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        if (!CanRun())
            return;

        IssueText = string.Empty;
        MoveTo(OnboardingFlow.Previous(CurrentStep, Workspace));
    }

    /// <summary>From Review: jump to a step to change it. Requires: the step is in Steps.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void GoTo(OnboardingStep step)
    {
        if (!CanRun() || Steps.All(i => i.Step != step))
            return;

        IssueText = string.Empty;
        CurrentStep = step;
    }

    private void MoveTo(OnboardingStep? step)
    {
        if (step is { } target)
            CurrentStep = target;
    }

    private async Task<OnboardingFacts> BuildFactsAsync(OnboardingChoices choices)
    {
        var joinFolderValid = OnboardingFolders.IsValidRootedPath(choices.JoinFolder);
        var overlaps = joinFolderValid && OnboardingFolders.OverlapsAny(choices.JoinFolder, await KnownRootsAsync().ConfigureAwait(true));
        return new OnboardingFacts(
            IsSignedIn,
            OnboardingFolders.IsValidRootedPath(choices.LocalRoot),
            OnboardingFolders.IsEmptyOrMissing(choices.JoinFolder),
            overlaps,
            IsActiveRootBound);
    }

    private async Task<List<string>> KnownRootsAsync()
    {
        var roots = new List<string>();
        try
        {
            var local = await _cloud.Catalog.ListLocalAsync().ConfigureAwait(true);
            roots.AddRange(local.Select(l => l.ContentRootPath));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The catalog list is best effort here; the active root below still guards the common overlap.
        }

        roots.Add(ActiveRoot);
        return roots.Where(OnboardingFolders.IsValidRootedPath).ToList();
    }

    // ---- Finish ------------------------------------------------------------------------------------------

    private async Task FinishAsync()
    {
        var choices = BuildChoices();
        var blocked = OnboardingFlow.FirstBlocked(choices, await BuildFactsAsync(choices).ConfigureAwait(true));
        if (blocked is { } found)
        {
            CurrentStep = found.Step;
            IssueText = found.Issue.Message;
            return;
        }

        IssueText = string.Empty;
        if (await ApplyAsync(choices).ConfigureAwait(true))
            Close(OnboardingOutcome.Completed);
    }

    private async Task<bool> ApplyAsync(OnboardingChoices choices)
    {
        ApplyError = string.Empty;
        IsCloudFailure = false;
        ApplyText = string.Empty;
        ApplyPercent = -1;
        IsApplying = true;
        try
        {
            var result = await _applier.ApplyAsync(choices, ActiveRoot, new SyncProgress(ReportProgress)).ConfigureAwait(true);
            return OnApplyResult(result);
        }
        catch (Exception)
        {
            ApplyError = FailureText;
            return false;
        }
        finally
        {
            RefreshActiveRoot();
            IsApplying = false;
        }
    }

    private bool OnApplyResult(OnboardingApplyResult result)
    {
        if (result is OnboardingApplyResult.CloudFailed failed)
        {
            ApplyError = failed.Message;
            IsCloudFailure = true;
            return false;
        }

        return true;
    }

    private void ReportProgress(CloudTransferProgress progress)
    {
        var verb = progress.Phase switch
        {
            "upload" => "Uploading",
            "download" => "Downloading",
            _ => "Working on",
        };
        ApplyText = progress.FilesTotal > 0
            ? $"{verb} {progress.FilesDone} of {progress.FilesTotal} {(progress.FilesTotal == 1 ? "file" : "files")}"
            : verb;
        ApplyPercent = PercentOf(progress);
    }

    private static double PercentOf(CloudTransferProgress progress)
    {
        if (progress.BytesTotal > 0)
            return Math.Clamp(progress.BytesDone * 100.0 / progress.BytesTotal, 0, 100);

        return progress.FilesTotal > 0 ? Math.Clamp(progress.FilesDone * 100.0 / progress.FilesTotal, 0, 100) : -1;
    }

    /// <summary>Runs the callback on the reporting thread, so tests stay deterministic.</summary>
    /// <summary>
    /// Reports on the context that created it. A report from that context runs at once (tests stay deterministic);
    /// a report from a worker thread is posted, because the bound properties belong to the UI thread.
    /// </summary>
    private sealed class SyncProgress(Action<CloudTransferProgress> report) : IProgress<CloudTransferProgress>
    {
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;

        public void Report(CloudTransferProgress value)
        {
            if (_context is null || SynchronizationContext.Current == _context)
                report(value);
            else
                _context.Post(_ => report(value), null);
        }
    }

    private void Close(OnboardingOutcome outcome)
    {
        if (_closed)
            return;

        _closed = true;
        CloseRequested?.Invoke(this, outcome);
    }

    /// <summary>Called by the host when the user tried to close the app window or the dialog before Finish.</summary>
    /// <remarks>
    /// Ensures: IssueText says that setup must finish first; changes nothing else;
    /// does nothing after <see cref="CloseRequested"/> fired.
    /// </remarks>
    public void ReportCloseBlocked()
    {
        if (_closed)
            return;

        IssueText = CloseBlockedText;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task FinishLocalAsync()
    {
        if (!CanRun())
            return;

        if (await FinishLocalCoreAsync().ConfigureAwait(true))
            Close(OnboardingOutcome.Completed);
    }

    private async Task<bool> FinishLocalCoreAsync()
    {
        IsApplying = true;
        try
        {
            await _applier.FinishLocalAsync(BuildChoices(), ActiveRoot).ConfigureAwait(true);
            ApplyError = string.Empty;
            IsCloudFailure = false;
            return true;
        }
        catch (Exception)
        {
            ApplyError = FailureText;
            IsCloudFailure = false;
            return false;
        }
        finally
        {
            RefreshActiveRoot();
            IsApplying = false;
        }
    }

    // ---- Displays ----------------------------------------------------------------------------------------------

    /// <summary>Selects a display for a role. Ensures the two roles never share one display (the other role clears).</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void AssignAudience(int? displayIndex)
    {
        AudienceDisplay = displayIndex;
        if (displayIndex is not null && StageDisplay == displayIndex)
            StageDisplay = null;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void AssignStage(int? displayIndex)
    {
        StageDisplay = displayIndex;
        if (displayIndex is not null && AudienceDisplay == displayIndex)
            AudienceDisplay = null;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Identify(int displayIndex)
    {
        try
        {
            _host.ToggleIdentify(displayIndex);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The labels are a convenience; a host fault must not break the dialog.
        }
    }
}

/// <summary>One Review line: the step, a label, and the chosen value.</summary>
public sealed record OnboardingSummaryLine(OnboardingStep Step, string Label, string Value);
