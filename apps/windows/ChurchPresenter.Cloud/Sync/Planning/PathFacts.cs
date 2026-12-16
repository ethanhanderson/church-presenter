using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync.Planning;

/// <summary>The baseline, local, and remote state of one path, with the derived change flags the planner reads.</summary>
internal sealed class PathFacts(SyncPath path)
{
    public SyncPath Path { get; } = path;

    public BaseEntry? Base { get; set; }

    public FileStamp? Local { get; set; }

    public RemoteEntry? Remote { get; set; }

    /// <summary>Local and remote are both live with the same content (a converged path counts as changed on neither side).</summary>
    public bool Converged => Local is not null && Remote is { Deleted: false } r && SameSha(Local.Sha256, r.Sha256);

    /// <summary>The local file is new or differs from the baseline, and the remote does not already hold the same content.</summary>
    public bool LocalEdit => Local is not null && !Converged && (Base is null || !SameSha(Local.Sha256, Base.Sha256));

    /// <summary>The remote row is live and is new or differs from the baseline, and the local file does not already hold it.</summary>
    public bool RemoteEdit => Remote is { Deleted: false } r && !Converged && (Base is null || !SameSha(r.Sha256, Base.Sha256));

    public bool LocalDeletedBase => Base is not null && Local is null;

    public bool RemoteDeletedBase => Base is not null && Remote is { Deleted: true };

    /// <summary>The remote row, or the baseline read as a remote row when the remote map has none ("R absent" means R = B).</summary>
    public RemoteEntry? EffectiveRemote => Remote ?? FromBase();

    /// <summary>The remote content is the baseline content but its revision moved.</summary>
    public bool RevisionDrift =>
        Base is not null && EffectiveRemote is { Deleted: false } r && SameSha(r.Sha256, Base.Sha256) && r.Revision != Base.Revision;

    public static bool SameSha(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private RemoteEntry? FromBase() =>
        Base is null ? null : new RemoteEntry(Base.Path, Base.Sha256, 0, Base.Revision, 0, false, null, default);
}
