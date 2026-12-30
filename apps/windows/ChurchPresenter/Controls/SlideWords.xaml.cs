using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace ChurchPresenter.Controls;

/// <summary>
/// The words of one slide in a flyout beside its card. Save, Ctrl+Enter and a click outside keep the words, as on the canvas of the
/// editor; Cancel and Escape do not.
/// </summary>
public sealed partial class SlideWords : UserControl
{
    SlideWords(SlideItem card)
    {
        InitializeComponent();
        var slide = card.Slide;
        var live = LiveState.Current;
        Dot.Fill = new SolidColorBrush(card.CardColor);
        TitleText.Text = $"Slide {card.Number} · {slide.Group}";
        LiveMark.Visibility = Ui.Vis(live.IsOnAir(slide));
        int plays = live.Slides.Count(s => s == slide);
        Note.Text = string.Join(" ", new[]
        {
            live.IsOnAir(slide) ? "The screens change when you save." : "",
            plays > 1 ? $"The arrangement plays this slide {plays} times, and each one changes." : "",
        }.Where(t => t.Length > 0));
        Note.Visibility = Ui.Has(Note.Text);
        Box.Text = slide.Text;
    }

    /// <summary>Opens the flyout.</summary>
    /// <param name="through">A click here also does what it does without the flyout, so the operator can take the next slide at once.</param>
    public static void Open(FrameworkElement at, SlideItem card, DependencyObject through, Action openInEditor)
    {
        var view = new SlideWords(card);
        bool keep = true;
        string was = view.Box.Text;
        var flyout = new Flyout { Content = view, Placement = FlyoutPlacementMode.RightEdgeAlignedTop, OverlayInputPassThroughElement = through };
        view.Save.Click += (_, _) => flyout.Hide();
        view.Cancel.Click += (_, _) => { keep = false; flyout.Hide(); };
        view.Editor.Click += (_, _) => { flyout.Hide(); openInEditor(); };
        view.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape) keep = false;
            else if (e.Key != VirtualKey.Enter || !Ui.KeyHeld(VirtualKey.Control)) return;
            e.Handled = true;
            flyout.Hide();
        };
        flyout.Opened += (_, _) => { view.Box.Focus(FocusState.Programmatic); view.Box.SelectionStart = view.Box.Text.Length; };
        // Closing comes before the click that closed the flyout takes another slide. The box has its own line ends, so it compares with itself.
        flyout.Closing += (_, _) => { if (keep && view.Box.Text != was) SlideEdits.SetWords(card.Slide, view.Box.Text); keep = false; };
        // A menu item asks: the menu closes first, or it would take this flyout down with it.
        at.DispatcherQueue.TryEnqueue(() => { if (at.XamlRoot is not null) flyout.ShowAt(at); });
    }
}
