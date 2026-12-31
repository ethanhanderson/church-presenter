using System.Runtime.CompilerServices;
using ChurchPresenter.Controls.Rendering;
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

    readonly DispatcherTimer _typed, _rest;
    object? _owner;
    Action<string> _set = _ => { };
    Func<bool>? _full;
    /// <summary>The code of the owner, as this box knows it. Another code there comes from an undo or another page.</summary>
    string _code = "";
    string? _before;
    int _line;
    /// <summary>The text in the box compiles. Slow is what the box says about its speed now.</summary>
    bool _works;
    string? _slow;

    public CodeBox()
    {
        InitializeComponent();
        HelpText.Text = ShaderCode.Help;
        (_typed, _rest) = (Ui.Pause(300, Check), Ui.Pause(1500, EndStep));
        Loaded += (_, _) => { ShaderSpeed.Changed -= OnSpeed; ShaderSpeed.Changed += OnSpeed; UndoStack.Edit.Settling -= EndStep; UndoStack.Edit.Settling += EndStep; };
        Unloaded += (_, _) => { ShaderSpeed.Changed -= OnSpeed; UndoStack.Edit.Settling -= EndStep; Leave(); };
    }

    static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
    string Text => Lines(Box.Text);

    /// <summary>Shows the code of an owner: a layer or a shader. The text of the user stays when nobody else changed the code.</summary>
    /// <param name="full">Whether the code works on a picture with all lines of the output now; see <see cref="CodeUse"/>. The answer can change with the other layers, so call Show again after each change of them.</param>
    public void Show(object owner, string code, Action<string> set, Func<bool>? full = null)
    {
        code = Lines(code);
        if (ReferenceEquals(owner, _owner) && code == _code) { SaySpeed(); return; }
        if (!ReferenceEquals(owner, _owner)) Leave();
        (_owner, _code, _set, _full) = (owner, code, set, full);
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
                // Someone opened it again meanwhile, and the box writes the code itself then.
                if (Drafts.TryGetValue(owner, out var draft) && draft.Text == text) Drafts.Remove(owner); else return;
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
        if (made.Error is null) SaySpeed();
        if (made.Error is not null || text == _code) return;
        _before ??= _code;
        _code = text;
        Drafts.Remove(owner);
        _set(text);
        SaySpeed();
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

    /// <summary>The time of the code comes a moment after the code itself.</summary>
    void SaySpeed()
    {
        if (_owner is null || !_works || Text != _code) return;
        var slow = ShaderSpeed.Note(new CodeUse[] { new(_code, _full?.Invoke() == true) });
        if (slow == _slow) return;
        Say(null, 0);
        if ((_slow = slow) is null) return;
        StateIcon.Glyph = "\uE7BA";
        StateText.Text = slow;
        StateText.Style = (Style)Application.Current.Resources["CriticalCaptionTextStyle"];
        ToolTipService.SetToolTip(StateText, slow);
    }
    void OnSpeed() => DispatcherQueue.TryEnqueue(SaySpeed);

    void Say(string? error, int line)
    {
        (_line, _works, _slow) = (line, error is null, null);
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
