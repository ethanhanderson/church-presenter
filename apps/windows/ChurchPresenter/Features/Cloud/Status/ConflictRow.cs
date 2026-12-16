using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Features.Cloud.Status;

/// <summary>One conflict as the flyout lists it.</summary>
/// <param name="Item">Key used to dismiss the conflict.</param>
/// <param name="Name">The item name, without its folder.</param>
/// <param name="Detail">The device and the time.</param>
public sealed record ConflictRow(SyncItemKey Item, string Name, string Detail)
{
    /// <summary>Builds a row from an engine conflict.</summary>
    public static ConflictRow From(SyncConflict conflict)
    {
        var value = conflict.Item.Value ?? string.Empty;
        var name = value[(value.LastIndexOf('/') + 1)..];
        return new ConflictRow(conflict.Item, name, $"{conflict.Device}, {conflict.At.ToLocalTime():g}");
    }
}
