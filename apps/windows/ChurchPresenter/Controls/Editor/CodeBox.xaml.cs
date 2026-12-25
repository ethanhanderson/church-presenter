using System.Runtime.CompilerServices;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The editor for shader code. Ensures: the owner gets only code that compiles, so the screens keep the last code that works while
/// the user types; a text with an error stays as a draft until the app closes; a pause in the typing ends one undo step.
/// </summary>
public sealed partial class CodeBox : UserControl
{
    /// <summary>A text that does not compile yet, and the code that it started from.</summary>
    sealed record Draft(string From, string Text);
    static readonly ConditionalWeakTable<object, Draft> Drafts = [];

    readonly DispatcherQueueTimer _typed, _rest;
    object? _owner;
    Action<string> _set = _ => { };
    /// <summary>The code of the owner, as this box knows it. Another code there comes from an undo or another page.</summary>
    string _code = "";
    string? _before;
    int _line;

    public CodeBox()
    {
        InitializeComponent();
        HelpText.Text = ShaderCode.Help;
        (_typed, _rest) = (Timer(300, Check), Timer(1500, EndStep));
        Unloaded += (_, _) => Leave();
    }

    DispatcherQueueTimer Timer(int ms, Action act)
    {
        var t = DispatcherQueue.CreateTimer();
        (t.Interval, t.IsRepeating) = (TimeSpan.FromMilliseconds(ms), false);
        t.Tick += (_, _) => act();
        return t;
    }

    static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
    string Text => Lines(Box.Text);

    /// <summary>Shows the code of an owner: a layer or a shader. The text of the user stays when nobody else changed the code.</summary>
    public void Show(object owner, string code, Action<string> set)
    {
        code = Lines(code);
        if (ReferenceEquals(owner, _owner) && code == _code) return;
        if (!ReferenceEquals(owner, _owner)) Leave();
        (_owner, _code, _set) = (owner, code, set);
        Box.Text = Drafts.TryGetValue(owner, out var draft) && draft.From == code ? draft.Text : code;
        Check();
    }

    /// <summary>Ends the work on this owner. A text with an error becomes a draft.</summary>
    public void Leave()
    {
        if (_owner is null) return;
        _typed.Stop();
        var (owner, text, code, set) = (_owner, Text, _code, _set);
        if (text != code)
        {
            Drafts.AddOrUpdate(owner, new(code, text));
            // The last key presses can be code that works.
            _ = Finish();
            async Task Finish()
            {
                if ((await ShaderCode.Compile(text)).Error is not null) return;
                set(text);
                UndoStack.Edit.Record("Change shader code", () => set(text), () => set(code));
            }
        }
        EndStep();
        _owner = null;
    }

    void OnTyped(object sender, TextChangedEventArgs e) { if (_owner is not null && Text != _code) { _typed.Stop(); _typed.Start(); } else if (_owner is not null) Check(); }
    void OnLeft(object sender, RoutedEventArgs e) => EndStep();

    async void Check()
    {
        _typed.Stop();
        var (owner, text) = (_owner, Text);
        var made = await ShaderCode.Compile(text);
        if (!ReferenceEquals(owner, _owner) || owner is null || text != Text) return;
        Say(made.Error, made.Line);
        if (made.Error is not null || text == _code) return;
        _before ??= _code;
        _code = text;
        Drafts.Remove(owner);
        _set(text);
        _rest.Stop();
        _rest.Start();
    }

    void EndStep()
    {
        _rest.Stop();
        if (_before is not { } before) return;
        _before = null;
        var (after, set) = (_code, _set);
        if (before != after) UndoStack.Edit.Record("Change shader code", () => set(after), () => set(before));
    }

    void Say(string? error, int line)
    {
        _line = line;
        StateIcon.Glyph = error is null ? "\uE73E" : "\uE783";
        StateText.Text = error ?? "The code works";
        StateText.Style = (Style)Application.Current.Resources[error is null ? "SecondaryCaptionTextStyle" : "CriticalCaptionTextStyle"];
        ToolTipService.SetToolTip(StateText, error);
        GoTo.Visibility = Ui.Vis(error is not null && line > 0);
        GoTo.Content = $"Go to line {line}";
    }

    void OnGoTo(object sender, RoutedEventArgs e)
    {
        var lines = Text.Split('\n');
        int at = lines.Take(Math.Min(_line, lines.Length) - 1).Sum(l => l.Length + 1);
        Box.Focus(FocusState.Programmatic);
        Box.Select(at, lines[Math.Min(_line, lines.Length) - 1].Length);
    }

    /// <summary>Tab writes four spaces and Enter keeps the indent. Shift+Tab leaves the box, for keyboard users.</summary>
    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (Ui.HeldModifiers() != 0) return;
        if (e.Key == Windows.System.VirtualKey.Tab) { Box.SelectedText = "    "; Box.Select(Box.SelectionStart + Box.SelectionLength, 0); e.Handled = true; }
        else if (e.Key == Windows.System.VirtualKey.Enter)
        {
            var before = Text[..Math.Min(Box.SelectionStart, Text.Length)];
            var line = before[(before.LastIndexOf('\n') + 1)..];
            Box.SelectedText = "\r" + line[..(line.Length - line.TrimStart(' ').Length)] + (line.TrimEnd().EndsWith('{') ? "    " : "");
            Box.Select(Box.SelectionStart + Box.SelectionLength, 0);
            e.Handled = true;
        }
    }
}
