#nullable enable

using System.Numerics;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;

using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Plays the configured slide transition on the single preview card.
/// One play at a time, off the UI thread, with a short debounce and a duration cap.
/// </summary>
internal sealed class InspectorTransitionPreviewPlayer
{
    private const int DebounceMs = 150;
    private const int MinPreviewMs = 100;
    private const int MaxPreviewMs = 1500;

    private readonly FrameworkElement _stage;
    private readonly FrameworkElement _card;
    private readonly DispatcherQueueTimer _timer;
    private readonly CornerRadius _cornerRadius = new(8);

    private PreviewConfig? _current;
    private PreviewConfig? _pending;
    private PreviewConfig? _played;
    private bool _stopped = true;
    private bool _suppressNextPlay;
    private bool _translationEnabled;
    private int _generation;
    private InsetClip? _wipeClip;
    private RectangleClip? _stageClip;

    public InspectorTransitionPreviewPlayer(FrameworkElement stage, FrameworkElement card)
    {
        _stage = stage;
        _card = card;
        _timer = stage.DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(DebounceMs);
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => PlayPending();
        _stage.SizeChanged += (_, _) => NotifyLayout();
    }

    /// <summary>Shows the card at rest. Call when the transition flyout opens.</summary>
    public void Resume()
    {
        _stopped = false;
        _suppressNextPlay = true;
        _timer.Stop();
        _pending = null;
        if (_stage.IsLoaded)
            ShowRest();
    }

    /// <summary>Stops playback and drops a pending play. Call when the flyout closes.</summary>
    public void Stop()
    {
        _timer.Stop();
        _stopped = true;
        _suppressNextPlay = false;
        _pending = null;
        _played = null;
        _generation++;
        if (_stage.IsLoaded)
            ShowRest();
    }

    /// <summary>Plays when the pointer enters the preview, including the current configuration.</summary>
    public void PlayFromPointer()
    {
        if (_stopped || _current is null)
            return;

        _suppressNextPlay = false;
        _played = null;
        _pending = _current;
        _timer.Stop();
        if (!HasSize())
            return;

        _timer.Start();
    }

    /// <summary>Stores the configuration and plays when it changes after the flyout is open.</summary>
    public void Request(string? type, string? direction, string? easing, int durationMs)
    {
        PreviewConfig config = PreviewConfig.Create(type, direction, easing, durationMs);
        _current = config;
        if (_stopped)
            return;

        if (_suppressNextPlay)
        {
            _suppressNextPlay = false;
            _played = config;
            return;
        }

        if (_pending == config && _timer.IsRunning)
            return;

        if (_played == config && !_timer.IsRunning)
            return;

        _pending = config;
        _timer.Stop();
        if (!HasSize())
            return;

        _timer.Start();
    }

    private void NotifyLayout()
    {
        if (_stage.ActualWidth > 0 && _stage.ActualHeight > 0)
            RoundedCompositionClip.Update(_stage, _cornerRadius, ref _stageClip);

        if (_stopped || _pending is null || _pending == _played || !HasSize() || _timer.IsRunning)
            return;

        _timer.Start();
    }

    private void PlayPending()
    {
        if (_stopped || _pending is not PreviewConfig config || !HasSize() || _played == config)
            return;

        _played = config;
        Play(config);
    }

    private void Play(PreviewConfig config)
    {
        int generation = ++_generation;
        EnsureTranslation();
        if (!HasSize())
            return;

        TransitionKind kind = TransitionContract.ParseKind(config.Type);
        bool cut = kind is TransitionKind.Cut or TransitionKind.None || config.PlaybackMs <= 0;
        if (cut)
        {
            VisualOf(_card).Opacity = 0f;
            _stage.DispatcherQueue.TryEnqueue(() =>
            {
                if (generation == _generation && !_stopped)
                    ShowRest();
            });
            return;
        }

        Compositor compositor = ElementCompositionPreview.GetElementVisual(_stage).Compositor;
        CompositionEasingFunction easing = LayerTransitionAnimator.ResolveEasing(compositor, config.Easing);
        TimeSpan duration = TimeSpan.FromMilliseconds(config.PlaybackMs);
        TransitionDirection direction = TransitionContract.ParseDirection(config.Direction);
        ResetCard();

        switch (kind)
        {
            case TransitionKind.Wipe:
                AnimateWipe(compositor, CardSize(), duration, easing, direction);
                break;
            case TransitionKind.Slide:
                AnimateSlide(compositor, StageSize(), duration, easing, direction);
                break;
            case TransitionKind.ZoomIn:
            case TransitionKind.ZoomOut:
                AnimateZoom(compositor, CardSize(), duration, easing, kind == TransitionKind.ZoomIn);
                break;
            default:
                AnimateFade(compositor, duration, easing);
                break;
        }
    }

    private void AnimateFade(Compositor compositor, TimeSpan duration, CompositionEasingFunction easing)
    {
        Visual card = VisualOf(_card);
        card.Opacity = 0f;
        card.StartAnimation("Opacity", Scalar(compositor, 0f, 1f, duration, easing));
    }

    private void AnimateWipe(
        Compositor compositor,
        Vector2 size,
        TimeSpan duration,
        CompositionEasingFunction easing,
        TransitionDirection direction)
    {
        Visual card = VisualOf(_card);
        card.Opacity = 1f;
        _wipeClip ??= compositor.CreateInsetClip();
        StopInsetAnimations(_wipeClip);
        _wipeClip.LeftInset = 0f;
        _wipeClip.RightInset = 0f;
        _wipeClip.TopInset = 0f;
        _wipeClip.BottomInset = 0f;
        card.Clip = _wipeClip;

        LayerTransitionAnimator.WipeReveal reveal = LayerTransitionAnimator.GetWipeReveal(size, direction);
        LayerTransitionAnimator.SetInset(_wipeClip, reveal.Property, reveal.From);
        _wipeClip.StartAnimation(reveal.Property, Scalar(compositor, reveal.From, 0f, duration, easing));
    }

    private void AnimateSlide(
        Compositor compositor,
        Vector2 size,
        TimeSpan duration,
        CompositionEasingFunction easing,
        TransitionDirection direction)
    {
        Visual card = VisualOf(_card);
        card.Opacity = 1f;
        Vector3 from = LayerTransitionAnimator.SlideIncomingOffset(size, direction);
        SetTranslation(_card, from);
        card.StartAnimation("Translation", Vector(compositor, from, Vector3.Zero, duration, easing));
    }

    private void AnimateZoom(
        Compositor compositor,
        Vector2 size,
        TimeSpan duration,
        CompositionEasingFunction easing,
        bool zoomIn)
    {
        Visual card = VisualOf(_card);
        card.CenterPoint = new Vector3(size.X / 2f, size.Y / 2f, 0f);
        card.Opacity = 0f;
        Vector3 fromScale = zoomIn ? new Vector3(0.7f, 0.7f, 1f) : new Vector3(1.3f, 1.3f, 1f);
        card.Scale = fromScale;
        card.StartAnimation("Scale", Vector(compositor, fromScale, Vector3.One, duration, easing));
        card.StartAnimation("Opacity", Scalar(compositor, 0f, 1f, duration, easing));
    }

    private void ShowRest()
    {
        if (!_stage.IsLoaded)
            return;

        EnsureTranslation();
        ResetCard();
        VisualOf(_card).Opacity = 1f;
    }

    private void ResetCard()
    {
        Visual visual = VisualOf(_card);
        visual.StopAnimation("Opacity");
        visual.StopAnimation("Scale");
        visual.StopAnimation("Translation");
        if (visual.Clip is InsetClip inset)
            StopInsetAnimations(inset);

        visual.Clip = null;
        visual.Opacity = 1f;
        visual.Scale = Vector3.One;
        SetTranslation(_card, Vector3.Zero);
    }

    private void EnsureTranslation()
    {
        if (_translationEnabled)
            return;

        ElementCompositionPreview.SetIsTranslationEnabled(_card, true);
        _translationEnabled = true;
    }

    private static void SetTranslation(FrameworkElement element, Vector3 value) =>
        ElementCompositionPreview.GetElementVisual(element).Properties.InsertVector3("Translation", value);

    private static Visual VisualOf(FrameworkElement element) =>
        ElementCompositionPreview.GetElementVisual(element);

    private static void StopInsetAnimations(InsetClip clip)
    {
        clip.StopAnimation("LeftInset");
        clip.StopAnimation("RightInset");
        clip.StopAnimation("TopInset");
        clip.StopAnimation("BottomInset");
    }

    private Vector2 CardSize() =>
        new((float)_card.ActualWidth, (float)_card.ActualHeight);

    private Vector2 StageSize() =>
        new((float)_stage.ActualWidth, (float)_stage.ActualHeight);

    private bool HasSize() =>
        _card.ActualWidth >= 2 && _card.ActualHeight >= 2
        && _stage.ActualWidth >= 2 && _stage.ActualHeight >= 2;

    private static ScalarKeyFrameAnimation Scalar(
        Compositor compositor, float from, float to, TimeSpan duration, CompositionEasingFunction easing)
    {
        ScalarKeyFrameAnimation animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(0f, from, easing);
        animation.InsertKeyFrame(1f, to, easing);
        animation.Duration = duration;
        return animation;
    }

    private static Vector3KeyFrameAnimation Vector(
        Compositor compositor, Vector3 from, Vector3 to, TimeSpan duration, CompositionEasingFunction easing)
    {
        Vector3KeyFrameAnimation animation = compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(0f, from, easing);
        animation.InsertKeyFrame(1f, to, easing);
        animation.Duration = duration;
        return animation;
    }

    private readonly record struct PreviewConfig(string Type, string Direction, string Easing, int PlaybackMs)
    {
        public static PreviewConfig Create(string? type, string? direction, string? easing, int durationMs)
        {
            TransitionKind kind = TransitionContract.ParseKind(type);
            bool cut = kind is TransitionKind.Cut or TransitionKind.None || durationMs <= 0;
            int playbackMs = cut ? 0 : Math.Clamp(durationMs, MinPreviewMs, MaxPreviewMs);
            return new PreviewConfig(
                kind.ToString(),
                TransitionContract.ParseDirection(direction).ToString(),
                easing?.Trim().ToLowerInvariant() ?? string.Empty,
                playbackMs);
        }
    }
}
