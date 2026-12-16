using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.Features.Cloud.SetLists;

/// <summary>The sign-in client of the set-list source. A named wrapper so DI can tell it from the workspace sign-in client (I136).</summary>
public sealed record SundayManagerAuth(ICloudAuthClient Client);
