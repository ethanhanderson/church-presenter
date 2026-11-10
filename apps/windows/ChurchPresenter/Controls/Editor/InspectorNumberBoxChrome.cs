using System.Runtime.CompilerServices;
using ChurchPresenter.Services.Editor;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Globalization.NumberFormatting;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Applies inspector chrome on WinUI <see cref="NumberBox"/> without replacing its
/// default template. The control's generic style sets <c>IsTabStop</c>
/// to false so the inner InputBox owns focus; evaluation then runs on lost focus or
/// Enter (<see href="https://learn.microsoft.com/windows/apps/develop/ui/controls/number-box"/>).
/// Pointer and keyboard focus show the inner TextBox clear button via the
/// <c>ButtonVisible</c> visual state; programmatic focus does not.
/// NumberFormatter clamps decimals per REQ-EDT-023 / REQ-SEL-046.
/// </summary>
internal static class InspectorNumberBoxChrome
{
    private static readonly ConditionalWeakTable<NumberBox, TextBox> InputBoxes = new();
    private static readonly ConditionalWeakTable<NumberBox, object> PendingInputBox = new();
    private static readonly ConditionalWeakTable<TextBox, object> AttachedInputs = new();
    private static readonly ConditionalWeakTable<Button, object> PinnedDeleteButtons = new();
    private static readonly ConditionalWeakTable<UIElement, object> WheelSuppressed = new();
    private static readonly ConditionalWeakTable<NumberBox, FractionPlaces> FractionPlacesByBox = new();
    private static readonly ConditionalWeakTable<NumberBox, SuffixState> SuffixByBox = new();
    private static readonly VisualStateManager SuppressClearButtonManager = new SuppressClearButtonVisualStateManager();

    private sealed class FractionPlaces
    {
        public int Places { get; set; }
    }

    private sealed class SuffixState
    {
        public string Suffix { get; set; } = string.Empty;

        public bool InputFocused { get; set; }
    }

    public static void Apply(NumberBox numberBox, int fractionDigits = EditorNumericPrecision.InspectorDecimalPlaces)
    {
        numberBox.IsTabStop = false;
        numberBox.SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden;
        ApplyNumberFormatter(numberBox, fractionDigits);
        if (numberBox.IsLoaded)
            AttachInputBox(numberBox);
        else
            numberBox.Loaded += OnLoaded;

        numberBox.ActualThemeChanged += (_, _) => AttachInputBox(numberBox);
    }

    public static void ApplyNumberFormatter(NumberBox numberBox, int fractionDigits)
    {
        int places = Math.Clamp(fractionDigits, 0, 6);
        if (FractionPlacesByBox.TryGetValue(numberBox, out FractionPlaces? stored))
            stored.Places = places;
        else
            FractionPlacesByBox.Add(numberBox, new FractionPlaces { Places = places });

        double increment = places == 0 ? 1d : Math.Pow(10, -places);
        numberBox.NumberFormatter = new DecimalFormatter
        {
            IntegerDigits = 1,
            FractionDigits = 0,
            IsGrouped = false,
            NumberRounder = new IncrementNumberRounder
            {
                Increment = increment,
                RoundingAlgorithm = RoundingAlgorithm.RoundHalfAwayFromZero,
            },
        };
    }

    public static int GetFractionDigits(NumberBox numberBox) =>
        FractionPlacesByBox.TryGetValue(numberBox, out FractionPlaces? stored)
            ? stored.Places
            : EditorNumericPrecision.InspectorDecimalPlaces;

    public static double RoundToField(NumberBox numberBox, double value) =>
        EditorNumericPrecision.RoundInspectorDecimal(value, GetFractionDigits(numberBox));

    public static void SetSuffix(NumberBox numberBox, string suffix)
    {
        GetSuffixState(numberBox).Suffix = suffix ?? string.Empty;
        RefreshDisplay(numberBox);
    }

    public static void RefreshDisplay(NumberBox numberBox)
    {
        if (!TryGetInputBox(numberBox, out TextBox input))
            return;

        SuffixState suffixState = GetSuffixState(numberBox);
        if (suffixState.InputFocused || string.IsNullOrEmpty(suffixState.Suffix))
            return;

        double value = double.IsNaN(numberBox.Value) ? 0 : numberBox.Value;
        string text = FormatDisplayText(numberBox, value);
        if (!string.Equals(input.Text, text, StringComparison.Ordinal))
            input.Text = text;
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not NumberBox numberBox)
            return;

        numberBox.Loaded -= OnLoaded;
        AttachInputBox(numberBox);
    }

    private static void AttachInputBox(NumberBox numberBox)
    {
        if (FindNamedDescendant<TextBox>(numberBox, "InputBox") is not TextBox input)
        {
            if (!PendingInputBox.TryAdd(numberBox, true))
                return;

            void OnLayoutUpdated(object? _, object e)
            {
                if (FindNamedDescendant<TextBox>(numberBox, "InputBox") is null)
                    return;

                numberBox.LayoutUpdated -= OnLayoutUpdated;
                AttachInputBox(numberBox);
            }

            numberBox.LayoutUpdated += OnLayoutUpdated;
            return;
        }

        SuppressClearButton(input);
        SuppressPointerWheel(numberBox, input);
        CacheInputBox(numberBox, input);
        if (!AttachedInputs.TryAdd(input, true))
            return;

        input.GettingFocus += (_, _) => QueueHideClearButton(input);
        input.GotFocus += (_, _) =>
        {
            QueueHideClearButton(input);
            OnInputGotFocus(numberBox, input);
        };
        input.LostFocus += (_, _) => OnInputLostFocus(numberBox, input);
        input.TextChanged += (_, _) => QueueHideClearButton(input);
        input.ActualThemeChanged += (_, _) => SuppressClearButton(input);
        RefreshDisplay(numberBox);
    }

    private static void QueueHideClearButton(TextBox input)
    {
        HideClearButton(input);
        input.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => HideClearButton(input));
    }

    private static void SuppressClearButton(TextBox input)
    {
        input.ApplyTemplate();
        if (VisualTreeHelper.GetChildrenCount(input) > 0
            && VisualTreeHelper.GetChild(input, 0) is FrameworkElement templateRoot)
        {
            VisualStateManager.SetCustomVisualStateManager(templateRoot, SuppressClearButtonManager);
        }

        HideClearButton(input);
    }

    public static void TryFocusInputBox(NumberBox numberBox)
    {
        if (FindNamedDescendant<TextBox>(numberBox, "InputBox") is TextBox input)
            input.Focus(FocusState.Pointer);
    }

    /// <summary>
    /// Updates the visible digits without assigning <see cref="NumberBox.Value"/>, which
    /// re-evaluates the expression and walks two-way bindings on every pointer move.
    /// </summary>
    public static void SetDisplayValue(NumberBox numberBox, double value)
    {
        if (!TryGetInputBox(numberBox, out TextBox input))
            return;

        string text = FormatDisplayText(numberBox, value);
        if (!string.Equals(input.Text, text, StringComparison.Ordinal))
            input.Text = text;
    }

    private static string FormatDisplayText(NumberBox numberBox, double value)
    {
        string text = FormatDisplayValue(value, GetFractionDigits(numberBox));
        SuffixState suffixState = GetSuffixState(numberBox);
        if (!suffixState.InputFocused && !string.IsNullOrEmpty(suffixState.Suffix))
            text += suffixState.Suffix;

        return text;
    }

    private static SuffixState GetSuffixState(NumberBox numberBox) =>
        SuffixByBox.GetOrCreateValue(numberBox);

    private static void OnInputGotFocus(NumberBox numberBox, TextBox input)
    {
        SuffixState suffixState = GetSuffixState(numberBox);
        suffixState.InputFocused = true;
        StripSuffix(input, suffixState.Suffix);
    }

    private static void OnInputLostFocus(NumberBox numberBox, TextBox input)
    {
        SuffixState suffixState = GetSuffixState(numberBox);
        suffixState.InputFocused = false;
        StripSuffix(input, suffixState.Suffix);
        input.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, () => RefreshDisplay(numberBox));
    }

    private static void StripSuffix(TextBox input, string suffix)
    {
        if (string.IsNullOrEmpty(suffix))
            return;

        string text = input.Text;
        if (text.EndsWith(suffix, StringComparison.Ordinal))
            input.Text = text[..^suffix.Length];
    }

    internal static bool TryGetInputBox(NumberBox numberBox, out TextBox input)
    {
        if (InputBoxes.TryGetValue(numberBox, out input!))
            return true;

        if (FindNamedDescendant<TextBox>(numberBox, "InputBox") is not TextBox found)
        {
            input = null!;
            return false;
        }

        CacheInputBox(numberBox, found);
        input = found;
        return true;
    }

    private static void CacheInputBox(NumberBox numberBox, TextBox input)
    {
        if (!InputBoxes.TryGetValue(numberBox, out _))
            InputBoxes.Add(numberBox, input);
    }

    internal static string FormatDisplayValue(double value, int fractionDigits = EditorNumericPrecision.InspectorDecimalPlaces)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return string.Empty;

        double rounded = EditorNumericPrecision.RoundInspectorDecimal(value, fractionDigits);
        System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.CurrentCulture;
        if (fractionDigits <= 0
            || Math.Abs(rounded - Math.Round(rounded, MidpointRounding.AwayFromZero)) < 1e-9)
        {
            return Math.Round(rounded, MidpointRounding.AwayFromZero).ToString("0", culture);
        }

        return rounded.ToString("0.##", culture);
    }

    /// <summary>
    /// NumberBox registers <c>PointerWheelChanged</c> on itself and steps
    /// <see cref="NumberBox.Value"/> when the inner InputBox is focused. Mark the
    /// event handled on the template root so it never reaches that handler, while
    /// unfocused fields still let the inspector <see cref="ScrollViewer"/> scroll.
    /// </summary>
    private static void SuppressPointerWheel(NumberBox numberBox, TextBox input)
    {
        void OnWheel(object sender, PointerRoutedEventArgs e)
        {
            if (input.FocusState != FocusState.Unfocused)
                e.Handled = true;
        }

        if (VisualTreeHelper.GetChildrenCount(numberBox) > 0
            && VisualTreeHelper.GetChild(numberBox, 0) is UIElement root
            && WheelSuppressed.TryAdd(root, true))
        {
            root.PointerWheelChanged += OnWheel;
        }

        if (WheelSuppressed.TryAdd(input, true))
            input.PointerWheelChanged += OnWheel;
    }

    private static void HideClearButton(TextBox input)
    {
        VisualStateManager.GoToState(input, "ButtonCollapsed", false);
        if (FindNamedDescendant<Button>(input, "DeleteButton") is not Button delete)
            return;

        delete.MinWidth = 0;
        delete.Width = 0;
        delete.MaxWidth = 0;
        delete.Opacity = 0;
        delete.Padding = new Thickness(0);
        delete.Margin = new Thickness(0);
        delete.IsHitTestVisible = false;
        delete.IsTabStop = false;
        delete.Visibility = Visibility.Collapsed;

        if (PinnedDeleteButtons.TryAdd(delete, true))
        {
            delete.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) =>
            {
                if (delete.Visibility != Visibility.Collapsed)
                    delete.Visibility = Visibility.Collapsed;
            });
        }
    }

    private static T? FindNamedDescendant<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match && string.Equals(match.Name, name, StringComparison.Ordinal))
                return match;

            if (FindNamedDescendant<T>(child, name) is T nested)
                return nested;
        }

        return null;
    }

    /// <summary>
    /// Maps the inner TextBox <c>ButtonVisible</c> state to <c>ButtonCollapsed</c>
    /// so pointer and keyboard focus do not show the clear button. Set on the
    /// template root per
    /// <see href="https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.visualstatemanager"/>.
    /// </summary>
    private sealed class SuppressClearButtonVisualStateManager : VisualStateManager
    {
        protected override bool GoToStateCore(
            Control control,
            FrameworkElement templateRoot,
            string stateName,
            VisualStateGroup group,
            VisualState state,
            bool useTransitions)
        {
            if (string.Equals(stateName, "ButtonVisible", StringComparison.Ordinal)
                && FindState(group, "ButtonCollapsed") is VisualState collapsed)
            {
                return base.GoToStateCore(
                    control,
                    templateRoot,
                    "ButtonCollapsed",
                    group,
                    collapsed,
                    useTransitions);
            }

            return base.GoToStateCore(control, templateRoot, stateName, group, state, useTransitions);
        }

        private static VisualState? FindState(VisualStateGroup? group, string name)
        {
            if (group is null)
                return null;

            foreach (VisualState candidate in group.States)
            {
                if (string.Equals(candidate.Name, name, StringComparison.Ordinal))
                    return candidate;
            }

            return null;
        }
    }
}
