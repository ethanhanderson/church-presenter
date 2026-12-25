using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>The transition for one layer. Two controls with the same Layer share one setting, so moving the group between bars keeps it.</summary>
public sealed partial class TransitionControl : UserControl
{
    string _layer = "Slides";
    // True until the first Apply: the slider takes its value from the XAML first, and that must not go over the saved one.
    bool _syncing = true;

    public TransitionControl()
    {
        InitializeComponent();
        Loaded += (_, _) => { TransitionSettings.Changed -= OnSetting; TransitionSettings.Changed += OnSetting; Apply(); };
        Unloaded += (_, _) => TransitionSettings.Changed -= OnSetting;
    }

    void OnSetting(string layer) { if (layer == _layer) Apply(); }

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

    /// <summary>Hides the name of the advanced transition too. The tooltip of its button still has it.</summary>
    public bool HidesName { get; set { if (field == value) return; field = value; Apply(); } }

    TransitionSetting Current => TransitionSettings.Of(_layer);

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
        AdvancedName.Visibility = s.Kind == 2 && !HidesName ? Visibility.Visible : Visibility.Collapsed;
        _syncing = false;
    }

    void Set(TransitionSetting s) => TransitionSettings.Set(_layer, s);

    void OnKindChanged(object? sender, EventArgs e) => Set(Current with { Kind = KindGroup.SelectedIndex });

    /// <summary>Advanced opens the gallery on every click, so a second pick does not need a second control. Enter and Space click too.</summary>
    void OnAdvancedClick(object sender, RoutedEventArgs e)
    {
        if (Current.Kind != 2) Set(Current with { Kind = 2 });
        TransitionPicker.Open(AdvancedItem, TransitionPlace.All(_layer), side: FlyoutPlacementMode.Top);
    }

    void OnDurationChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncing) return;
        Set(Current with { Seconds = Math.Round(e.NewValue, 1) });
    }
}
