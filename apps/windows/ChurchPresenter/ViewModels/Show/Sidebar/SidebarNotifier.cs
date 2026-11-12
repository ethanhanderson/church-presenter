using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>Severity of a sidebar notice. The view maps it to an <c>InfoBarSeverity</c>.</summary>
public enum SidebarNoticeSeverity
{
    Informational,
    Success,
    Warning,
    Error,
}

/// <summary>
/// One notice bar for the whole sidebar. Every failed command reports here so the operator sees a plain-language
/// message and never a crash or silence (LIB-077).
/// </summary>
public sealed partial class SidebarNotifier : ObservableObject
{
    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    [ObservableProperty]
    public partial SidebarNoticeSeverity Severity { get; set; } = SidebarNoticeSeverity.Informational;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>Reports a command result. Returns true when it succeeded and changed something.</summary>
    /// <param name="result">The command result.</param>
    /// <param name="attempted">Short phrase for the failure text, for example "Could not rename the library".</param>
    public bool Report(SidebarCommandResult result, string attempted)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Success)
            return result.AffectedIds.Count > 0;

        Show(SidebarErrorText.Describe(attempted, result.Error), SidebarNoticeSeverity.Error);
        return false;
    }

    /// <summary>
    /// Runs a UI action and turns any exception into a notice. This is the one catch-all at the UI boundary:
    /// a failed file operation or dialog must never crash the operator's screen.
    /// </summary>
    public async Task GuardAsync(Func<Task> action, string attempted)
    {
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // The operator cancelled. Nothing to report.
        }
#pragma warning disable CA1031 // Boundary handler by design.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Error($"{attempted}. {ex.Message}");
        }
    }

    public void Info(string message) => Show(message, SidebarNoticeSeverity.Informational);

    public void Error(string message) => Show(message, SidebarNoticeSeverity.Error);

    public void Show(string message, SidebarNoticeSeverity severity)
    {
        Message = message;
        Severity = severity;
        IsOpen = true;
    }

    [RelayCommand]
    private void Dismiss() => IsOpen = false;
}
