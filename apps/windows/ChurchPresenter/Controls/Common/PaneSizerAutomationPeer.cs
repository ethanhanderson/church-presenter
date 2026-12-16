using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace ChurchPresenter.Controls;

/// <summary>
/// UI Automation peer for <see cref="PaneSizer"/>. It reads as a Thumb with the RangeValue pattern,
/// so assistive tools and <c>winapp ui set-value</c> can read and set the pane length.
/// </summary>
public sealed partial class PaneSizerAutomationPeer : FrameworkElementAutomationPeer, IRangeValueProvider
{
    private readonly PaneSizer _owner;

    /// <summary>Creates the peer for <paramref name="owner"/>.</summary>
    /// <remarks>Requires: <paramref name="owner"/> is not null.</remarks>
    public PaneSizerAutomationPeer(PaneSizer owner)
        : base(owner)
    {
        _owner = owner;
    }

    /// <summary>Gets false: the length can always be changed.</summary>
    public bool IsReadOnly => false;

    /// <summary>Gets four arrow key steps.</summary>
    public double LargeChange => _owner.StepSize * 4;

    /// <summary>Gets the largest length.</summary>
    public double Maximum => _owner.EffectiveMaximum;

    /// <summary>Gets the smallest length.</summary>
    public double Minimum => _owner.EffectiveMinimum;

    /// <summary>Gets one arrow key step.</summary>
    public double SmallChange => _owner.StepSize;

    /// <summary>Gets the current length.</summary>
    public double Value => _owner.CurrentLength;

    /// <summary>Sets the length as a user change.</summary>
    /// <remarks>Ensures: the length is clamped to <see cref="Minimum"/>..<see cref="Maximum"/>.</remarks>
    public void SetValue(double value) => _owner.ApplyLength(value);

    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Thumb;

    /// <inheritdoc />
    protected override string GetClassNameCore() => nameof(PaneSizer);

    /// <inheritdoc />
    protected override object? GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.RangeValue ? this : base.GetPatternCore(patternInterface);
}
