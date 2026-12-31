using System.Globalization;
using System.Text;

namespace ChurchPresenter.Data;

/// <summary>
/// A small expression and script language for macros. ProPresenter macros are a fixed list of actions with no logic;
/// here a macro can test the show ("if media is playing the countdown"), keep variables, and run script lines.
/// Values are numbers, text and true/false. Reads (on, playing, timer, item…) work everywhere; commands (play, clear,
/// show…) work only in script lines, so a condition can never change the output by accident.
/// </summary>
public sealed class ScriptError(string message) : Exception(message);

public interface IScriptHost
{
    object? Variable(string name);
    void SetVariable(string name, object value);
    object Call(string name, IReadOnlyList<object> args, bool commandsAllowed);
}

public static class Script
{
    public static bool Truthy(object? v) => v switch
    {
        null => false,
        bool b => b,
        double d => d != 0,
        string s => s.Length > 0 && !s.Equals("false", StringComparison.OrdinalIgnoreCase),
        _ => true,
    };

    public static string Text(object? v) => v switch
    {
        null => "",
        bool b => b ? "true" : "false",
        double d => d.ToString(d == Math.Floor(d) ? "0" : "0.###", CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    static double Num(object? v) => v switch
    {
        double d => d,
        bool b => b ? 1 : 0,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => 0,
    };

    public static object Evaluate(string expression, IScriptHost host, bool commandsAllowed = false)
    {
        try
        {
            var p = new Parser(Lex(expression), host, commandsAllowed);
            var v = p.Expr();
            p.End();
            return v;
        }
        catch (ScriptError) { throw; }
        // Any other failure (a number like 1.2.3, an engine error) is the script's fault, not the app's: report it.
        catch (Exception e) { throw new ScriptError(e is FormatException ? "A number is not written correctly" : e.Message); }
    }

    /// <summary>
    /// Runs script lines: "name = expression" sets a variable, any other line is an expression (usually a command).
    /// Lines starting with // are comments. Returns a short log line for each line that ran.
    /// </summary>
    public static List<string> Run(string code, IScriptHost host)
    {
        var log = new List<string>();
        int n = 0;
        foreach (var raw in code.Split('\n'))
        {
            n++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//")) continue;
            try
            {
                int eq = AssignIndex(line);
                if (eq > 0)
                {
                    var name = line[..eq].Trim();
                    if (!IsName(name)) throw new ScriptError($"\"{name}\" is not a variable name");
                    var value = Evaluate(line[(eq + 1)..], host, commandsAllowed: true);
                    host.SetVariable(name, value);
                    log.Add($"{name} = {Text(value)}");
                }
                else Evaluate(line, host, commandsAllowed: true);
            }
            catch (ScriptError e) { log.Add($"Line {n}: {e.Message}"); break; }
        }
        return log;
    }

    /// <summary>The = of an assignment, not part of ==, !=, &lt;= or &gt;=, and not inside text.</summary>
    static int AssignIndex(string line)
    {
        bool inText = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"') inText = !inText;
            if (inText || c != '=') continue;
            char prev = i > 0 ? line[i - 1] : ' ', next = i + 1 < line.Length ? line[i + 1] : ' ';
            if (next == '=' || prev is '=' or '!' or '<' or '>') { i++; continue; }
            return i;
        }
        return -1;
    }

    static bool IsName(string s) => s.Length > 0 && (char.IsLetter(s[0]) || s[0] == '_') && s.All(c => char.IsLetterOrDigit(c) || c == '_');

    /// <summary>Checks an expression or script for syntax errors without running anything. Null when it is valid.</summary>
    public static string? Check(string code, bool script)
    {
        var host = new NullHost();
        try
        {
            if (!script) { Evaluate(code, host); return null; }
            var log = Run(code, host);
            return log.FirstOrDefault(l => l.StartsWith("Line ", StringComparison.Ordinal));
        }
        catch (ScriptError e) { return e.Message; }
    }

    sealed class NullHost : IScriptHost
    {
        public object? Variable(string name) => 1.0;
        public void SetVariable(string name, object value) { }
        public object Call(string name, IReadOnlyList<object> args, bool commandsAllowed)
        {
            var info = ScriptFunctions.All.FirstOrDefault(f => f.Name == name);
            if (info.Name is null) throw new ScriptError($"Unknown function {name}()");
            if (info.Command && !commandsAllowed) throw new ScriptError($"{name}() changes the show; use it in a Script step, not a condition");
            return 1.0; // Not 0, so a check of "x / timer(...)" does not report a false division by zero.
        }
    }

    // ---- Lexer ----
    enum T { Num, Str, Name, Op, LParen, RParen, Comma, End }
    readonly record struct Tok(T Kind, string Text);

    static List<Tok> Lex(string s)
    {
        var list = new List<Tok>();
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
            {
                int j = i;
                while (j < s.Length && (char.IsDigit(s[j]) || s[j] == '.')) j++;
                list.Add(new(T.Num, s[i..j])); i = j; continue;
            }
            if (c == '"')
            {
                var sb = new StringBuilder();
                int j = i + 1;
                while (j < s.Length && s[j] != '"') sb.Append(s[j++]);
                if (j >= s.Length) throw new ScriptError("Text is missing its closing quote");
                list.Add(new(T.Str, sb.ToString())); i = j + 1; continue;
            }
            if (char.IsLetter(c) || c == '_')
            {
                int j = i;
                while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) j++;
                list.Add(new(T.Name, s[i..j])); i = j; continue;
            }
            if (c == '(') { list.Add(new(T.LParen, "(")); i++; continue; }
            if (c == ')') { list.Add(new(T.RParen, ")")); i++; continue; }
            if (c == ',') { list.Add(new(T.Comma, ",")); i++; continue; }
            var two = i + 1 < s.Length ? s.Substring(i, 2) : "";
            if (two is "==" or "!=" or "<=" or ">=" or "&&" or "||") { list.Add(new(T.Op, two)); i += 2; continue; }
            if ("+-*/%<>!".Contains(c)) { list.Add(new(T.Op, c.ToString())); i++; continue; }
            throw new ScriptError($"Unexpected \"{c}\"");
        }
        list.Add(new(T.End, ""));
        return list;
    }

    // ---- Parser and evaluator in one pass (the expressions are short) ----
    sealed class Parser(List<Tok> toks, IScriptHost host, bool commands)
    {
        int _i;
        Tok Peek => toks[_i];
        Tok Next() => toks[_i++];
        bool IsOp(params string[] ops) => Peek.Kind == T.Op && ops.Contains(Peek.Text) || Peek.Kind == T.Name && ops.Contains(Peek.Text.ToLowerInvariant());

        public void End() { if (Peek.Kind != T.End) throw new ScriptError($"Unexpected \"{Peek.Text}\""); }

        public object Expr() => Or();

        object Or()
        {
            var a = And();
            while (IsOp("or", "||")) { Next(); bool yes = Truthy(a); var b = Read(And, use: !yes); a = yes || Truthy(b); }
            return a;
        }

        object And()
        {
            var a = Compare();
            while (IsOp("and", "&&")) { Next(); bool yes = Truthy(a); var b = Read(Compare, use: yes); a = yes && Truthy(b); }
            return a;
        }

        /// <summary>Reads the right side. When the left side has decided already, it is only read past: "x != 0 and 10 / x > 2" is no mistake for 0.</summary>
        object Read(Func<object> part, bool use)
        {
            if (use) return part();
            var now = host;
            host = new NullHost();
            _past++;
            try { return part(); }
            finally { host = now; _past--; }
        }
        int _past;

        object Compare()
        {
            var a = Sum();
            while (IsOp("==", "!=", "<", "<=", ">", ">="))
            {
                var op = Next().Text;
                var b = Sum();
                bool numeric = a is double || b is double;
                int cmp = numeric ? Num(a).CompareTo(Num(b)) : string.Compare(Text(a), Text(b), StringComparison.OrdinalIgnoreCase);
                a = op switch { "==" => cmp == 0, "!=" => cmp != 0, "<" => cmp < 0, "<=" => cmp <= 0, ">" => cmp > 0, _ => cmp >= 0 };
            }
            return a;
        }

        object Sum()
        {
            var a = Product();
            while (IsOp("+", "-"))
            {
                var op = Next().Text;
                var b = Product();
                a = op == "+" && (a is string || b is string) ? Text(a) + Text(b) : op == "+" ? Num(a) + Num(b) : Num(a) - Num(b);
            }
            return a;
        }

        object Product()
        {
            var a = Unary();
            while (IsOp("*", "/", "%"))
            {
                var op = Next().Text;
                var b = Num(Unary());
                a = op switch { "*" => Num(a) * b, "/" => b == 0 ? _past > 0 ? 0.0 : throw new ScriptError("Division by zero") : Num(a) / b, _ => b == 0 ? 0.0 : Num(a) % b };
            }
            return a;
        }

        object Unary()
        {
            // Each open bracket is one call deeper, and a stack that is full ends the app.
            if (++_depth > 100) throw new ScriptError("Too many brackets in each other");
            try
            {
                if (IsOp("-")) { Next(); return -Num(Unary()); }
                if (IsOp("!", "not")) { Next(); return !Truthy(Unary()); }
                return Primary();
            }
            finally { _depth--; }
        }
        int _depth;

        object Primary()
        {
            var t = Next();
            switch (t.Kind)
            {
                case T.Num: return double.TryParse(t.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : throw new ScriptError($"\"{t.Text}\" is not a number");
                case T.Str: return t.Text;
                case T.LParen:
                    var v = Expr();
                    if (Next().Kind != T.RParen) throw new ScriptError("A \")\" is missing");
                    return v;
                case T.Name:
                    var low = t.Text.ToLowerInvariant();
                    if (low == "true") return true;
                    if (low == "false") return false;
                    if (Peek.Kind == T.LParen)
                    {
                        Next();
                        var args = new List<object>();
                        if (Peek.Kind != T.RParen)
                        {
                            args.Add(Expr());
                            while (Peek.Kind == T.Comma) { Next(); args.Add(Expr()); }
                        }
                        if (Next().Kind != T.RParen) throw new ScriptError($"A \")\" is missing after {t.Text}(");
                        return host.Call(low, args, commands);
                    }
                    return host.Variable(t.Text) ?? 0.0;
                default:
                    throw new ScriptError(t.Kind == T.End ? "The expression ends too soon" : $"Unexpected \"{t.Text}\"");
            }
        }
    }
}

/// <summary>The functions scripts can call, with a one-line help each, for the editor's reference list.</summary>
public static class ScriptFunctions
{
    public static readonly (string Name, string Usage, string Help, bool Command)[] All =
    [
        ("on", "on(\"media\")", "True when a layer is showing", false),
        ("playing", "playing(\"media\")", "What a layer shows, or empty text", false),
        ("remaining", "remaining(\"media\")", "Seconds left in what a layer plays", false),
        ("locked", "locked(\"props\")", "True when a layer is locked", false),
        ("timer", "timer(\"Sermon\")", "A timer's value in seconds", false),
        ("running", "running(\"Sermon\")", "True when a timer runs", false),
        ("item", "item()", "The title of the item that was taken last", false),
        ("group", "group()", "The group of the slide that was taken last", false),
        ("slide", "slide()", "The number in its item of the slide that was taken last", false),
        ("signal", "signal(\"Pulpit\")", "The level that an audio input gets now, 0 to 100; 0 when it is off", false),
        ("macro", "macro(\"Walk-in\")", "True while a macro runs", false),
        ("livelook", "livelook()", "The name of the look that the screens show, or Custom", false),
        ("capturing", "capturing(\"Recording\")", "True when a recording or a stream runs", false),
        ("midi", "midi()", "The value of the last MIDI press, 0 to 127, such as how hard a pad was hit", false),
        ("hour", "hour()", "The hour, 0 to 23", false),
        ("minute", "minute()", "The minute, 0 to 59", false),
        ("time", "time()", "The time as text, for example 9:41", false),
        ("contains", "contains(a, b)", "True when text a contains text b", false),
        ("random", "random(6)", "A whole number from 1 to n", false),
        ("play", "play(\"Countdown 5 min\")", "Plays a media or audio file", true),
        ("ready", "ready(\"Welcome bumper\")", "Puts a media or audio file on, and it waits for Play", true),
        ("clear", "clear(\"media\", \"audio\")", "Clears layers (not locked ones)", true),
        ("cleargroup", "cleargroup(\"Lower thirds\")", "Clears the layers of a clear group", true),
        ("show", "show(\"Welcome guests\")", "Shows a message", true),
        ("hide", "hide()", "Hides the message", true),
        ("stage", "stage(\"Wrap up\")", "Sets the stage message", true),
        ("prop", "prop(\"LIVE bug\", true)", "Adds a prop, or with false clears it; without the second value it takes the place of the others; prop(\"\") clears all", true),
        ("look", "look(\"Teaching\") or look(\"Lobby\", \"Full\")", "Switches the look, or sets one screen's layers", true),
        ("lock", "lock(\"media\")", "Locks a layer", true),
        ("unlock", "unlock(\"media\")", "Unlocks a layer", true),
        ("goto", "goto(\"Doxology\"), goto(\"Doxology\", 2) or goto(\"\", \"Chorus\")", "Takes an item's first slide live, or the slide with that number, group or label; with no title, of the live item", true),
        ("next", "next()", "Takes the next slide live", true),
        ("back", "back()", "Takes the slide before live", true),
        ("screen", "screen(\"Lobby\", false)", "Turns one screen on or off", true),
        ("input", "input(\"Pulpit\", true)", "Turns an audio input on, or off with false", true),
        ("mute", "mute(\"Pulpit\", true)", "Mutes an audio input, or not with false", true),
        ("capture", "capture(\"Recording\", true)", "Starts a recording or a stream, or stops it with false", true),
        ("start", "start(\"Sermon\") or start(\"Sermon\", 300)", "Starts a timer; with seconds, as a countdown of that length", true),
        ("stop", "stop(\"Sermon\")", "Stops a timer", true),
        ("reset", "reset(\"Sermon\")", "Resets a timer", true),
        ("run", "run(\"Worship\")", "Runs another macro", true),
        ("stopmacro", "stopmacro(\"Worship\")", "Stops a macro that runs; without a name, all other macros", true),
        ("layer", "layer(\"Wash\", \"#000000\")", "Sets what a custom layer shows and turns it on", true),
        ("opacity", "opacity(\"Wash\", 0.6, 3)", "Sets a layer's opacity, over seconds if given", true),
        ("sendmidi", "sendmidi(\"Press\", 60, 127, 1)", "Sends a MIDI message with its number, value and channel: Press, NoteOn, NoteOff, Control or Program; or bytes, as sendmidi(\"F0 7F F7\")", true),
        ("log", "log(\"text\")", "Writes a line to the run log", true),
    ];

    public static readonly HashSet<string> Known = All.Select(f => f.Name).ToHashSet();
}
