using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// A settings card that opens a page. The toolkit's clickable card has no UI Automation invoke pattern, so a screen
/// reader can focus it but not open it. This card adds the pattern, and raises <see cref="Opened"/> for a click, Enter,
/// Space or an automation invoke alike.
/// </summary>
public partial class NavCard : SettingsCard
{
    public NavCard()
    {
        IsClickEnabled = true;
        Click += (_, e) => Opened?.Invoke(this, e);
    }

    public event RoutedEventHandler? Opened;

    TextBlock? _state;
    InfoBadge? _badge;

    /// <summary>Shows at the right what the page is set to now, and a caution badge when something on it needs attention.</summary>
    public void ShowState(string state, bool needsAttention = false)
    {
        if (_state is null)
        {
            var styles = Application.Current.Resources;
            _state = new() { Style = (Style)styles["SecondaryBodyTextStyle"], VerticalAlignment = VerticalAlignment.Center, MaxWidth = 320, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
            _badge = new() { Style = (Style)styles["CautionIconInfoBadgeStyle"], VerticalAlignment = VerticalAlignment.Center };
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _badge, _state } };
        }
        _state.Text = state;
        _badge!.Visibility = Ui.Vis(needsAttention);
        // The text and the badge are no part of the card's name, so a screen reader says them as its state.
        AutomationProperties.SetItemStatus(this, needsAttention ? $"{state}. Needs attention".TrimStart('.', ' ') : state);
    }

    internal void Open() { if (IsEnabled) Opened?.Invoke(this, new RoutedEventArgs()); }

    protected override AutomationPeer OnCreateAutomationPeer() => new NavCardPeer(this);

    /// <summary>Windows can keep a peer after its page is gone. A field with the card would then keep the card and the page in memory, so the peer asks for its Owner.</summary>
    sealed partial class NavCardPeer(NavCard card) : SettingsCardAutomationPeer(card), IInvokeProvider
    {
        protected override object? GetPatternCore(PatternInterface p) => p == PatternInterface.Invoke ? this : base.GetPatternCore(p);
        public void Invoke() => (Owner as NavCard)?.Open();
    }
}
