using System.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;

namespace ChurchPresenter.Controls;

/// <summary>
/// The status icon of one place on screen (I175): hidden while its <see cref="Slot"/> is empty, a red warning glyph for a
/// failure, a caution info glyph when the operator must act. Hover or keyboard focus shows the message in a tooltip; a
/// click opens a flyout with the full text and a Dismiss button.
/// Requires: the host puts it beside stretch space or at the inner end of a right-aligned group, or overlays it as a
/// badge (<see cref="IsBadge"/>), so showing or hiding it moves no other control.
/// Ensures: it shows only what its slot holds and never opens on its own; dismissing it clears the slot.
/// </summary>
public sealed partial class OperatorAlertIndicator : Button
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    public static readonly DependencyProperty SlotProperty = DependencyProperty.Register(
        nameof(Slot),
        typeof(OperatorAlertSlot),
        typeof(OperatorAlertIndicator),
        new PropertyMetadata(null, OnSlotChanged));

    public static readonly DependencyProperty IsBadgeProperty = DependencyProperty.Register(
        nameof(IsBadge),
        typeof(bool),
        typeof(OperatorAlertIndicator),
        new PropertyMetadata(false, (d, _) => ((OperatorAlertIndicator)d).ApplySize()));

    // Theme resources are set in markup so the icon and the badge plate follow light, dark, and high-contrast changes.
    private readonly Border _badgePlate = (Border)XamlReader.Load(
        $"<Border xmlns=\"{XamlNamespace}\" CornerRadius=\"8\" Background=\"{{ThemeResource SolidBackgroundFillColorBaseBrush}}\" />");
    private readonly Grid _plate = new();
    private readonly FontIcon _failureIcon = Icon("&#xE7BA;", "SystemFillColorCriticalBrush");
    private readonly FontIcon _actionNeededIcon = Icon("&#xE946;", "SystemFillColorCautionBrush");
    private readonly TextBlock _flyoutTitle = new();
    private readonly TextBlock _flyoutMessage = new();
    private readonly Flyout _flyout = new();
    private OperatorAlertSlot? _subscribed;

    public OperatorAlertIndicator()
    {
        Padding = new Thickness(0);
        MinWidth = 0;
        MinHeight = 0;
        VerticalAlignment = VerticalAlignment.Center;
        Visibility = Visibility.Collapsed;
        if (Application.Current.Resources.TryGetValue("SubtleButtonStyle", out object style) && style is Style subtle)
            Style = subtle;

        _plate.Children.Add(_badgePlate);
        _plate.Children.Add(_failureIcon);
        _plate.Children.Add(_actionNeededIcon);
        Content = _plate;
        Flyout = BuildFlyout();
        ApplySize();
        Loaded += (_, _) => Subscribe(Slot);
        Unloaded += (_, _) => Subscribe(null);
    }

    /// <summary>The slot this icon shows. Null hides the icon.</summary>
    public OperatorAlertSlot? Slot
    {
        get => (OperatorAlertSlot?)GetValue(SlotProperty);
        set => SetValue(SlotProperty, value);
    }

    /// <summary>True draws a small badge (16 DIP) on a solid plate, to overlay on the corner of the control the action came from.</summary>
    public bool IsBadge
    {
        get => (bool)GetValue(IsBadgeProperty);
        set => SetValue(IsBadgeProperty, value);
    }

    private static FontIcon Icon(string glyph, string brushKey) => (FontIcon)XamlReader.Load(
        $"<FontIcon xmlns=\"{XamlNamespace}\" FontFamily=\"{{ThemeResource SymbolThemeFontFamily}}\" Glyph=\"{glyph}\" " +
        $"Foreground=\"{{ThemeResource {brushKey}}}\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\" />");

    private static void OnSlotChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var indicator = (OperatorAlertIndicator)d;
        if (indicator.IsLoaded)
            indicator.Subscribe(e.NewValue as OperatorAlertSlot);
        else
            indicator.Apply((e.NewValue as OperatorAlertSlot)?.Current);
    }

    private Flyout BuildFlyout()
    {
        if (Application.Current.Resources.TryGetValue("BodyStrongTextBlockStyle", out object strong) && strong is Style strongStyle)
            _flyoutTitle.Style = strongStyle;

        _flyoutMessage.TextWrapping = TextWrapping.Wrap;
        _flyoutMessage.IsTextSelectionEnabled = true;
        var dismiss = new Button { Content = "Dismiss", HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetAutomationId(dismiss, "OperatorAlertDismissButton");
        dismiss.Click += (_, _) =>
        {
            _flyout.Hide();
            Slot?.Clear();
        };

        var panel = new StackPanel { Width = 320, Spacing = 8 };
        panel.Children.Add(_flyoutTitle);
        panel.Children.Add(_flyoutMessage);
        panel.Children.Add(dismiss);
        _flyout.Content = panel;
        _flyout.Placement = FlyoutPlacementMode.Bottom;
        return _flyout;
    }

    private void ApplySize()
    {
        double size = IsBadge ? 16 : 28;
        Width = size;
        Height = size;
        CornerRadius = new CornerRadius(IsBadge ? 8 : 4);
        _failureIcon.FontSize = IsBadge ? 10 : 14;
        _actionNeededIcon.FontSize = _failureIcon.FontSize;
        _plate.Width = size;
        _plate.Height = size;
        _badgePlate.Visibility = IsBadge ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Subscribe(OperatorAlertSlot? slot)
    {
        if (_subscribed is not null)
            _subscribed.PropertyChanged -= Slot_PropertyChanged;

        _subscribed = slot;
        if (slot is not null)
            slot.PropertyChanged += Slot_PropertyChanged;

        Apply(slot?.Current);
    }

    private void Slot_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperatorAlertSlot.Current))
            DispatcherQueue.TryEnqueue(() => Apply(_subscribed?.Current));
    }

    private void Apply(OperatorAlert? alert)
    {
        if (alert is null)
        {
            _flyout.Hide();
            Visibility = Visibility.Collapsed;
            ToolTipService.SetToolTip(this, null);
            AutomationProperties.SetName(this, string.Empty);
            return;
        }

        bool failure = alert.Kind == OperatorAlertKind.Failure;
        string title = failure ? "Action failed" : "Action needed";
        _failureIcon.Visibility = failure ? Visibility.Visible : Visibility.Collapsed;
        _actionNeededIcon.Visibility = failure ? Visibility.Collapsed : Visibility.Visible;
        _flyoutTitle.Text = title;
        _flyoutMessage.Text = alert.Message;
        ToolTipService.SetToolTip(this, alert.Message);
        AutomationProperties.SetName(this, $"{title}: {alert.Message}");
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Visibility = Visibility.Visible;
        FrameworkElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
