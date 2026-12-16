using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.System;

namespace ChurchPresenter.Controls;

/// <summary>
/// One settings row in the Windows 11 settings pattern: icon, header, description, and a right-side control.
/// When <see cref="IsClickEnabled"/> is true, the card is a button: it shows a chevron, takes focus, and raises <see cref="Click"/>.
/// The template is the implicit style in <c>Controls/Settings/SettingsControls.xaml</c>.
/// </summary>
public sealed partial class SettingsCard : ContentControl
{
    /// <summary>Identifies the <see cref="Header"/> property.</summary>
    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(object), typeof(SettingsCard), new PropertyMetadata(null, OnPartsChanged));

    /// <summary>Identifies the <see cref="Description"/> property.</summary>
    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(object), typeof(SettingsCard), new PropertyMetadata(null, OnPartsChanged));

    /// <summary>Identifies the <see cref="HeaderIcon"/> property.</summary>
    public static readonly DependencyProperty HeaderIconProperty =
        DependencyProperty.Register(nameof(HeaderIcon), typeof(IconElement), typeof(SettingsCard), new PropertyMetadata(null, OnPartsChanged));

    /// <summary>Identifies the <see cref="IsClickEnabled"/> property.</summary>
    public static readonly DependencyProperty IsClickEnabledProperty =
        DependencyProperty.Register(nameof(IsClickEnabled), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false, OnIsClickEnabledChanged));

    /// <summary>Identifies the <see cref="ReservesActionIconSpace"/> property.</summary>
    public static readonly DependencyProperty ReservesActionIconSpaceProperty =
        DependencyProperty.Register(nameof(ReservesActionIconSpace), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false, OnPartsChanged));

    private FrameworkElement? _headerIconHost;
    private FrameworkElement? _descriptionHost;
    private FrameworkElement? _actionIconHost;
    private FrameworkElement? _actionIcon;
    private bool _isPointerOver;
    private bool _isPressed;

    /// <summary>Creates a card that is not clickable.</summary>
    /// <remarks>Ensures: the card is not a tab stop until <see cref="IsClickEnabled"/> is true.</remarks>
    public SettingsCard()
    {
        IsTabStop = false;
        IsEnabledChanged += (_, _) => UpdateCommonState();
    }

    /// <summary>Raised when a clickable card is activated by pointer, Enter, Space, or UI Automation Invoke.</summary>
    public event RoutedEventHandler? Click;

    /// <summary>Gets or sets the primary text (or element) of the card.</summary>
    public object? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary>Gets or sets the secondary text (or element) under the header. Null or an empty string hides the description line.</summary>
    public object? Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>Gets or sets the 20 px icon left of the header. Null removes the icon column.</summary>
    public IconElement? HeaderIcon
    {
        get => (IconElement?)GetValue(HeaderIconProperty);
        set => SetValue(HeaderIconProperty, value);
    }

    /// <summary>Gets or sets whether the card acts as a button.</summary>
    /// <remarks>Ensures: when true, the card is a tab stop, shows the chevron, and reads as a UIA Button with the Invoke pattern.</remarks>
    public bool IsClickEnabled
    {
        get => (bool)GetValue(IsClickEnabledProperty);
        set => SetValue(IsClickEnabledProperty, value);
    }

    /// <summary>
    /// Gets or sets whether the chevron column keeps its width when the card is not clickable.
    /// Rows inside <see cref="SettingsExpander"/> set it so that every right-side control lines up.
    /// </summary>
    public bool ReservesActionIconSpace
    {
        get => (bool)GetValue(ReservesActionIconSpaceProperty);
        set => SetValue(ReservesActionIconSpaceProperty, value);
    }

    /// <summary>Raises <see cref="Click"/> once.</summary>
    /// <remarks>
    /// Requires: <see cref="IsClickEnabled"/> and <see cref="Control.IsEnabled"/> are true; otherwise nothing happens.
    /// Ensures: <see cref="Click"/> handlers run with this card as the sender.
    /// </remarks>
    internal void PerformClick()
    {
        if (IsClickEnabled && IsEnabled)
            Click?.Invoke(this, new RoutedEventArgs());
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _headerIconHost = GetTemplateChild("HeaderIconPresenter") as FrameworkElement;
        _descriptionHost = GetTemplateChild("DescriptionPresenter") as FrameworkElement;
        _actionIconHost = GetTemplateChild("ActionIconHost") as FrameworkElement;
        _actionIcon = GetTemplateChild("ActionIcon") as FrameworkElement;
        UpdateParts();
        UpdateCommonState();
        ApplySettingsToggleStyle();
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new SettingsCardAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        ApplySettingsToggleStyle();
    }

    // The template's implicit ToggleSwitch style does not reach content that a page declares, because implicit styles
    // resolve through the logical parent (the page). Without this, a card's toggle shows "On" right of the switch while
    // an expander's shows it left, as Windows Settings does.
    private void ApplySettingsToggleStyle()
    {
        if (Content is ToggleSwitch { Style: null } toggle
            && Application.Current.Resources.TryGetValue("SettingsCardToggleSwitchStyle", out object style))
        {
            toggle.Style = (Style)style;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        _isPointerOver = true;
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        _isPointerOver = false;
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsClickEnabled || e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _isPressed = CapturePointer(e.Pointer);
        e.Handled = true;
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_isPressed)
            return;

        _isPressed = false;
        ReleasePointerCapture(e.Pointer);
        e.Handled = true;
        UpdateCommonState();
        if (IsInside(e.GetCurrentPoint(this).Position))
            PerformClick();
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _isPressed = false;
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);
        if (IsOwnKey(e) && e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            PerformClick();
        }
    }

    /// <inheritdoc />
    protected override void OnKeyUp(KeyRoutedEventArgs e)
    {
        base.OnKeyUp(e);
        if (IsOwnKey(e) && e.Key == VirtualKey.Space)
        {
            e.Handled = true;
            PerformClick();
        }
    }

    // A key typed into a child control (a ComboBox, a ToggleSwitch) must not activate the card.
    private bool IsOwnKey(KeyRoutedEventArgs e) => IsClickEnabled && !e.Handled && ReferenceEquals(e.OriginalSource, this);

    private bool IsInside(Windows.Foundation.Point point) =>
        point.X >= 0 && point.Y >= 0 && point.X <= ActualWidth && point.Y <= ActualHeight;

    /// <summary>Ensures: false for null and for an empty or white-space string, so the card shows no empty description line.</summary>
    internal static bool HasDescription(object? description) => description is not null && !(description is string text && string.IsNullOrWhiteSpace(text));

    private static void OnPartsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((SettingsCard)d).UpdateParts();

    private static void OnIsClickEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (SettingsCard)d;
        card.IsTabStop = card.IsClickEnabled;
        card.UpdateParts();
        card.UpdateCommonState();
    }

    private void UpdateParts()
    {
        SetVisible(_headerIconHost, HeaderIcon is not null);
        // An empty string hides the line too: a visible description presenter with empty text failed layout with
        // E_INVALIDARG (0x80070057) and fail-fast 0xC000027B on Settings › Control.
        SetVisible(_descriptionHost, HasDescription(Description));
        SetVisible(_actionIconHost, IsClickEnabled || ReservesActionIconSpace);
        if (_actionIcon is not null)
            _actionIcon.Opacity = IsClickEnabled ? 1 : 0;
    }

    private static void SetVisible(FrameworkElement? element, bool visible)
    {
        if (element is not null)
            element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateCommonState()
    {
        string state = !IsEnabled ? "Disabled"
            : _isPressed ? "Pressed"
            : _isPointerOver && IsClickEnabled ? "PointerOver"
            : "Normal";
        VisualStateManager.GoToState(this, state, true);
    }
}
