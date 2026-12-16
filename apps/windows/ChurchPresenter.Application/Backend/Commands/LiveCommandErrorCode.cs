namespace ChurchPresenter.Backend.Commands;

/// <summary>
/// Typed reason for a rejected live command (skeleton target, REQ-AUT-067, REQ-RT-023).
/// Not used yet: <c>DispatchReceipt.Error</c> is still free text (see CAVEATS C103).
/// Ensures (target): every rejected receipt and command-log entry carries exactly one non-<see cref="None"/> code.
/// </summary>
public enum LiveCommandErrorCode
{
    /// <summary>The command was accepted.</summary>
    None,

    /// <summary>The command kind has no executor route.</summary>
    UnknownCommandKind,

    /// <summary>A macro id did not resolve.</summary>
    UnknownMacroId,

    /// <summary>A nested macro expansion found a cycle.</summary>
    MacroCycle,

    /// <summary>The command kind does not accept StageOnly delivery.</summary>
    StageOnlyRejectedForKind,

    /// <summary>The bounded command bus was full; network and device producers fail fast.</summary>
    BusBackpressure,

    /// <summary>A network listener refused a non-loopback client.</summary>
    BindAddressDenied,

    /// <summary>A Network Link peer used an id that is not known here.</summary>
    NetworkLinkUnknownId,

    /// <summary>A timecode-driven command arrived while timecode was not locked.</summary>
    TimecodeUnlocked,

    /// <summary>A calendar item precondition was false at fire time.</summary>
    CalendarPreconditionFailed,

    /// <summary>Cue preparation failed; the snapshot did not change.</summary>
    PreparationFailed,
}
