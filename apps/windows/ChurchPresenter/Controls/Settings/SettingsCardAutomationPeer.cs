using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace ChurchPresenter.Controls;

/// <summary>
/// UI Automation peer for <see cref="SettingsCard"/>. A clickable card reads as a Button with the Invoke pattern;
/// any other card reads as a Group so screen readers and <c>winapp ui</c> reach its child controls.
/// </summary>
public sealed partial class SettingsCardAutomationPeer : FrameworkElementAutomationPeer, IInvokeProvider
{
    private readonly SettingsCard _owner;

    /// <summary>Creates the peer for <paramref name="owner"/>.</summary>
    /// <remarks>Requires: <paramref name="owner"/> is not null.</remarks>
    public SettingsCardAutomationPeer(SettingsCard owner)
        : base(owner)
    {
        _owner = owner;
    }

    /// <summary>Raises the card's Click event.</summary>
    /// <remarks>Requires: the card is clickable and enabled; otherwise nothing happens.</remarks>
    public void Invoke() => _owner.PerformClick();

    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore() =>
        _owner.IsClickEnabled ? AutomationControlType.Button : AutomationControlType.Group;

    /// <inheritdoc />
    protected override string GetClassNameCore() => nameof(SettingsCard);

    /// <inheritdoc />
    protected override string GetNameCore()
    {
        string name = base.GetNameCore();
        if (!string.IsNullOrEmpty(name))
            return name;

        return _owner.Header as string ?? string.Empty;
    }

    /// <inheritdoc />
    protected override object? GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.Invoke && _owner.IsClickEnabled ? this : base.GetPatternCore(patternInterface);
}
