using System.Collections.Specialized;
using System.ComponentModel;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// The show controls' messages panel. A field edit renders the preview at once; if that message is on screen, the
/// panel shows it again a moment after typing stops, so the screen updates without a history entry per key press.
/// </summary>
public sealed partial class MessagesPanel : UserControl
{
    public LiveState Live => LiveState.Current;

    readonly Dictionary<MessageField, ShowMessage> _owners = [];
    readonly HashSet<ShowMessage> _pending = [];
    readonly DispatcherTimer _reshow = new() { Interval = TimeSpan.FromMilliseconds(600) };

    const string Scope = "messages";
    readonly CueSelection _sel;

    public MessagesPanel()
    {
        InitializeComponent();
        _sel = new CueSelection(MessageList, item => Delete((ShowMessage)item));
        Root.ContextFlyout = UndoMenu.Background(Scope);
        _reshow.Tick += (_, _) => ReshowPending();
        Loaded += (_, _) =>
        {
            Live.Messages.CollectionChanged += OnMessagesChanged;
            Watch();
        };
        Unloaded += (_, _) =>
        {
            Live.Messages.CollectionChanged -= OnMessagesChanged;
            Unwatch();
            ReshowPending();
        };
    }

    public static string ShowName(string label, string name) => $"{label} {name}";
    public static Visibility HasFields(int count) => Ui.Vis(count > 0);

    // ---- Field edits ----
    void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e) { Unwatch(); Watch(); }

    void Watch()
    {
        foreach (var m in Live.Messages)
        {
            // A timer token goes stale while the message is off screen; render once so the preview is current.
            m.Render(Live.TimerText);
            foreach (var f in m.Fields) { _owners[f] = m; f.PropertyChanged += OnFieldChanged; }
        }
    }

    void Unwatch()
    {
        foreach (var f in _owners.Keys) f.PropertyChanged -= OnFieldChanged;
        _owners.Clear();
    }

    void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MessageField.Value) || sender is not MessageField f || !_owners.TryGetValue(f, out var m)) return;
        // A field edit changes the message on screen at once; RefreshMessage writes no history, so no delay is needed.
        m.Render(Live.TimerText);
        Live.RefreshMessage(m);
    }

    void ReshowPending()
    {
        _reshow.Stop();
        foreach (var m in _pending.ToList()) if (m.IsShowing) Live.ShowMessage(m);
        _pending.Clear();
    }

    void OnChoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { Tag: MessageField f, SelectedItem: string v } && f.Value != v) f.Value = v;
    }

    // The generated bindings set a field's value before its options, so a bound SelectedItem would find no item
    // and the list would open blank. Code picks the item after the options are in place.
    void OnChoiceLoaded(object sender, RoutedEventArgs e) => SyncChoice((ComboBox)sender);

    void OnChoiceContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        var box = (ComboBox)sender;
        DispatcherQueue.TryEnqueue(() => SyncChoice(box));
    }

    static void SyncChoice(ComboBox box)
    {
        // ItemsRepeater can leave the box without a DataContext, so the box carries its field in Tag.
        if (box.Tag is MessageField { IsChoice: true } f && !Equals(box.SelectedItem, f.Value)) box.SelectedItem = f.Value;
    }

    // ---- Show and hide ----
    void OnShowToggle(object sender, RoutedEventArgs e)
    {
        // ItemsRepeater can leave a realized card without a DataContext, so the button carries its message in Tag.
        if ((sender as FrameworkElement)?.Tag is not ShowMessage m) return;
        if (m.IsShowing)
        {
            Live.HideMessage();
            // HideMessage does nothing when the layer is already off; the flag must still follow the screen.
            if (m.IsShowing && !Live.L("msg").IsOn) m.IsShowing = false;
        }
        else
        {
            _pending.Remove(m);
            Live.ShowMessage(m);
        }
        // A locked layer can stop the change; the button then goes back to what the screen shows.
        if (sender is ToggleButton b) b.IsChecked = m.IsShowing;
    }

    // ---- New, edit, delete ----
    ShowMessage? _editing;
    static readonly double[] HideChoices = [0, 10, 20, 30, 60];

    void OnNew(object sender, RoutedEventArgs e) => OpenEditor(null, NewMessageButton);

    void OnEdit(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ShowMessage m) return;
        // The menu item is in a popup; anchor the editor to the card it came from.
        var card = Cards().FirstOrDefault(c => c.Tag == m);
        OpenEditor(m, (FrameworkElement?)card ?? NewMessageButton);
    }

    IEnumerable<FrameworkElement> Cards()
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (d is Border { Tag: ShowMessage } b) yield return b;
            for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(d); i++) stack.Push(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(d, i));
        }
    }

    void OpenEditor(ShowMessage? m, FrameworkElement anchor)
    {
        _editing = m;
        EditName.Text = m?.Name ?? "";
        EditText.Text = m?.Template ?? "";
        EditHide.SelectedIndex = Math.Max(0, Array.IndexOf(HideChoices, m?.AutoHide ?? 0));
        EditSave.Content = m is null ? "Add" : "Save";
        Editor.ShowAt(anchor);
    }

    /// <summary>Lists the tokens: a new text field, and each timer, which stays live while the message shows.</summary>
    void OnInsertOpening(object? sender, object e)
    {
        InsertMenu.Items.Clear();
        var field = new MenuFlyoutItem { Text = "Text field", Icon = new FontIcon { Glyph = "\uE8D2" } };
        field.Click += (_, _) => Insert("{" + NextFieldName() + "}");
        InsertMenu.Items.Add(field);
        if (Live.Timers.Count > 0) InsertMenu.Items.Add(new MenuFlyoutSeparator());
        foreach (var t in Live.Timers)
        {
            var item = new MenuFlyoutItem { Text = t.Name, Icon = new FontIcon { Glyph = "\uE916" } };
            item.Click += (_, _) => Insert("{timer:" + t.Name + "}");
            InsertMenu.Items.Add(item);
        }
    }

    string NextFieldName()
    {
        var used = ShowMessage.FieldNames(EditText.Text).ToHashSet();
        int n = 1;
        while (used.Contains($"Field {n}")) n++;
        return $"Field {n}";
    }

    void Insert(string token)
    {
        int at = EditText.SelectionStart;
        EditText.Text = EditText.Text.Insert(at, token);
        EditText.SelectionStart = at + token.Length;
        EditText.Focus(FocusState.Programmatic);
    }

    void OnSave(object sender, RoutedEventArgs e)
    {
        var text = EditText.Text.Trim();
        if (text.Length == 0) { EditText.Focus(FocusState.Programmatic); return; }
        var m = _editing ?? new ShowMessage();
        m.Name = UniqueName(EditName.Text.Trim(), m);
        m.AutoHide = HideChoices[Math.Max(0, EditHide.SelectedIndex)];
        m.SetTemplate(text);
        m.Render(Live.TimerText);
        if (_editing is null) Live.Messages.Add(m);
        else
        {
            // Fields may have changed: watch the new ones, and update the screen if this message is up.
            Unwatch(); Watch();
            if (m.IsShowing) Live.RefreshMessage(m);
        }
        Editor.Hide();
    }

    void OnCancel(object sender, RoutedEventArgs e) => Editor.Hide();

    void OnDelete(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ShowMessage m) Delete(m);
    }

    void Delete(ShowMessage m) => Ask.Delete(Ask.CardOf(MessageList, m), m, () => Remove(m));

    /// <summary>
    /// Takes the message down if it is up, then deletes it. Ctrl+Z or the menu puts it back in its place, off screen:
    /// a restore never shows a message by itself.
    /// </summary>
    void Remove(ShowMessage m)
    {
        if (m.IsShowing) Live.HideMessage();
        _sel.Select(null);
        int at = Live.Messages.IndexOf(m);
        if (at < 0) return;
        Live.Messages.RemoveAt(at);
        Trash.Push(Scope, m.Name, () =>
        {
            if (Live.Messages.Contains(m)) return;
            m.IsShowing = false;
            m.Name = UniqueName(m.Name, m);
            Live.Messages.Insert(Trash.At(at, Live.Messages.Count), m);
        }, m.Id);
    }

    void OnCardMenuOpening(object? sender, object e) { if (sender is MenuFlyout menu) UndoMenu.Fill(menu, Scope); }

    /// <summary>Macros find messages by name, so a name in use gets a number.</summary>
    string UniqueName(string name, ShowMessage self)
    {
        if (name.Length == 0) name = "Message";
        bool Taken(string n) => Live.Messages.Any(x => x != self && x.Name == n);
        if (!Taken(name)) return name;
        int i = 2;
        while (Taken($"{name} {i}")) i++;
        return $"{name} {i}";
    }
}
