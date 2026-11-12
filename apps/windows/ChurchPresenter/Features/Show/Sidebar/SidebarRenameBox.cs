using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>
/// Inline rename box for outline nodes and item rows (LIB-056, LIB-068). When it becomes visible it takes focus and
/// selects the default name. Enter and focus loss run <see cref="CommitCommand"/>; Escape runs <see cref="CancelCommand"/>.
/// The view model decides what a blank or unchanged name means.
/// </summary>
public sealed class SidebarRenameBox : TextBox
{
    public static readonly DependencyProperty CommitCommandProperty = DependencyProperty.Register(
        nameof(CommitCommand), typeof(ICommand), typeof(SidebarRenameBox), new PropertyMetadata(null));

    public static readonly DependencyProperty CancelCommandProperty = DependencyProperty.Register(
        nameof(CancelCommand), typeof(ICommand), typeof(SidebarRenameBox), new PropertyMetadata(null));

    private bool _hadFocus;
    private bool _activationQueued;

    public SidebarRenameBox()
    {
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => RequestActivation());
        Loaded += (_, _) => RequestActivation();
        Unloaded += (_, _) => _activationQueued = false;
        KeyDown += OnKeyDown;
        LostFocus += OnLostFocus;
        GotFocus += (_, _) => _hadFocus = true;
    }

    public ICommand? CommitCommand
    {
        get => (ICommand?)GetValue(CommitCommandProperty);
        set => SetValue(CommitCommandProperty, value);
    }

    public ICommand? CancelCommand
    {
        get => (ICommand?)GetValue(CancelCommandProperty);
        set => SetValue(CancelCommandProperty, value);
    }

    // The box takes focus once, when it is loaded and visible and no menu is open. A menu that started the rename
    // (New Library, Rename) hands focus back to its anchor while it closes, so the box waits for that menu popup to close.
    // This replaces any retry loop: each step waits for a real event (Loaded, Visibility, Popup.Closed).
    private void RequestActivation()
    {
        if (_activationQueued || !IsLoaded || Visibility != Visibility.Visible)
            return;

        _activationQueued = true;
        var menus = OpenMenuPopups();
        var remaining = menus.Count;
        if (remaining == 0)
        {
            QueueFocus();
            return;
        }

        foreach (var popup in menus)
        {
            void OnClosed(object? s, object e)
            {
                popup.Closed -= OnClosed;
                if (--remaining == 0)
                    QueueFocus();
            }

            popup.Closed += OnClosed;
        }
    }

    private List<Popup> OpenMenuPopups() =>
        XamlRoot == null
            ? new List<Popup>()
            : VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Where(p => p.Child is MenuFlyoutPresenter).ToList();

    private void QueueFocus() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        _activationQueued = false;
        Activate();
        // The closing menu may still return focus to its anchor once more, so the box checks again on the next tick.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Activate);
    });

    /// <summary>
    /// True when no live control other than a rename box holds focus. A rename that ended by Enter or Escape gives focus
    /// back to its item only then, so a click on another control (the filter box) keeps the focus it moved there.
    /// </summary>
    public static bool IsFocusFree(XamlRoot? root) =>
        root == null || FocusManager.GetFocusedElement(root) is not Control { IsLoaded: true, Visibility: Visibility.Visible } focused || focused is SidebarRenameBox;

    /// <summary>Takes focus and selects the text, when the box is visible and does not hold focus yet.</summary>
    public void Activate()
    {
        if (Visibility == Visibility.Visible && IsLoaded && FocusState == FocusState.Unfocused && Focus(FocusState.Programmatic))
            SelectAll();
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case Windows.System.VirtualKey.Enter:
                e.Handled = true;
                Run(CommitCommand);
                break;
            case Windows.System.VirtualKey.Escape:
                e.Handled = true;
                Run(CancelCommand);
                break;
        }
    }

    // A focus loss before the box ever had focus (a closing menu hands focus back to its button) is not a commit.
    private void OnLostFocus(object sender, RoutedEventArgs e)
    { 
        if (_hadFocus)
            Run(CommitCommand);

        _hadFocus = false;
    }

    private static void Run(ICommand? command)
    {
        if (command?.CanExecute(null) == true)
            command.Execute(null);
    }
}
