using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;


using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.System;

namespace ChurchPresenter.Features.Show.Deck;

public sealed partial class ShowDeckView
{
    // ── Deck toolbar handlers ─────────────────────────────────────────────────

    private void ThumbnailViewToggle_Click(object sender, RoutedEventArgs e)
    {
        Vm.DeckViewMode = "thumbnail";
    }

    private void TextViewToggle_Click(object sender, RoutedEventArgs e)
    {
        Vm.DeckViewMode = "text";
    }

    private void ListViewToggle_Click(object sender, RoutedEventArgs e)
    {
        Vm.DeckViewMode = "list";
    }

    private void GlobalSlideCut_Click(object sender, RoutedEventArgs e) =>
        Vm.GlobalSlideTransitionModeIndex = 0;

    private void GlobalSlideDissolve_Click(object sender, RoutedEventArgs e) =>
        Vm.GlobalSlideTransitionModeIndex = 1;

    private void GlobalMediaCut_Click(object sender, RoutedEventArgs e) =>
        Vm.GlobalMediaTransitionModeIndex = 0;

    private void GlobalMediaDissolve_Click(object sender, RoutedEventArgs e) =>
        Vm.GlobalMediaTransitionModeIndex = 1;

    // GlobalSlideCustom_Click lives in ShowDeckView.Flyouts.partial.cs

    private void DeckScaleSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        Vm.DeckScaleStep = (int)Math.Round(e.NewValue);
    }

    private bool _colorPickerInitializing;

    private void SlideBackgroundSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch ts)
            Vm.TransparentThumbnailBackgroundEnabled = ts.IsOn;
    }

    private void ThumbnailBgColorFlyout_Opening(object? sender, object e)
    {
        _colorPickerInitializing = true;
        ThumbnailBgColorPicker.Color = Vm.TransparentThumbnailColorWinUI;
        DeckOpacitySlider.Value = Vm.TransparentThumbnailOpacity;
        _colorPickerInitializing = false;
    }

    private void ThumbnailBgColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (_colorPickerInitializing)
            return;

        var c = args.NewColor;
        Vm.TransparentThumbnailColor = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    private void DeckOpacitySlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_colorPickerInitializing)
            return;

        Vm.TransparentThumbnailOpacity = (int)Math.Round(e.NewValue);
    }
}
