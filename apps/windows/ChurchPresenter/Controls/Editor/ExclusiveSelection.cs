using Microsoft.UI.Xaml;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Keeps a toggle checked when the operator clicks the already selected choice.
/// Another button in the group clears it through the binding.
/// </summary>
public static class ExclusiveSelection
{
    public static readonly DependencyProperty LockProperty =
        DependencyProperty.RegisterAttached(
            "Lock",
            typeof(bool),
            typeof(ExclusiveSelection),
            new PropertyMetadata(false, OnLockChanged));

    public static bool GetLock(DependencyObject element) => (bool)element.GetValue(LockProperty);

    public static void SetLock(DependencyObject element, bool value) => element.SetValue(LockProperty, value);

    private static void OnLockChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not Microsoft.UI.Xaml.Controls.Primitives.ToggleButton button)
            return;

        button.Click -= RestoreChecked;
        if (args.NewValue is true)
            button.Click += RestoreChecked;
    }

    private static void RestoreChecked(object sender, RoutedEventArgs e)
    {
        if (sender is Microsoft.UI.Xaml.Controls.Primitives.ToggleButton button && button.IsChecked != true)
            button.IsChecked = true;
    }
}
