namespace ChurchPresenter.Cloud.Remote;

/// <summary>Friendly text for a refused cloud call, for the host to show in an info bar.</summary>
/// <remarks>Ensures: the text holds no token, key, URL, or exception text (I136, I141); every <see cref="CloudFailure"/> case has a message.</remarks>
public static class CloudFailureMessages
{
    /// <summary>Returns the message for a failure.</summary>
    /// <param name="failure">The case the call threw.</param>
    /// <param name="isFileTransfer">True for an upload or a convert; the server then refuses a too large file as InvalidArgument.</param>
    public static string Describe(CloudFailure failure, bool isFileTransfer = false) => failure switch
    {
        CloudFailure.NotSignedIn => "Sign in to the cloud account first.",
        CloudFailure.Forbidden => "You need to be an owner or admin to do that.",
        CloudFailure.InvalidArgument => isFileTransfer
            ? "File is larger than the cloud limit (50 MB)."
            : "The cloud did not accept that value. Check it and try again.",
        CloudFailure.StateConflict => "That is not possible in the current state. Refresh the page and try again.",
        CloudFailure.BlobMissing => "A file is missing from the cloud copy.",
        CloudFailure.Offline => "You're offline. Local work continues; try again when you are connected.",
        _ => "The cloud call failed.",
    };
}
