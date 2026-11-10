using ChurchPresenter.Services.Editor;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Dialogs;

public sealed partial class MediaCueInspectorDialogContent : UserControl
{
    private readonly IMediaCueInspectorService _inspector = new MediaCueInspectorService();
    private PresentationSlide? _slide;
    private SlideMediaCue? _selectedCue;

    public MediaCueInspectorDialogContent()
    {
        InitializeComponent();
    }

    public void Initialize(PresentationSlide slide)
    {
        _slide = slide ?? throw new ArgumentNullException(nameof(slide));
        CuePicker.ItemsSource = slide.MediaCues;
        CuePicker.SelectedIndex = slide.MediaCues.Count > 0 ? 0 : -1;
    }

    public void ApplyChanges()
    {
        if (_slide == null || _selectedCue == null)
            return;

        _selectedCue.MediaId = MediaIdBox.Text?.Trim() ?? string.Empty;
        _selectedCue.DisplayName = string.IsNullOrWhiteSpace(DisplayNameBox.Text) ? null : DisplayNameBox.Text.Trim();
        _selectedCue.Target = (TargetBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "mediaUnderlay";
        _selectedCue.Loop = LoopSwitch.IsOn;
        _selectedCue.Muted = MutedSwitch.IsOn;
        _inspector.UpdateCue(_slide, _selectedCue);
    }

    private void CuePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CuePicker.SelectedItem is not SlideMediaCue cue)
        {
            _selectedCue = null;
            return;
        }

        _selectedCue = cue;
        MediaIdBox.Text = cue.MediaId;
        DisplayNameBox.Text = cue.DisplayName ?? string.Empty;
        LoopSwitch.IsOn = cue.Loop == true;
        MutedSwitch.IsOn = cue.Muted == true;

        for (int i = 0; i < TargetBox.Items.Count; i++)
        {
            if (TargetBox.Items[i] is ComboBoxItem item
                && string.Equals(item.Content?.ToString(), cue.Target, StringComparison.OrdinalIgnoreCase))
            {
                TargetBox.SelectedIndex = i;
                break;
            }
        }
    }
}
