using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ChurchPresenter.Data;

/// <summary>A field the operator fills in before showing a message, for example a child's number.</summary>
public sealed class MessageField : Observable
{
    public string Name { get; init; } = "";
    /// <summary>Choices for a list field; empty for free text.</summary>
    public string[] Options { get; init; } = [];
    public bool IsChoice => Options.Length > 0;
    string _value = "";
    public string Value { get => _value; set => Set(ref _value, value); }
}

/// <summary>
/// A message for the messages layer. Its text has tokens: {Field} takes a field's value and {timer:Name} a running
/// timer, which stays live on screen while the message shows. AutoHide takes it down by itself after that many seconds.
/// With a Theme its text has the place and the style of that theme slide; without one it is a small line at the top left.
/// </summary>
public sealed partial class ShowMessage : Observable, ISelectable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    bool _selected;
    [JsonIgnore] public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    string _name = "", _template = "", _theme = "";
    double _autoHide;
    public string Name { get => _name; set { if (Set(ref _name, value)) Raise(nameof(StateName)); } }
    public string Template { get => _template; set => Set(ref _template, value); }
    /// <summary>Seconds on screen before the message hides by itself; 0 to stay until hidden.</summary>
    public double AutoHide { get => _autoHide; set => Set(ref _autoHide, value); }
    /// <summary>The path of the theme slide that the message looks like; empty for the plain look.</summary>
    [SkipEmpty] public string Theme { get => _theme; set => Set(ref _theme, value ?? ""); }

    /// <summary>The {Field} names in a template, in order, without timer and variable tokens.</summary>
    public static IEnumerable<string> FieldNames(string template) =>
        FieldToken().Matches(template).Select(m => m.Groups[1].Value).Where(n => !n.Contains(':')).Distinct();

    /// <summary>
    /// Changes the text. Ensures: Fields match the template's {Field} tokens; a field that stays keeps its value
    /// and options, a new token gets an empty text field, and a removed token's field goes.
    /// </summary>
    public void SetTemplate(string template)
    {
        Template = template;
        var names = FieldNames(template).ToList();
        foreach (var f in Fields.Where(f => !names.Contains(f.Name)).ToList()) Fields.Remove(f);
        for (int i = 0; i < names.Count; i++)
        {
            var at = Fields.ToList().FindIndex(f => f.Name == names[i]);
            if (at < 0) Fields.Insert(i, new MessageField { Name = names[i] });
            else if (at != i) Fields.Move(at, i);
        }
    }
    [Stored] public ObservableCollection<MessageField> Fields { get; } = [];

    /// <summary>What the editor changes, for an undo step. The fields are the same objects, so what was typed in one that an edit removed comes back.</summary>
    internal (string Name, string Template, double AutoHide, string Theme, IReadOnlyList<MessageField> Fields) Setup
    {
        get => (Name, Template, AutoHide, Theme, Fields.ToList());
        set
        {
            (Name, Template, AutoHide, Theme) = (value.Name, value.Template, value.AutoHide, value.Theme);
            if (Fields.SequenceEqual(value.Fields)) return;
            Fields.Clear();
            foreach (var f in value.Fields) Fields.Add(f);
        }
    }

    bool _showing;
    [JsonIgnore] public bool IsShowing { get => _showing; set { if (Set(ref _showing, value)) { Raise(nameof(ShowLabel)); Raise(nameof(StateName)); Raise(nameof(Footer)); } } }
    public string ShowLabel => IsShowing ? "Hide" : "Show";
    double _left;
    /// <summary>Seconds before an auto-hide message comes down; 0 when it stays.</summary>
    [JsonIgnore] public double HideLeft { get => _left; set { if (Set(ref _left, value)) Raise(nameof(Footer)); } }

    string _preview = "";
    public string Preview { get => _preview; private set { if (Set(ref _preview, value)) Raise(nameof(StateName)); } }
    /// <summary>Live info only: the countdown while the message is up. The hide rule itself is setup, in the editor.</summary>
    public string Footer => IsShowing && HideLeft > 0 ? $"Hides in {HideLeft:0} s" : "";
    public string StateName => $"{Name}: {Preview}{(IsShowing ? ", showing" : "")}";
    public string? TimerName => TimerToken().Match(Template) is { Success: true } m ? m.Groups[1].Value : null;

    public string Render(Func<string, string?> timerText)
    {
        var s = TimerToken().Replace(Template, m => timerText(m.Groups[1].Value) ?? "--:--");
        s = VarToken().Replace(s, m => VarText?.Invoke(m.Groups[1].Value) ?? "");
        foreach (var f in Fields) s = s.Replace("{" + f.Name + "}", f.Value.Length > 0 ? f.Value : "…");
        Preview = s;
        return s;
    }

    [GeneratedRegex(@"\{([^}]+)\}")]
    private static partial Regex FieldToken();

    [GeneratedRegex(@"\{timer:([^}]+)\}")]
    private static partial Regex TimerToken();

    [GeneratedRegex(@"\{var:([^}]+)\}")]
    private static partial Regex VarToken();

    /// <summary>Reads a macro variable for {var:name}. The live state sets it.</summary>
    public static Func<string, string?>? VarText { get; set; }
}
