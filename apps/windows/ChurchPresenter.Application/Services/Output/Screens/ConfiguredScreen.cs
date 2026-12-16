using ChurchPresenter.Backend.Output;

namespace ChurchPresenter.Services.Output.Screens;

/// <summary>One slot of a configured screen and the display that fills it on this machine.</summary>
/// <param name="Slot">Zero-based slot.</param>
/// <param name="DisplayKey">Assigned <c>MonitorInfoDto.StableKey</c>, or null when the slot is free.</param>
/// <param name="DisplayName">Connected name, else the last known name, else empty.</param>
/// <param name="IsConnected">True when the assigned display is connected now; false for a free slot.</param>
public sealed record ScreenSlotAssignment(int Slot, string? DisplayKey, string DisplayName, bool IsConnected);

/// <summary>
/// One operator-configured output screen with its machine-local slot assignments (I147).
/// Ensures: <see cref="Slots"/> holds exactly <see cref="ScreenArrangement.SlotCount"/> items (Mirror: assigned slots plus one free slot, at most
/// <see cref="ScreenArrangement.MaxMirrorSlots"/>), ordered by slot.
/// </summary>
/// <param name="Id">Stable screen id; never derived from a display (I20).</param>
/// <param name="Name">Operator-facing name.</param>
/// <param name="Kind">Audience or Stage.</param>
/// <param name="Arrangement">Arrangement.</param>
/// <param name="CellWidth">Width of one output cell in pixels.</param>
/// <param name="CellHeight">Height of one output cell in pixels.</param>
/// <param name="Slots">Slots with their assignments.</param>
public sealed record ConfiguredScreen(
    string Id,
    string Name,
    OutputScreenKind Kind,
    ScreenArrangement Arrangement,
    int CellWidth,
    int CellHeight,
    IReadOnlyList<ScreenSlotAssignment> Slots);
