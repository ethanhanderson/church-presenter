using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorTransitionRow : UserControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(InspectorTransitionRow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty TransitionTypeProperty =
        DependencyProperty.Register(nameof(TransitionType), typeof(string), typeof(InspectorTransitionRow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IsRowSelectedProperty =
        DependencyProperty.Register(nameof(IsRowSelected), typeof(bool), typeof(InspectorTransitionRow), new PropertyMetadata(false, OnIsRowSelectedChanged));

    private readonly InspectorPaintRowFocus _focus;
    private bool _chromeReady;
    private bool _flyoutOpen;
    private bool _hideFromEditorClose;

    public InspectorTransitionRow()
    {
        InitializeComponent();
        _focus = new InspectorPaintRowFocus(
            this,
            () => _flyoutOpen,
            () => _flyoutOpen && TransitionSettings.HasNestedPopup,
            () => RowActivateRequested?.Invoke(this, EventArgs.Empty),
            () => RowDismissRequested?.Invoke(this, EventArgs.Empty),
            ClosePicker,
            selected => InspectorPaintRowSelection.GoTo(this, RowChrome, selected),
            () => PickerButton);
        TransitionSettings.AddHandler(UIElement.KeyDownEvent, new Microsoft.UI.Xaml.Input.KeyEventHandler(TransitionSettings_KeyDown), true);
        _chromeReady = true;
        if (IsRowSelected)
            _focus.NoteModelSelected();
    }

    public event EventHandler? RemoveRequested;

    public event EventHandler? RowActivateRequested;

    public event EventHandler? RowDismissRequested;

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string TransitionType
    {
        get => (string)GetValue(TransitionTypeProperty);
        set => SetValue(TransitionTypeProperty, value);
    }

    public bool IsRowSelected
    {
        get => (bool)GetValue(IsRowSelectedProperty);
        set => SetValue(IsRowSelectedProperty, value);
    }

    public void ClosePicker()
    {
        if (TransitionFlyout.IsOpen)
            TransitionFlyout.Hide();
    }

    private void TransitionFlyout_Opening(object sender, object e)
    {
        _flyoutOpen = true;
        TransitionSettings.DataContext = DataContext;
        TransitionSettings.ResumePreview();
        TransitionSettings.SyncFromWorkspace();
        RowActivateRequested?.Invoke(this, EventArgs.Empty);
        _focus.NoteModelSelected();
    }

    private void TransitionFlyout_Closed(object sender, object e)
    {
        _hideFromEditorClose = false;
        _flyoutOpen = false;
        TransitionSettings.StopPreview();
        _focus.OnCustomizeSurfaceClosed();
    }

    private void TransitionFlyout_Closing(FlyoutBase sender, FlyoutBaseClosingEventArgs args)
    {
        if (_hideFromEditorClose)
        {
            _hideFromEditorClose = false;
            return;
        }

        if (TransitionSettings.KeepHostFlyoutOpen)
            args.Cancel = true;
    }

    private void TransitionSettings_CloseRequested(object sender, EventArgs e)
    {
        _hideFromEditorClose = true;
        ClosePicker();
    }

    private void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        ClosePicker();
        RemoveRequested?.Invoke(this, EventArgs.Empty);
    }

    private void TransitionSettings_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Handled || e.Key != Windows.System.VirtualKey.Escape)
            return;

        if (TransitionSettings.HasNestedPopup)
            return;

        _focus.DismissFromEscape();
        e.Handled = true;
    }

    private static void OnIsRowSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not InspectorTransitionRow row || !row._chromeReady)
            return;

        if (e.NewValue is true)
            row._focus.NoteModelSelected();
        else
            row._focus.NoteModelCleared();
    }
}
