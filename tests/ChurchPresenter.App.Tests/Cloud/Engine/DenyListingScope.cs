using System.Security.AccessControl;
using System.Security.Principal;

namespace ChurchPresenter.App.Tests.Cloud.Engine;

/// <summary>Denies the current user the right to list a folder until disposed: an unreadable folder for scan tests (Windows).</summary>
internal sealed class DenyListingScope : IDisposable
{
    private readonly DirectoryInfo _directory;
    private readonly FileSystemAccessRule _rule;

    public DenyListingScope(string path)
    {
        _directory = new DirectoryInfo(path);
        _rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = _directory.GetAccessControl();
        security.AddAccessRule(_rule);
        _directory.SetAccessControl(security);
    }

    public void Dispose()
    {
        var security = _directory.GetAccessControl();
        security.RemoveAccessRule(_rule);
        _directory.SetAccessControl(security);
    }
}
