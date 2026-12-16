namespace ChurchPresenter.App.Tests.Structure;

/// <summary>Finds the repository root so structure tests can read source files.</summary>
internal static class RepoLocator
{
    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "REPO_MAP.md")))
                return dir.FullName;

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not find the repo root (the folder with REPO_MAP.md) from the test output directory.");
    }
}
