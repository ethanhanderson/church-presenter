using System.Text.Json;

namespace ChurchPresenter.Services.Content;

/// <summary>
/// Picks a portable content root when Windows Documents Known Folder (often OneDrive)
/// is a different directory than <c>%USERPROFILE%\Documents</c> (REQ-CNT-018).
/// </summary>
public static class ContentRootDiscovery
{
    public const string ContentRootFolderName = "Church Presenter";

    /// <summary>
    /// Default Documents Known Folder plus the profile Documents folder when they differ.
    /// </summary>
    public static IReadOnlyList<string> EnumerateDefaultCandidates(string defaultDocumentsRoot)
    {
        var candidates = new List<string>();
        AddCandidate(candidates, defaultDocumentsRoot);

        string profileDocuments = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Documents",
            ContentRootFolderName);
        AddCandidate(candidates, profileDocuments);

        return candidates;
    }

    /// <summary>
    /// Prefers a candidate whose library/playlist registry has entries. Ties keep
    /// <paramref name="defaultDocumentsRoot"/>. Empty roots stay on the default.
    /// </summary>
    public static string SelectContentRoot(
        IReadOnlyList<string> candidates,
        string defaultDocumentsRoot)
    {
        string fallback = Path.GetFullPath(defaultDocumentsRoot);
        if (candidates.Count == 0)
            return fallback;

        string best = fallback;
        int bestScore = ScoreContentRoot(fallback);
        foreach (string candidate in candidates)
        {
            string full = Path.GetFullPath(candidate);
            int score = ScoreContentRoot(full);
            if (score > bestScore)
            {
                best = full;
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>Library plus playlist index entry counts. Zero if the root has no registry yet.</summary>
    public static int ScoreContentRoot(string contentRoot)
    {
        if (string.IsNullOrWhiteSpace(contentRoot))
            return 0;

        return CountIndexEntries(Path.Combine(contentRoot, "Libraries", "Index.json"))
            + CountIndexEntries(Path.Combine(contentRoot, "Playlists", "Index.json"));
    }

    public static int CountIndexEntries(string indexPath)
    {
        if (!File.Exists(indexPath))
            return 0;

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(indexPath));
            if (document.RootElement.TryGetProperty("entries", out JsonElement entries)
                && entries.ValueKind == JsonValueKind.Array)
            {
                return entries.GetArrayLength();
            }
        }
        catch (JsonException)
        {
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return 0;
    }

    private static void AddCandidate(List<string> candidates, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        string full = Path.GetFullPath(path);
        if (candidates.Any(existing => string.Equals(existing, full, StringComparison.OrdinalIgnoreCase)))
            return;

        candidates.Add(full);
    }
}
