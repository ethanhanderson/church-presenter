namespace ChurchPresenter.Services.Automation;

// How one editor field reads, commits, and lists its choices, testable without WinUI (C808). The host field view model only adapts these.

/// <summary>The field rules of the macro editor's property panels. Pure.</summary>
public static class MacroFieldEditing
{
    /// <summary>True for free text, numbers, seconds, and times (a text box).</summary>
    public static bool IsText(MacroFieldKind kind) => kind is MacroFieldKind.Text or MacroFieldKind.Number or MacroFieldKind.Duration or MacroFieldKind.Time;

    /// <summary>True for every kind the operator types (text-like kinds and name/value pairs): typed text may stay after a reload.</summary>
    public static bool IsTyped(MacroFieldKind kind) => IsText(kind) || kind == MacroFieldKind.Pairs;

    /// <summary>True for a single choice or reference picker.</summary>
    public static bool IsPicker(MacroFieldKind kind) => kind is MacroFieldKind.Choice or MacroFieldKind.Reference;

    /// <summary>
    /// Writes <paramref name="value"/> into <paramref name="record"/> through the field table. Returns the parse error, or null.
    /// Ensures: <paramref name="apply"/> runs only when the field value changes (a rewrite with the same value, such as the same pairs in a new
    /// dictionary, is not an edit); a read-only field, a missing record, or bad text writes nothing.
    /// </summary>
    public static string? Commit<T>(MacroFieldSpec<T> spec, T? record, Action<T> apply, string value)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(apply);
        if (spec.Kind == MacroFieldKind.ReadOnly || record is null)
            return null;

        try
        {
            T next = spec.Write(record, value);
            if (!Equals(next, record) && spec.Read(next) != spec.Read(record))
                apply(next);

            return null;
        }
        catch (FormatException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Ensures: true when text the operator typed must stay in the box after a reload: it does not parse yet (the error shows), or it
    /// parses to the stored value (for example "1.50" for 1.5). Replacing it would move the caret.
    /// </summary>
    public static bool KeepTyped<T>(MacroFieldSpec<T> spec, T? record, string typed)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (record is null || !IsTyped(spec.Kind))
            return false;

        try
        {
            return spec.Read(spec.Write(record, typed)) == spec.Read(record);
        }
        catch (FormatException)
        {
            return true;
        }
    }

    /// <summary>The choices of a picker or list: the reference list (or the fixed choices), after the empty choice when the field has one.</summary>
    public static IReadOnlyList<MacroReferenceOption> Choices<T>(MacroFieldSpec<T> spec, IMacroReferenceOptions references, string? context)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(references);
        IReadOnlyList<MacroReferenceOption> listed = spec.Reference is { } kind
            ? references.List(kind, context)
            : spec.Choices.Select(choice => new MacroReferenceOption(choice.Key, choice.Label)).ToArray();
        return spec.EmptyLabel is { } empty ? listed.Prepend(new MacroReferenceOption(string.Empty, empty)).ToArray() : listed;
    }

    /// <summary>True when the field shows for the record (<see cref="MacroFieldSpec{T}.Visible"/>); a missing record hides it.</summary>
    public static bool IsVisible<T>(MacroFieldSpec<T> spec, T? record)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(spec);
        return record is not null && (spec.Visible?.Invoke(record) ?? true);
    }

    /// <summary>
    /// The hint under a field with a <see cref="MacroFieldSpec{T}.HintReference"/>: the ids the operator can use, as "id (name)". Null for a field
    /// with no hint or a missing record.
    /// </summary>
    public static string? Hint<T>(MacroFieldSpec<T> spec, IMacroReferenceOptions references, T? record)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(references);
        if (spec.HintReference is not { } kind || record is null)
            return null;

        IReadOnlyList<MacroReferenceOption> options = references.List(kind, spec.Context?.Invoke(record));
        return options.Count == 0
            ? "No ids are listed for this choice."
            : $"Ids you can use: {string.Join(", ", options.Select(option => option.Name == option.Id ? option.Id : $"{option.Id} ({option.Name})"))}";
    }

    /// <summary>
    /// Ensures: a stored id that the options do not hold (deleted, or not loaded yet) is added at the end as "{id} (not found)",
    /// so a refresh never drops it. For a list field, <paramref name="value"/> is a joined id list.
    /// </summary>
    public static IReadOnlyList<MacroReferenceOption> WithMissing(IReadOnlyList<MacroReferenceOption> options, string value, bool isList)
    {
        ArgumentNullException.ThrowIfNull(options);
        IEnumerable<string> stored = isList ? MacroFieldText.Split(value) : string.IsNullOrEmpty(value) ? Array.Empty<string>() : new[] { value };
        IEnumerable<MacroReferenceOption> missing = stored
            .Where(id => !options.Any(option => string.Equals(option.Id, id, StringComparison.OrdinalIgnoreCase)))
            .Select(id => new MacroReferenceOption(id, $"{id} (not found)"));
        return options.Concat(missing).ToArray();
    }
}
