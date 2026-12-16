using System.Collections.Specialized;
using System.ComponentModel;

using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Model;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

using Windows.UI.ViewManagement;

namespace ChurchPresenter.Features.Onboarding;

/// <summary>The segmented step progress bar and its "Title · n of total" caption.</summary>
/// <remarks>
/// Requires: <see cref="ViewModel"/> is set on the UI thread.
/// Ensures: one segment per entry of Steps; only Done segments are clickable (tab stops) and they move through GoToCommand; width changes animate unless the user turned animations off in Windows.
/// </remarks>
public sealed partial class StepProgress : UserControl
{
    private const double UpcomingWidth = 20;
    private const double CurrentWidth = 40;
    private const double BarHeight = 6;
    private const double HoverBarHeight = 8;

    private static readonly Duration SegmentDuration = new(TimeSpan.FromMilliseconds(250));

    private readonly Dictionary<OnboardingStep, Segment> _segments = [];
    private OnboardingViewModel? _viewModel;
    private bool _reconcileQueued;

    public StepProgress()
    {
        InitializeComponent();
        Unloaded += (_, _) => Unsubscribe();
    }

    public OnboardingViewModel? ViewModel
    {
        get => _viewModel;
        set
        {
            Unsubscribe();
            _viewModel = value;
            if (value is null)
                return;

            value.Steps.CollectionChanged += OnStepsChanged;
            value.PropertyChanged += OnViewModelPropertyChanged;
            Reconcile(animate: false);
        }
    }

    private static bool AnimationsOn => new UISettings().AnimationsEnabled;

    private void Unsubscribe()
    {
        if (_viewModel is null)
            return;

        _viewModel.Steps.CollectionChanged -= OnStepsChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        foreach (Segment segment in _segments.Values)
            segment.Detach();
        _viewModel = null;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OnboardingViewModel.CurrentStep))
            UpdateCaption();
    }

    // The view model clears and refills Steps in one go, so reconcile once after the burst.
    private void OnStepsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_reconcileQueued)
            return;

        _reconcileQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _reconcileQueued = false;
            Reconcile(animate: true);
        });
    }

    private void Reconcile(bool animate)
    {
        if (_viewModel is null)
            return;

        HashSet<OnboardingStep> wanted = [.. _viewModel.Steps.Select(i => i.Step)];
        RemoveMissing(wanted, animate);

        Button? previous = null;
        foreach (OnboardingStepItem item in _viewModel.Steps)
        {
            Segment segment = GetOrCreate(item, animate);
            segment.Bind(item);
            PlaceAfter(segment.Root, previous);
            previous = segment.Root;
        }

        UpdateCaption();
    }

    private void RemoveMissing(HashSet<OnboardingStep> wanted, bool animate)
    {
        foreach (OnboardingStep step in _segments.Keys.Where(k => !wanted.Contains(k)).ToList())
        {
            Segment segment = _segments[step];
            _segments.Remove(step);
            segment.Detach();
            if (animate && AnimationsOn)
                AnimateOut(segment.Root);
            else
                Track.Children.Remove(segment.Root);
        }
    }

    private Segment GetOrCreate(OnboardingStepItem item, bool animate)
    {
        if (_segments.TryGetValue(item.Step, out Segment? existing))
            return existing;

        Segment created = new(this);
        _segments[item.Step] = created;
        if (animate && AnimationsOn)
            AnimateIn(created.Root);
        return created;
    }

    /// <summary>
    /// Puts a segment right after the previous live segment (or first). A segment already after it stays where it is, so a segment that
    /// is fading out keeps its own spot: an inserted step grows in, and a removed step shrinks away, at the same place in the bar.
    /// </summary>
    private void PlaceAfter(Button root, Button? previous)
    {
        int current = Track.Children.IndexOf(root);
        int after = previous is null ? -1 : Track.Children.IndexOf(previous);
        if (current > after)
            return;

        if (current >= 0)
            Track.Children.RemoveAt(current);
        Track.Children.Insert(after + 1, root);
    }

    private void UpdateCaption()
    {
        if (_viewModel is null)
            return;

        OnboardingStepItem? current = _viewModel.Steps.FirstOrDefault(i => i.Step == _viewModel.CurrentStep);
        if (current is null)
            return;

        string count = $"{current.Number} of {_viewModel.Steps.Count}";
        Caption.Text = current.Step == OnboardingStep.Welcome ? count : $"{current.Title} · {count}";
    }

    private void GoTo(OnboardingStep step)
    {
        if (_viewModel?.GoToCommand.CanExecute(step) == true)
            _viewModel.GoToCommand.Execute(step);
    }

    private static DoubleAnimation Animate(Storyboard board, FrameworkElement element, string property, double to)
    {
        DoubleAnimation animation = new()
        {
            To = to,
            Duration = SegmentDuration,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(animation, element);
        Storyboard.SetTargetProperty(animation, property);
        board.Children.Add(animation);
        return animation;
    }

    private static void AnimateWidth(FrameworkElement element, double to)
    {
        if (!AnimationsOn || !element.IsLoaded)
        {
            element.Width = to;
            return;
        }

        Storyboard board = new();
        Animate(board, element, "Width", to);
        board.Completed += (_, _) =>
        {
            board.Stop();
            element.Width = to;
        };
        board.Begin();
    }

    private static void AnimateIn(FrameworkElement element)
    {
        element.Opacity = 0;
        element.Width = 0;
        Storyboard board = new();
        Animate(board, element, "Opacity", 1);
        Animate(board, element, "Width", UpcomingWidth);
        board.Completed += (_, _) =>
        {
            board.Stop();
            element.Opacity = 1;
            element.Width = UpcomingWidth;
        };
        board.Begin();
    }

    private void AnimateOut(FrameworkElement element)
    {
        element.IsHitTestVisible = false;
        Storyboard board = new();
        Animate(board, element, "Opacity", 0);
        Animate(board, element, "Width", 0);
        board.Completed += (_, _) => Track.Children.Remove(element);
        board.Begin();
    }

    /// <summary>One segment: a button that holds the hit target, with its bar and the step it shows.</summary>
    private sealed class Segment
    {
        private readonly StepProgress _owner;
        private OnboardingStepItem? _item;
        private Border? _bar;

        public Segment(StepProgress owner)
        {
            _owner = owner;
            Root = new Button
            {
                Style = (Style)owner.Resources["StepSegmentButtonStyle"],
                Width = UpcomingWidth,
            };
            Root.Click += OnClick;
            Root.PointerEntered += OnPointerEntered;
            Root.PointerExited += OnPointerExited;
            Root.Loaded += OnLoaded;
        }

        public Button Root { get; }

        public void Bind(OnboardingStepItem item)
        {
            Detach();
            _item = item;
            item.PropertyChanged += OnItemChanged;
            Apply(animate: Root.IsLoaded);
        }

        public void Detach()
        {
            if (_item is not null)
                _item.PropertyChanged -= OnItemChanged;
            _item = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Root.Loaded -= OnLoaded;
            _bar = FindBar(Root);
            Apply(animate: false);
        }

        private void OnItemChanged(object? sender, PropertyChangedEventArgs e) => Apply(animate: true);

        private void OnClick(object sender, RoutedEventArgs e)
        {
            if (_item is { State: OnboardingStepState.Done } item)
                _owner.GoTo(item.Step);
        }

        private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (_bar is not null && _item?.State == OnboardingStepState.Done)
                _bar.Height = HoverBarHeight;
        }

        private void OnPointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (_bar is not null)
                _bar.Height = BarHeight;
        }

        private void Apply(bool animate)
        {
            if (_item is null)
                return;

            OnboardingStepState state = _item.State;
            double width = state == OnboardingStepState.Current ? CurrentWidth : UpcomingWidth;
            if (animate)
                AnimateWidth(Root, width);
            else
                Root.Width = width;

            Root.IsTabStop = state == OnboardingStepState.Done;
            AutomationProperties.SetAutomationId(Root, OnboardingAutomationIds.StepSegmentPrefix + _item.Number);
            AutomationProperties.SetName(Root, NameFor(_item));
            ToolTipService.SetToolTip(Root, _item.Title);

            if (_bar is not null)
                _bar.Style = (Style)_owner.Resources[state == OnboardingStepState.Upcoming ? "StepBarUpcomingStyle" : "StepBarActiveStyle"];
        }

        private static string NameFor(OnboardingStepItem item) => item.State switch
        {
            OnboardingStepState.Done => $"Step {item.Number}, {item.Title}, done",
            OnboardingStepState.Current => $"Step {item.Number}, {item.Title}, current step",
            _ => $"Step {item.Number}, {item.Title}",
        };

        private static Border? FindBar(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is Border { Name: "Bar" } bar)
                    return bar;

                if (FindBar(child) is { } found)
                    return found;
            }

            return null;
        }
    }
}
