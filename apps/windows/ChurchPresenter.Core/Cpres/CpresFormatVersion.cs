namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// Semver rule for <c>formatVersion</c> in <c>.cpres</c>, <c>.cplibrary</c>, <c>.cpplaylist</c>, and <c>.cpsupport</c> manifests.
/// Writers emit <see cref="Current"/>. Readers fail closed on an unsupported major. Gap: C305.
/// </summary>
public static class CpresFormatVersion
{
    /// <summary>The version every v1 writer emits.</summary>
    public const string Current = "1.0.0";

    /// <summary>
    /// Ensures: true only for a <c>MAJOR.MINOR.PATCH</c> string whose major is 1 (so <c>1.0.1</c> and <c>1.2.0</c> are true);
    /// false for null, empty, non-semver, or another major.
    /// </summary>
    public static bool IsSupported(string? formatVersion) =>
        throw new NotImplementedException("Skeleton stub: CpresFormatVersion.IsSupported.");
}
