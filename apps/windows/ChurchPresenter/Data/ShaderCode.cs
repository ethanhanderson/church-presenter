using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Windows.UI;

namespace ChurchPresenter.Data;

public enum InputKind { Number, Color, Switch, Choice }

/// <summary>A value that the user of a shader can set. Default is written as the values are: a number, #RRGGBB, true or false, or a word.</summary>
public sealed record ShaderInput(string Name, InputKind Kind, string Default, double Min = 0, double Max = 1, IReadOnlyList<string>? Choices = null)
{
    /// <summary>"LineWidth" as people read it: "Line width".</summary>
    public string Label => ShaderCode.Words().Replace(Name, m => " " + m.Value.ToLowerInvariant()).Trim();

    /// <summary>The number that the graphics card gets, for a value of this input. A value that does not fit gives the default.</summary>
    public (float X, float Y, float Z, float W) Read(string? value)
    {
        foreach (var text in new[] { value, Default })
            switch (Kind)
            {
                case InputKind.Color when ShaderCode.Color(text) is { } c: return (c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);
                case InputKind.Switch when bool.TryParse(text, out var on): return (on ? 1 : 0, 0, 0, 0);
                case InputKind.Choice when Choices!.ToList().FindIndex(c => c.Equals(text, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i: return (i, 0, 0, 0);
                case InputKind.Number when Follow.Of(text) is { } f: return ((float)Math.Clamp(f.To, Min, Max), 0, 0, 0);
                case InputKind.Number when ShaderCode.Number(text) is { } n: return ((float)Math.Clamp(n, Min, Max), 0, 0, 0);
            }
        return default;
    }
}

/// <summary>
/// The language of the shaders: HLSL with a function <c>float4 Draw(float2 uv)</c>, and one line for each value that the user can set:
/// <code>
/// input float Speed = 0.3 (0 to 2);
/// input color Low = #0F172A;
/// input bool Mirror = false;
/// input choice Direction = Left (Left, Right, Up, Down);
/// </code>
/// This class reads those lines, adds the part that every shader has, and compiles. Ensures: line 1 of an error is line 1 of the text
/// that the user wrote.
/// </summary>
public static partial class ShaderCode
{
    /// <summary>A picture that a shader can read, next to the one that it makes.</summary>
    public enum Reads
    {
        /// <summary>What it changes, or what is below it. For a transition, the old picture.</summary>
        Picture,
        /// <summary>The new picture of a transition.</summary>
        Second,
        /// <summary>The first picture, blurred in seven steps, each half as large as the one before. They are side by side in one texture.</summary>
        Soft,
        /// <summary>The same for the second picture.</summary>
        SoftSecond,
        /// <summary>What the shader itself made for the frame before.</summary>
        Past,
    }

    /// <summary>
    /// A compiled shader, or what is wrong with it. Pictures are the ones that it reads, in the order of their numbers on the graphics
    /// card. Moves is true when it changes with the time. First is the code that changes the picture before it is blurred for Soft.
    /// </summary>
    public sealed record Program(byte[]? Code, string? Error = null, int Line = 0, IReadOnlyList<Reads>? Pictures = null, bool Moves = false, Program? First = null)
    {
        public bool Has(Reads picture) => Pictures?.Contains(picture) == true;
    }

    /// <summary>What the code of a shader can use. The command line and the editor show this text.</summary>
    public static string Help => Guide + "\n" + string.Join("\n", Functions.Value.Values.Where(f => f.Note.Length > 0).Select(f => f.Note));

    const string Guide =
        "Write HLSL with a function float4 Draw(float2 uv). uv goes from 0,0 at the top left to 1,1. The color has its alpha multiplied in.\n" +
        "A value that the user can set is one line: input float Speed = 0.3 (0 to 2); input color Low = #0F172A; input bool Mirror = false; input choice Direction = Left (Left, Right, Up, Down);\n" +
        "Everywhere: Time (seconds), Size (pixels), Aspect, Unit (uv of one pixel in a 1080-line picture), PI, Hash(float2), Noise(float2), Fbm(float2), Turn(float2, angle), Luma(rgb), Over(top, bottom), Ease(t), Way(direction), Lay(uv, direction), Unlay(uv, direction).\n" +
        "A background layer: Picture(uv) is what is below it. A filter: Picture(uv) is what it changes, PictureEdge(uv) goes on at the edge, and InBox(uv) is the place in the object. A transition: From(uv), To(uv), or FromEdge and ToEdge, and Progress from 0 to 1.\n" +
        "A function float4 Soften(float2 uv) is optional. Soft(uv, radius) then blurs what Soften gives, and not the picture. Use it to let only bright parts glow. In a transition it can mix From and To by Progress, so one Soft is enough for both pictures.\n" +
        "A shape: Shape(uv) gives how far the edge is, Picture(uv) is what is behind the shape, and Draw gives what goes over it, clear outside the shape.";

    const string Before = """
        float2 Size;
        float2 Unit;
        float4 Box;
        float Time;
        float Progress;
        float Hold;
        float4 _shape;
        float _angle;
        float _passed;
        float4 _level[7];
        static int _steps = 0;
        static const float PI = 3.14159265;
        #define Aspect (Size.x / Size.y)
        float4 PictureEdge(float2 uv) { return _read0(clamp(uv * Size, 0.5, Size - 0.5)); }
        float4 _second(float2 uv) { return _read1(clamp(uv * Size, 0.5, Size - 0.5)); }
        float4 Picture(float2 uv) { return Hold < 0.5 && any(uv != saturate(uv)) ? float4(0, 0, 0, 0) : PictureEdge(uv); }
        float4 From(float2 uv) { return Picture(uv); }
        float4 To(float2 uv) { return any(uv != saturate(uv)) ? float4(0, 0, 0, 0) : _second(uv); }
        float4 FromEdge(float2 uv) { return PictureEdge(uv); }
        float4 ToEdge(float2 uv) { return _second(uv); }
        float2 InBox(float2 uv) { return (uv - Box.xy) / (Box.zw - Box.xy); }
        float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
        // The four corners are Hash of each. They share a part of the work, so this is faster than four calls.
        float Noise(float2 p) { float2 i = floor(p), f = p - i; f = f * f * (3 - 2 * f); float4 q = frac(float4(i, i + 1) * float4(123.34, 456.21, 123.34, 456.21)), s = q * (q + 45.32), d = s.xzxz + s.yyww; d = frac((q.xzxz + d) * (q.yyww + d)); return lerp(lerp(d.x, d.y, f.x), lerp(d.z, d.w, f.x), f.y); }
        float2 Turn(float2 p, float angle) { float s, c; sincos(angle, s, c); return float2(p.x * c - p.y * s, p.x * s + p.y * c); }
        float Fbm(float2 p) { float v = 0, a = 0.5; for (int i = 0; i < 5; i++) { v += a * Noise(p); p = Turn(p, 0.6) * 2.03 + 11.7; a *= 0.5; } return v; }
        float Luma(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
        float4 Over(float4 top, float4 bottom) { return top + bottom * (1 - top.a); }
        float Ease(float t) { return smoothstep(0, 1, t); }
        float2 Lay(float2 uv, float direction) { return direction < 0.5 ? uv : direction < 1.5 ? float2(1 - uv.x, uv.y) : direction < 2.5 ? uv.yx : float2(1 - uv.y, uv.x); }
        float2 Unlay(float2 uv, float direction) { return direction < 0.5 ? uv : direction < 1.5 ? float2(1 - uv.x, uv.y) : direction < 2.5 ? uv.yx : float2(uv.y, 1 - uv.x); }
        float2 Way(float direction) { return direction < 0.5 ? float2(-1, 0) : direction < 1.5 ? float2(1, 0) : direction < 2.5 ? float2(0, -1) : float2(0, 1); }

        """;

    /// <summary>The names of the part above, which an input cannot have.</summary>
    static readonly HashSet<string> Taken = ["Size", "Unit", "Box", "Time", "Progress", "Hold", "PI", "Aspect", "Picture", "PictureEdge", "From", "To", "FromEdge", "ToEdge", "InBox", "Hash", "Noise", "Turn", "Fbm", "Luma", "Over", "Way", "Ease", "Lay", "Unlay", "Draw", "Soften", "main"];

    /// <summary>
    /// The functions of Functions.hlsl. A shader gets only those that it calls, so a compile stays short, and a user can have an own
    /// function with the same name.
    /// </summary>
    sealed record Function(string Name, string Note, string Code, string[] Uses);

    static readonly Lazy<Dictionary<string, Function>> Functions = new(() =>
    {
        var parts = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "Shaders", "Functions.hlsl")).Replace("\r\n", "\n").Split("\n//# ").Skip(1).Select(part =>
        {
            int line = part.IndexOf('\n');
            var head = part[..line].Split('|', 2, StringSplitOptions.TrimEntries);
            return (Name: head[0], Note: head.ElementAtOrDefault(1) ?? "", Code: part[(line + 1)..].Trim());
        }).ToList();
        var names = parts.Select(p => p.Name).ToHashSet();
        return parts.ToDictionary(p => p.Name, p => new Function(p.Name, p.Note, p.Code, [.. Call().Matches(p.Code).Select(m => m.Groups[1].Value).Where(n => n != p.Name && names.Contains(n)).Distinct()]));
    });

    /// <summary>The functions that a text calls and does not have, each after the ones that it needs.</summary>
    static string FunctionsFor(string code)
    {
        var all = Functions.Value;
        var own = Definition().Matches(code).Select(m => m.Groups[1].Value).ToHashSet();
        var given = new HashSet<string>();
        var text = new StringBuilder();
        void Give(string name)
        {
            if (!given.Add(name)) return;
            foreach (var used in all[name].Uses) Give(used);
            text.Append(all[name].Code).Append('\n');
        }
        foreach (Match m in Call().Matches(code)) if (all.ContainsKey(m.Groups[1].Value) && !own.Contains(m.Groups[1].Value)) Give(m.Groups[1].Value);
        return text.ToString();
    }

    // ---- The inputs ----

    static readonly ConcurrentDictionary<string, IReadOnlyList<ShaderInput>> _inputs = new();

    /// <summary>The values that a user of this code can set, in the order of the lines. A line that cannot be read is left out here, and Compile reports it.</summary>
    public static IReadOnlyList<ShaderInput> InputsOf(string code)
    {
        if (_inputs.TryGetValue(code, out var known)) return known;
        if (_inputs.Count > 500) _inputs.Clear();
        return _inputs[code] = InputLine().Matches(code).Select(m => Input(m, out _)).OfType<ShaderInput>().DistinctBy(i => i.Name).ToArray();
    }

    static ShaderInput? Input(Match m, out string? wrong)
    {
        var (type, name, start, range) = (m.Groups["type"].Value, m.Groups["name"].Value, m.Groups["start"].Value.Trim(), m.Groups["range"].Value);
        wrong = null;
        if (Taken.Contains(name)) wrong = $"\"{name}\" is a name that every shader has. Give the input another name";
        else
            switch (type)
            {
                case "float":
                    if (Number(start) is not { } n) { wrong = $"write a number after \"{name} =\""; break; }
                    var ends = range.Split(" to ", StringSplitOptions.TrimEntries);
                    if (range.Length == 0) return new(name, InputKind.Number, start, Math.Min(0, n), Math.Max(1, n));
                    if (ends.Length != 2 || Number(ends[0]) is not { } low || Number(ends[1]) is not { } high || low >= high) { wrong = $"write the range of {name} as (0 to 1)"; break; }
                    if (n < low || n > high) { wrong = $"the number of {name} is not in its range"; break; }
                    return new(name, InputKind.Number, start, low, high);
                case "color":
                    if (Color(start) is null) { wrong = $"write the color of {name} as #RRGGBB"; break; }
                    return new(name, InputKind.Color, start);
                case "bool":
                    if (!bool.TryParse(start, out _)) { wrong = $"write true or false after \"{name} =\""; break; }
                    return new(name, InputKind.Switch, start.ToLowerInvariant());
                case "choice":
                    var words = range.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    if (words.Length < 2 || !words.Contains(start)) { wrong = $"write the words of {name} as (Left, Right), with \"{start}\" in them"; break; }
                    return new(name, InputKind.Choice, start, 0, words.Length - 1, words);
                default: wrong = $"an input is a float, a color, a bool or a choice, not a {type}"; break;
            }
        return null;
    }

    /// <summary>What is wrong with these values for these inputs, or null.</summary>
    public static string? Problem(IReadOnlyList<ShaderInput> inputs, ShaderValues? values)
    {
        foreach (var (name, value) in values ?? ShaderValues.None)
        {
            if (inputs.FirstOrDefault(i => i.Name == name) is not { } input) return inputs.Count == 0 ? $"it has no inputs, so {name} has no use" : $"no input has the name \"{name}\". The inputs are {string.Join(", ", inputs.Select(i => i.Name))}";
            switch (input.Kind)
            {
                case InputKind.Number when Follow.Of(value) is { Began: null } f && In(input, f.From) && In(input, f.To): break;
                case InputKind.Number when value.Contains(" with ") && Follow.Of(value) is null: return $"{name}: \"{value}\" cannot be read. Write it as {FollowForms}";
                case InputKind.Number when Number(value) is not { } n || n < input.Min || n > input.Max: return $"{name} goes from {input.Min.ToString(CultureInfo.InvariantCulture)} to {input.Max.ToString(CultureInfo.InvariantCulture)}, not {value}";
                case InputKind.Color when Color(value) is null: return $"{name}: \"{value}\" is not a color. Write #RRGGBB";
                case InputKind.Switch when !bool.TryParse(value, out _): return $"{name} is true or false, not {value}";
                case InputKind.Choice when !input.Choices!.Contains(value, StringComparer.OrdinalIgnoreCase): return $"{name}: \"{value}\" is not one of {string.Join(", ", input.Choices!)}";
            }
        }
        return null;
    }

    static bool In(ShaderInput i, double n) => n >= i.Min && n <= i.Max;
    /// <summary>How a number that changes by itself is written.</summary>
    internal static readonly string FollowForms = $"\"0.2 to 1 with time 4\" (there and back in 4 seconds), \"0 to 1 with loop 4\", \"0 to 1 with sound\", \"0 to 1 with timer Name\" or \"0 to 1 with live 2\" (one time, as the slide goes live). The seconds go from {Follow.Shortest.ToString(CultureInfo.InvariantCulture)} to {Follow.Longest}";

    internal static double? Number(string? text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;
    internal static Color? Color(string? text)
    {
        if (text is not { Length: 7 or 9 } || text[0] != '#' || !uint.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return null;
        if (text.Length == 7) v |= 0xFF000000;
        return Windows.UI.Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    // ---- Compiling ----

    static readonly ConcurrentDictionary<string, Task<Program>> _programs = new();

    /// <summary>The compiled form of a text. The work is on another thread, and the same text compiles once. Works from every thread.</summary>
    public static Task<Program> Compile(string code)
    {
        if (_programs.TryGetValue(code, out var known)) return known;
        // Each key press in the editor is a new text. Only those go away: a transition of the live show must always be ready.
        if (_typed.Count > MostTyped) while (_typed.TryDequeue(out var old)) _programs.TryRemove(old, out _);
        return _programs.GetOrAdd(code, c => { if (!ShaderCatalog.IsKept(c)) _typed.Enqueue(c); return Task.Run(() => Make(c)); });
    }
    const int MostTyped = 400;
    static readonly ConcurrentQueue<string> _typed = new();

    /// <summary>What is wrong with a text, as "Line 3: …", or null.</summary>
    public static string? Problem(string code) => Compile(code).GetAwaiter().GetResult() is { Error: { } error, Line: var line } ? line > 0 ? $"Line {line}: {error}" : error : null;

    static Program Make(string code)
    {
        // The words in a comment are not code.
        var plain = Comments().Replace(code, m => new string('\n', m.Value.Count(c => c == '\n')));
        if (!DrawFunction().IsMatch(plain)) return new(null, "The shader needs a function float4 Draw(float2 uv)");
        string? wrong = null;
        int at = 0;
        var names = new HashSet<string>();
        var lines = InputLine().Replace(plain, m =>
        {
            var input = Input(m, out var problem);
            if (input is not null && !names.Add(input.Name)) problem = $"two inputs have the name {input.Name}";
            if (problem is not null && wrong is null) (wrong, at) = (problem, 1 + plain.AsSpan(0, m.Index).Count('\n'));
            return input is null ? "" : $"{(input.Kind == InputKind.Color ? "float4" : "float")} {input.Name};";
        });
        if (wrong is not null) return new(null, wrong, at);
        if (ShaderCatalog.IsKept(code)) return MakeAll(lines, plain);
        // Some loops must end at a number that the compiler knows, and then it takes only the text as it is.
        var bounded = Bounded(lines);
        return bounded != lines && MakeAll(bounded, plain) is { Code: not null } made ? made : MakeAll(lines, plain);
    }

    static Program MakeAll(string lines, string plain)
    {
        bool first = SoftenFunction().IsMatch(plain);
        var made = Make(lines, "Draw", Enum.GetValues<Reads>());
        if (made.Code is null || !first || !(made.Has(Reads.Soft) || made.Has(Reads.SoftSecond))) return made;
        // What Soften gives cannot be blurred before it is there, and the frame before belongs to Draw.
        var soften = Make(lines, "Soften", new[] { Reads.Picture, Reads.Second });
        return soften.Code is null ? soften : made with { First = soften, Moves = made.Moves || soften.Moves };
    }

    /// <summary>The steps of all loops together for one pixel. Code that needs more is much too slow for a screen.</summary>
    const int MostSteps = 20_000;

    /// <summary>
    /// The same code, where each loop also ends when the pixel used up its steps. A loop that never ends stops the graphics card, also
    /// when it draws only one pixel, so the speed check could not find it. Loops with a small number in them stay as they are, because
    /// the compiler writes them out. Ensures: every line keeps its number.
    /// </summary>
    internal static string Bounded(string code)
    {
        var text = new StringBuilder();
        int done = 0;
        foreach (Match m in Loop().Matches(code))
        {
            int open = m.Index + m.Length, end = open, depth = 1;
            var parts = new List<int>();
            for (; end < code.Length; end++)
            {
                if (code[end] == '(') depth++;
                else if (code[end] == ')' && --depth == 0) break;
                else if (code[end] == ';' && depth == 1) parts.Add(end);
            }
            bool counts = m.Value[0] == 'f';
            if (open < done || depth != 0 || parts.Count != (counts ? 2 : 0) || SmallLoop().IsMatch(code[open..end]) || Unrolled().IsMatch(code[Math.Max(0, m.Index - 40)..m.Index])) continue;
            var (from, to) = counts ? (parts[0] + 1, parts[1]) : (open, end);
            var asks = code[from..to];
            text.Append(code, done, from - done).Append(string.IsNullOrWhiteSpace(asks) ? "" : $"({asks}) && ").Append($"_steps++ < {MostSteps}");
            done = to;
        }
        return text.Append(code, done, code.Length - done).ToString();
    }

    /// <summary>Compiles one function of a text.</summary>
    /// <param name="function">Draw, or Soften, which makes a picture of half the size.</param>
    /// <param name="can">The pictures that the function can read. The program gets those that it does read.</param>
    static Program Make(string lines, string function, IReadOnlyList<Reads> can)
    {
        var functions = FunctionsFor(lines);
        var texts = Before + functions + lines;
        // Windows gives a place in a picture only to a shader that has one, so the first try has every picture that the text names.
        var reads = can.Where(r => r switch
        {
            Reads.Picture => Regex.IsMatch(functions + lines, @"\b(Picture|PictureEdge|From|FromEdge)\s*\("),
            Reads.Second => Regex.IsMatch(functions + lines, @"\b(To|ToEdge)\s*\("),
            _ => texts.Contains($"_read{(int)r}(", StringComparison.Ordinal),
        }).ToList();
        while (true)
        {
            var head = new StringBuilder();
            foreach (var r in Enum.GetValues<Reads>())
            {
                int n = (int)r, slot = reads.IndexOf(r);
                head.Append(slot < 0 ? $"float4 _read{n}(float2 p) {{ return 0; }}\n"
                    : $"Texture2D Texture{n} : register(t{slot});\nSamplerState Sampler{n} : register(s{slot});\nstatic float4 _at{n};\nfloat4 _read{n}(float2 p) {{ return Texture{n}.SampleLevel(Sampler{n}, _at{n}.xy + (p - _here) * _at{n}.zw, 0); }}\n");
            }
            var after = $$"""

                #line 1 "end"
                float4 main(float4 pos : SV_POSITION, float4 scene : SCENE_POSITION{{string.Concat(reads.Select((r, slot) => $", float4 at{(int)r} : TEXCOORD{slot}"))}}) : SV_Target
                {
                    _here = scene.xy;
                    {{string.Concat(reads.Select(r => $"_at{(int)r} = at{(int)r}; "))}}
                    return saturate({{(function == "Draw" ? "Draw(scene.xy" : "Soften(scene.xy * 2")}} / Size));
                }
                """;
            var source = Encoding.UTF8.GetBytes("static float2 _here;\n" + head + Before + functions + "#line 1 \"shader\"\n" + lines + after);
            const uint strict = 1 << 11, best = 1 << 15;
            int result = D3DCompile(source, source.Length, "shader", 0, 0, "main", "ps_4_0", strict | best, 0, out var made, out var messages);
            var text = Bytes(messages);
            var bytes = Bytes(made);
            if (result < 0 || bytes is null)
            {
                var m = ErrorLine().Match(text is null ? "" : Encoding.UTF8.GetString(text));
                return m.Success ? new(null, Friendly(m.Groups["what"].Value.Trim()), int.Parse(m.Groups["line"].Value, CultureInfo.InvariantCulture)) : new(null, "The graphics compiler does not take this code");
            }
            // The compiled form lists only what the code uses, and Win2D takes no other picture.
            var used = reads.Where(r => bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes($"Texture{(int)r}")) >= 0).ToList();
            if (used.Count == reads.Count) return new(bytes, null, 0, used, used.Contains(Reads.Past) || Regex.IsMatch(functions + lines, @"\bTime\b"));
            reads = used;
        }
    }

    static string Friendly(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    /// <summary>The bytes of a blob of the compiler, which then goes away.</summary>
    static byte[]? Bytes(IntPtr blob)
    {
        if (blob == 0) return null;
        unsafe
        {
            var table = *(IntPtr**)blob;
            var data = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)table[3])(blob);
            var size = ((delegate* unmanaged[Stdcall]<IntPtr, nuint>)table[4])(blob);
            var bytes = new ReadOnlySpan<byte>((void*)data, (int)size).ToArray();
            Marshal.Release(blob);
            return bytes;
        }
    }

    [DllImport("d3dcompiler_47.dll")]
    static extern int D3DCompile(byte[] source, nint length, [MarshalAs(UnmanagedType.LPStr)] string name, IntPtr defines, IntPtr include, [MarshalAs(UnmanagedType.LPStr)] string entry, [MarshalAs(UnmanagedType.LPStr)] string target, uint flags, uint effectFlags, out IntPtr code, out IntPtr messages);

    [GeneratedRegex(@"^[ \t]*input[ \t]+(?<type>\w+)[ \t]+(?<name>[A-Za-z]\w*)[ \t]*=[ \t]*(?<start>[^;(\n]*)(\((?<range>[^)\n]*)\))?[ \t]*;", RegexOptions.Multiline)] private static partial Regex InputLine();
    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline)] private static partial Regex Comments();
    [GeneratedRegex(@"\bfloat4\s+Draw\s*\(")] private static partial Regex DrawFunction();
    [GeneratedRegex(@"\bfloat4\s+Soften\s*\(")] private static partial Regex SoftenFunction();
    [GeneratedRegex(@"\b(for|while)\s*\(")] private static partial Regex Loop();
    [GeneratedRegex(@"^\s*(?:u?int\s+)?(\w+)\s*=\s*-?\d{1,2}\s*;\s*\1\s*<=?\s*\d{1,2}\s*;\s*(?:\1\s*\+\+|\+\+\s*\1)\s*$")] private static partial Regex SmallLoop();
    [GeneratedRegex(@"\[\s*unroll[^\]]*\]\s*$")] private static partial Regex Unrolled();
    [GeneratedRegex(@"\b([A-Za-z_]\w*)\s*\(")] private static partial Regex Call();
    [GeneratedRegex(@"\b(?:float|int|uint|bool)[1-4]?(?:x[1-4])?\s+([A-Za-z_]\w*)\s*\(")] private static partial Regex Definition();
    [GeneratedRegex(@"\((?<line>\d+),[^)]*\):\s*error\s+\w+:\s*(?<what>[^\n]*)")] private static partial Regex ErrorLine();
    [GeneratedRegex("(?<=[a-z0-9])[A-Z]")] internal static partial Regex Words();
}
