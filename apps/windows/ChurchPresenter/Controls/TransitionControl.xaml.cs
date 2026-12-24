using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>A layer's transition: 0 for a cut, 1 for a dissolve, 2 for the preset that Advanced names.</summary>
public sealed record TransitionSetting(int Kind, string Advanced, double Seconds);

/// <summary>The transition for one layer. Two controls with the same Layer share one setting, so moving the group between bars keeps it.</summary>
public sealed partial class TransitionControl : UserControl
{
    static readonly Dictionary<string, TransitionSetting> Shared = [];
    /// <summary>The transitions that were chosen, by layer.</summary>
    public static IReadOnlyDictionary<string, TransitionSetting> All => Shared;
    /// <summary>Ensures: the transitions are the saved ones, and a layer that is not in them has the default again.</summary>
    public static void Restore(IReadOnlyDictionary<string, TransitionSetting> saved)
    {
        var layers = Shared.Keys.Union(saved.Keys).ToList();
        Shared.Clear();
        foreach (var (layer, s) in saved) Shared[layer] = s;
        foreach (var layer in layers) SharedChanged?.Invoke(layer);
    }
    static event Action<string>? SharedChanged;

    string _layer = "Slides";
    // True until the first Apply: the slider takes its value from the XAML first, and that must not go over the saved one.
    bool _syncing = true;

    public TransitionControl()
    {
        InitializeComponent();
        // Right-click, Shift+F10 and the menu key open the presets too.
        AdvancedItem.ContextFlyout = AdvancedMenu;
        SharedChanged += layer => { if (layer == _layer) Apply(); };
        Loaded += (_, _) => Apply();
    }

    /// <summary>The layer this group sets, shown as its label: "Slides" or "Media".</summary>
    public string Layer
    {
        get => _layer;
        set
        {
            _layer = value;
            LabelText.Text = value;
            AutomationProperties.SetName(this, $"{value} transition");
            ToolTipService.SetToolTip(KindGroup, $"{value} transition");
            AutomationProperties.SetName(Duration, $"{value} transition duration");
            DurationHeader.Text = $"{value} transition duration";
            Apply();
        }
    }

    /// <summary>Hides the label, for a narrow bar. The tooltips still name the layer.</summary>
    public bool Compact
    {
        set => LabelText.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
    }

    TransitionSetting Current => Shared.TryGetValue(_layer, out var s) ? s : new TransitionSetting(1, "Push", 0.2);

    void Apply()
    {
        _syncing = true;
        var s = Current;
        KindGroup.SelectedIndex = s.Kind;
        Duration.Value = s.Seconds;
        DurationText.Text = $"{s.Seconds:0.0}s";
        // A cut has no duration.
        DurationButton.IsEnabled = s.Kind != 0;
        ToolTipService.SetToolTip(DurationButton, $"{_layer} transition: {s.Seconds:0.0} seconds");
        AutomationProperties.SetName(DurationButton, $"{_layer} transition duration, {s.Seconds:0.0} seconds");
        ToolTipService.SetToolTip(AdvancedItem, $"Advanced: {s.Advanced}");
        // As in ProPresenter, Advanced names its preset in the bar, so the operator sees what will run.
        AdvancedName.Text = s.Advanced;
        AdvancedName.Visibility = s.Kind == 2 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var i in AdvancedMenu.Items.OfType<RadioMenuFlyoutItem>()) i.IsChecked = i.Text == s.Advanced;
        _syncing = false;
    }

    void Set(TransitionSetting s)
    {
        Shared[_layer] = s;
        SharedChanged?.Invoke(_layer);
    }

    void OnKindChanged(object? sender, EventArgs e) => Set(Current with { Kind = KindGroup.SelectedIndex });

    /// <summary>Advanced opens its presets on every click, so a second pick does not need a second control. Enter and Space click too.</summary>
    void OnAdvancedClick(object sender, RoutedEventArgs e)
    {
        if (Current.Kind != 2) Set(Current with { Kind = 2 });
        FlyoutBase.ShowAttachedFlyout(AdvancedItem);
    }

    void OnAdvancedPick(object sender, RoutedEventArgs e) => Set(Current with { Kind = 2, Advanced = ((MenuFlyoutItem)sender).Text });

    void OnDurationChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncing) return;
        Set(Current with { Seconds = Math.Round(e.NewValue, 1) });
    }
}
