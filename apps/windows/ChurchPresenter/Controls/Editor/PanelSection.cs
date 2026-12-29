using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// One section of a property panel: a title, and fields under it. A section with a Thing, such as "fill", can be empty: then it is one
/// line with "+". The style is in Styles/Editor.xaml.
/// </summary>
public sealed partial class PanelSection : ContentControl
{
    TextBlock? _title;
    FrameworkElement? _head, _body;
    Button? _button, _mark, _look;
    TextBlock? _lookText;
    FontIcon? _icon;

    /// <summary>Empty for a section whose content has a title of its own.</summary>
    public string Title { get; set { field = value; Show(); } } = "";
    /// <summary>What "+" adds. Empty for a section that is always there.</summary>
    public string Thing { get; set { field = value; Show(); } } = "";
    /// <summary>The section can have several of the Thing, and each one has its own way to go away. So its button always adds.</summary>
    public bool IsList { get; set { field = value; Show(); } }
    public bool IsEmpty { get; set { if (field == value) return; field = value; Show(); } }

    /// <summary>The values here that are not as on all screens, with what each click takes back. The title has a mark while there are some.</summary>
    internal IReadOnlyList<(string Label, Action Reset)> Own { get; set { field = value; Show(); } } = [];

    /// <summary>The saved style of the values here: its name, or none, a word on it, and what opens the menu of the styles. Null hides the button.</summary>
    internal (string Name, string Tip, Action<Button> Open)? Look { get; set { field = value; Show(); } }

    public event Action? Added;
    public event Action? Removed;

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _title = GetTemplateChild("TitleText") as TextBlock;
        _head = GetTemplateChild("Head") as FrameworkElement;
        _body = GetTemplateChild("Body") as FrameworkElement;
        _button = GetTemplateChild("Switch") as Button;
        _icon = GetTemplateChild("SwitchIcon") as FontIcon;
        _mark = GetTemplateChild("Mark") as Button;
        _look = GetTemplateChild("Look") as Button;
        _lookText = GetTemplateChild("LookText") as TextBlock;
        if (_look is not null) _look.Click += (_, _) => Look?.Open(_look);
        if (_mark is not null) _mark.Click += (_, _) => OpenOwn(_mark);
        if (_button is not null) _button.Click += (_, _) => { if (IsEmpty || IsList) Added?.Invoke(); else Removed?.Invoke(); };
        Show();
    }

    void Show()
    {
        if (_title is null || _head is null || _body is null || _button is null || _icon is null) return;
        _title.Text = Title;
        _head.Visibility = Ui.Has(Title);
        _body.Visibility = Ui.Hide(Thing.Length > 0 && IsEmpty);
        _button.Visibility = Ui.Has(Thing);
        _icon.Glyph = IsEmpty || IsList ? "\uE710" : "\uE738";
        if (_mark is not null)
        {
            _mark.Visibility = Ui.Vis(Own.Count > 0);
            var what = $"Not as on all screens: {string.Join(", ", Own.Select(o => o.Label))}";
            AutomationProperties.SetName(_mark, what);
            AutomationProperties.SetAutomationId(_mark, $"Own{Title}");
            ToolTipService.SetToolTip(_mark, what);
        }
        if (_look is not null && _lookText is not null)
        {
            _look.Visibility = Ui.Vis(Look is not null);
            _lookText.Text = Look?.Name ?? "";
            _lookText.Visibility = Ui.Has(_lookText.Text);
            var tip = Look?.Tip ?? "";
            AutomationProperties.SetName(_look, tip);
            AutomationProperties.SetAutomationId(_look, $"Style{Title}");
            ToolTipService.SetToolTip(_look, tip);
        }
        string does = IsEmpty || IsList ? $"Add {Thing}" : $"Remove {Thing}";
        AutomationProperties.SetName(_button, does);
        AutomationProperties.SetAutomationId(_button, $"{AutomationProperties.GetAutomationId(this)}Switch");
        ToolTipService.SetToolTip(_button, does);
    }

    void OpenOwn(Button at)
    {
        var menu = new MenuFlyout();
        foreach (var (label, reset) in Own)
        {
            var item = new MenuFlyoutItem { Text = $"{label}: same as all screens", Icon = new FontIcon { Glyph = "\uE7A7" } };
            item.Click += (_, _) => reset();
            menu.Items.Add(item);
        }
        menu.ShowAt(at);
    }
}
