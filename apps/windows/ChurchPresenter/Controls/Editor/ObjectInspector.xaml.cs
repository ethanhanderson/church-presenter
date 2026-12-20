using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.ComponentModel;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Shape and Text tabs for one CanvasObject. Each field writes the object at once (the canvas redraws from the object's
/// change notifications) and records one undo step in UndoStack.Edit when the edit is committed.
/// A locked object shows its values read-only. AutomationIds: InsShapeTab, InsTextTab, InsX, InsY, InsW, InsH, InsRotation,
/// InsOpacity, InsRadius, InsFill, InsWords, InsFont, InsSize, InsBold, InsAlign, InsColor, InsCaps, InsFit, InsShadow, InsStroke.
/// </summary>
public sealed partial class ObjectInspector : UserControl
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(nameof(Target), typeof(CanvasObject), typeof(ObjectInspector), new PropertyMetadata(null, (d, e) => ((ObjectInspector)d).OnTargetChanged((CanvasObject?)e.OldValue, (CanvasObject?)e.NewValue)));
    public CanvasObject? Target { get => (CanvasObject?)GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    /// <summary>Shows the Text tab (0 Shape, 1 Text).</summary>
    public int SelectedTab
    {
        get => _tab;
        set { _tab = value; Bar.SelectedItem = Bar.Items[Math.Clamp(value, 0, 1)]; ShowTab(); }
    }

    /// <summary>When false, the Words box is hidden (theme slides, whose words are sample text).</summary>
    public bool ShowWords
    {
        get => _showWords;
        set { _showWords = value; InsWords.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
    }

    /// <summary>An edit not yet on the undo stack. Slider and color drags join into one step.</summary>
    sealed class Step(string label, CanvasObject target, Action undo)
    {
        public string Label { get; } = label;
        public CanvasObject Target { get; } = target;
        public Action Undo { get; } = undo;
        public Action Redo { get; set; } = () => { };
    }

    /// <summary>When false, the Shape and Text tabs are hidden, for a page that shows its own tabs and sets SelectedTab.</summary>
    public bool ShowTabs
    {
        get => _showTabs;
        set { _showTabs = value; Refresh(); }
    }

    int _tab;
    bool _showWords = true, _showTabs = true, _loading;
    CanvasObject? _wordsTarget;
    string _wordsBefore = "";
    readonly Dictionary<string, Step> _steps = [];
    readonly DispatcherQueueTimer _settle;
    readonly Control[] _fields;

    public ObjectInspector()
    {
        InitializeComponent();
        _settle = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _settle.Interval = TimeSpan.FromMilliseconds(500);
        _settle.IsRepeating = false;
        _settle.Tick += (_, _) => Flush();
        _fields = [InsX, InsY, InsW, InsH, InsRotation, InsOpacity, InsRadius, InsFill, InsWords, InsFont, InsSize, InsBold, InsCaps, InsFit, InsShadow, InsStroke, InsColor];
        foreach (var s in new[] { InsRotation, InsOpacity, InsRadius })
            s.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => Flush()), true);
        Bar.SelectedItem = Bar.Items[0];
        Refresh();
    }

    // ---- Target ----

    void OnTargetChanged(CanvasObject? old, CanvasObject? now)
    {
        Flush();
        // Only a text object has words, so a shape or a picture opens on the Shape tab and hides the Text tab.
        bool words = now is null || now.Kind == CanvasKind.Text;
        TextTabItem.Visibility = words ? Visibility.Visible : Visibility.Collapsed;
        if (!words) SelectedTab = 0;
        if (old is not null) old.PropertyChanged -= OnTargetProperty;
        if (now is not null) now.PropertyChanged += OnTargetProperty;
        Refresh();
    }

    void OnTargetProperty(object? sender, PropertyChangedEventArgs e) => Refresh();

    void OnTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        _tab = Math.Max(0, sender.Items.IndexOf(sender.SelectedItem));
        ShowTab();
    }

    void ShowTab()
    {
        bool has = Target is not null;
        ShapeTab.Visibility = has && _tab == 0 ? Visibility.Visible : Visibility.Collapsed;
        TextTab.Visibility = has && _tab == 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Loads every field from the target. The guard stops the field events from writing the values back.</summary>
    void Refresh()
    {
        _loading = true;
        try
        {
            var t = Target;
            Hint.Visibility = t is null ? Visibility.Visible : Visibility.Collapsed;
            Bar.Visibility = t is null || !_showTabs ? Visibility.Collapsed : Visibility.Visible;
            ShowTab();
            if (t is null) return;
            LoadShape(t);
            LoadText(t);
            bool open = !t.IsLocked;
            foreach (var f in _fields) f.IsEnabled = open;
            InsAlign.IsEnabled = open;
        }
        finally { _loading = false; }
    }

    void LoadShape(CanvasObject t)
    {
        Put(InsX, t.X); Put(InsY, t.Y); Put(InsW, t.W); Put(InsH, t.H);
        Put(InsRotation, t.Rotation); Put(InsOpacity, t.Opacity * 100); Put(InsRadius, t.CornerRadius);
        InsFill.Color = t.Fill;
    }

    void LoadText(CanvasObject t)
    {
        if (Lines(InsWords.Text) != t.Text) InsWords.Text = t.Text;
        if (!Equals(InsFont.SelectedItem, t.FontFamily)) InsFont.SelectedItem = t.FontFamily;
        Put(InsSize, t.FontSize);
        InsBold.IsChecked = t.Bold;
        InsAlign.SelectedIndex = (int)t.Align;
        InsColor.Color = t.TextColor;
        InsCaps.IsOn = t.AllCaps; InsFit.IsOn = t.ScaleToFit; InsShadow.IsOn = t.Shadow;
        Put(InsStroke, t.StrokeWidth);
    }

    static void Put(NumberBox b, double v) { if (b.Value != v) b.Value = v; }
    static void Put(Slider s, double v) { if (s.Value != v) s.Value = v; }

    // ---- Writing ----

    /// <summary>
    /// Writes a value to the target at once. The undo step opens with the value before the first change and ends with the
    /// last one; <paramref name="commit"/> closes it now, otherwise it closes when the edits pause.
    /// </summary>
    void Change<T>(string key, string label, Func<CanvasObject, T> get, Action<CanvasObject, T> set, T value, bool commit)
    {
        if (_loading || Target is not { } t) return;
        if (!_steps.TryGetValue(key, out var step) || !ReferenceEquals(step.Target, t))
        {
            if (EqualityComparer<T>.Default.Equals(get(t), value)) return;
            Flush();
            var old = get(t);
            step = new Step(label, t, () => set(t, old));
            _steps[key] = step;
        }
        set(t, value);
        step.Redo = () => set(t, value);
        if (commit) Flush(); else { _settle.Stop(); _settle.Start(); }
    }

    void Flush()
    {
        _settle.Stop();
        var done = _steps.Values.ToList();
        _steps.Clear();
        foreach (var s in done) UndoStack.Edit.Record(s.Label, s.Redo, s.Undo);
    }

    static bool Valid(NumberBox b) => !double.IsNaN(b.Value);

    void OnX(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("x", "Change X", o => o.X, (o, v) => o.X = v, s.Value, true); }
    void OnY(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("y", "Change Y", o => o.Y, (o, v) => o.Y = v, s.Value, true); }
    void OnW(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("w", "Change width", o => o.W, (o, v) => o.W = v, s.Value, true); }
    void OnH(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("h", "Change height", o => o.H, (o, v) => o.H = v, s.Value, true); }
    void OnSize(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("size", "Change font size", o => o.FontSize, (o, v) => o.FontSize = v, s.Value, true); }
    void OnStroke(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("stroke", "Change outline width", o => o.StrokeWidth, (o, v) => o.StrokeWidth = v, s.Value, true); }

    void OnRotation(object s, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => Change("rot", "Change rotation", o => o.Rotation, (o, v) => o.Rotation = v, e.NewValue, false);
    void OnOpacity(object s, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => Change("opacity", "Change opacity", o => o.Opacity, (o, v) => o.Opacity = v, e.NewValue / 100, false);
    void OnRadius(object s, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => Change("radius", "Change corner radius", o => o.CornerRadius, (o, v) => o.CornerRadius = v, e.NewValue, false);

    void OnFill(object? s, Color c) => Change("fill", "Change fill", o => o.Fill, (o, v) => o.Fill = v, c, false);
    void OnColor(object? s, Color c) => Change("color", "Change text color", o => o.TextColor, (o, v) => o.TextColor = v, c, false);

    void OnFont(object s, SelectionChangedEventArgs e)
    {
        if (InsFont.SelectedItem is string f) Change("font", "Change font", o => o.FontFamily, (o, v) => o.FontFamily = v, f, true);
    }

    void OnBold(object s, RoutedEventArgs e) => Change("bold", "Change bold", o => o.Bold, (o, v) => o.Bold = v, InsBold.IsChecked == true, true);
    void OnAlign(object? s, EventArgs e) => Change("align", "Change alignment", o => o.Align, (o, v) => o.Align = v, (TextAlign)InsAlign.SelectedIndex, true);
    void OnCaps(object s, RoutedEventArgs e) => Change("caps", "Change all caps", o => o.AllCaps, (o, v) => o.AllCaps = v, InsCaps.IsOn, true);
    void OnFit(object s, RoutedEventArgs e) => Change("fit", "Change shrink to fit", o => o.ScaleToFit, (o, v) => o.ScaleToFit = v, InsFit.IsOn, true);
    void OnShadow(object s, RoutedEventArgs e) => Change("shadow", "Change shadow", o => o.Shadow, (o, v) => o.Shadow = v, InsShadow.IsOn, true);

    // ---- Words ----

    void OnWords(object s, TextChangedEventArgs e)
    {
        if (!_loading && Target is { } t && t.Text != Lines(InsWords.Text)) t.Text = Lines(InsWords.Text);
    }

    // A TextBox gives "\r" line breaks. Slides keep "\n", so the line checks and Reflow see each line.
    static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    void OnWordsFocus(object s, RoutedEventArgs e)
    {
        _wordsTarget = Target;
        _wordsBefore = Target?.Text ?? "";
    }

    /// <summary>One undo step for a whole typing session in the box, from focus to focus loss.</summary>
    void OnWordsLost(object s, RoutedEventArgs e)
    {
        if (_wordsTarget is not { } t) return;
        string before = _wordsBefore, after = t.Text;
        _wordsTarget = null;
        if (before == after) return;
        UndoStack.Edit.Record("Change words", () => t.Text = after, () => t.Text = before);
    }
}
