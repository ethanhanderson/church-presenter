using System.Globalization;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.Services.Automation;

// The property editors of the macro editor as data (C808): one field table per action, condition, and event trigger type. The host
// renders a field by its kind and writes back through Write, which returns a new record made with a `with` expression, so every
// property a field does not own (id, enabled, note, the condition tree) is kept. Pure.

/// <summary>How the host shows and edits one field. Every value travels as a string (see <see cref="MacroFieldText"/>).</summary>
public enum MacroFieldKind
{
    /// <summary>Free text.</summary>
    Text,

    /// <summary>A number in invariant culture.</summary>
    Number,

    /// <summary><c>true</c> or <c>false</c>.</summary>
    Toggle,

    /// <summary>One key of <see cref="MacroFieldSpec{T}.Choices"/>.</summary>
    Choice,

    /// <summary>One id from <see cref="IMacroReferenceOptions"/> of <see cref="MacroFieldSpec{T}.Reference"/>.</summary>
    Reference,

    /// <summary>Ids joined by commas: from <see cref="IMacroReferenceOptions"/>, or from <see cref="MacroFieldSpec{T}.Choices"/> when no reference kind is set.</summary>
    ReferenceList,

    /// <summary>Seconds in invariant culture.</summary>
    Duration,

    /// <summary>A local clock time as <c>HH:mm</c>.</summary>
    Time,

    /// <summary>Shown, never written (a property the editor keeps but does not edit).</summary>
    ReadOnly,

    /// <summary>Name and value pairs, one <c>name=value</c> per line (see <see cref="MacroFieldText.ParsePairs"/>).</summary>
    Pairs,
}

/// <summary>One choice of a <see cref="MacroFieldKind.Choice"/> or fixed <see cref="MacroFieldKind.ReferenceList"/> field.</summary>
/// <param name="Key">The stored value.</param>
/// <param name="Label">The operator-facing text.</param>
public sealed record MacroChoice(string Key, string Label);

/// <summary>
/// One editable field of a record of type <typeparamref name="T"/>.
/// Ensures: <see cref="Write"/> returns a new record and keeps every other property; it throws <see cref="FormatException"/> for a value that does not parse
/// (the host shows the message and writes nothing).
/// </summary>
/// <typeparam name="T">The edited record type: <see cref="MacroAction"/>, <see cref="MacroCondition"/>, or <see cref="MacroEventTrigger"/>.</typeparam>
/// <param name="Key">Stable field key, unique in one table.</param>
/// <param name="Label">The operator-facing label.</param>
/// <param name="Kind">How the host edits the value.</param>
/// <param name="Read">The current value as a string; empty for an unset optional value.</param>
/// <param name="Write">The record with the new value.</param>
public sealed record MacroFieldSpec<T>(string Key, string Label, MacroFieldKind Kind, Func<T, string> Read, Func<T, string, T> Write)
    where T : class
{
    /// <summary>The reference list of a <see cref="MacroFieldKind.Reference"/> or <see cref="MacroFieldKind.ReferenceList"/> field.</summary>
    public MacroReferenceKind? Reference { get; init; }

    /// <summary>The choices of a <see cref="MacroFieldKind.Choice"/> field, or the fixed items of a <see cref="MacroFieldKind.ReferenceList"/> field.</summary>
    public IReadOnlyList<MacroChoice> Choices { get; init; } = [];

    /// <summary>The label of the empty value of an optional reference (for example "Default layer"); null when a value is required.</summary>
    public string? EmptyLabel { get; init; }

    /// <summary>The context id of a scoped reference list (the playlist id of a playlist row), or null.</summary>
    public Func<T, string?>? Context { get; init; }

    /// <summary>Whether the host shows the field for this record (a timer override only with Reset); null shows it always. A hidden field keeps its value.</summary>
    public Func<T, bool>? Visible { get; init; }

    /// <summary>A reference list the host names under the field as a hint (the token ids of the chosen message), read with <see cref="Context"/>; null for none.</summary>
    public MacroReferenceKind? HintReference { get; init; }

    /// <summary>The summary word of a <see cref="MacroFieldKind.Toggle"/> that is off (for example "Hide" for Show); empty leaves an off toggle out of the summary.</summary>
    public string OffText { get; init; } = string.Empty;
}

/// <summary>The words a summary or tooltip shows for one field value. <see cref="MacroFieldSpec{T}.Read"/> stays the stored form that Write parses.</summary>
public static class MacroFieldDisplay
{
    /// <summary>
    /// Ensures: a toggle gives its label when on and <see cref="MacroFieldSpec{T}.OffText"/> when off; a duration gives "{seconds} s";
    /// a choice gives the choice label; pairs give their count ("2 values"); a read-only field or one hidden for the record gives empty;
    /// every other kind gives the stored value. Empty means "leave it out of the summary".
    /// </summary>
    public static string Text<T>(MacroFieldSpec<T> spec, T record)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.Kind == MacroFieldKind.ReadOnly || !MacroFieldEditing.IsVisible(spec, record))
            return string.Empty;

        string value = spec.Read(record);
        return spec.Kind switch
        {
            MacroFieldKind.Pairs => PairCount(value),
            MacroFieldKind.Toggle => MacroFieldText.ParseFlag(value) ? spec.Label : spec.OffText,
            MacroFieldKind.Duration => value.Length == 0 ? value : $"{value} s",
            MacroFieldKind.Choice => spec.Choices.FirstOrDefault(choice => string.Equals(choice.Key, value, StringComparison.OrdinalIgnoreCase))?.Label ?? value,
            _ => value,
        };
    }

    private static string PairCount(string lines)
    {
        int count = lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
        return count switch { 0 => string.Empty, 1 => "1 value", _ => $"{count} values" };
    }
}

/// <summary>String forms of field values. Invariant culture throughout.</summary>
public static class MacroFieldText
{
    /// <summary>Formats a number.</summary>
    public static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Parses a whole number. Throws <see cref="FormatException"/>.</summary>
    public static int ParseInt(string text) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : throw new FormatException("Enter a whole number.");

    /// <summary>Formats a duration as seconds.</summary>
    public static string Seconds(TimeSpan? value) => value is { } span ? Number(Math.Round(span.TotalSeconds, 3)) : string.Empty;

    /// <summary>Parses seconds; empty gives null. Throws <see cref="FormatException"/> for text that is not a number of 0 or more.</summary>
    public static TimeSpan? ParseSeconds(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) && seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds
            ? TimeSpan.FromSeconds(seconds)
            : throw new FormatException("Enter a number of seconds.");
    }

    /// <summary>Parses seconds; empty is an error.</summary>
    public static TimeSpan ParseRequiredSeconds(string text) => ParseSeconds(text) ?? throw new FormatException("Enter a number of seconds.");

    /// <summary>Formats a clock time as <c>HH:mm</c>.</summary>
    public static string Time(TimeOnly value) => value.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Parses <c>H:mm</c> or <c>HH:mm</c>. Throws <see cref="FormatException"/>.</summary>
    public static TimeOnly ParseTime(string text) =>
        TimeOnly.TryParseExact(text.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out TimeOnly time)
            ? time
            : throw new FormatException("Enter a time as HH:mm.");

    /// <summary>Formats an optional clock time as <c>HH:mm</c>, or <c>HH:mm:ss</c> when it has seconds; empty for none.</summary>
    public static string TimeWithSeconds(TimeOnly? value) => value switch
    {
        null => string.Empty,
        { Second: 0 } time => Time(time),
        { } time => time.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
    };

    /// <summary>Parses <c>HH:mm</c> or <c>HH:mm:ss</c>; empty gives null. Throws <see cref="FormatException"/>.</summary>
    public static TimeOnly? ParseOptionalTime(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        return TimeOnly.TryParseExact(text.Trim(), ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out TimeOnly time)
            ? time
            : throw new FormatException("Enter a time as HH:mm or HH:mm:ss.");
    }

    /// <summary>Formats an optional whole number; empty for none.</summary>
    public static string OptionalNumber(int? value) => value is { } number ? Number(number) : string.Empty;

    /// <summary>Parses a whole number of 0 or more; empty gives null. Throws <see cref="FormatException"/>.</summary>
    public static int? ParseOptionalCount(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value >= 0
            ? value
            : throw new FormatException("Enter a whole number of 0 or more.");
    }

    /// <summary>Formats an optional flag; empty for none (keep the stored setting).</summary>
    public static string OptionalFlag(bool? value) => value is { } flag ? Flag(flag) : string.Empty;

    /// <summary>Parses an optional flag: empty is null.</summary>
    public static bool? ParseOptionalFlag(string text) => string.IsNullOrEmpty(text) ? null : ParseFlag(text);

    /// <summary>Formats name and value pairs as one <c>name=value</c> per line (carriage returns, as a WinUI text box keeps them), in stored order.</summary>
    public static string Pairs(IReadOnlyDictionary<string, string>? pairs) =>
        pairs is null ? string.Empty : string.Join("\r", pairs.Select(pair => $"{pair.Key}={pair.Value}"));

    /// <summary>
    /// True when the stored pairs survive <see cref="Pairs"/> then <see cref="ParsePairs"/> unchanged: no name is empty or holds '=' or a line break or
    /// outer spaces, and no value holds a line break. Pairs that fail this are kept and shown read-only (never split or changed).
    /// </summary>
    public static bool PairsAreTypeable(IReadOnlyDictionary<string, string>? pairs) =>
        pairs is null || pairs.All(pair => pair.Key.Length > 0 && pair.Key == pair.Key.Trim() && pair.Key.IndexOfAny(['=', '\r', '\n']) < 0
            && pair.Value.IndexOfAny(['\r', '\n']) < 0);

    /// <summary>
    /// Parses one <c>name=value</c> per line (any line break). Blank lines are skipped; the name is trimmed, the value is kept as typed.
    /// Ensures: no pair gives null. Throws <see cref="FormatException"/> for a line with no '=', an empty name, or a name listed twice (ordinal).
    /// </summary>
    public static IReadOnlyDictionary<string, string>? ParsePairs(string text)
    {
        Dictionary<string, string> pairs = new(StringComparer.Ordinal);
        foreach (string line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Where(line => line.Trim().Length > 0))
        {
            int split = line.IndexOf('=', StringComparison.Ordinal);
            string name = split < 0 ? string.Empty : line[..split].Trim();
            if (name.Length == 0)
                throw new FormatException("Write each token as name=value on its own line.");

            if (!pairs.TryAdd(name, line[(split + 1)..]))
                throw new FormatException($"The token {name} is listed twice.");
        }

        return pairs.Count == 0 ? null : pairs;
    }

    /// <summary>Joins ids with commas.</summary>
    public static string Join(IEnumerable<string>? ids) => ids is null ? string.Empty : string.Join(",", ids);

    /// <summary>Splits comma-joined ids; empty entries are dropped.</summary>
    public static IReadOnlyList<string> Split(string text) =>
        [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>A variable value as text: the text, the number, <c>true</c> or <c>false</c>, or empty for none.</summary>
    public static string Value(MacroValue? value) => value switch
    {
        { Text: { } text } => text,
        { Number: { } number } => Number(number),
        { Flag: { } flag } => flag ? "true" : "false",
        _ => string.Empty,
    };

    /// <summary>
    /// Parses a variable value: empty is none; <c>true</c> and <c>false</c> are flags; a finite invariant number whose text reads back the same
    /// (<see cref="Number"/>) is a number; else text. So "007", "1e3", "NaN", and "Infinity" stay text and round-trip as typed.
    /// </summary>
    public static MacroValue ParseValue(string text)
    {
        if (text.Length == 0)
            return MacroValue.None;

        if (bool.TryParse(text, out bool flag))
            return MacroValue.Of(flag);

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) && Number(number) == text
            ? MacroValue.Of(number)
            : MacroValue.Of(text);
    }

    /// <summary>The days of a time trigger or condition; empty gives null (every day). Throws <see cref="FormatException"/> for a name that is not a day.</summary>
    public static IReadOnlyList<DayOfWeek>? ParseDays(string text)
    {
        IReadOnlyList<DayOfWeek> days = [.. Split(text).Select(ParseDay).Distinct().Order()];
        return days.Count == 0 ? null : days;
    }

    private static DayOfWeek ParseDay(string name) =>
        Enum.TryParse(name, ignoreCase: false, out DayOfWeek day) && Enum.IsDefined(day) && !int.TryParse(name, out _)
            ? day
            : throw new FormatException($"{name} is not a day of the week.");

    /// <summary>The day choices, Sunday first.</summary>
    public static IReadOnlyList<MacroChoice> DayChoices { get; } = [.. Enum.GetValues<DayOfWeek>().Select(day => new MacroChoice(day.ToString(), day.ToString()[..3]))];

    /// <summary>The choices of an enum, with spaced labels (<c>ResetAndStart</c> reads "Reset And Start").</summary>
    public static IReadOnlyList<MacroChoice> Choices<TEnum>()
        where TEnum : struct, Enum =>
        [.. Enum.GetValues<TEnum>().Select(value => new MacroChoice(value.ToString(), Spaced(value.ToString())))];

    /// <summary>Parses an enum key. Throws <see cref="FormatException"/>.</summary>
    public static TEnum Parse<TEnum>(string key)
        where TEnum : struct, Enum =>
        Enum.TryParse(key, ignoreCase: false, out TEnum value) ? value : throw new FormatException($"Choose one of {string.Join(", ", Enum.GetNames<TEnum>())}.");

    /// <summary>Formats a flag.</summary>
    public static string Flag(bool value) => value ? "true" : "false";

    /// <summary>Parses a flag.</summary>
    public static bool ParseFlag(string text) => string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Null for empty text.</summary>
    public static string? OrNull(string text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static string Spaced(string name) =>
        string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + c : c.ToString()));
}

/// <summary>The field tables of the action kinds (C808). Unknown kinds (<see cref="UnsupportedMacroAction"/>) have no fields: the editor shows them read-only (I164).</summary>
public static class MacroActionFields
{
    private static readonly IReadOnlyDictionary<Type, IReadOnlyList<MacroFieldSpec<MacroAction>>> Tables = BuildTables();

    /// <summary>The read-only note for stored token pairs that a name=value box cannot hold (<see cref="MacroFieldText.PairsAreTypeable"/>).</summary>
    public static string KeptTokensNote(IReadOnlyDictionary<string, string>? tokens) =>
        $"{tokens?.Count ?? 0} token values are kept as stored: a value has a line break or a name has '=', so this editor cannot change them.";

    /// <summary>The fields of the action's type; empty for a type with no table (Clear All, Next Build defaults are listed; unsupported actions are empty).</summary>
    public static IReadOnlyList<MacroFieldSpec<MacroAction>> For(MacroAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return Tables.TryGetValue(action.GetType(), out IReadOnlyList<MacroFieldSpec<MacroAction>>? fields) ? fields : [];
    }

    /// <summary>
    /// The condition an action edits (<see cref="IfAction.Condition"/>, <see cref="WaitUntilAction.Condition"/>), or null for other kinds.
    /// </summary>
    public static MacroCondition? ConditionOf(MacroAction action) => action switch
    {
        IfAction branch => branch.Condition,
        WaitUntilAction wait => wait.Condition,
        _ => null,
    };

    /// <summary>The action with a new condition; other kinds come back unchanged. An If action keeps its branches.</summary>
    public static MacroAction WithCondition(MacroAction action, MacroCondition condition) => action switch
    {
        IfAction branch => branch with { Condition = condition },
        WaitUntilAction wait => wait with { Condition = condition },
        _ => action,
    };

    private static MacroFieldSpec<MacroAction> F<TAction>(string key, string label, MacroFieldKind kind, Func<TAction, string> read, Func<TAction, string, TAction> write)
        where TAction : MacroAction =>
        new(key, label, kind, action => read((TAction)action), (action, value) => write((TAction)action, value));

    private static MacroFieldSpec<MacroAction> Ref<TAction>(string key, string label, MacroReferenceKind reference, Func<TAction, string?> read, Func<TAction, string, TAction> write, string? emptyLabel = null)
        where TAction : MacroAction =>
        F(key, label, MacroFieldKind.Reference, a => read(a) ?? string.Empty, write) with { Reference = reference, EmptyLabel = emptyLabel };

    private static MacroFieldSpec<MacroAction> Toggle<TAction>(string key, string label, Func<TAction, bool> read, Func<TAction, bool, TAction> write, string offText = "")
        where TAction : MacroAction =>
        F<TAction>(key, label, MacroFieldKind.Toggle, a => MacroFieldText.Flag(read(a)), (a, v) => write(a, MacroFieldText.ParseFlag(v))) with { OffText = offText };

    private static MacroFieldSpec<MacroAction> Choice<TAction, TEnum>(string key, string label, Func<TAction, TEnum> read, Func<TAction, TEnum, TAction> write)
        where TAction : MacroAction
        where TEnum : struct, Enum =>
        F<TAction>(key, label, MacroFieldKind.Choice, a => read(a).ToString(), (a, v) => write(a, MacroFieldText.Parse<TEnum>(v))) with { Choices = MacroFieldText.Choices<TEnum>() };

    private static MacroFieldSpec<MacroAction> OptionalLayer<TAction>(Func<TAction, string?> read, Func<TAction, string?, TAction> write, string emptyLabel)
        where TAction : MacroAction =>
        Ref<TAction>("layerId", "Layer", MacroReferenceKind.Layer, read, (a, v) => write(a, MacroFieldText.OrNull(v)), emptyLabel);

    private static Dictionary<Type, IReadOnlyList<MacroFieldSpec<MacroAction>>> BuildTables()
    {
        Dictionary<Type, IReadOnlyList<MacroFieldSpec<MacroAction>>> tables = [];
        AddClearAndScreens(tables);
        AddOverlaysAndMedia(tables);
        AddContent(tables);
        AddLogicAndDevices(tables);
        return tables;
    }

    private static void AddClearAndScreens(Dictionary<Type, IReadOnlyList<MacroFieldSpec<MacroAction>>> tables)
    {
        tables[typeof(ClearLayersAction)] = [F<ClearLayersAction>("layerIds", "Layers", MacroFieldKind.ReferenceList, a => MacroFieldText.Join(a.LayerIds), (a, v) => a with { LayerIds = MacroFieldText.Split(v) }) with { Reference = MacroReferenceKind.Layer }];
        tables[typeof(ReleaseClearAction)] = [F<ReleaseClearAction>("layerIds", "Layers", MacroFieldKind.ReferenceList, a => MacroFieldText.Join(a.LayerIds), (a, v) => a with { LayerIds = MacroFieldText.Split(v) }) with { Reference = MacroReferenceKind.Layer }];
        tables[typeof(ClearGroupAction)] = [Ref<ClearGroupAction>("clearGroupId", "Clear group", MacroReferenceKind.ClearGroup, a => a.ClearGroupId, (a, v) => a with { ClearGroupId = v })];
        tables[typeof(ClearAllAction)] = [];
        tables[typeof(SetLookAction)] = [Ref<SetLookAction>("lookId", "Look", MacroReferenceKind.Look, a => a.LookId, (a, v) => a with { LookId = v })];
        tables[typeof(SetStageLayoutAction)] =
        [
            Ref<SetStageLayoutAction>("screenId", "Stage screen", MacroReferenceKind.StageScreen, a => a.ScreenId, (a, v) => a with { ScreenId = v }),
            Ref<SetStageLayoutAction>("layoutId", "Stage layout", MacroReferenceKind.StageLayout, a => a.LayoutId, (a, v) => a with { LayoutId = v }),
            Choice<SetStageLayoutAction, StageAudienceCommandMode>("delivery", "Delivery", a => a.Delivery, (a, v) => a with { Delivery = v }),
        ];
        tables[typeof(StageMessageAction)] =
        [
            F<StageMessageAction>("text", "Message text", MacroFieldKind.Text, a => a.Text ?? string.Empty, (a, v) => a with { Text = v }),
            Toggle<StageMessageAction>("show", "Show", a => a.Show, (a, v) => a with { Show = v }, "Hide"),
        ];
    }

    private static void AddOverlaysAndMedia(Dictionary<Type, IReadOnlyList<MacroFieldSpec<MacroAction>>> tables)
    {
        tables[typeof(TimerAction)] =
        [
            Ref<TimerAction>("timerId", "Timer", MacroReferenceKind.Timer, a => a.TimerId, (a, v) => a with { TimerId = v }),
            Choice<TimerAction, MacroTimerVerb>("verb", "Action", a => a.Verb, (a, v) => a with { Verb = v }),
            .. MacroTimerOverrideFields.Fields,
        ];
        tables[typeof(MessageAction)] =
        [
            Ref<MessageAction>("messageId", "Message", MacroReferenceKind.Message, a => a.MessageId, (a, v) => a with { MessageId = v }),
            Toggle<MessageAction>("show", "Show", a => a.Show, (a, v) => a with { Show = v }, "Hide"),
            F<MessageAction>("tokens", "Token values (one id=value per line; values may use {variable})", MacroFieldKind.Pairs, a => MacroFieldText.Pairs(a.Tokens), (a, v) => a with { Tokens = MacroFieldText.ParsePairs(v) })
                with
                {
                    HintReference = MacroReferenceKind.MessageToken,
                    Context = a => ((MessageAction)a).MessageId,
                    Visible = a => MacroFieldText.PairsAreTypeable(((MessageAction)a).Tokens),
                },
            F<MessageAction>("tokensKept", "Token values", MacroFieldKind.ReadOnly, a => KeptTokensNote(a.Tokens), (a, _) => a)
                with { Visible = a => !MacroFieldText.PairsAreTypeable(((MessageAction)a).Tokens) },
        ];
        tables[typeof(PropAction)] =
        [
            Ref<PropAction>("propId", "Prop", MacroReferenceKind.Prop, a => a.PropId, (a, v) => a with { PropId = v }),
            Toggle<PropAction>("show", "Show", a => a.Show, (a, v) => a with { Show = v }, "Hide"),
            F<PropAction>("autoClearAfter", "Hide after (seconds, empty for never)", MacroFieldKind.Duration, a => MacroFieldText.Seconds(a.AutoClearAfter), (a, v) => a with { AutoClearAfter = MacroFieldText.ParseSeconds(v) }),
        ];
        tables[typeof(AudioCueAction)] =
        [
            Ref<AudioCueAction>("audioCueId", "Audio cue", MacroReferenceKind.AudioCue, a => a.AudioCueId, (a, v) => a with { AudioCueId = v }),
            Toggle<AudioCueAction>("fadeIn", "Fade in", a => a.FadeIn, (a, v) => a with { FadeIn = v }),
        ];
        tables[typeof(MediaItemAction)] =
        [
            Ref<MediaItemAction>("mediaItemId", "Media item", MacroReferenceKind.MediaItem, a => a.MediaItemId, (a, v) => a with { MediaItemId = v }),
            OptionalLayer<MediaItemAction>(a => a.LayerId, (a, v) => a with { LayerId = v }, "Item destination"),
        ];
        tables[typeof(VideoInputAction)] =
        [
            Ref<VideoInputAction>("inputId", "Video input", MacroReferenceKind.VideoInput, a => a.InputId, (a, v) => a with { InputId = v }),
            OptionalLayer<VideoInputAction>(a => a.LayerId, (a, v) => a with { LayerId = v }, "Live video layer"),
        ];
    }

    private static void AddContent(Dictionary<Type, IReadOnlyList<MacroFieldSpec<MacroAction>>> tables)
    {
        tables[typeof(TakeSlideAction)] =
        [
            Ref<TakeSlideAction>("presentation", "Presentation", MacroReferenceKind.Presentation, a => MacroSlideFields.PresentationPath(a.Presentation), (a, v) => a with { Presentation = MacroSlideFields.WithPath(a.Presentation, v) }, "Live presentation"),
            F<TakeSlideAction>("slide", "Slide", MacroFieldKind.Choice, a => MacroSlideFields.Mode(a.Slide), (a, v) => a with { Slide = MacroSlideFields.WithMode(a.Slide, v) }) with { Choices = MacroSlideFields.ModeChoices },
            .. MacroSlideFields.ValueFields,
            OptionalLayer<TakeSlideAction>(a => a.LayerId, (a, v) => a with { LayerId = v }, "Presentation destination"),
            Toggle<TakeSlideAction>("runSlideActions", "Run slide actions", a => a.RunSlideActions, (a, v) => a with { RunSlideActions = v }),
        ];
        tables[typeof(TakePlaylistItemAction)] =
        [
            Ref<TakePlaylistItemAction>("playlistId", "Playlist", MacroReferenceKind.Playlist, a => a.PlaylistId, (a, v) => a with { PlaylistId = v }),
            F<TakePlaylistItemAction>("row", "Row", MacroFieldKind.Choice, a => a.Step?.ToString() ?? MacroSlideFields.ItemMode, MacroSlideFields.WithRowMode) with { Choices = MacroSlideFields.RowChoices },
            Ref<TakePlaylistItemAction>("itemId", "Playlist row", MacroReferenceKind.PlaylistItem, a => a.ItemId, (a, v) => v.Length == 0 ? a : a with { ItemId = v, Step = null }, "Relative row") with { Context = a => ((TakePlaylistItemAction)a).PlaylistId },
        ];
        tables[typeof(NextBuildAction)] =
        [
            OptionalLayer<NextBuildAction>(a => a.LayerId, (a, v) => a with { LayerId = v }, "Slide layer"),
            F<NextBuildAction>("delta", "Steps (negative goes back)", MacroFieldKind.Number, a => MacroFieldText.Number(a.Delta), (a, v) => a with { Delta = MacroFieldText.ParseInt(v) }),
        ];
        tables[typeof(SetSlideDestinationAction)] = [Ref<SetSlideDestinationAction>("layerId", "Layer", MacroReferenceKind.Layer, a => a.LayerId, (a, v) => a with { LayerId = v })];
    }

    private static void AddLogicAndDevices(Dictionary<Type, IReadOnlyList<MacroFieldSpec<MacroAction>>> tables)
    {
        tables[typeof(WaitAction)] = [F<WaitAction>("duration", "Wait (seconds)", MacroFieldKind.Duration, a => MacroFieldText.Seconds(a.Duration), (a, v) => a with { Duration = MacroFieldText.ParseRequiredSeconds(v) })];
        tables[typeof(WaitUntilAction)] =
        [
            F<WaitUntilAction>("timeout", "Timeout (seconds)", MacroFieldKind.Duration, a => MacroFieldText.Seconds(a.Timeout), (a, v) => a with { Timeout = MacroFieldText.ParseRequiredSeconds(v) }),
            Choice<WaitUntilAction, MacroTimeoutBehavior>("onTimeout", "On timeout", a => a.OnTimeout, (a, v) => a with { OnTimeout = v }),
        ];
        tables[typeof(IfAction)] = [];
        tables[typeof(SetVariableAction)] =
        [
            F<SetVariableAction>("name", "Variable", MacroFieldKind.Text, a => a.Name, (a, v) => a with { Name = v }),
            Choice<SetVariableAction, MacroVariableOperation>("operation", "Operation", a => a.Operation, (a, v) => a with { Operation = v }),
            F<SetVariableAction>("value", "Value", MacroFieldKind.Text, a => MacroFieldText.Value(a.Value), (a, v) => a with { Value = v.Length == 0 ? null : MacroFieldText.ParseValue(v) }),
        ];
        tables[typeof(RunMacroAction)] = [Ref<RunMacroAction>("macroId", "Macro", MacroReferenceKind.Macro, a => a.MacroId, (a, v) => a with { MacroId = v })];
        tables[typeof(StopMacroAction)] = [Ref<StopMacroAction>("macroId", "Macro", MacroReferenceKind.Macro, a => a.MacroId, (a, v) => a with { MacroId = MacroFieldText.OrNull(v) }, "This run")];
        tables[typeof(MidiOutAction)] =
        [
            F<MidiOutAction>("deviceId", "MIDI device id (empty: default output)", MacroFieldKind.Text, a => a.DeviceId ?? string.Empty, (a, v) => a with { DeviceId = MacroFieldText.OrNull(v) }),
            Choice<MidiOutAction, MidiMessageType>("message", "Message", a => a.Message, (a, v) => a with { Message = v }),
            F<MidiOutAction>("channel", "Channel (1 to 16)", MacroFieldKind.Number, a => MacroFieldText.Number(a.Channel), (a, v) => a with { Channel = MacroFieldText.ParseInt(v) }),
            F<MidiOutAction>("data1", "Note or controller (0 to 127)", MacroFieldKind.Number, a => MacroFieldText.Number(a.Data1), (a, v) => a with { Data1 = MacroFieldText.ParseInt(v) }),
            F<MidiOutAction>("data2", "Velocity or value (0 to 127)", MacroFieldKind.Number, a => MacroFieldText.Number(a.Data2), (a, v) => a with { Data2 = MacroFieldText.ParseInt(v) }),
        ];
        tables[typeof(CaptureAction)] =
        [
            Choice<CaptureAction, MacroCaptureVerb>("verb", "Action", a => a.Verb, (a, v) => a with { Verb = v }),
            Ref<CaptureAction>("screenId", "Screen", MacroReferenceKind.Screen, a => a.ScreenId, (a, v) => a with { ScreenId = MacroFieldText.OrNull(v) }, "Configured screen"),
        ];
    }
}

/// <summary>The presentation, slide, and playlist row fields of the take actions.</summary>
public static class MacroSlideFields
{
    /// <summary>The row mode key for a fixed playlist row.</summary>
    public const string ItemMode = "Item";

    private const string ById = "Id";
    private const string ByPosition = "Position";
    private const string ByGroup = "Group";

    /// <summary>The slide modes: the four steps, then by id, by position, and by group.</summary>
    public static IReadOnlyList<MacroChoice> ModeChoices { get; } =
    [
        .. MacroFieldText.Choices<SlideStep>(),
        new MacroChoice(ById, "Slide by id"),
        new MacroChoice(ByPosition, "Slide by position"),
        new MacroChoice(ByGroup, "First slide of a group"),
    ];

    /// <summary>
    /// The value fields of the slide reference. Each shows only for its mode: by id, a slide picker of the chosen presentation (a text box for
    /// the live presentation, whose slides are not known here); by position, a number; by group, a label.
    /// </summary>
    public static IReadOnlyList<MacroFieldSpec<MacroAction>> ValueFields { get; } =
    [
        ValueField("slideId", "Slide", MacroFieldKind.Reference, ById, byPath: true) with
        {
            Reference = MacroReferenceKind.Slide,
            Context = a => PresentationPath(((TakeSlideAction)a).Presentation),
        },
        ValueField("slideIdText", "Slide id", MacroFieldKind.Text, ById, byPath: false),
        ValueField("slidePosition", "Position (1 is the first slide)", MacroFieldKind.Number, ByPosition, byPath: null),
        ValueField("slideGroup", "Group label", MacroFieldKind.Text, ByGroup, byPath: null),
    ];

    /// <summary>The playlist row modes: a fixed row, then the four steps.</summary>
    public static IReadOnlyList<MacroChoice> RowChoices { get; } = [new MacroChoice(ItemMode, "Chosen row"), .. MacroFieldText.Choices<SlideStep>()];

    /// <summary>The content-relative path of a by-path presentation; empty for the live presentation.</summary>
    public static string PresentationPath(PresentationRef presentation) => presentation is PresentationRef.ByPath byPath ? byPath.ContentRelativePath : string.Empty;

    /// <summary>Empty: the live presentation (a live layer id is kept); else that path.</summary>
    public static PresentationRef WithPath(PresentationRef presentation, string path) =>
        path.Length == 0 ? presentation as PresentationRef.Live ?? new PresentationRef.Live() : new PresentationRef.ByPath(path);

    /// <summary>The mode key of a slide reference.</summary>
    public static string Mode(SlideRef slide) => slide switch
    {
        SlideRef.Relative relative => relative.Step.ToString(),
        SlideRef.ById => ById,
        SlideRef.ByPosition => ByPosition,
        _ => ByGroup,
    };

    /// <summary>A slide reference of the mode; the current reference when the mode does not change.</summary>
    public static SlideRef WithMode(SlideRef slide, string mode)
    {
        if (Mode(slide) == mode)
            return slide;

        return mode switch
        {
            ById => new SlideRef.ById(string.Empty),
            ByPosition => new SlideRef.ByPosition(1),
            ByGroup => new SlideRef.ByGroup(string.Empty),
            _ => new SlideRef.Relative(MacroFieldText.Parse<SlideStep>(mode)),
        };
    }

    /// <summary>The slide id, position, or group label; empty for a step.</summary>
    public static string Value(SlideRef slide) => slide switch
    {
        SlideRef.ById byId => byId.SlideId,
        SlideRef.ByPosition byPosition => MacroFieldText.Number(byPosition.Position),
        SlideRef.ByGroup byGroup => byGroup.GroupLabel,
        _ => string.Empty,
    };

    /// <summary>The reference with a new id, position, or group label; a step is unchanged.</summary>
    public static SlideRef WithValue(SlideRef slide, string value) => slide switch
    {
        SlideRef.ById byId => byId with { SlideId = value },
        SlideRef.ByPosition byPosition => byPosition with { Position = MacroFieldText.ParseInt(value) is >= 1 and var position ? position : throw new FormatException("Enter a position of 1 or more.") },
        SlideRef.ByGroup byGroup => byGroup with { GroupLabel = value },
        _ => slide,
    };

    // A slide value field: it reads and writes the slide reference's value, and shows for one mode (and, with byPath, only with or without a path).
    private static MacroFieldSpec<MacroAction> ValueField(string key, string label, MacroFieldKind kind, string mode, bool? byPath) =>
        new(key, label, kind, a => Value(((TakeSlideAction)a).Slide), (a, v) => (TakeSlideAction)a with { Slide = WithValue(((TakeSlideAction)a).Slide, v) })
        {
            Visible = a => a is TakeSlideAction take && Mode(take.Slide) == mode && (byPath is not { } wanted || PresentationPath(take.Presentation).Length > 0 == wanted),
        };

    /// <summary>A fixed row keeps or starts an item id and clears the step; a step clears the item id.</summary>
    public static TakePlaylistItemAction WithRowMode(TakePlaylistItemAction action, string mode)
    {
        ArgumentNullException.ThrowIfNull(action);
        return mode == ItemMode
            ? action with { ItemId = action.ItemId ?? string.Empty, Step = null }
            : action with { ItemId = null, Step = MacroFieldText.Parse<SlideStep>(mode) };
    }
}
