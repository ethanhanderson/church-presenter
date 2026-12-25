using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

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

    internal void Open() { if (IsEnabled) Opened?.Invoke(this, new RoutedEventArgs()); }

    protected override AutomationPeer OnCreateAutomationPeer() => new NavCardPeer(this);

    /// <summary>Windows can keep a peer after its page is gone. A field with the card would then keep the card and the page in memory, so the peer asks for its Owner.</summary>
    sealed partial class NavCardPeer(NavCard card) : SettingsCardAutomationPeer(card), IInvokeProvider
    {
        protected override object? GetPatternCore(PatternInterface p) => p == PatternInterface.Invoke ? this : base.GetPatternCore(p);
        public void Invoke() => (Owner as NavCard)?.Open();
    }
}
