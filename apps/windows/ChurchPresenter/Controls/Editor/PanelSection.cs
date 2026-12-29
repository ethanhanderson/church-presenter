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
    Button? _button;
    FontIcon? _icon;

    /// <summary>Empty for a section whose content has a title of its own.</summary>
    public string Title { get; set { field = value; Show(); } } = "";
    /// <summary>What "+" adds. Empty for a section that is always there.</summary>
    public string Thing { get; set { field = value; Show(); } } = "";
    public bool IsEmpty { get; set { if (field == value) return; field = value; Show(); } }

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
        if (_button is not null) _button.Click += (_, _) => { if (IsEmpty) Added?.Invoke(); else Removed?.Invoke(); };
        Show();
    }

    void Show()
    {
        if (_title is null || _head is null || _body is null || _button is null || _icon is null) return;
        _title.Text = Title;
        _head.Visibility = Ui.Has(Title);
        _body.Visibility = Ui.Hide(Thing.Length > 0 && IsEmpty);
        _button.Visibility = Ui.Has(Thing);
        _icon.Glyph = IsEmpty ? "\uE710" : "\uE738";
        string does = IsEmpty ? $"Add {Thing}" : $"Remove {Thing}";
        AutomationProperties.SetName(_button, does);
        AutomationProperties.SetAutomationId(_button, $"{AutomationProperties.GetAutomationId(this)}Switch");
        ToolTipService.SetToolTip(_button, does);
    }
}
