using System.ComponentModel;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// The player of the Show page. Media that an operator follows has controls: one video or song with its slider, or two in a line each,
/// which stand side by side with their sliders in a wide column. Of a
/// background that plays again and again it shows only the name, because nobody touches it during a song; its pause is in the menu of the
/// Media button. <see cref="LiveState.Players"/> says which is which. Ensures: the height is the same in every state.
/// </summary>
public sealed partial class TransportBar : UserControl
{
    readonly LiveState _live = LiveState.Current;
    readonly List<TransportSource> _watched = [];
    bool _wide;

    public TransportBar()
    {
        InitializeComponent();
        Ui.WhenWide(this, 536, wide => { _wide = wide; Update(); });
        Loaded += (_, _) => { _live.OutputChanged += Update; _live.PropertyChanged += OnLiveProperty; Update(); };
        Unloaded += (_, _) => { _live.OutputChanged -= Update; _live.PropertyChanged -= OnLiveProperty; Watch([]); };
    }

    void OnLiveProperty(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(LiveState.Continuous)) Update(); }

    /// <summary>A loop that an agent or a macro ends, or pauses, changes its place here with no other change of the output.</summary>
    void Watch(IReadOnlyList<TransportSource> now)
    {
        foreach (var t in _watched) t.PropertyChanged -= OnSourceProperty;
        _watched.Clear();
        _watched.AddRange(now);
        foreach (var t in _watched) t.PropertyChanged += OnSourceProperty;
    }

    void OnSourceProperty(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TransportSource.IsLooping) or nameof(TransportSource.IsPlaying) or nameof(TransportSource.Title) or nameof(TransportSource.Duration)) DispatcherQueue.Post(Update);
    }

    void Update()
    {
        if (!IsLoaded) return;
        var (players, loops) = (_live.Players(), _live.Backgrounds());
        bool beside = _wide && players.Count > 1;
        Beside.Width = new(beside ? 1 : 0, GridUnitType.Star);
        Grid.SetRow(Second, beside ? 0 : 1);
        Grid.SetColumn(Second, beside ? 1 : 0);
        First.Show(players.ElementAtOrDefault(0), players.Count > 1 && !beside);
        Second.Show(players.ElementAtOrDefault(1), small: !beside);
        bool background = players.Count == 0 && loops.Count > 0;
        Loops.Visibility = Ui.Vis(background);
        if (background)
        {
            bool paused = loops.All(t => !t.IsPlaying);
            LoopsIcon.Glyph = paused ? "\uE769" : "\uE8EE";
            LoopsText.Text = string.Join(", ", loops.Select(t => t.Title)) + (paused ? " (paused)" : "");
            ToolTipService.SetToolTip(Loops, $"{LoopsText.Text}\nPlays again and again. To pause it, hold {(loops.All(t => t.LayerKey == "audio") ? "Audio" : "Media")}.");
        }
        Nothing.Visibility = Ui.Vis(players.Count == 0 && loops.Count == 0);
        Watch(players.Concat(loops).ToList());
    }
}
