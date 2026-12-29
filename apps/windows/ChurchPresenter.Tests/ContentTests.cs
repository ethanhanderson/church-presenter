using System.Collections;
using System.Reflection;
using System.Text.Json.Serialization;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>
/// The stored form of each kind of content. The model classes are the format, so these tests find the properties by
/// reflection: a property that is added later is tested without a change here.
/// </summary>
[TestClass]
public sealed class ContentTests
{
    static readonly Type[] Kinds =
    [
        typeof(ServiceItem), typeof(Theme), typeof(PropItem), typeof(StageLayout), typeof(Look), typeof(LookPreset),
        typeof(ClearGroup), typeof(ShowTimer), typeof(SavedStyle), typeof(ShowMessage), typeof(AudioPlaylist), typeof(Macro), typeof(ServicePlan),
        typeof(SlideGroup), typeof(SlideTag), typeof(Shader), typeof(AudioInput),
    ];
    static IEnumerable<object[]> AllKinds => Kinds.Select(t => new object[] { t });

    /// <summary>What is read back is what was written, in each stored property of each object, for random content.</summary>
    [TestMethod, DynamicData(nameof(AllKinds))]
    public void ContentComesBackAsItWas(Type kind)
    {
        for (int seed = 0; seed < 150; seed++)
        {
            var random = new Random(seed);
            var before = Make(kind, random);
            var json = ContentJson.Write(before);
            var after = typeof(ContentJson).GetMethods().Single(m => m.Name == "Read" && m.IsGenericMethod).MakeGenericMethod(kind).Invoke(null, [json])!;
            Same(before, after, $"{kind.Name} (seed {seed})");
            Assert.AreEqual(json, ContentJson.Write(after), $"{kind.Name} (seed {seed}): a second save writes something else, so it is saved again for ever.");
        }
    }

    /// <summary>
    /// The settable state that is not stored, by type. This list is the decision, so a property that someone adds and marks
    /// [JsonIgnore] must also be added here, with thought.
    /// </summary>
    [TestMethod]
    public void OnlyLiveStateIsLeftOut()
    {
        var found = Reachable().SelectMany(t => t.GetProperties().Where(p => p.SetMethod is { IsPublic: true } && p.IsDefined(typeof(JsonIgnoreAttribute)) && p.DeclaringType == t).Select(p => $"{t.Name}.{p.Name}")).Order(StringComparer.Ordinal).ToList();
        string[] expected =
        [
            "CanvasObject.AllCaps", "CanvasObject.Owner", "CanvasObject.PreviewText",
            "Macro.CurrentStep", "Macro.IsRunning", "Macro.IsSelected", "Macro.LastReason", "Macro.LastRun", "Macro.WaitText", "MacroStep.Depth", "MacroStep.Error",
            "PropItem.ClearsIn", "PropItem.IsLive", "PropItem.IsSelected", "PropItem.Move",
            "ServiceItem.Arrangement", "ServiceItem.IsLive", "ServiceItem.Section", "ServicePlan.IsCurrent",
            "ShowMessage.HideLeft", "ShowMessage.IsSelected", "ShowMessage.IsShowing", "ShowTimer.IsSelected", "Slide.Item", "Slide.Number",
        ];
        CollectionAssert.AreEqual(expected, found, string.Join(", ", found));
    }

    /// <summary>A list with no setter is stored only when it is marked, so a forgotten mark loses content without an error.</summary>
    [TestMethod]
    public void EveryListIsStoredOrIsKnown()
    {
        var found = Reachable().SelectMany(t => t.GetProperties().Where(p => p.SetMethod is null && p.DeclaringType == t && p.PropertyType != typeof(string)
            && typeof(IEnumerable).IsAssignableFrom(p.PropertyType) && !p.IsDefined(typeof(StoredAttribute)) && p.GetMethod is { IsStatic: false }).Select(p => $"{t.Name}.{p.Name}")).Order(StringComparer.Ordinal).ToList();
        // Each of these is worked out from stored properties.
        CollectionAssert.AreEqual(KnownLists, found, string.Join(", ", found));
    }
    static readonly string[] KnownLists = ["Macro.ActionSteps", "Macro.Log", "ObjectVersions.Sets", "Shader.Inputs", "Slide.Objects"];


    // ---- Random content ----

    /// <summary>Every type that a stored item can hold.</summary>
    static HashSet<Type> Reachable()
    {
        var seen = new HashSet<Type>();
        void Add(Type t)
        {
            if (t.IsArray) { Add(t.GetElementType()!); return; }
            if (t.IsGenericType) { foreach (var a in t.GetGenericArguments()) Add(a); return; }
            if (t.Assembly != typeof(ServiceItem).Assembly || t.IsEnum || t == typeof(Passage) || !seen.Add(t)) return;
            foreach (var d in t.GetCustomAttributes<JsonDerivedTypeAttribute>()) Add(d.DerivedType);
            foreach (var p in Stored(t)) Add(p.PropertyType);
        }
        foreach (var k in Kinds) Add(k);
        return seen;
    }

    static bool IsList(PropertyInfo p) => p.IsDefined(typeof(StoredAttribute));

    static IEnumerable<PropertyInfo> Stored(Type t) => t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(p => p.GetIndexParameters().Length == 0 && !p.IsDefined(typeof(JsonIgnoreAttribute)) && p.Name != "EqualityContract"
            && (IsList(p) || p.SetMethod is { IsPublic: true } && p.GetMethod is { IsPublic: true } || p.IsDefined(typeof(JsonIncludeAttribute))));

    static readonly string[] Texts = ["", "Amen", "Line one\nLine two", "He said \"Peace\" \\ and {name}", "Zoë 日本語 🎵", " spaces ", "<b>&amp;</b>", "{timer:Service countdown}", "\u2028\t\r\n"];

    static object Make(Type t, Random r)
    {
        if (Nullable.GetUnderlyingType(t) is { } inner) t = inner;
        if (t == typeof(string)) return Texts[r.Next(Texts.Length)] + (r.Next(2) == 0 ? "" : r.Next(1000).ToString());
        if (t == typeof(bool)) return r.Next(2) == 0;
        if (t == typeof(int)) return r.Next(-5, 5000);
        if (t == typeof(double)) return r.Next(20) switch { 0 => 0d, 1 => 1d / 3, 2 => 1e-9, 3 => -12.5, _ => r.NextDouble() * 2000 };
        if (t == typeof(Guid)) return Guid.NewGuid();
        if (t == typeof(Color)) return Color.FromArgb((byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(256));
        if (t == typeof(Thickness)) return new Thickness(r.NextDouble(), r.Next(100), -r.Next(9), 1d / 3);
        if (t == typeof(DateTime)) return new DateTime(2026, 1, 1).AddMinutes(r.Next(1_000_000));
        if (t == typeof(TimeSpan)) return TimeSpan.FromSeconds(r.Next(86400));
        if (t == typeof(Passage)) return Scripture.All[r.Next(Scripture.All.Count)];
        if (t.IsEnum) { var v = Enum.GetValues(t); return v.GetValue(r.Next(v.Length))!; }
        if (t.IsArray)
        {
            var a = Array.CreateInstance(t.GetElementType()!, r.Next(4));
            for (int i = 0; i < a.Length; i++) a.SetValue(Make(t.GetElementType()!, r), i);
            return a;
        }
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)) return Make(t.GetGenericArguments()[0].MakeArrayType(), r);
        if (t == typeof(ShaderValues)) return new ShaderValues(Enumerable.Range(0, r.Next(4)).Select(_ => KeyValuePair.Create((string)Make(typeof(string), r), (string)Make(typeof(string), r))));
        if (t == typeof(ObjectVersions))
        {
            var versions = ObjectVersions.None;
            foreach (var part in ObjectVersions.Parts.Values) if (r.Next(3) == 0) versions = versions.With(r.Next(2) == 0 ? "Full" : "Lower third", part.Name, Make(part.Type, r));
            return versions;
        }
        if (typeof(IEnumerable).IsAssignableFrom(t)) { var list = Activator.CreateInstance(t)!; Fill(list, r); return list; }
        if (t.GetCustomAttributes<JsonDerivedTypeAttribute>().ToList() is { Count: > 0 } derived && t.IsAbstract) return Make(derived[r.Next(derived.Count)].DerivedType, r);

        // A record has a constructor with its properties; the other classes start empty.
        var make = t.GetConstructors().OrderBy(c => c.GetParameters().Length).First(c => c.GetParameters() is not [{ } p] || p.ParameterType != t);
        var made = make.Invoke([.. make.GetParameters().Select(p => Make(p.ParameterType, r))]);
        foreach (var p in Stored(t))
        {
            if (IsList(p)) Fill(p.GetValue(made)!, r);
            else if (new NullabilityInfoContext().Create(p).WriteState == NullabilityState.Nullable && r.Next(3) == 0) p.SetValue(made, null);
            else p.SetValue(made, Make(p.PropertyType, r));
        }
        // A slide has at most one words object, and its text is the text of the slide.
        if (made is Slide { StoredObjects: { } objects } slide)
        {
            foreach (var o in objects.Where(o => o.IsSlideText).Skip(1)) o.IsSlideText = false;
            if (objects.FirstOrDefault(o => o.IsSlideText) is { } words) { words.Owner = slide; words.Text = slide.Text; }
        }
        return made;
    }

    static void Fill(object list, Random r)
    {
        var add = list.GetType().GetMethods().First(m => m.Name == (list is IDictionary ? "TryAdd" : "Add"));
        for (int n = r.Next(4); n > 0; n--) add.Invoke(list, [.. add.GetParameters().Select(p => Make(p.ParameterType, r))]);
    }

    /// <summary>A slider records its step when it rests. An undo before that takes back the slider, not the step before it.</summary>
    [TestMethod]
    public void AnUndoTakesBackTheChangeThatStillWaits()
    {
        var steps = new UndoStack();
        string now = "", waits = "";
        steps.Do("first", () => now += "1", () => now = now[..^1]);
        void Record() { if (waits.Length > 0) steps.Record(waits, () => now += "2", () => now = now[..^1]); waits = ""; }
        steps.Settling += Record;
        (now, waits) = ("12", "slider");
        steps.Undo();
        Assert.AreEqual(("1", "first", "slider"), (now, steps.UndoName, steps.RedoName));
        steps.Redo();
        Assert.AreEqual("12", now);
    }

    static void Same(object? a, object? b, string path)
    {
        if (a is null || b is null) { Assert.IsTrue(a is null && b is null, $"{path}: {a ?? "null"} became {b ?? "null"}"); return; }
        var t = a.GetType();
        if (a is not IEnumerable) Assert.AreEqual(t, b.GetType(), path);
        if (a is IDictionary da && b is IDictionary db)
        {
            Assert.AreEqual(da.Count, db.Count, path);
            foreach (var k in da.Keys) Same(da[k], db[k], $"{path}[{k}]");
        }
        else if (a is string || t.IsValueType || a is Passage) Assert.AreEqual(a, b, path);
        else if (a is IEnumerable ea && b is IEnumerable eb)
        {
            var (la, lb) = (ea.Cast<object>().ToList(), eb.Cast<object>().ToList());
            Assert.HasCount(la.Count, lb, path);
            for (int i = 0; i < la.Count; i++) Same(la[i], lb[i], $"{path}[{i}]");
        }
        else foreach (var p in Stored(t)) Same(p.GetValue(a), p.GetValue(b), $"{path}.{p.Name}");
    }
}
