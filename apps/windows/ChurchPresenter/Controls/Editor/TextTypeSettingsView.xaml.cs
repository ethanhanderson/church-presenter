using System.Globalization;

using Microsoft.UI.Xaml.Automation;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using Windows.System;
using Windows.UI.Core;
using Windows.UI.Text;

using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class TextTypeSettingsView : UserControl
{
    private const string Pangram = "The quick brown fox jumps over 17 lazy dogs.";

    private static readonly Action<DependencyObject, bool>[] StylisticSetSetters =
    [
        Typography.SetStylisticSet1,
        Typography.SetStylisticSet2,
        Typography.SetStylisticSet3,
        Typography.SetStylisticSet4,
        Typography.SetStylisticSet5,
        Typography.SetStylisticSet6,
        Typography.SetStylisticSet7,
        Typography.SetStylisticSet8,
        Typography.SetStylisticSet9,
        Typography.SetStylisticSet10,
        Typography.SetStylisticSet11,
        Typography.SetStylisticSet12,
        Typography.SetStylisticSet13,
        Typography.SetStylisticSet14,
        Typography.SetStylisticSet15,
        Typography.SetStylisticSet16,
        Typography.SetStylisticSet17,
        Typography.SetStylisticSet18,
        Typography.SetStylisticSet19,
        Typography.SetStylisticSet20,
    ];

    private readonly HashSet<FrameworkElement> _previewRows = new();

    private EditorWorkspaceViewModel? _workspace;
    private object? _hoverOwner;
    private string? _hoverAlign;
    private string? _hoverCase;
    private bool? _hoverStrike;
    private bool? _hoverUnderline;
    private string? _hoverUnderlineStyle;
    private bool? _hoverSkipInk;
    private string? _hoverTrim;
    private string? _hoverList;
    private bool? _hoverTruncate;
    private string? _hoverNumber;
    private string? _hoverWrap;
    private string? _hoverDetail;
    private readonly List<(string Tag, ToggleButton Off, ToggleButton On)> _featureRows = new();
    private readonly Dictionary<int, string> _setLabels = new();
    private readonly List<AxisEditor> _axisSliders = new();
    private readonly Dictionary<string, VariableFontAxis> _axes = new(StringComparer.Ordinal);

    private sealed record AxisEditor(string Tag, Slider Slider, TextBox Input, CheckBox? Automatic);
    private string? _faceKey;
    private string? _axisKey;
    private bool _axisSync;

    public TextTypeSettingsView()
    {
        InitializeComponent();
        ThicknessInput.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(AutoValueInput_PreviewKeyDown), true);
        OffsetInput.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(AutoValueInput_PreviewKeyDown), true);
        UnderlineColorEditor.RegisterPropertyChangedCallback(
            InspectorColorEditor.PaintKindProperty,
            OnUnderlinePaintKindChanged);
        UnderlineColorEditor.RegisterPropertyChangedCallback(
            InspectorColorEditor.SelectedStopIndexProperty,
            OnUnderlineStopIndexChanged);
    }

    private bool _seedingUnderline;

    private bool _ownsLiveSession;

    private void Root_Loaded(object sender, RoutedEventArgs e)
    {
        Attach(DataContext as EditorWorkspaceViewModel);
        ShowTab(BasicsPanel);
        HookPreviewButtons();
        BeginTypeSettingsSession();
    }

    private void Root_Unloaded(object sender, RoutedEventArgs e)
    {
        EndTypeSettingsSession();
        Attach(null);
    }

    private void BeginTypeSettingsSession()
    {
        if (_workspace is null)
            return;

        bool already = _workspace.IsInteractiveGeometryPreview;
        _workspace.BeginInteractiveGeometryPreview();
        _ownsLiveSession = !already && _workspace.IsInteractiveGeometryPreview;
    }

    private void EndTypeSettingsSession()
    {
        if (!_ownsLiveSession || _workspace is null)
            return;

        _ownsLiveSession = false;
        _workspace.EndInteractiveGeometryPreview();
    }

    private void Attach(EditorWorkspaceViewModel? workspace)
    {
        if (_workspace != null)
            _workspace.PropertyChanged -= Workspace_PropertyChanged;

        _workspace = workspace;
        if (_workspace != null)
        {
            _workspace.PropertyChanged += Workspace_PropertyChanged;
            RefreshPreview();
        }
    }

    private void Workspace_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_refreshQueued)
            return;

        _refreshQueued = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _refreshQueued = false;
            RebuildOpenTypeSections();
            RebuildVariableAxes();
            RefreshPreview();
        });
    }

    private void HookPreviewButtons()
    {
        Hook(AlignLeftButton, () => _hoverAlign = "left");
        Hook(AlignCenterButton, () => _hoverAlign = "center");
        Hook(AlignRightButton, () => _hoverAlign = "right");
        Hook(AlignJustifyButton, () => _hoverAlign = "justify");
        Hook(StrikeButton, () => _hoverStrike = true);
        Hook(UnderlineButton, () => _hoverUnderline = true);
        Hook(PageStrikeButton, () => _hoverStrike = true);
        Hook(PageUnderlineButton, () => _hoverUnderline = true);
        Hook(UnderlineSolidButton, () => _hoverUnderlineStyle = "Solid");
        Hook(UnderlineDottedButton, () => _hoverUnderlineStyle = "Dotted");
        Hook(UnderlineWavyButton, () => _hoverUnderlineStyle = "Wavy");
        Hook(SkipInkOffButton, () => _hoverSkipInk = false);
        Hook(SkipInkOnButton, () => _hoverSkipInk = true);
        Hook(CaseNoneButton, () => _hoverCase = "None");
        Hook(CaseUpperButton, () => _hoverCase = "Uppercase");
        Hook(CaseLowerButton, () => _hoverCase = "Lowercase");
        Hook(CaseTitleButton, () => _hoverCase = "Title");
        Hook(CaseSmallButton, () => _hoverCase = "Small caps");
        Hook(CaseForcedButton, () => _hoverCase = "Forced small caps");
        Hook(TrimNoneButton, () => _hoverTrim = "none");
        Hook(TrimCapButton, () => _hoverTrim = "cap");
        Hook(ListNoneButton, () => _hoverList = "none");
        Hook(ListBulletButton, () => _hoverList = "bullet");
        Hook(ListNumberButton, () => _hoverList = "numbered");
        Hook(TruncateOffButton, () => _hoverTruncate = false);
        Hook(TruncateOnButton, () => _hoverTruncate = true);
        Hook(NumberSubButton, () => _hoverNumber = "subscript");
        Hook(NumberNormalButton, () => _hoverNumber = "normal");
        Hook(NumberSuperButton, () => _hoverNumber = "superscript");
        Hook(DetailsCaseNoneButton, () => _hoverCase = "None");
        Hook(DetailsCaseUpperButton, () => _hoverCase = "Uppercase");
        Hook(DetailsCaseLowerButton, () => _hoverCase = "Lowercase");
        Hook(DetailsCaseTitleButton, () => _hoverCase = "Title");
        Hook(DetailsCaseSmallButton, () => _hoverCase = "Small caps");
        Hook(DetailsCaseForcedButton, () => _hoverCase = "Forced small caps");
        Hook(CaseSensitiveOffButton, () => _hoverDetail = "caseForms:off");
        Hook(CaseSensitiveOnButton, () => _hoverDetail = "caseForms:on");
        Hook(CapitalSpacingOffButton, () => _hoverDetail = "capitalSpacing:off");
        Hook(CapitalSpacingOnButton, () => _hoverDetail = "capitalSpacing:on");
        Hook(FigureDefaultButton, () => _hoverDetail = "figure:default");
        Hook(FigureProportionalLiningButton, () => _hoverDetail = "figure:plining");
        Hook(FigureProportionalOldStyleButton, () => _hoverDetail = "figure:pold");
        Hook(FigureTabularLiningButton, () => _hoverDetail = "figure:tlining");
        Hook(FigureTabularOldStyleButton, () => _hoverDetail = "figure:told");
        Hook(FractionsOffButton, () => _hoverDetail = "fraction:off");
        Hook(FractionsOnButton, () => _hoverDetail = "fraction:on");
        Hook(HangingPunctuationOffButton, () => _hoverDetail = "hangPunct:off");
        Hook(HangingPunctuationOnButton, () => _hoverDetail = "hangPunct:on");
        Hook(HangingListsOffButton, () => _hoverDetail = "hangList:off");
        Hook(HangingListsOnButton, () => _hoverDetail = "hangList:on");
        RebuildOpenTypeSections();
        RebuildVariableAxes();
    }

    private void RebuildVariableAxes()
    {
        if (VariableAxisRows is null || VariableEmpty is null || _workspace is null)
            return;

        string family = _workspace.SelectedTextFontFamily ?? string.Empty;
        string styleName = _workspace.SelectedTextStyle ?? string.Empty;
        bool italic = styleName.Contains("italic", StringComparison.OrdinalIgnoreCase);
        int weight = styleName.Contains("bold", StringComparison.OrdinalIgnoreCase) ? 700 : 400;
        string key = $"{family}|{(italic ? 1 : 0)}";
        OpenTypeFaceFeatures face = OpenTypeFaceFeatures.For(family, weight, italic);
        if (key == _axisKey)
        {
            SyncAxisSliders(face);
            return;
        }

        _axisKey = key;
        _axisSliders.Clear();
        _axes.Clear();
        VariableAxisRows.Children.Clear();
        VariableEmpty.Visibility = face.Axes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (VariableFontAxis axis in face.Axes)
            AddAxisRow(axis);
    }

    private void AddAxisRow(VariableFontAxis axis)
    {
        _axes[axis.Tag] = axis;
        Style? rowStyle = Application.Current.Resources["EditorStrokeSettingsLabeledRowStyle"] as Style;
        Style? labelStyle = Application.Current.Resources["EditorInspectorRowLabelStyle"] as Style;
        Style? inputStyle = Resources["TypeAutoInputStyle"] as Style;
        Style? sliderStyle = Application.Current.Resources["EditorColorEditorSliderStyle"] as Style;
        double current = AxisValue(axis);
        string tag = axis.Tag;
        var group = new StackPanel { Spacing = 6 };
        var row = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        if (rowStyle is not null)
            row.Style = rowStyle;

        var caption = new TextBlock { Text = axis.Label, Style = labelStyle, VerticalAlignment = VerticalAlignment.Center };
        var input = new TextBox
        {
            Text = FormatAxis(current),
            Style = inputStyle,
            Tag = tag,
            TextAlignment = TextAlignment.Center,
        };
        AutomationProperties.SetName(input, axis.Label);
        input.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(AxisInput_PreviewKeyDown), true);
        input.KeyDown += AxisInput_KeyDown;
        input.LostFocus += AxisInput_LostFocus;
        Grid.SetColumn(input, 1);
        row.Children.Add(caption);
        row.Children.Add(input);

        var slider = new Slider
        {
            Style = sliderStyle,
            Minimum = axis.Min,
            Maximum = axis.Max,
            Value = current,
            StepFrequency = tag == "wght" ? 1 : 0.1,
            SmallChange = 1,
        };
        AutomationProperties.SetName(slider, axis.Label);
        var track = new Grid();
        var marks = new Canvas
        {
            Height = 8,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
        };
        float[] stops = axis.Stops;
        slider.SizeChanged += (_, _) => PlaceAxisMarks(slider, marks, stops);
        track.Children.Add(slider);
        track.Children.Add(marks);

        slider.ValueChanged += (_, args) =>
        {
            if (_axisSync || _workspace is null)
                return;

            _workspace.SetFontVariationAxis(tag, args.NewValue);
            if (input.FocusState == FocusState.Unfocused)
                input.Text = FormatAxis(args.NewValue);
        };

        group.Children.Add(row);
        group.Children.Add(track);
        CheckBox? automatic = null;
        if (tag == "opsz")
        {
            automatic = new CheckBox
            {
                Content = "Set optical size automatically",
                IsChecked = _workspace?.IsOpticalSizeAutomatic == true,
                FontSize = 12,
            };
            AutomationProperties.SetName(automatic, "Set optical size automatically");
            if (Application.Current.Resources["TextFillColorSecondaryBrush"] is Brush ink)
                automatic.Foreground = ink;

            automatic.Checked += (_, _) =>
            {
                if (_axisSync)
                    return;

                _workspace?.SetOpticalSizeAutomatic(true);
            };
            automatic.Unchecked += (_, _) =>
            {
                if (_axisSync || _workspace is null)
                    return;

                _workspace.SetFontVariationAxis(tag, slider.Value);
            };
            group.Children.Add(automatic);
        }

        HookAxisGroup(group, tag);
        VariableAxisRows.Children.Add(group);
        _axisSliders.Add(new AxisEditor(tag, slider, input, automatic));
    }

    private void HookAxisGroup(FrameworkElement group, string tag)
    {
        group.AddHandler(UIElement.PointerEnteredEvent, new PointerEventHandler((_, _) =>
        {
            _hoverOwner = group;
            ClearHover();
            _hoverDetail = "axis:" + tag;
            RefreshPreview();
        }), true);
        group.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler((_, args) =>
        {
            if (!ReferenceEquals(_hoverOwner, group) || PointerInside(group, args))
                return;

            EndHover();
        }), true);
    }

    private void SyncAxisSliders(OpenTypeFaceFeatures face)
    {
        _axisSync = true;
        try
        {
            foreach (AxisEditor editor in _axisSliders)
            {
                VariableFontAxis axis = face.Axes.FirstOrDefault(candidate => candidate.Tag == editor.Tag);
                if (string.IsNullOrEmpty(axis.Tag))
                    continue;

                _axes[editor.Tag] = axis;
                double value = AxisValue(axis);
                if (Math.Abs(editor.Slider.Value - value) > 0.05)
                    editor.Slider.Value = value;

                if (editor.Input.FocusState == FocusState.Unfocused)
                    editor.Input.Text = FormatAxis(editor.Slider.Value);

                if (editor.Automatic is not null)
                    editor.Automatic.IsChecked = _workspace?.IsOpticalSizeAutomatic == true;
            }
        }
        finally
        {
            _axisSync = false;
        }
    }

    private void AxisInput_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox input || input.Tag is not string tag || !_axes.TryGetValue(tag, out VariableFontAxis axis))
            return;

        VirtualKey key = e.OriginalKey is VirtualKey.Up or VirtualKey.Down ? e.OriginalKey : e.Key;
        if (key is not (VirtualKey.Up or VirtualKey.Down))
            return;

        e.Handled = true;
        double step = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down) ? 10 : 1;
        double start = TryParseAxis(input.Text, axis.Min, axis.Max, out double typed) ? typed : AxisValue(axis);
        CommitAxis(tag, axis, start + (key == VirtualKey.Up ? step : -step));
    }

    private void AxisInput_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || sender is not TextBox input)
            return;

        e.Handled = true;
        CommitAxisInput(input);
    }

    private void AxisInput_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox input)
            CommitAxisInput(input);
    }

    private void CommitAxisInput(TextBox input)
    {
        if (input.Tag is not string tag || !_axes.TryGetValue(tag, out VariableFontAxis axis))
            return;

        if (!TryParseAxis(input.Text, axis.Min, axis.Max, out double value))
        {
            input.Text = FormatAxis(AxisValue(axis));
            return;
        }

        CommitAxis(tag, axis, value);
    }

    private void CommitAxis(string tag, VariableFontAxis axis, double value)
    {
        if (_axisSync || _workspace is null)
            return;

        value = Math.Clamp(value, axis.Min, axis.Max);
        _workspace.SetFontVariationAxis(tag, value);
        AxisEditor? editor = _axisSliders.FirstOrDefault(candidate => candidate.Tag == tag);
        if (editor is not null)
            editor.Input.Text = FormatAxis(value);
    }

    private double AxisValue(VariableFontAxis axis) =>
        _workspace?.FontVariationAxis(axis.Tag, axis.Default, axis.Min, axis.Max) ?? axis.Default;

    private static string FormatAxis(double value) =>
        Math.Abs(value - Math.Round(value)) < 0.05
            ? Math.Round(value).ToString(CultureInfo.InvariantCulture)
            : value.ToString("0.#", CultureInfo.InvariantCulture);

    private static bool TryParseAxis(string? text, double min, double max, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            return false;

        value = Math.Clamp(value, min, max);
        return true;
    }

    private static void PlaceAxisMarks(Slider slider, Canvas marks, float[] stops)
    {
        marks.Children.Clear();
        if (stops.Length == 0 || slider.ActualWidth < 24 || slider.Maximum <= slider.Minimum)
            return;

        const double inset = 10;
        double span = slider.ActualWidth - (inset * 2);
        Brush fill = Application.Current.Resources["TextFillColorPrimaryBrush"] as Brush
            ?? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0));
        foreach (float stop in stops)
        {
            double t = (stop - slider.Minimum) / (slider.Maximum - slider.Minimum);
            var dot = new Ellipse
            {
                Width = 4,
                Height = 4,
                Fill = fill,
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(dot, inset + (Math.Clamp(t, 0, 1) * span) - 2);
            Canvas.SetTop(dot, 2);
            marks.Children.Add(dot);
        }
    }

    private void Hook(FrameworkElement element, Action enter)
    {
        element.PointerEntered += (_, _) =>
        {
            _hoverOwner = element;
            ClearHover();
            enter();
            RefreshPreview();
        };
        element.PointerExited += (_, args) =>
        {
            if (!ReferenceEquals(_hoverOwner, element))
                return;

            if (ButtonRow(element) is FrameworkElement row && PointerInside(row, args))
                return;

            EndHover();
        };

        if (ButtonRow(element) is FrameworkElement buttonRow && _previewRows.Add(buttonRow))
        {
            buttonRow.PointerExited += (_, args) =>
            {
                if (_hoverOwner is not FrameworkElement owner || !ReferenceEquals(ButtonRow(owner), buttonRow))
                    return;

                if (PointerInside(buttonRow, args))
                    return;

                EndHover();
            };
        }
    }

    private static FrameworkElement? ButtonRow(FrameworkElement element) =>
        element.Parent as FrameworkElement;

    private static bool PointerInside(FrameworkElement row, PointerRoutedEventArgs args)
    {
        Windows.Foundation.Point point = args.GetCurrentPoint(row).Position;
        return point.X >= 0
            && point.Y >= 0
            && point.X < row.ActualWidth
            && point.Y < row.ActualHeight;
    }

    private void EndHover()
    {
        _hoverOwner = null;
        ClearHover();
        RefreshPreview();
    }

    private void ClearHover()
    {
        _hoverAlign = null;
        _hoverCase = null;
        _hoverStrike = null;
        _hoverUnderline = null;
        _hoverUnderlineStyle = null;
        _hoverSkipInk = null;
        _hoverTrim = null;
        _hoverList = null;
        _hoverTruncate = null;
        _hoverNumber = null;
        _hoverWrap = null;
        _hoverDetail = null;
    }

    private void RefreshPreview()
    {
        if (PreviewText is null || PreviewFrame is null)
            return;

        SyncSliders();
        if (UnderlinePage?.Visibility == Visibility.Visible)
        {
            ShowUnderlineEditorPreview();
            return;
        }

        if (_hoverAlign != null)
            ShowAlignment(_hoverAlign);
        else if (_hoverStrike == true)
            ShowDecorationPreview(underline: false, strike: true);
        else if (_hoverUnderline == true)
            ShowDecorationPreview(underline: true, strike: false);
        else if (_hoverCase is { } casing && casing != "None")
            ShowCase(casing);
        else if (_hoverTrim != null)
            ShowTrim(_hoverTrim == "cap");
        else if (_hoverList != null)
            ShowList(_hoverList);
        else if (_hoverTruncate is { } truncate)
            ShowTruncate(truncate);
        else if (_hoverWrap != null)
            ShowWrap(_hoverWrap);
        else if (_hoverNumber is { } number && number != "normal")
            ShowNumber(number);
        else if (_hoverDetail is { } detail)
        {
            if (detail.StartsWith("axis:", StringComparison.Ordinal))
                ShowAxisPreview(detail["axis:".Length..]);
            else
                ShowDetail(detail);
        }
        else
            ShowPlaceholder();
    }

    private void ShowPlaceholder()
    {
        UseSampleText("Preview", 18, new FontWeight(400), TextAlignment.Center, TextDecorations.None);
        PreviewText.Foreground = Brush("TextFillColorSecondaryBrush");
    }

    private void ShowAlignment(string align)
    {
        var weight = new FontWeight(700);
        double size = FitFont("The quick brown", 3);
        UseSampleText(Pangram, size, weight, TextAlignment.Left, TextDecorations.None);
        double measure = MeasureSampleWidth("The quick brown", size, weight) + 1;
        PreviewText.Width = measure;
        PreviewText.MaxWidth = measure;
        PreviewText.TextWrapping = TextWrapping.WrapWholeWords;
        PreviewText.TextAlignment = align switch
        {
            "left" => TextAlignment.Left,
            "right" => TextAlignment.Right,
            "justify" => TextAlignment.Justify,
            _ => TextAlignment.Center,
        };
        PreviewText.HorizontalAlignment = HorizontalAlignment.Center;
    }

    private void ShowDecorationPreview(bool underline, bool strike) =>
        ShowPangramLines(underline, strike);

    private void ShowCase(string casing)
    {
        string text = casing switch
        {
            "Lowercase" => "the quick brown\nfox jumps over\n17 lazy dogs.",
            "Title" => "The Quick\nBrown Fox\nJumps Over 17\nLazy Dogs.",
            _ => "THE QUICK\nBROWN FOX\nJUMPS OVER 17\nLAZY DOGS.",
        };
        string widest = casing switch
        {
            "Lowercase" => "the quick brown",
            "Title" => "Jumps Over 17",
            _ => "JUMPS OVER 17",
        };
        ShowLines(text, TextAlignment.Center, FitFont(widest, casing == "Lowercase" ? 3 : 4));
    }

    private void ShowTrim(bool capHeight)
    {
        const string text = "Pack my text\nbox with five\ndozen leading\ntrims";
        double size = FitFont("dozen leading", 4, 40);
        ShowLines(text, TextAlignment.Left, size);
        PreviewText.HorizontalAlignment = HorizontalAlignment.Left;
        PreviewFrame.BorderThickness = new Thickness(1);
        PreviewFrame.HorizontalAlignment = HorizontalAlignment.Left;
        PreviewFrame.VerticalAlignment = VerticalAlignment.Top;
        PreviewFrame.Margin = new Thickness(4, 8, 0, 0);
        PreviewFrame.Padding = new Thickness(8, 0, 8, 0);
        if (capHeight && TryPreviewTrimEdges(text, size, out double top, out double bottom))
            PreviewText.Margin = new Thickness(0, -top, 0, -bottom);
    }

    private void ShowList(string list)
    {
        string items = list switch
        {
            "numbered" => "1. Brown fox\n2. Lazy dog",
            "bullet" => "• Brown fox\n• Lazy dog",
            _ => "Brown fox\nLazy dog",
        };
        ShowLines($"The quick list:\n{items}", TextAlignment.Center, FitFont("The quick list:", 3));
    }

    private void ShowTruncate(bool on)
    {
        ShowLines(on ? "The lazy do..." : "The lazy dog\ndoes not\njump.", TextAlignment.Left, FitFont(on ? "The lazy do..." : "The lazy dog", on ? 1 : 3));
        PreviewText.HorizontalAlignment = HorizontalAlignment.Left;
        PreviewFrame.BorderThickness = new Thickness(1);
        PreviewFrame.Padding = new Thickness(8, 2, 8, 2);
        PreviewFrame.HorizontalAlignment = HorizontalAlignment.Center;
        PreviewFrame.VerticalAlignment = VerticalAlignment.Center;
        PreviewFrame.Margin = new Thickness(0);
    }

    private void ShowWrap(string style)
    {
        string text = style switch
        {
            "Pretty" => "The quick brown fox\njumped over a\nlazy dog.",
            "Balance" => "The quick brown\nfox jumped over\na lazy dog.",
            _ => "The quick brown fox\njumped over a lazy\ndog.",
        };
        string widest = style switch
        {
            "Pretty" => "The quick brown fox",
            "Balance" => "fox jumped over",
            _ => "jumped over a lazy",
        };
        ShowLines(text, TextAlignment.Center, FitFont(widest, 3));
    }

    private void ShowNumber(string position)
    {
        if (position == "superscript")
        {
            ShowLines("C⁸H¹⁰N⁴O²", TextAlignment.Center, 32);
            return;
        }

        if (position == "subscript")
        {
            ShowLines("H₂O", TextAlignment.Center, 40);
            return;
        }
    }

    private void ShowAxisPreview(string tag)
    {
        if (!_axes.TryGetValue(tag, out VariableFontAxis axis) || axis.Max <= axis.Min)
        {
            ShowPlaceholder();
            return;
        }

        int drawn = CurrentAxisWeight();
        bool optical = tag == "opsz";
        int count = optical ? 2 : 4;
        string glyph = optical ? "Ra" : "R";
        string gap = optical ? "      " : "   ";
        double size = optical ? 64 : 48;
        string family = string.IsNullOrWhiteSpace(_workspace?.SelectedTextFontFamily)
            ? "Segoe UI"
            : _workspace.SelectedTextFontFamily;
        var probe = new TextBlock
        {
            Text = glyph + string.Concat(Enumerable.Repeat(gap + glyph, count - 1)),
            FontFamily = new FontFamily(family),
            FontSize = size,
            FontWeight = new FontWeight((ushort)Math.Clamp(drawn, 1, 999)),
            TextWrapping = TextWrapping.NoWrap,
        };
        probe.Measure(new Windows.Foundation.Size(4000, 400));
        double target = ContentWidth() * 0.9;
        if (probe.DesiredSize.Width > target && probe.DesiredSize.Width > 1)
            size *= target / probe.DesiredSize.Width;

        size = Math.Clamp(size, 28, optical ? 72 : 56);
        UseSampleText(string.Empty, size, new FontWeight((ushort)Math.Clamp(drawn, 1, 999)), TextAlignment.Center, TextDecorations.None);
        PreviewText.Inlines.Clear();
        PreviewText.TextWrapping = TextWrapping.NoWrap;
        PreviewText.HorizontalAlignment = HorizontalAlignment.Center;
        for (int i = 0; i < count; i++)
        {
            double sample = axis.Min + ((axis.Max - axis.Min) * i / (count - 1d));
            ushort weight = tag == "wght"
                ? (ushort)Math.Clamp(Math.Round(sample), 1, 999)
                : (ushort)Math.Clamp(drawn, 1, 999);
            PreviewText.Inlines.Add(new Run
            {
                Text = i == 0 ? glyph : gap + glyph,
                FontWeight = new FontWeight(weight),
                FontSize = size,
            });
        }
    }

    private int CurrentAxisWeight()
    {
        if (_axes.TryGetValue("wght", out VariableFontAxis weight))
            return (int)Math.Round(AxisValue(weight));

        return _workspace?.SelectedTextStyle?.Contains("bold", StringComparison.OrdinalIgnoreCase) == true ? 700 : 400;
    }

    private void ShowDetail(string detail)
    {
        bool on = detail.EndsWith(":on", StringComparison.Ordinal);
        string kind = detail.Split(':')[0];
        if (kind.StartsWith("ss", StringComparison.Ordinal) && int.TryParse(kind[2..], out int set))
        {
            _setLabels.TryGetValue(set, out string? label);
            ShowSetSample(on, set, label ?? $"Stylistic set {set}");
            return;
        }

        switch (kind)
        {
            case "caseForms":
            case "calt":
            case "rclt":
                ShowLines("No preview available", TextAlignment.Center, FitFont("No preview available", 1));
                break;
            case "capitalSpacing":
                ShowLines("CHAPTER", TextAlignment.Center, FitFont("CHAPTER", 1));
                Typography.SetCapitalSpacing(PreviewText, on);
                break;
            case "figure":
                ShowLines("1234567890", TextAlignment.Center, FitFont("1234567890", 1));
                Typography.SetNumeralStyle(PreviewText, detail is "figure:pold" or "figure:told"
                    ? FontNumeralStyle.OldStyle
                    : detail == "figure:default"
                        ? FontNumeralStyle.Normal
                        : FontNumeralStyle.Lining);
                Typography.SetNumeralAlignment(PreviewText, detail is "figure:tlining" or "figure:told"
                    ? FontNumeralAlignment.Tabular
                    : detail is "figure:plining" or "figure:pold"
                        ? FontNumeralAlignment.Proportional
                        : FontNumeralAlignment.Normal);
                break;
            case "fraction":
                ShowLines("1/2 1/4 3/4 1/3\n2/3 1/8 3/8 5/8\n7/8 1/5", TextAlignment.Center, FitFont("1/2 1/4 3/4 1/3", 3));
                if (on)
                    Typography.SetFraction(PreviewText, FontFraction.Slashed);
                break;
            case "liga":
                ShowLines("fi fl", TextAlignment.Center, 40);
                Typography.SetStandardLigatures(PreviewText, on);
                break;
            case "dlig":
                ShowLines("ct st", TextAlignment.Center, 40);
                Typography.SetDiscretionaryLigatures(PreviewText, on);
                break;
            case "ordn":
                ShowLines("1st 2nd", TextAlignment.Center, 40);
                if (on)
                    Typography.SetVariants(PreviewText, FontVariants.Ordinal);
                break;
            case "zero":
                ShowLines("0", TextAlignment.Center, 48);
                Typography.SetSlashedZero(PreviewText, on);
                break;
            case "kern":
                ShowLines("LT VA LV TO\nAT Wo Ya Te\nY. r.", TextAlignment.Center, FitFont("LT VA LV TO", 3));
                Typography.SetKerning(PreviewText, on);
                break;
            case "hangPunct":
                ShowLines("“The quick brown fox\njumps over 17 lazy\ndogs.”", TextAlignment.Left, FitFont("“The quick brown fox", 3));
                break;
            case "hangList":
                ShowLines("The quick list:\n• Brown fox\n• Lazy dog", TextAlignment.Left, FitFont("The quick list:", 3));
                break;
            case "fina":
            case "init":
            case "isol":
            case "medi":
                ShowLines("ه", TextAlignment.Center, 48);
                break;
            case "salt":
                ShowSetSample(on, 0, "Stylistic alternates");
                break;
        }
    }

    private void ShowSetSample(bool on, int set, string label)
    {
        string? named = NamedGlyph(label);
        string sample = named ?? "0123456789\nAa & ! ?";
        string widest = named ?? "0123456789";
        ShowLines(sample, TextAlignment.Center, FitFont(widest, named is null ? 2 : 1));
        if (on && set is >= 1 and <= 20)
            StylisticSetSetters[set - 1](PreviewText, true);
        if (on && set == 0)
            Typography.SetStylisticAlternates(PreviewText, 1);
    }

    private static string? NamedGlyph(string label)
    {
        string name = label.ToLowerInvariant();
        if (name.Contains("six") && name.Contains("nine"))
            return "69";
        if (name.Contains("four"))
            return "4";
        if (name.Contains("zero"))
            return "0";
        if (name.Contains("ampersand"))
            return "&";
        if (name.Contains("digit one") || name.Contains("figure one"))
            return "1";
        return null;
    }

    private void ShowLines(string text, TextAlignment alignment, double size)
    {
        UseSampleText(text, size, new FontWeight(700), alignment, TextDecorations.None);
        PreviewText.TextWrapping = TextWrapping.NoWrap;
        PreviewText.HorizontalAlignment = HorizontalAlignment.Center;
    }

    private double FitFont(string widestLine, int lineCount, double reservedHeight = 0)
    {
        double target = ContentWidth() * 0.94;
        const double probe = 22;
        double width = MeasureSampleWidth(widestLine, probe, new FontWeight(700));
        if (width < 1)
            width = Math.Max(1, widestLine.Length * probe * 0.55);

        double size = probe * target / width;
        double max = Math.Max(12, (ContentHeight() - reservedHeight) / (lineCount * 1.22));
        return Math.Clamp(Math.Min(size, max), 13, 36);
    }

    private double ContentWidth()
    {
        double width = PreviewHost.ActualWidth - PreviewHost.Padding.Left - PreviewHost.Padding.Right;
        return width > 40 ? width : 220;
    }

    private double ContentHeight()
    {
        double height = PreviewHost.ActualHeight - PreviewHost.Padding.Top - PreviewHost.Padding.Bottom;
        return height > 40 ? height : 120;
    }

    private static bool TryPreviewTrimEdges(string text, double size, out double top, out double bottom)
    {
        top = 0;
        bottom = 0;
        try
        {
            var format = new CanvasTextFormat
            {
                FontFamily = "Segoe UI",
                FontSize = (float)size,
                FontWeight = new FontWeight(700),
                WordWrapping = CanvasWordWrapping.NoWrap,
            };
            using CanvasTextLayout layout = new(CanvasDevice.GetSharedDevice(), text, format, 4000, 4000);
            if (!SceneTextTypePaint.TryMeasureCapTrim(layout, format, out VerticalTrimPolicy.Edges edges))
                return false;

            top = edges.Top;
            bottom = edges.Bottom;
            return top > 0.5 || bottom > 0.5;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static double MeasureSampleWidth(string text, double size, FontWeight weight)
    {
        var probe = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = size,
            FontWeight = weight,
            TextWrapping = TextWrapping.NoWrap,
        };
        probe.Measure(new Windows.Foundation.Size(4000, 400));
        return probe.DesiredSize.Width;
    }

    private void ShowUnderlineEditorPreview()
    {
        if (_hoverStrike == true)
        {
            ShowPangramLines(underline: false, strike: true);
            return;
        }

        ShowPangramLines(underline: true, strike: false);
    }

    private void ShowPangramLines(bool underline, bool strike)
    {
        PreviewText.Visibility = Visibility.Collapsed;
        PreviewFrame.BorderThickness = new Thickness(0);
        PreviewFrame.Padding = new Thickness(0);
        PreviewUnderline.Visibility = Visibility.Collapsed;
        PreviewDotted.Visibility = Visibility.Visible;
        PreviewDotted.Children.Clear();
        double size = FitFont("The quick brown", 3);
        var weight = new FontWeight(700);
        Brush ink = PreviewInk();
        string style = PreviewUnderlineStyle();
        bool skipInk = PreviewSkipInk();
        SceneTextTypePaint.FontDecoration decoration = PreviewDecoration(size, weight);
        foreach (string lineText in new[] { "The quick brown", "fox jumps over", "17 lazy dogs." })
        {
            double width = Math.Max(8, MeasureSampleWidth(lineText, size, weight));
            var row = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 1) };
            var lineHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            lineHost.Children.Add(new TextBlock
            {
                Text = lineText,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = size,
                FontWeight = weight,
                Foreground = ink,
            });
            if (strike)
                lineHost.Children.Add(StrikeRule(width, size, decoration, ink));

            row.Children.Add(lineHost);
            if (underline)
            {
                foreach ((double start, double end) in PreviewUnderlineSegments(lineText, width, size, weight, skipInk, decoration))
                    row.Children.Add(UnderlineRule(start, end, size, style, decoration, ink));
            }

            PreviewDotted.Children.Add(row);
        }
    }

    private string PreviewUnderlineStyle() =>
        _hoverUnderlineStyle ?? _workspace?.SelectedUnderlineStyle ?? "Solid";

    private bool PreviewSkipInk() =>
        _hoverSkipInk ?? _workspace?.IsUnderlineSkipInk == true;

    private static SceneTextTypePaint.FontDecoration PreviewDecoration(double size, FontWeight weight)
    {
        using var format = new CanvasTextFormat
        {
            FontFamily = "Segoe UI",
            FontSize = (float)size,
            FontWeight = weight,
        };
        return SceneTextTypePaint.DecorationFor(format);
    }

    private static Microsoft.UI.Xaml.Shapes.Line StrikeRule(
        double width,
        double size,
        SceneTextTypePaint.FontDecoration decoration,
        Brush ink)
    {
        double baseline = size * 0.8;
        try
        {
            using var format = new CanvasTextFormat
            {
                FontFamily = "Segoe UI",
                FontSize = (float)size,
                FontWeight = new FontWeight(700),
            };
            using var layout = new CanvasTextLayout(CanvasDevice.GetSharedDevice(), "Ag", format, 1000, 1000);
            if (layout.LineMetrics.Length > 0)
                baseline = layout.LineMetrics[0].Baseline;
        }
        catch (Exception)
        {
            baseline = size * 0.8;
        }

        double thickness = Math.Max(0.75, decoration.StrikeThickness);
        double center = baseline - decoration.StrikeTop + (thickness / 2d);
        return new Microsoft.UI.Xaml.Shapes.Line
        {
            X1 = 0,
            X2 = width,
            Y1 = 0,
            Y2 = 0,
            Stroke = ink,
            StrokeThickness = thickness,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, center, 0, 0),
        };
    }

    private UIElement UnderlineRule(
        double start,
        double end,
        double size,
        string style,
        SceneTextTypePaint.FontDecoration decoration,
        Brush ink)
    {
        double thickness = Math.Max(
            0.75,
            SceneTextTypePaint.UnderlineThicknessPixels(_workspace?.SelectedUnderlineThickness ?? 0, size, decoration));
        double top = SceneTextTypePaint.UnderlineTopPixels(_workspace?.SelectedUnderlineOffset ?? 0, size, decoration);
        double pull = decoration.Descent - (top + (thickness / 2d));
        var margin = new Thickness(0, -pull, 0, 0);
        Brush stroke = ink;
        bool wavy = string.Equals(style, "Wavy", StringComparison.OrdinalIgnoreCase);
        bool dotted = string.Equals(style, "Dotted", StringComparison.OrdinalIgnoreCase);
        if (wavy)
        {
            var wave = new Microsoft.UI.Xaml.Shapes.Polyline
            {
                Points = WavePoints(start, end, thickness),
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Margin = margin,
            };
            return wave;
        }

        var rule = new Microsoft.UI.Xaml.Shapes.Line
        {
            X1 = start,
            X2 = end,
            Y1 = 1,
            Y2 = 1,
            Stroke = stroke,
            StrokeThickness = thickness,
            Margin = margin,
        };
        if (dotted)
        {
            rule.StrokeDashArray = new DoubleCollection { 0, 2 };
            rule.StrokeDashCap = PenLineCap.Round;
            rule.StrokeStartLineCap = PenLineCap.Round;
            rule.StrokeEndLineCap = PenLineCap.Round;
        }

        return rule;
    }

    private static PointCollection WavePoints(double start, double end, double thickness)
    {
        var points = new PointCollection();
        const double step = 4;
        points.Add(new Windows.Foundation.Point(start, 1 + WaveOffset(start, thickness)));
        double first = Math.Ceiling(start / step) * step;
        if (first <= start)
            first += step;

        for (double cursor = first; cursor <= end; cursor += step)
            points.Add(new Windows.Foundation.Point(cursor, 1 + WaveOffset(cursor, thickness)));

        if (points.Count == 0 || Math.Abs(points[^1].X - end) > 0.5)
            points.Add(new Windows.Foundation.Point(end, 1 + WaveOffset(end, thickness)));

        return points;
    }

    private static double WaveOffset(double along, double thickness)
    {
        const double step = 4;
        int index = (int)Math.Round(along / step);
        if (index <= 0)
            return 0;

        return index % 2 == 0 ? thickness : -thickness;
    }

    private IReadOnlyList<(double Start, double End)> PreviewUnderlineSegments(
        string lineText,
        double width,
        double size,
        FontWeight weight,
        bool skipInk,
        SceneTextTypePaint.FontDecoration decoration)
    {
        if (!skipInk || _workspace is null || width <= 1)
            return ((double Start, double End)[])[(0, width)];

        try
        {
            using var format = new CanvasTextFormat
            {
                FontFamily = "Segoe UI",
                FontSize = (float)size,
                FontWeight = weight,
            };
            using var layout = new CanvasTextLayout(CanvasDevice.GetSharedDevice(), lineText, format, 10_000f, 10_000f);
            if (layout.LineMetrics.Length == 0)
                return ((double Start, double End)[])[(0, width)];

            float layoutWidth = Math.Max(1f, (float)layout.LayoutBounds.Width);
            float thickness = (float)SceneTextTypePaint.UnderlineThicknessPixels(_workspace.SelectedUnderlineThickness, size, decoration);
            float top = layout.LineMetrics[0].Baseline
                + (float)SceneTextTypePaint.UnderlineTopPixels(_workspace.SelectedUnderlineOffset, size, decoration);
            float gap = Math.Max(1f, (float)size * 0.06f);
            IReadOnlyList<SceneTextTypePaint.SkipSpan> skips = SceneTextTypePaint.SkipCrossings(
                layout,
                top,
                thickness,
                gap,
                0,
                layoutWidth);
            if (skips.Count == 0)
                return ((double Start, double End)[])[(0, width)];

            double scale = width / layoutWidth;
            var pieces = new List<(double Start, double End)>();
            double cursor = 0;
            foreach (SceneTextTypePaint.SkipSpan skip in skips)
            {
                double start = Math.Clamp(skip.Start * scale, 0, width);
                double end = Math.Clamp(skip.End * scale, 0, width);
                if (start > cursor + 0.5)
                    pieces.Add((cursor, start));

                cursor = Math.Max(cursor, end);
            }

            if (width > cursor + 0.5)
                pieces.Add((cursor, width));

            return pieces.Count == 0 ? [(0, width)] : pieces;
        }
        catch (Exception)
        {
            return ((double Start, double End)[])[(0, width)];
        }
    }

    private void ResetSampleTypography()
    {
        Typography.SetCapitals(PreviewText, FontCapitals.Normal);
        Typography.SetCapitalSpacing(PreviewText, false);
        Typography.SetCaseSensitiveForms(PreviewText, false);
        Typography.SetNumeralStyle(PreviewText, FontNumeralStyle.Normal);
        Typography.SetNumeralAlignment(PreviewText, FontNumeralAlignment.Normal);
        Typography.SetFraction(PreviewText, FontFraction.Normal);
        Typography.SetVariants(PreviewText, FontVariants.Normal);
        Typography.SetStandardLigatures(PreviewText, true);
        Typography.SetDiscretionaryLigatures(PreviewText, false);
        Typography.SetContextualAlternates(PreviewText, true);
        Typography.SetStylisticAlternates(PreviewText, 0);
        Typography.SetKerning(PreviewText, true);
        Typography.SetSlashedZero(PreviewText, false);
        foreach (Action<DependencyObject, bool> set in StylisticSetSetters)
            set(PreviewText, false);
    }

    private void RebuildOpenTypeSections()
    {
        if (OpenTypeHost is null || _workspace is null)
            return;

        string family = _workspace.SelectedTextFontFamily ?? string.Empty;
        string styleName = _workspace.SelectedTextStyle ?? string.Empty;
        bool italic = styleName.Contains("italic", StringComparison.OrdinalIgnoreCase);
        int weight = styleName.Contains("bold", StringComparison.OrdinalIgnoreCase) ? 700 : 400;
        string key = $"{family}|{weight}|{(italic ? 1 : 0)}";
        OpenTypeFaceFeatures face = OpenTypeFaceFeatures.For(family, weight, italic);
        ApplyFixedRowVisibility(face);
        if (key == _faceKey)
        {
            SyncFeatureChecks();
            return;
        }

        _faceKey = key;
        _setLabels.Clear();
        _featureRows.Clear();
        OpenTypeHost.Children.Clear();

        AddGroup(face, "Letterforms",
        [
            ("liga", "Ligatures"),
            ("dlig", "Rare ligatures"),
            ("calt", "Contextual alternates"),
            ("rclt", "Required contextual alternates"),
            ("ordn", "Ordinals"),
        ]);
        AddStylisticSets(face);
        AddGroup(face, "Horizontal spacing", [("kern", "Kerning pairs")]);
        AddGroup(face, "Character variants", [("zero", "Slashed zero")]);
        AddGroup(face, "More features",
        [
            ("fina", "Terminal forms"),
            ("init", "Initial forms"),
            ("isol", "Isolated forms"),
            ("medi", "Medial forms"),
        ]);
        SyncFeatureChecks();
    }

    private void ApplyFixedRowVisibility(OpenTypeFaceFeatures face)
    {
        CaseSensitiveRow.Visibility = face.Has("case") ? Visibility.Visible : Visibility.Collapsed;
        CapitalSpacingRow.Visibility = face.Has("cpsp") ? Visibility.Visible : Visibility.Collapsed;
        FractionsRow.Visibility = face.Has("frac") ? Visibility.Visible : Visibility.Collapsed;
        bool lining = face.Has("lnum") || face.Has("pnum");
        bool oldStyle = face.Has("onum");
        bool tabular = face.Has("tnum");
        FigureProportionalLiningButton.Visibility = lining ? Visibility.Visible : Visibility.Collapsed;
        FigureProportionalOldStyleButton.Visibility = oldStyle ? Visibility.Visible : Visibility.Collapsed;
        FigureTabularLiningButton.Visibility = tabular ? Visibility.Visible : Visibility.Collapsed;
        FigureTabularOldStyleButton.Visibility = tabular && oldStyle ? Visibility.Visible : Visibility.Collapsed;
        FigureStyleRow.Visibility = lining || oldStyle || tabular ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddStylisticSets(OpenTypeFaceFeatures face)
    {
        var rows = new List<(string Tag, string Label)>();
        if (face.Has("salt"))
            rows.Add(("salt", "Stylistic alternates"));

        foreach (StylisticSetFeature set in face.StylisticSets)
        {
            _setLabels[set.Index] = set.Label;
            rows.Add(($"ss{set.Index}", set.Label));
        }

        if (rows.Count == 0)
            return;

        AddSection("Stylistic sets");
        foreach ((string tag, string label) in rows)
            AddFeatureRow(tag, label);
    }

    private void AddGroup(OpenTypeFaceFeatures face, string title, (string Tag, string Label)[] rows)
    {
        var present = new List<(string Tag, string Label)>();
        foreach ((string tag, string label) in rows)
        {
            if (face.Has(tag))
                present.Add((tag, label));
        }

        if (present.Count == 0)
            return;

        AddSection(title);
        foreach ((string tag, string label) in present)
            AddFeatureRow(tag, label);
    }

    private void AddSection(string title)
    {
        OpenTypeHost.Children.Add(new Border
        {
            Height = 1,
            Background = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
        });
        Style? titleStyle = Resources["TypeSectionTitleStyle"] as Style;
        OpenTypeHost.Children.Add(new TextBlock { Text = title, Style = titleStyle });
    }

    private void AddFeatureRow(string tag, string label)
    {
        Style? rowStyle = Application.Current.Resources["EditorStrokeSettingsLabeledRowStyle"] as Style;
        Style? labelStyle = Application.Current.Resources["EditorInspectorRowLabelStyle"] as Style;
        Style? buttonStyle = (Style)Resources["ExclusiveTypeOptionButtonStyle"];
        var row = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        if (rowStyle is not null)
            row.Style = rowStyle;

        var caption = new TextBlock { Text = label, Style = labelStyle, TextWrapping = TextWrapping.Wrap };
        var cluster = new Grid { ColumnSpacing = 4, HorizontalAlignment = HorizontalAlignment.Right };
        cluster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        cluster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        var off = new ToggleButton { Content = "—", Style = buttonStyle };
        var on = new ToggleButton
        {
            Style = buttonStyle,
            Content = new FontIcon
            {
                FontFamily = (FontFamily)Application.Current.Resources["SymbolThemeFontFamily"],
                FontSize = 12,
                Glyph = "\uE73E",
            },
        };
        AutomationProperties.SetName(off, $"{label} off");
        AutomationProperties.SetName(on, label);
        ExclusiveSelection.SetLock(off, true);
        ExclusiveSelection.SetLock(on, true);
        Grid.SetColumn(on, 1);
        cluster.Children.Add(off);
        cluster.Children.Add(on);
        Grid.SetColumn(cluster, 1);
        row.Children.Add(caption);
        row.Children.Add(cluster);
        OpenTypeHost.Children.Add(row);
        _featureRows.Add((tag, off, on));
        string captured = tag;
        off.Click += (_, _) => ApplyFeature(captured, false);
        on.Click += (_, _) => ApplyFeature(captured, true);
        Hook(off, () => _hoverDetail = $"{captured}:off");
        Hook(on, () => _hoverDetail = $"{captured}:on");
    }

    private void ApplyFeature(string tag, bool enabled)
    {
        if (_workspace is null)
            return;

        if (tag.StartsWith("ss", StringComparison.Ordinal) && int.TryParse(tag[2..], out int set))
            _workspace.ApplyStylisticSet(set, enabled);
        else
            _workspace.ApplyOpenType(tag, enabled);

        SyncFeatureChecks();
    }

    private void SyncFeatureChecks()
    {
        if (_workspace is null)
            return;

        foreach ((string tag, ToggleButton off, ToggleButton on) in _featureRows)
        {
            bool enabled = tag.StartsWith("ss", StringComparison.Ordinal) && int.TryParse(tag[2..], out int set)
                ? _workspace.StylisticSetEnabled(set)
                : _workspace.OpenTypeEnabled(tag);
            off.IsChecked = !enabled;
            on.IsChecked = enabled;
        }
    }

    private void UseSampleText(string text, double size, FontWeight weight, TextAlignment alignment, TextDecorations decorations)
    {
        PreviewDotted.Visibility = Visibility.Collapsed;
        PreviewText.Visibility = Visibility.Visible;
        PreviewText.Text = text;
        string family = _workspace?.SelectedTextFontFamily ?? string.Empty;
        PreviewText.FontFamily = new FontFamily(string.IsNullOrWhiteSpace(family) ? "Segoe UI" : family);
        PreviewText.FontSize = size;
        PreviewText.FontWeight = weight;
        PreviewText.FontStyle = FontStyle.Normal;
        PreviewText.Foreground = PreviewInk();
        PreviewText.TextAlignment = alignment;
        PreviewText.TextDecorations = decorations;
        PreviewText.TextWrapping = TextWrapping.WrapWholeWords;
        PreviewText.TextTrimming = TextTrimming.None;
        PreviewText.MaxLines = 0;
        PreviewText.LineHeight = 0;
        PreviewText.LineStackingStrategy = LineStackingStrategy.MaxHeight;
        PreviewText.ClearValue(FrameworkElement.WidthProperty);
        PreviewText.ClearValue(FrameworkElement.MarginProperty);
        PreviewText.MaxWidth = double.PositiveInfinity;
        PreviewText.HorizontalAlignment = HorizontalAlignment.Stretch;
        PreviewFrame.BorderThickness = new Thickness(0);
        PreviewFrame.Padding = new Thickness(0);
        PreviewFrame.Margin = new Thickness(0);
        PreviewFrame.HorizontalAlignment = HorizontalAlignment.Stretch;
        PreviewFrame.VerticalAlignment = VerticalAlignment.Center;
        ResetSampleTypography();
        if (UnderlinePage?.Visibility != Visibility.Visible)
            PreviewUnderline.Visibility = Visibility.Collapsed;
    }

    private void WrapStyleBox_DropDownOpened(object sender, object e)
    {
        _hoverOwner = WrapStyleBox;
        ClearHover();
        _hoverWrap = _workspace?.SelectedWrapStyle ?? "Auto";
        RefreshPreview();
        WrapStyleBox.DispatcherQueue.TryEnqueue(HookWrapItems);
    }

    private void WrapStyleBox_DropDownClosed(object sender, object e)
    {
        if (!ReferenceEquals(_hoverOwner, WrapStyleBox))
            return;

        _hoverOwner = null;
        ClearHover();
        RefreshPreview();
    }

    private void HookWrapItems()
    {
        if (WrapStyleBox?.Items is null)
            return;

        foreach (object item in WrapStyleBox.Items)
        {
            if (WrapStyleBox.ContainerFromItem(item) is not ComboBoxItem container)
                continue;

            container.PointerEntered -= WrapItem_PointerEntered;
            container.PointerEntered += WrapItem_PointerEntered;
        }
    }

    private void WrapItem_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (sender is not ComboBoxItem item)
            return;

        _hoverWrap = item.Content as string ?? "Auto";
        RefreshPreview();
    }

    private static Brush Brush(string key) =>
        Application.Current.Resources.TryGetValue(key, out object? value) && value is Brush brush
            ? brush
            : new SolidColorBrush(Microsoft.UI.Colors.Black);

    private int _sliderSyncDepth;
    private bool _slidersLive;
    private bool _refreshQueued;
    private int _commitDepth;

    private static Brush PreviewInk() => Brush("TextFillColorSecondaryBrush");

    private void SyncSliders()
    {
        if (_workspace is null || ThicknessSlider is null || OffsetSlider is null)
            return;

        _sliderSyncDepth++;
        try
        {
            SceneTextTypePaint.FontDecoration decoration = SelectedDecoration();
            float fontSize = SelectedDecorationSize();
            SetSlider(
                ThicknessSlider,
                _workspace.SelectedUnderlineThickness > 0
                    ? _workspace.SelectedUnderlineThickness
                    : SceneTextTypePaint.AutoThicknessPercent(decoration, fontSize));
            SetSlider(
                OffsetSlider,
                Math.Abs(_workspace.SelectedUnderlineOffset) < 0.01
                    ? SceneTextTypePaint.AutoOffsetPercent(decoration, fontSize)
                    : _workspace.SelectedUnderlineOffset);
        }
        finally
        {
            _sliderSyncDepth--;
            _slidersLive = true;
        }

        SyncAutoInputs();
    }

    private static void SetSlider(Slider slider, double value)
    {
        double snapped = Math.Clamp(Math.Round(value), slider.Minimum, slider.Maximum);
        if (Math.Abs(slider.Value - snapped) >= 0.001)
            slider.Value = snapped;
    }

    private void SyncAutoInputs()
    {
        if (_workspace is null)
            return;

        if (_commitDepth > 0)
            return;

        if (ThicknessInput is not null && ThicknessInput.FocusState == FocusState.Unfocused)
            AssignInputText(ThicknessInput, _workspace.UnderlineThicknessLabel);

        if (OffsetInput is not null && OffsetInput.FocusState == FocusState.Unfocused)
            AssignInputText(OffsetInput, _workspace.UnderlineOffsetLabel);
    }

    private void AutoValueInput_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        VirtualKey key = e.OriginalKey is VirtualKey.Up or VirtualKey.Down ? e.OriginalKey : e.Key;
        if (key is not (VirtualKey.Up or VirtualKey.Down))
            return;

        e.Handled = true;
        double step = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down)
            ? 10
            : 1;
        double delta = key == VirtualKey.Up ? step : -step;
        if (ReferenceEquals(sender, ThicknessInput))
            StepThickness(delta);
        else if (ReferenceEquals(sender, OffsetInput))
            StepOffset(delta);
    }

    private void AutoValueInput_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;

        e.Handled = true;
        if (ReferenceEquals(sender, ThicknessInput))
            CommitThicknessInput();
        else if (ReferenceEquals(sender, OffsetInput))
            CommitOffsetInput();
    }

    private void ThicknessInput_GotFocus(object sender, RoutedEventArgs e)
    {
        if (_workspace is null || ThicknessInput is null)
            return;

        if (_workspace.SelectedUnderlineThickness <= 0)
        {
            ThicknessInput.PlaceholderText = AutoPercentLabel(thickness: true);
            ThicknessInput.Text = string.Empty;
        }
        else
        {
            ThicknessInput.PlaceholderText = string.Empty;
        }
    }

    private void OffsetInput_GotFocus(object sender, RoutedEventArgs e)
    {
        if (_workspace is null || OffsetInput is null)
            return;

        if (Math.Abs(_workspace.SelectedUnderlineOffset) < 0.01)
        {
            OffsetInput.PlaceholderText = AutoPercentLabel(thickness: false);
            OffsetInput.Text = string.Empty;
        }
        else
        {
            OffsetInput.PlaceholderText = string.Empty;
        }
    }

    private void ThicknessInput_LostFocus(object sender, RoutedEventArgs e) => CommitThicknessInput();

    private void OffsetInput_LostFocus(object sender, RoutedEventArgs e) => CommitOffsetInput();

    private void CommitThicknessInput()
    {
        if (_commitDepth > 0 || _workspace is null || ThicknessInput is null)
            return;

        _commitDepth++;
        try
        {
            if (TryParseAutoNumber(ThicknessInput.Text, 1, 100, out double value))
                _workspace.SelectedUnderlineThickness = value;

            AssignInputText(ThicknessInput, _workspace.UnderlineThicknessLabel);
        }
        finally
        {
            _commitDepth--;
        }
    }

    private void CommitOffsetInput()
    {
        if (_commitDepth > 0 || _workspace is null || OffsetInput is null)
            return;

        _commitDepth++;
        try
        {
            if (TryParseAutoNumber(OffsetInput.Text, -100, 100, out double value))
                _workspace.SelectedUnderlineOffset = value;

            AssignInputText(OffsetInput, _workspace.UnderlineOffsetLabel);
        }
        finally
        {
            _commitDepth--;
        }
    }

    private static void AssignInputText(TextBox input, string label)
    {
        if (!string.Equals(input.Text, label, StringComparison.Ordinal))
            input.Text = label;
    }

    private static bool TryParseAutoNumber(string? text, double minimum, double maximum, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim().TrimEnd('%').Trim();
        if (trimmed.Equals("auto", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed)
            && !double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
        {
            return false;
        }

        if (Math.Abs(parsed) < 0.0001)
            return true;

        value = Math.Clamp(parsed, minimum, maximum);
        return true;
    }

    private void StepThickness(double delta)
    {
        if (_workspace is null || ThicknessInput is null)
            return;

        double start = StepStart(ThicknessInput.Text, _workspace.SelectedUnderlineThickness, SceneTextTypePaint.AutoThicknessPercent(SelectedDecoration(), SelectedDecorationSize()));
        double next = Math.Clamp(start + delta, 1, 100);
        _workspace.SelectedUnderlineThickness = next;
        ThicknessInput.PlaceholderText = string.Empty;
        ThicknessInput.Text = _workspace.UnderlineThicknessLabel;
    }

    private void StepOffset(double delta)
    {
        if (_workspace is null || OffsetInput is null)
            return;

        double start = StepStart(OffsetInput.Text, _workspace.SelectedUnderlineOffset, SceneTextTypePaint.AutoOffsetPercent(SelectedDecoration(), SelectedDecorationSize()));
        double next = Math.Clamp(start + delta, -100, 100);
        _workspace.SelectedUnderlineOffset = next;
        OffsetInput.PlaceholderText = string.Empty;
        OffsetInput.Text = _workspace.UnderlineOffsetLabel;
    }

    private bool AcceptSliderEdit() => _slidersLive && _sliderSyncDepth == 0;

    private bool IsParkedAuto(double sliderValue, bool thickness)
    {
        if (_workspace is null)
            return true;

        bool storedIsAuto = thickness
            ? _workspace.SelectedUnderlineThickness <= 0
            : Math.Abs(_workspace.SelectedUnderlineOffset) < 0.01;
        if (!storedIsAuto)
            return false;

        SceneTextTypePaint.FontDecoration decoration = SelectedDecoration();
        float size = SelectedDecorationSize();
        double auto = thickness
            ? SceneTextTypePaint.AutoThicknessPercent(decoration, size)
            : SceneTextTypePaint.AutoOffsetPercent(decoration, size);
        return Math.Abs(sliderValue - Math.Round(auto)) < 0.001;
    }

    private SceneTextTypePaint.FontDecoration SelectedDecoration()
    {
        float size = SelectedDecorationSize();
        string family = string.IsNullOrWhiteSpace(_workspace?.SelectedTextFontFamily)
            ? "Segoe UI"
            : _workspace.SelectedTextFontFamily;
        string style = _workspace?.SelectedTextStyle ?? "Regular";
        using var format = new CanvasTextFormat
        {
            FontFamily = family,
            FontSize = size,
            FontWeight = new FontWeight((ushort)(style.Contains("Bold", StringComparison.Ordinal) ? 700 : 400)),
            FontStyle = style.Contains("Italic", StringComparison.Ordinal) ? FontStyle.Italic : FontStyle.Normal,
        };
        return SceneTextTypePaint.DecorationFor(format);
    }

    private float SelectedDecorationSize() =>
        (float)Math.Max(1, _workspace?.SelectedTextFontSize ?? 72);

    private string AutoPercentLabel(bool thickness)
    {
        SceneTextTypePaint.FontDecoration decoration = SelectedDecoration();
        float size = SelectedDecorationSize();
        double percent = thickness
            ? SceneTextTypePaint.AutoThicknessPercent(decoration, size)
            : SceneTextTypePaint.AutoOffsetPercent(decoration, size);
        return percent.ToString("0.##", CultureInfo.CurrentCulture) + "%";
    }

    private static double StepStart(string? text, double stored, double autoStart)
    {
        if (TryParseAutoNumber(text, double.MinValue, double.MaxValue, out double typed) && Math.Abs(typed) >= 0.0001)
            return typed;

        return Math.Abs(stored) < 0.0001 ? autoStart : stored;
    }

    private void ThicknessSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (!AcceptSliderEdit() || _workspace is null || IsParkedAuto(e.NewValue, thickness: true))
            return;

        _workspace.SelectedUnderlineThickness = e.NewValue;
        if (ThicknessInput is not null)
            ThicknessInput.Text = _workspace.UnderlineThicknessLabel;
    }

    private void OffsetSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (!AcceptSliderEdit() || _workspace is null || IsParkedAuto(e.NewValue, thickness: false))
            return;

        _workspace.SelectedUnderlineOffset = e.NewValue;
        if (OffsetInput is not null)
            OffsetInput.Text = _workspace.UnderlineOffsetLabel;
    }

    private void UnderlineColorFlyout_Opening(object sender, object e)
    {
        if (_workspace is null || UnderlineColorEditor is null)
            return;

        UnderlineColorEditor.ShowKindTabs = true;
        UnderlineColorEditor.AllowImageKind = true;
        PushUnderlineEditor(keepSeedOpen: true);
        UnderlineColorEditor.LivePreviewColor = OnUnderlineColorPreview;
    }

    private void UnderlineColorFlyout_Opened(object sender, object e)
        => UnderlineColorEditor?.EndSwatchSeed();

    private void UnderlineColorFlyout_Closed(object sender, object e)
    {
        if (UnderlineColorEditor is not null)
            UnderlineColorEditor.LivePreviewColor = null;
    }

    private void UnderlineColorEditor_CloseRequested(object sender, EventArgs e)
        => UnderlineColorFlyout?.Hide();

    private void ResetColor_Click(object sender, RoutedEventArgs e)
    {
        if (_workspace is null)
            return;

        _workspace.ClearUnderlineFill();
        PushUnderlineEditor();
    }

    private void OnUnderlineColorPreview(Windows.UI.Color color)
    {
        if (_workspace is null || _seedingUnderline)
            return;

        _workspace.SetUnderlineSolidColor(
            $"#{color.R:X2}{color.G:X2}{color.B:X2}",
            color.A / 255d);
    }

    private void OnUnderlinePaintKindChanged(DependencyObject sender, DependencyProperty property)
    {
        if (_seedingUnderline || _workspace is null || UnderlineColorEditor is null)
            return;

        string kind = UnderlineColorEditor.PaintKind ?? "solid";
        if (string.Equals(kind, _workspace.UnderlinePaintKind, StringComparison.OrdinalIgnoreCase))
            return;

        _workspace.SetUnderlinePaintKind(kind, UnderlineColorEditor.ColorText);
        PushUnderlineEditor();
    }

    private void OnUnderlineStopIndexChanged(DependencyObject sender, DependencyProperty property)
    {
        if (_seedingUnderline || _workspace is null || UnderlineColorEditor is null)
            return;

        _workspace.UnderlineSelectedStopIndex = UnderlineColorEditor.SelectedStopIndex;
    }

    private void UnderlineColorEditor_AddGradientStopRequested(object sender, EventArgs e)
    {
        _workspace?.AddUnderlineGradientStop();
        PushUnderlineEditor();
    }

    private void UnderlineColorEditor_AddGradientStopAtRequested(object sender, double position)
    {
        _workspace?.AddUnderlineGradientStop(position);
        PushUnderlineEditor();
    }

    private void UnderlineColorEditor_ReverseGradientRequested(object sender, EventArgs e)
    {
        _workspace?.ReverseUnderlineGradient();
        PushUnderlineEditor();
    }

    private void UnderlineColorEditor_RotateGradientRequested(object sender, EventArgs e)
    {
        _workspace?.RotateUnderlineGradient();
        PushUnderlineEditor();
    }

    private void UnderlineColorEditor_RemoveGradientStopRequested(object sender, int stopIndex)
    {
        _workspace?.RemoveUnderlineGradientStop(stopIndex);
        PushUnderlineEditor();
    }

    private void UnderlineColorEditor_GradientStopPositionChanged(object sender, (int Index, double Position) e) =>
        _workspace?.SetUnderlineGradientStopPosition(e.Index, e.Position);

    private void UnderlineColorEditor_GradientStopOpacityChanged(object sender, (int Index, double Opacity) e) =>
        _workspace?.SetUnderlineGradientStopOpacity(e.Index, e.Opacity);

    private void UnderlineColorEditor_GradientStopHexChanged(object sender, (int Index, string Hex) e) =>
        _workspace?.SetUnderlineGradientStopColor(e.Index, e.Hex);

    private async void UnderlineColorEditor_PickImageRequested(object sender, EventArgs e)
    {
        if (_workspace is null)
            return;

        await _workspace.PickUnderlineImageAsync(UnderlineColorEditor?.ColorText).ConfigureAwait(true);
        PushUnderlineEditor();
    }

    private void PushUnderlineEditor(bool keepSeedOpen = false)
    {
        if (_workspace is null || UnderlineColorEditor is null)
            return;

        _seedingUnderline = true;
        UnderlineColorEditor.BeginSwatchSeed();
        try
        {
            UnderlineColorEditor.PaintKind = _workspace.UnderlinePaintKind;
            UnderlineColorEditor.ColorText = _workspace.UnderlineEditorColor;
            UnderlineColorEditor.PaintOpacity = _workspace.UnderlinePaintOpacity;
            UnderlineColorEditor.GradientAngle = _workspace.UnderlineGradientAngle;
            UnderlineColorEditor.GradientStopItems = _workspace.UnderlineGradientStops.ToList();
            UnderlineColorEditor.ImageLabel = _workspace.UnderlineImageLabel;
            UnderlineColorEditor.SelectedStopIndex = _workspace.UnderlineSelectedStopIndex;
            UnderlineColorEditor.SynchronizeFromBoundValues();
        }
        finally
        {
            _seedingUnderline = false;
            if (!keepSeedOpen)
                UnderlineColorEditor.EndSwatchSeed();
        }
    }

    private void UnderlineDetails_Click(object sender, RoutedEventArgs e) => ShowUnderlinePage();

    private void Back_Click(object sender, RoutedEventArgs e) => ShowTab(BasicsPanel);

    private void BasicsTab_Click(object sender, RoutedEventArgs e) => ShowTab(BasicsPanel);

    private void DetailsTab_Click(object sender, RoutedEventArgs e) => ShowTab(DetailsPanel);

    private void VariableTab_Click(object sender, RoutedEventArgs e) => ShowTab(VariablePanel);

    private void ShowUnderlinePage()
    {
        BasicsPanel.Visibility = Visibility.Collapsed;
        DetailsPanel.Visibility = Visibility.Collapsed;
        VariablePanel.Visibility = Visibility.Collapsed;
        UnderlinePage.Visibility = Visibility.Visible;
        RootHeader.Visibility = Visibility.Collapsed;
        SubpageHeader.Visibility = Visibility.Visible;
        PreviewHost.Visibility = Visibility.Visible;
        RefreshPreview();
    }

    private void ShowTab(StackPanel panel)
    {
        UnderlinePage.Visibility = Visibility.Collapsed;
        RootHeader.Visibility = Visibility.Visible;
        SubpageHeader.Visibility = Visibility.Collapsed;
        BasicsPanel.Visibility = panel == BasicsPanel ? Visibility.Visible : Visibility.Collapsed;
        DetailsPanel.Visibility = panel == DetailsPanel ? Visibility.Visible : Visibility.Collapsed;
        VariablePanel.Visibility = panel == VariablePanel ? Visibility.Visible : Visibility.Collapsed;
        PreviewHost.Visibility = Visibility.Visible;
        MarkTab(BasicsTab, panel == BasicsPanel);
        MarkTab(DetailsTab, panel == DetailsPanel);
        MarkTab(VariableTab, panel == VariablePanel);
        RefreshPreview();
    }

    private static void MarkTab(ToggleButton tab, bool selected) =>
        tab.IsChecked = selected;

    public event EventHandler? CloseRequested;

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        DismissHostingPopup();
    }

    private void DismissHostingPopup()
    {
        DependencyObject? current = this;
        while (current != null)
        {
            if (current is Popup popup)
            {
                popup.IsOpen = false;
                return;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        if (XamlRoot is null)
            return;

        foreach (Popup popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot))
        {
            if (popup.Child is DependencyObject child && Contains(child, this))
                popup.IsOpen = false;
        }
    }

    private static bool Contains(DependencyObject root, DependencyObject target)
    {
        if (ReferenceEquals(root, target))
            return true;

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < count; index++)
        {
            if (Contains(VisualTreeHelper.GetChild(root, index), target))
                return true;
        }

        return false;
    }
}
