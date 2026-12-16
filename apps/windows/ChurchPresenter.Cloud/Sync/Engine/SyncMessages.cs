namespace ChurchPresenter.Cloud.Sync.Engine;

/// <summary>User-facing text for <c>SyncStatus.Failed</c>. No token, URL, or exception text (I141).</summary>
internal static class SyncMessages
{
    public const string Unexpected = "Sync stopped because of an unexpected error. See the log for details.";
    public const string Refused = "The cloud refused a request. Check your role in this workspace.";

    public static string Download(string path) => $"Could not download '{path}'.";

    public static string DownloadChecksum(string path) => $"Could not download '{path}': the file did not match its checksum.";

    public static string Upload(string path) => $"Could not upload '{path}'.";

    public static string Local(string path) => $"Could not change '{path}' on this computer.";

    public static string DeleteRemote(string path) => $"Could not delete '{path}' in the cloud.";

    public static string CaseCollision(string path) => $"Could not upload '{path}': another file in the cloud has the same name with different letter case.";

    public const string ScanFailed = "Could not read a folder in the content root. Nothing was changed in the cloud.";

    public static string Conflict(string item) => $"Could not keep both versions of '{item}'. It was left as it is.";
}
