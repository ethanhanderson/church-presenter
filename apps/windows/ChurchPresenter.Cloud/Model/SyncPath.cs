namespace ChurchPresenter.Cloud.Model;

/// <summary>
/// A content-root-relative file path with forward slashes: the sync unit on the wire. <see cref="Parse"/> is the only way to make one.
/// </summary>
/// <remarks>
/// Requires (<see cref="Parse"/>), the same rules as the SQL function <c>cloud.is_valid_path</c> plus the Windows rules below:
/// length 1 to 1024; no leading or trailing '/'; no backslash; no empty segment (no '//'); no '.' or '..' segment; no control
/// character; no ':' anywhere (so no drive letter); the first segment is not <c>MachineState</c> or <c>.cloud-trash</c> (case-insensitive);
/// no segment ends in '.' or a space; no segment is a Windows reserved device name (CON, PRN, AUX, NUL, COM1 to COM9, LPT1 to LPT9),
/// with or without an extension, in any case. Violation throws <see cref="ArgumentException"/>.
/// Ensures: a parsed value cannot leave the content root (I135). Equality and hashing are <see cref="StringComparison.OrdinalIgnoreCase"/>;
/// <see cref="Value"/> keeps the original casing. <c>default(SyncPath)</c> has a null <see cref="Value"/> and is invalid: every API in this
/// project rejects it (throws <see cref="ArgumentException"/> or ignores it as stated per member).
/// </remarks>
public readonly record struct SyncPath
{
    private SyncPath(string value) => Value = value;

    /// <summary>The path text, or null for <c>default</c> (invalid).</summary>
    public string? Value { get; }

    /// <summary>Tells whether this is a parsed value (false for <c>default</c>).</summary>
    public bool IsValid => Value is not null;

    /// <summary>Validates and wraps a relative path. See the type remarks for the rules.</summary>
    public static SyncPath Parse(string value)
    {
        var problem = FindProblem(value);
        if (problem is not null)
            throw new ArgumentException($"Invalid sync path '{value}': {problem}.", nameof(value));

        return new SyncPath(value);
    }

    /// <inheritdoc />
    public bool Equals(SyncPath other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override int GetHashCode() => Value is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;

    private static string? FindProblem(string? value)
    {
        var whole = FindWholePathProblem(value);
        if (whole is not null)
            return whole;

        var segments = value!.Split('/');
        if (IsExcludedRoot(segments[0]))
            return "the first segment is reserved";

        foreach (var segment in segments)
        {
            var problem = FindSegmentProblem(segment);
            if (problem is not null)
                return problem;
        }

        return null;
    }

    private static string? FindWholePathProblem(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 1024)
            return "length must be 1 to 1024";
        if (value.StartsWith('/') || value.EndsWith('/'))
            return "must not start or end with '/'";
        if (value.Contains('\\') || value.Contains(':'))
            return "must not contain a backslash or ':'";
        return value.Any(char.IsControl) ? "must not contain a control character" : null;
    }

    private static string? FindSegmentProblem(string segment)
    {
        if (segment.Length == 0 || segment == "." || segment == "..")
            return "must not hold an empty, dot, or dot-dot segment";
        if (segment.EndsWith('.') || segment.EndsWith(' '))
            return "a segment must not end in '.' or a space";
        return IsReservedDeviceName(segment) ? "a segment must not be a Windows device name" : null;
    }

    private static bool IsExcludedRoot(string first) =>
        first.Equals("MachineState", StringComparison.OrdinalIgnoreCase)
        || first.Equals(".cloud-trash", StringComparison.OrdinalIgnoreCase);

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static bool IsReservedDeviceName(string segment)
    {
        var dot = segment.IndexOf('.');
        return ReservedDeviceNames.Contains(dot < 0 ? segment : segment[..dot]);
    }
}
