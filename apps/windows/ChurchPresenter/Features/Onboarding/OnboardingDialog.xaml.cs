using System.ComponentModel;
using System.Numerics;

using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Model;

using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media.Animation;

using Windows.UI.ViewManagement;

namespace ChurchPresenter.Features.Onboarding;

/// <summary>The setup dialog: one page per step, a step progress bar, and Back and Next buttons. It closes only when the view model asks.</summary>
/// <remarks>
/// Requires: constructed and shown on the UI thread with a loaded view model (<c>LoadAsync</c> done).
/// Ensures: Escape, light dismiss, and any other close the view model did not ask for are cancelled and reported with ReportCloseBlocked; <see cref="OnboardingViewModel.CloseRequested"/> closes it once, after a short success message;
/// the dialog sizes itself to the window and follows window size changes until it closes; identify labels hide on close;
/// the host stops previewing into this dialog when it closes.
/// </remarks>
internal sealed partial class OnboardingDialog : ContentDialog
{
    private static readonly TimeSpan SuccessHold = TimeSpan.FromMilliseconds(700);

    private readonly OnboardingHost _host;
    private bool _closeRequested;
    private XamlRoot? _root;
    private int _stepIndex;
    private Storyboard? _nextBoard;

    public OnboardingDialog(OnboardingViewModel viewModel, OnboardingHost host)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(host);
        ViewModel = viewModel;
        _host = host;
        InitializeComponent();

        AttachSteps();
        UpdateNext(animate: false);
        host.AttachDialog(this);
        viewModel.CloseRequested += OnCloseRequested;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closing += OnClosing;
        Closed += OnClosed;
        Shell.Loaded += OnShellLoaded;
        Opened += OnOpened;
    }

    public OnboardingViewModel ViewModel { get; }

    private static bool AnimationsOn => new UISettings().AnimationsEnabled;

    private void AttachSteps()
    {
        WelcomeStepView.ViewModel = ViewModel;
        WorkspaceStepView.ViewModel = ViewModel;
        CloudAccountStepView.ViewModel = ViewModel;
        DisplaysStepView.ViewModel = ViewModel;
        PreferencesStepView.ViewModel = ViewModel;
        SetListsStepView.ViewModel = ViewModel;
        ReviewStepView.ViewModel = ViewModel;
        Progress.ViewModel = ViewModel;
        _stepIndex = IndexOfCurrentStep();
    }

    private void OnShellLoaded(object sender, RoutedEventArgs e)
    {
        Shell.Loaded -= OnShellLoaded;
        _root = XamlRoot;
        if (_root is null)
            return;

        _root.Changed += OnRootChanged;
        ApplySize();
    }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args) =>
        NextButton.Focus(FocusState.Programmatic);

    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => ApplySize();

    /// <summary>Sizes the dialog to the window: width 520 to 1040 and height 480 to 560 (the tallest step fits; more height only adds empty space), 48 off each side. Padding shrinks on narrow dialogs.</summary>
    private void ApplySize()
    {
        if (_root is null)
            return;

        Shell.Width = Math.Clamp(_root.Size.Width - 96, 520, 1040);
        Shell.Height = Math.Clamp(_root.Size.Height - 96, 480, 560);
        double pad = Shell.Width < 640 ? 20 : 32;
        Body.Padding = new Thickness(pad, 24, pad, 0);
        Footer.Padding = new Thickness(pad - 8, 0, pad - 8, 0);
    }

    private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        if (_closeRequested)
            return;

        args.Cancel = true;
        ViewModel.ReportCloseBlocked();
    }

    private async void OnCloseRequested(object? sender, OnboardingOutcome outcome)
    {
        _closeRequested = true;
        try
        {
            if (outcome == OnboardingOutcome.Completed && AnimationsOn)
                await ShowSuccessAsync();
        }
        finally
        {
            Hide();
        }
    }

    private async Task ShowSuccessAsync()
    {
        SuccessOverlay.Visibility = Visibility.Visible;
        Visual overlay = ElementCompositionPreview.GetElementVisual(SuccessOverlay);
        Visual badge = ElementCompositionPreview.GetElementVisual(SuccessBadge);
        Compositor compositor = overlay.Compositor;
        CubicBezierEasingFunction ease = compositor.CreateCubicBezierEasingFunction(new(0f, 0f), new(0f, 1f));

        overlay.StartAnimation("Opacity", Keyed(compositor, 0f, 1f, 150, ease));
        badge.CenterPoint = new Vector3((float)SuccessBadge.Width / 2, (float)SuccessBadge.Height / 2, 0);
        badge.StartAnimation("Opacity", Keyed(compositor, 0f, 1f, 300, ease));
        Vector2KeyFrameAnimation scale = compositor.CreateVector2KeyFrameAnimation();
        scale.InsertKeyFrame(0f, new Vector2(0.6f), ease);
        scale.InsertKeyFrame(1f, Vector2.One, ease);
        scale.Duration = TimeSpan.FromMilliseconds(300);
        badge.StartAnimation("Scale.XY", scale);

        await Task.Delay(SuccessHold);
    }

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args) => Detach();

    /// <summary>Unsubscribes from the view model and the window, and releases the host. Safe to call more than once. The launcher calls it when the dialog never opened.</summary>
    internal void Detach()
    {
        ViewModel.CloseRequested -= OnCloseRequested;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        if (_root is not null)
            _root.Changed -= OnRootChanged;
        _root = null;
        Progress.ViewModel = null;
        _host.HideIdentify();
        _host.AttachDialog(null);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(OnboardingViewModel.CurrentStep):
                StepScroller.ChangeView(null, 0, null, disableAnimation: true);
                UpdateNext(animate: true);
                SlideStepIn();
                break;
            case nameof(OnboardingViewModel.IsApplying):
            case nameof(OnboardingViewModel.ApplyPercent):
                UpdateNext(animate: true);
                break;
        }
    }

    private int IndexOfCurrentStep()
    {
        for (int i = 0; i < ViewModel.Steps.Count; i++)
        {
            if (ViewModel.Steps[i].Step == ViewModel.CurrentStep)
                return i;
        }

        return -1;
    }

    /// <summary>Fades the step content in and slides it 12 px in the direction of travel. Skipped when the user turned animations off in Windows.</summary>
    private void SlideStepIn()
    {
        int index = IndexOfCurrentStep();
        float from = index >= _stepIndex ? 12f : -12f;
        _stepIndex = index;
        if (!AnimationsOn)
            return;

        ElementCompositionPreview.SetIsTranslationEnabled(StepHost, true);
        Visual visual = ElementCompositionPreview.GetElementVisual(StepHost);
        Compositor compositor = visual.Compositor;
        CubicBezierEasingFunction ease = compositor.CreateCubicBezierEasingFunction(new(0f, 0f), new(0f, 1f));
        visual.StartAnimation("Opacity", Keyed(compositor, 0f, 1f, 250, ease));
        visual.StartAnimation("Translation.X", Keyed(compositor, from, 0f, 250, ease));
    }

    private static ScalarKeyFrameAnimation Keyed(Compositor compositor, float from, float to, int milliseconds, CompositionEasingFunction ease)
    {
        ScalarKeyFrameAnimation animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(0f, from);
        animation.InsertKeyFrame(1f, to, ease);
        animation.Duration = TimeSpan.FromMilliseconds(milliseconds);
        return animation;
    }

    /// <summary>Shows the Next button as a round chevron, a "Get started" or "Finish" pill, or a "Finishing" pill with a progress ring.</summary>
    private void UpdateNext(bool animate)
    {
        OnboardingStep step = ViewModel.CurrentStep;
        bool applying = ViewModel.IsApplying;
        string label = OnboardingBindings.NextLabel(step, applying);
        bool pill = label.Length > 0;
        double from = NextButton.ActualWidth;

        NextLabel.Text = label;
        NextLabel.Visibility = OnboardingBindings.Show(pill);
        NextRing.Visibility = OnboardingBindings.Show(applying);
        NextRing.IsIndeterminate = OnboardingBindings.IsIndeterminate(ViewModel.ApplyPercent);
        NextRing.Value = Math.Max(ViewModel.ApplyPercent, 0);
        NextGlyph.Visibility = OnboardingBindings.Hide(applying);
        NextGlyph.Glyph = OnboardingBindings.NextGlyph(step);
        NextButton.Padding = pill ? new Thickness(20, 0, 20, 0) : new Thickness(0);
        AutomationProperties.SetName(NextButton, pill ? label : "Next");
        ToolTipService.SetToolTip(NextButton, pill ? null : "Next");

        ResizeNext(from, animate);
    }

    /// <summary>Animates the Next button width from <paramref name="from"/> to the width its new content needs.</summary>
    private void ResizeNext(double from, bool animate)
    {
        _nextBoard?.Stop();
        _nextBoard = null;
        NextButton.Width = double.NaN;
        if (!animate || !AnimationsOn || !NextButton.IsLoaded || from <= 0)
            return;

        NextButton.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        double to = NextButton.DesiredSize.Width;
        if (Math.Abs(to - from) < 1)
            return;

        NextButton.Width = from;
        DoubleAnimation width = new()
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(200)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(width, NextButton);
        Storyboard.SetTargetProperty(width, "Width");
        Storyboard board = new();
        board.Children.Add(width);
        board.Completed += (_, _) =>
        {
            if (_nextBoard != board)
                return;

            board.Stop();
            NextButton.Width = double.NaN;
        };
        _nextBoard = board;
        board.Begin();
    }
}
