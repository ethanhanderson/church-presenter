using System.ComponentModel;

namespace ChurchPresenter.Services.Show;

/// <summary>
/// The place on screen where an action happened, and so the one place where its status icon shows (I175). There is no
/// global or default member on purpose: each report must name the place of its action. The Editor and Theme editor
/// pages own their own <see cref="OperatorAlertSlot"/>, so they are not on this list.
/// </summary>
public enum OperatorAlertArea
{
    /// <summary>The slide deck: takes and deck menu commands. Icon: the deck toolbar, beside the view-mode buttons.</summary>
    ShowDeck,

    /// <summary>The Show sidebar: library, playlist, and presentation commands, opens, and content loads. Icon: the pane header.</summary>
    ShowSidebar,

    /// <summary>The media drawer: media play and file commands. Icon: the drawer toolbar.</summary>
    MediaDrawer,

    /// <summary>The Show controls card (audio, stage, timers, messages, props, macros). Icon: the end of its tab bar.</summary>
    ShowControls,

    /// <summary>The Looks switcher in the title bar. Icon: a badge on the Looks button.</summary>
    Looks,
}

/// <summary>
/// The status of one place on screen: the newest issue there, or nothing (I175).
/// Ensures: <see cref="Current"/> holds only an <see cref="OperatorAlert"/>, so a confirmation never lights the icon.
/// A new issue replaces the old one. <see cref="Clear"/> runs when the operator dismisses the icon or the next action in
/// the same place succeeds; no timer clears an issue.
/// </summary>
public sealed class OperatorAlertSlot : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs CurrentChanged = new(nameof(Current));
    private static readonly PropertyChangedEventArgs HasAlertChanged = new(nameof(HasAlert));

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The newest issue, or null when the place has nothing to report.</summary>
    public OperatorAlert? Current { get; private set; }

    public bool HasAlert => Current is not null;

    /// <summary>Requires: an alert. Ensures: <see cref="Current"/> is the alert, and a change is raised each call.</summary>
    public void Raise(OperatorAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        bool had = HasAlert;
        Current = alert;
        PropertyChanged?.Invoke(this, CurrentChanged);
        if (!had)
            PropertyChanged?.Invoke(this, HasAlertChanged);
    }

    /// <summary>Ensures: <see cref="Current"/> is null. Does nothing when it is already null.</summary>
    public void Clear()
    {
        if (Current is null)
            return;

        Current = null;
        PropertyChanged?.Invoke(this, CurrentChanged);
        PropertyChanged?.Invoke(this, HasAlertChanged);
    }
}

/// <summary>
/// One <see cref="OperatorAlertSlot"/> for each Show and title-bar place (I175). The host registers one board, so a
/// view and the code that reports into it share the same slot.
/// Ensures: <see cref="Report"/> lights only the slot of its area, so an issue shows in one place only.
/// </summary>
public sealed class OperatorAlertBoard
{
    public OperatorAlertSlot ShowDeck { get; } = new();

    public OperatorAlertSlot ShowSidebar { get; } = new();

    public OperatorAlertSlot MediaDrawer { get; } = new();

    public OperatorAlertSlot ShowControls { get; } = new();

    public OperatorAlertSlot Looks { get; } = new();

    /// <summary>Ensures: the slot of <paramref name="area"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The area is not a member of <see cref="OperatorAlertArea"/>.</exception>
    public OperatorAlertSlot Slot(OperatorAlertArea area) => area switch
    {
        OperatorAlertArea.ShowDeck => ShowDeck,
        OperatorAlertArea.ShowSidebar => ShowSidebar,
        OperatorAlertArea.MediaDrawer => MediaDrawer,
        OperatorAlertArea.ShowControls => ShowControls,
        OperatorAlertArea.Looks => Looks,
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, "Unknown alert area."),
    };

    /// <summary>Requires: an area and an alert. Ensures: only that area's slot shows the alert.</summary>
    public void Report(OperatorAlertArea area, OperatorAlert alert) => Slot(area).Raise(alert);

    /// <summary>Ensures: that area's slot is empty. Call it when the next action in the area succeeds.</summary>
    public void Clear(OperatorAlertArea area) => Slot(area).Clear();
}
