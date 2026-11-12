namespace ChurchPresenter.Models.Content;

/// <summary>
/// URL rules for <c>videoStream</c> and <c>audioStream</c> playlist rows (LIB-009b, REQ-003a).
/// One place, so entry validation and package export cannot disagree.
/// </summary>
public static class StreamUrlRules
{
    private static readonly string[] AllowedSchemes = { "http", "https", "rtsp", "rtmp", "srt" };

    /// <summary>
    /// Accepts only an absolute URL with scheme http, https, rtsp, rtmp, or srt.
    /// On success <paramref name="normalized"/> is the trimmed original text, not a re-encoded form.
    /// </summary>
    public static bool TryValidate(string? url, out string normalized)
    {
        normalized = string.Empty;
        var text = url?.Trim();
        if (string.IsNullOrEmpty(text))
            return false;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
            return false;
        if (!AllowedSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase))
            return false;
        if (string.IsNullOrEmpty(uri.Host))
            return false;

        normalized = text;
        return true;
    }

    /// <summary>
    /// Removes user-info (<c>user:password@</c>) from a stream URL (REQ-003a). A text that is not an absolute
    /// URL is returned unchanged.
    /// </summary>
    public static string StripUserInfo(string url)
    {
        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.UserInfo))
            return url;

        var builder = new UriBuilder(uri) { UserName = string.Empty, Password = string.Empty };
        return builder.Uri.OriginalString;
    }
}
