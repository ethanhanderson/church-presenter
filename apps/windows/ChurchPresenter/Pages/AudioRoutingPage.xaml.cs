using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>
/// Settings › Audio › an output › Channel routing. A row per app channel, with mute, solo and test tone, and a column
/// per device channel, with mute and test tone: a check sends that app channel to that device channel. The parameter is the <see cref="AudioOutput"/>.
/// </summary>
public sealed partial class AudioRoutingPage : Page
{
    AudioOutput _o = null!;

    public AudioRoutingPage()
    {
        InitializeComponent();
        Unloaded += (_, _) => { if (_o is null) return; _o.RoutesChanged -= Build; _o.StopTones(); };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _o = e.Parameter as AudioOutput ?? AudioSetup.Current.Output("main");
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Audio, SettingsNav.Output(_o), new SettingsNav.Crumb("Channel routing", typeof(AudioRoutingPage), _o));
        _o.RoutesChanged += Build;
        if (_o.CanTurnOff) (Status.Title, Status.Message, Status.IsOpen) = ($"{_o.Title} plays no sound yet", "The app has no SDI or NDI output now. These routes are kept for when it has one.", true);
        if (_o.IsPreview) (Status.Title, Status.Message, Status.IsOpen) = ("Preview uses channels 1 and 2", "What you listen to always plays on these, also when it has other channels in the show.", true);
        Build();
    }

    void OnAuto(object sender, RoutedEventArgs e) => _o.EditRoutes("Usual routes", _o.AutoRoute);
    void OnClear(object sender, RoutedEventArgs e) => _o.EditRoutes("Clear the routes", _o.ClearRoutes);
    void OnUnmuteAll(object sender, RoutedEventArgs e) => _o.UnmuteAll();
    void OnClearSolo(object sender, RoutedEventArgs e) => _o.ClearSolo();

    bool _quiet;
    void Quiet(Action change) { _quiet = true; try { change(); } finally { _quiet = false; } }

    const int HeaderRows = 4, FirstCell = 4;

    /// <summary>Redraws the matrix from the output, so Auto, Clear and the per-channel toggles always show the stored state.</summary>
    void Build()
    {
        UnmuteButton.IsEnabled = _o.AnyMuted;
        UnsoloButton.IsEnabled = _o.AnySolo;
        // A click in the matrix already shows its own state: a rebuild would only move keyboard focus away.
        if (_quiet) return;
        Matrix.Children.Clear();
        Matrix.RowDefinitions.Clear();
        Matrix.ColumnDefinitions.Clear();
        var channels = AudioSetup.Current.Channels;
        int devices = _o.DeviceChannels;

        Matrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        for (int i = 0; i < 3; i++) Matrix.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (int i = 0; i < devices; i++) Matrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        for (int i = 0; i < HeaderRows + channels.Count; i++) Matrix.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Header: the device name over its channel numbers, and the app channel column.
        Put(new TextBlock { Text = _o.Device.Name, Style = Res<Style>("MatrixHeaderStyle"), HorizontalAlignment = HorizontalAlignment.Left }, 0, FirstCell, span: Math.Max(1, devices));
        Put(new TextBlock { Text = "Channel", Style = Res<Style>("MatrixHeaderStyle"), HorizontalAlignment = HorizontalAlignment.Left }, 1, 0);
        for (int d = 1; d <= devices; d++)
        {
            int dev = d;
            var name = $"{_o.Device.Name} channel {d}";
            Put(new TextBlock { Text = $"{d}", Style = Res<Style>("MatrixHeaderStyle") }, 1, FirstCell + d - 1);
            Put(Toggle("M", $"Mute {name}", _o.IsDeviceMuted(dev), on => _o.SetDeviceMuted(dev, on)), 2, FirstCell + d - 1);
            Put(Toggle("T", $"Test tone on {name}", _o.IsDeviceTone(dev), on => _o.SetDeviceTone(dev, on)), 3, FirstCell + d - 1);
        }

        for (int a = 1; a <= channels.Count; a++)
        {
            int row = HeaderRows + a - 1, ch = a;
            var name = channels[a - 1].Name;
            Put(new TextBlock { Text = name, Style = Res<Style>("MatrixNameStyle") }, row, 0);
            Put(Toggle("M", $"Mute {name}", _o.IsChannelMuted(ch), on => _o.SetChannelMuted(ch, on)), row, 1);
            Put(Toggle("S", $"Solo {name}", _o.IsChannelSolo(ch), on => _o.SetChannelSolo(ch, on)), row, 2);
            Put(Toggle("T", $"Test tone on {name}", _o.IsChannelTone(ch), on => _o.SetChannelTone(ch, on)), row, 3);
            for (int d = 1; d <= devices; d++)
            {
                int dev = d;
                var cell = new CheckBox { Style = Res<Style>("RouteCellStyle"), IsChecked = _o.IsRouted(ch, dev) };
                AutomationProperties.SetName(cell, $"{name} to {_o.Device.Name} channel {dev}");
                cell.Click += (_, _) => Quiet(() => _o.EditRoutes("Route", () => _o.SetRoute(ch, dev, cell.IsChecked == true)));
                Put(cell, row, FirstCell + d - 1);
            }
        }
    }

    ToggleButton Toggle(string letter, string name, bool on, Action<bool> set)
    {
        var t = new ToggleButton { Content = letter, Style = Res<Style>("ChannelToggleStyle"), IsChecked = on };
        ToolTipService.SetToolTip(t, name);
        AutomationProperties.SetName(t, name);
        t.Click += (_, _) => Quiet(() => set(t.IsChecked == true));
        return t;
    }

    void Put(FrameworkElement e, int row, int col, int span = 1)
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, col);
        if (span > 1) Grid.SetColumnSpan(e, span);
        Matrix.Children.Add(e);
    }

    T Res<T>(string key) => (T)Resources[key];
}
