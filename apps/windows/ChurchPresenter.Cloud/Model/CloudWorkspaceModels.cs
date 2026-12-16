namespace ChurchPresenter.Cloud.Model;

/// <summary>One cloud workspace as the signed-in user sees it.</summary>
/// <remarks>Ensures: <paramref name="Role"/> is the signed-in user's own role; <paramref name="SizeBytes"/> sums stored blobs.</remarks>
public sealed record CloudWorkspaceSummary(Guid Id, string Name, CloudRole Role, DateTimeOffset UpdatedAt, long SizeBytes, int DeviceCount);

/// <summary>One member of a cloud workspace.</summary>
public sealed record CloudMember(Guid UserId, string Email, CloudRole Role, DateTimeOffset JoinedAt);

/// <summary>One open invite to a cloud workspace.</summary>
/// <remarks>Ensures: an expired invite cannot be accepted (server check). <paramref name="Token"/> is the secret the invitee passes to <c>AcceptInviteAsync</c>; the host shows it once and never logs or stores it (I136).</remarks>
public sealed record CloudInvite(Guid Id, string Email, CloudRole Role, DateTimeOffset ExpiresAt, string Token);
