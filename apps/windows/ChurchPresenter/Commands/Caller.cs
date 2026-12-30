using ChurchPresenter.Data;

namespace ChurchPresenter.Commands;

/// <summary>
/// Who gives the command, and what the user lets it do: an agent on this computer, or a device with a key. See <see cref="AgentAccess"/> and
/// <see cref="Remote"/>.
/// </summary>
sealed record Caller(string Name, bool CanRead, bool CanEdit, bool CanGoLive)
{
    static Caller? _now;
    static Caller Agent => new("an agent", AgentAccess.CanEdit, AgentAccess.CanEdit, AgentAccess.CanGoLive) { IsAgent = true };

    /// <summary>The caller of the command that runs. Only one command runs at a time, on the UI thread.</summary>
    public static Caller Now { get => _now ?? Agent; }
    /// <summary>For the time of one command. Null is an agent.</summary>
    public static void Set(Caller? caller) => _now = caller;

    public static Caller Of(RemoteDevice d) => new(d.Name, true, d.May >= RemoteRole.Edit, d.May >= RemoteRole.Show);

    public bool IsAgent { get; private init; }
    /// <summary>The name at the start of a sentence.</summary>
    public string Subject => IsAgent ? "An agent" : Name;
    /// <summary>The name in the undo menu.</summary>
    public string Label => IsAgent ? "Agent" : Name;
}
