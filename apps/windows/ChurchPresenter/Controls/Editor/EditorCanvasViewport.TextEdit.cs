using System.Runtime.InteropServices;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

using Microsoft.Graphics.Canvas;

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.Text;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class EditorCanvasViewport
{
    private TextBox? _textEditor;
    private double _textEditorScale = 1;
    private double _textEditorLineHeight = 1;
    private double _textEditorBaseline;
    private string? _openTextEditLayerId;
    private bool _isCommittingCanvasText;
    private bool _textEditorRevealPending;
    private bool _suppressEditorTextLayout;
    private int _textEditorOpenGeneration;
    private double _textEditorBaseLeft;
    private double _textEditorBaseTop;

    private void CommitCanvasTextEditIfSelectionLeft()
    {
        if (_isCommittingCanvasText || ViewModel is not { IsCanvasTextEditing: true } viewModel)
            return;

        bool sameSlide = string.Equals(viewModel.SelectedSlide?.Id, viewModel.CanvasTextEditingSlideId, StringComparison.OrdinalIgnoreCase);
        bool sameLayer = string.Equals(viewModel.SelectedLayer?.Id, viewModel.CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase);
        if (sameSlide && sameLayer)
            return;

        CommitOpenCanvasTextEditor();
    }

    private void CommitOpenCanvasTextEditor()
    {
        if (_isCommittingCanvasText || ViewModel is not { IsCanvasTextEditing: true } viewModel)
            return;

        _isCommittingCanvasText = true;
        try
        {
            viewModel.CommitCanvasTextEdit(_textEditor?.Text ?? string.Empty);
        }
        finally
        {
            _isCommittingCanvasText = false;
            SyncCanvasTextEditor();
        }
    }

    private bool IsCanvasTextEditorSource(DependencyObject? source)
    {
        while (source != null)
        {
            if (ReferenceEquals(source, _textEditor))
                return true;

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void SyncCanvasTextEditor()
    {
        if (_isCommittingCanvasText && ViewModel?.IsCanvasTextEditing == true)
            return;

        if (ViewModel is not { IsCanvasTextEditing: true } viewModel
            || _layout == null
            || string.IsNullOrWhiteSpace(viewModel.CanvasTextEditingLayerId))
        {
            CloseCanvasTextEditor();
            return;
        }

        TextLayer? layer = viewModel.SelectedSlide?.Layers.OfType<TextLayer>().FirstOrDefault(candidate =>
            string.Equals(candidate.Id, viewModel.CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase));
        if (layer == null)
        {
            CloseCanvasTextEditor();
            return;
        }

        TextBox editor = EnsureTextEditor();
        bool seed = !string.Equals(_openTextEditLayerId, layer.Id, StringComparison.OrdinalIgnoreCase);
        if (seed)
        {
            _textEditorRevealPending = true;
            _suppressEditorTextLayout = true;
            editor.Text = viewModel.ReadCanvasTextEditingContent();
            _suppressEditorTextLayout = false;
        }

        ApplyTextEditorChrome(editor, layer, _layout, editor.Text ?? string.Empty);
        if (!seed)
            return;

        // Focus and caret geometry run after the double-tap returns. Doing that work inside
        // the pointer handler — while the input surface still owns the pointer — makes the
        // text services return E_INVALIDARG, which WinUI fail-fasts (0xC000027B).
        _openTextEditLayerId = layer.Id;
        editor.Visibility = Visibility.Collapsed;
        editor.IsHitTestVisible = false;
        int generation = ++_textEditorOpenGeneration;
        string layerId = layer.Id;
        var pointer = new Point(viewModel.CanvasTextEditPointer.X, viewModel.CanvasTextEditPointer.Y);
        DispatcherQueue.TryEnqueue(() => RevealCanvasTextEditor(generation, layerId, pointer));
    }

    private void RevealCanvasTextEditor(int generation, string layerId, Point pointer)
    {
        if (generation != _textEditorOpenGeneration
            || _textEditor == null
            || ViewModel is not { IsCanvasTextEditing: true }
            || !string.Equals(_openTextEditLayerId, layerId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _textEditorRevealPending = false;
        _textEditor.Visibility = Visibility.Visible;
        _textEditor.IsHitTestVisible = true;
        _textEditor.UpdateLayout();
        AlignEditorBaseline(_textEditor);
        _textEditor.Focus(FocusState.Programmatic);
        // Focus selects the whole string after it returns. Place the caret on the
        // next tick so the glyphs keep the layer color instead of the selection color.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (generation == _textEditorOpenGeneration && _textEditor != null && ViewModel?.IsCanvasTextEditing == true)
                PlaceCaret(_textEditor, pointer, allowRetry: true);
        });
    }

    private TextBox EnsureTextEditor()
    {
        if (_textEditor != null)
            return _textEditor;

        _textEditor = new TextBox
        {
            AcceptsReturn = true,
            Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
            Template = (ControlTemplate)Resources["CanvasTextEditorTemplate"],
            BorderThickness = new Thickness(0),
            IsSpellCheckEnabled = false,
            MinHeight = 0,
            MinWidth = 0,
            Padding = new Thickness(0),
            TextWrapping = TextWrapping.Wrap,
            UseSystemFocusVisuals = false,
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetAutomationId(_textEditor, "CanvasTextEditor");
        AutomationProperties.SetName(_textEditor, "Text");
        ScrollViewer.SetVerticalScrollBarVisibility(_textEditor, ScrollBarVisibility.Hidden);
        ScrollViewer.SetHorizontalScrollBarVisibility(_textEditor, ScrollBarVisibility.Hidden);
        ScrollViewer.SetVerticalScrollMode(_textEditor, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollMode(_textEditor, ScrollMode.Disabled);
        _textEditor.PreviewKeyDown += TextEditor_PreviewKeyDown;
        _textEditor.TextChanged += TextEditor_TextChanged;
        Canvas.SetZIndex(_textEditor, 2);
        InputCanvas.Children.Add(_textEditor);
        return _textEditor;
    }

    private void CloseCanvasTextEditor()
    {
        bool wasOpen = _openTextEditLayerId != null || _textEditor?.Visibility == Visibility.Visible;
        _textEditorOpenGeneration++;
        _textEditorRevealPending = false;
        _openTextEditLayerId = null;
        if (_textEditor == null)
            return;

        _textEditor.Visibility = Visibility.Collapsed;
        if (wasOpen)
            InputLayer.Focus(FocusState.Programmatic);
    }

    private void TextEditor_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool control = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key == VirtualKey.Escape || (e.Key == VirtualKey.Enter && control))
        {
            CommitOpenCanvasTextEditor();
            InputLayer.Focus(FocusState.Programmatic);
            e.Handled = true;
        }
    }

    private void RefitOpenCanvasTextEditor()
    {
        if (ViewModel is not { IsCanvasTextEditing: true } viewModel || _textEditor == null || _layout == null)
            return;

        TextLayer? layer = viewModel.SelectedSlide?.Layers.OfType<TextLayer>().FirstOrDefault(candidate =>
            string.Equals(candidate.Id, viewModel.CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase));
        if (layer == null)
            return;

        ApplyTextEditorChrome(_textEditor, layer, _layout, _textEditor.Text ?? string.Empty);
        TextBox editor = _textEditor;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ReferenceEquals(_textEditor, editor) && ViewModel?.IsCanvasTextEditing == true)
                AlignEditorBaseline(editor);
        });
    }

    private void TextEditor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEditorTextLayout || _textEditorRevealPending || _isCommittingCanvasText)
            return;

        if (sender is not TextBox editor || ViewModel is not { IsCanvasTextEditing: true } viewModel || _layout == null)
            return;

        TextLayer? layer = viewModel.SelectedSlide?.Layers.OfType<TextLayer>().FirstOrDefault(candidate =>
            string.Equals(candidate.Id, viewModel.CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase));
        if (layer == null)
            return;

        ApplyTextEditorChrome(editor, layer, _layout, editor.Text ?? string.Empty);
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ReferenceEquals(_textEditor, editor) && ViewModel?.IsCanvasTextEditing == true)
                AlignEditorBaseline(editor);
        });
    }

    private void ApplyTextEditorChrome(TextBox editor, TextLayer layer, EditorViewportLayout layout, string content)
    {
        TextStyleModel style = layer.Style ?? new TextStyleModel();
        TextBoxSizing sizing = ViewModel?.ResolveTextBoxSizing(layer) ?? TextBoxSizingPolicy.Parse(layer.TextBoxSizing);
        double boxX = layer.Transform.X;
        double boxY = layer.Transform.Y;
        double boxWidth = layer.Transform.Width;
        double boxHeight = layer.Transform.Height;
        if (ViewModel != null && ViewModel.TryGetCanvasTextBox(layer.Id, out double previewX, out double previewY, out double previewWidth, out double previewHeight))
        {
            boxX = previewX;
            boxY = previewY;
            boxWidth = previewWidth;
            boxHeight = previewHeight;
        }

        if (sizing != TextBoxSizing.Fixed && ViewModel != null)
        {
            try
            {
                double pad = Math.Max(0, layer.Padding ?? 0);
                TextBlockMetrics block = MeasureBlock(layer, style, content, sizing, Math.Max(1, boxWidth - (pad * 2d)));
                TextBoxSizingPolicy.FittedBox fitted = TextBoxSizingPolicy.Fit(
                    sizing,
                    style.Alignment,
                    boxX,
                    boxY,
                    boxWidth,
                    boxHeight,
                    pad,
                    block.Width,
                    block.Height);
                ViewModel.SetCanvasTextBoxPreview(layer.Id, fitted, sizing);
                boxX = fitted.X;
                boxY = fitted.Y;
                boxWidth = fitted.Width;
                boxHeight = fitted.Height;
            }
            catch (Exception)
            {
                // Keep the current box when Win2D cannot measure this string.
            }
        }

        editor.TextWrapping = sizing == TextBoxSizing.AutoWidth ? TextWrapping.NoWrap : TextWrapping.Wrap;
        LayerTransformModel transform = layer.Transform;
        (double artboardX, double artboardY) = EditorCanvasCoordinateMapper.MapArtboardOrigin(
            layout,
            EditorCanvasSurfaceKind.ContentViewport);
        (double artboardW, _) = LastMileRasterBudget.SnapDisplayedArtboardSize(
            layout.ArtboardScreenWidth,
            layout.ArtboardScreenHeight);
        double scale = layout.SlideWidth > 0 ? artboardW / layout.SlideWidth : 1;
        if (scale <= 0)
            scale = 1;

        double originX = Math.Round(artboardX);
        double originY = Math.Round(artboardY);
        _textEditorBaseLeft = originX + (boxX * scale);
        _textEditorBaseTop = originY + (boxY * scale);
        Canvas.SetLeft(editor, _textEditorBaseLeft);
        Canvas.SetTop(editor, _textEditorBaseTop);
        editor.Width = Math.Max(1, boxWidth * scale);
        editor.Height = Math.Max(1, boxHeight * scale);

        EditorTextFrame frame = MeasureFrame(layer, style, content, boxX, boxY, boxWidth, boxHeight, sizing);

        editor.FontFamily = new FontFamily(string.IsNullOrWhiteSpace(style.Font.Family) ? "Segoe UI" : style.Font.Family);
        editor.FontSize = Math.Max(1, frame.FontSize * scale);
        editor.FontWeight = new FontWeight { Weight = (ushort)Math.Clamp(style.Font.Weight, 1, 999) };
        editor.FontStyle = style.Font.Italic ? FontStyle.Italic : FontStyle.Normal;
        editor.TextAlignment = MapHorizontalAlignment(style.Alignment);
        // The default TextBox template ignores VerticalContentAlignment, so the line
        // position is the padding. Top padding places the first line on the same
        // edge Win2D uses after text-fit, line height, and vertical alignment.
        editor.VerticalContentAlignment = VerticalAlignment.Top;
        double left = Math.Max(0, (frame.ContentX - boxX) * scale);
        double right = Math.Max(0, ((boxX + boxWidth) - (frame.ContentX + frame.ContentWidth)) * scale);
        double top = Math.Max(0, (frame.FirstLineTop - boxY) * scale);
        editor.Padding = new Thickness(left, top, right, 0);
        _textEditorScale = scale;
        _textEditorLineHeight = Math.Max(1, frame.LineHeight);
        _textEditorBaseline = frame.Baseline;
        LayerFillModel? glyphFill = layer.Fills?.FirstOrDefault(static fill => fill.Enabled is not false);
        bool drawGlyphFill = layer.Fills is not { Count: > 0 } || glyphFill != null;
        editor.Foreground = new SolidColorBrush(drawGlyphFill
            ? ParseHexColor(glyphFill?.Color ?? style.Color)
            : Color.FromArgb(0, 0, 0, 0));
        editor.Opacity = Math.Clamp(transform.Opacity, 0, 1);
        editor.RenderTransformOrigin = new Point(0.5, 0.5);
        editor.RenderTransform = BuildLayerTransform(transform.Rotation, transform.FlipX == true, transform.FlipY == true);
        if (!_textEditorRevealPending)
            editor.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// WinUI lays the line box out with the font's default spacing, which puts the
    /// baseline lower than the editor raster. Shift the text so the baselines match.
    /// </summary>
    private void AlignEditorBaseline(TextBox editor)
    {
        if (string.IsNullOrEmpty(editor.Text) || _textEditorLineHeight <= 0 || VisualTreeHelper.GetChildrenCount(editor) == 0)
            return;

        Rect glyph;
        try
        {
            glyph = editor.GetRectFromCharacterIndex(0, false);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            return;
        }

        if (glyph.Height <= 0 || VisualTreeHelper.GetChild(editor, 0) is not UIElement content)
            return;

        double fraction = _textEditorBaseline / _textEditorLineHeight;
        double textBoxBaseline = glyph.Y + (glyph.Height * fraction);
        double rasterBaseline = editor.Padding.Top + (_textEditorBaseline * _textEditorScale);
        content.RenderTransform = new TranslateTransform { Y = rasterBaseline - textBoxBaseline };
    }

    private TextBoxSizingPolicy.FittedBox? MeasureFittedTextBox(TextLayer layer, string content, TextBoxSizing sizing)
    {
        if (sizing == TextBoxSizing.Fixed)
            return null;

        try
        {
            TextStyleModel style = layer.Style ?? new TextStyleModel();
            double pad = Math.Max(0, layer.Padding ?? 0);
            TextBlockMetrics block = MeasureBlock(layer, style, content, sizing, Math.Max(1, layer.Transform.Width - (pad * 2d)));
            return TextBoxSizingPolicy.Fit(
                sizing,
                style.Alignment,
                layer.Transform.X,
                layer.Transform.Y,
                layer.Transform.Width,
                layer.Transform.Height,
                pad,
                block.Width,
                block.Height);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static TextBlockMetrics MeasureBlock(
        TextLayer layer,
        TextStyleModel style,
        string content,
        TextBoxSizing sizing,
        double wrapWidth)
    {
        var node = new TextSceneNode
        {
            Text = content ?? string.Empty,
            FontFamily = string.IsNullOrWhiteSpace(style.Font.Family) ? "Segoe UI" : style.Font.Family,
            FontSize = style.Font.Size,
            FontWeight = style.Font.Weight,
            IsItalic = style.Font.Italic,
            Alignment = style.Alignment,
            VerticalAlignment = style.VerticalAlignment,
            LineHeight = style.Font.LineHeight,
            LetterSpacing = style.Font.LetterSpacing,
            Padding = layer.Padding ?? 0,
            ScaleBehavior = sizing == TextBoxSizing.Fixed
                ? TextScaleBehaviorExtensions.Parse(layer.TextFit)
                : TextScaleBehavior.None,
            Capitalization = TextCapitalizationExtensions.Parse(style.Capitalization),
            Type = SceneTextTypeSettings.From(style),
        };

        return SceneTextPaint.MeasureTextBlock(
            CanvasDevice.GetSharedDevice(),
            node,
            wrapWidth,
            wrap: sizing != TextBoxSizing.AutoWidth);
    }

    private static EditorTextFrame MeasureFrame(
        TextLayer layer,
        TextStyleModel style,
        string content,
        double x,
        double y,
        double width,
        double height,
        TextBoxSizing sizing)
    {
        var bounds = new Rect(x, y, Math.Max(1, width), Math.Max(1, height));
        var node = new TextSceneNode
        {
            Text = content ?? string.Empty,
            FontFamily = string.IsNullOrWhiteSpace(style.Font.Family) ? "Segoe UI" : style.Font.Family,
            FontSize = style.Font.Size,
            FontWeight = style.Font.Weight,
            IsItalic = style.Font.Italic,
            Alignment = style.Alignment,
            VerticalAlignment = style.VerticalAlignment,
            LineHeight = style.Font.LineHeight,
            LetterSpacing = style.Font.LetterSpacing,
            Padding = layer.Padding ?? 0,
            ScaleBehavior = sizing == TextBoxSizing.Fixed
                ? TextScaleBehaviorExtensions.Parse(layer.TextFit)
                : TextScaleBehavior.None,
            Capitalization = TextCapitalizationExtensions.Parse(style.Capitalization),
            Type = SceneTextTypeSettings.From(style),
        };

        try
        {
            return SceneTextPaint.MeasureEditorTextFrame(CanvasDevice.GetSharedDevice(), node, bounds);
        }
        catch (Exception)
        {
            double pad = Math.Max(0, layer.Padding ?? 0);
            double fontSize = Math.Max(1, style.Font.Size);
            return new EditorTextFrame(
                bounds.X + pad,
                bounds.Y + pad,
                Math.Max(1, bounds.Width - (pad * 2)),
                Math.Max(1, bounds.Height - (pad * 2)),
                fontSize,
                bounds.Y + pad,
                bounds.X + pad,
                fontSize,
                fontSize);
        }
    }

    private static Transform? BuildLayerTransform(double rotation, bool flipX, bool flipY)
    {
        var group = new TransformGroup();
        if (flipX || flipY)
            group.Children.Add(new ScaleTransform { ScaleX = flipX ? -1 : 1, ScaleY = flipY ? -1 : 1 });

        if (Math.Abs(rotation) > 0.01)
            group.Children.Add(new RotateTransform { Angle = rotation });

        return group.Children.Count == 0 ? null : group;
    }

    private void PlaceCaret(TextBox editor, Point viewportPoint, bool allowRetry)
    {
        if (string.IsNullOrEmpty(editor.Text))
        {
            editor.Select(0, 0);
            return;
        }

        GeneralTransform transform;
        try
        {
            transform = InputLayer.TransformToVisual(editor);
        }
        catch (ArgumentException)
        {
            ScheduleCaretRetry(editor, viewportPoint, allowRetry);
            return;
        }

        Point local = transform.TransformPoint(viewportPoint);
        int index = HitTestCharacterIndex(editor, local);
        if (index < 0)
        {
            ScheduleCaretRetry(editor, viewportPoint, allowRetry);
            return;
        }

        editor.Select(index, 0);
    }

    private void ScheduleCaretRetry(TextBox editor, Point viewportPoint, bool allowRetry)
    {
        if (!allowRetry)
        {
            editor.Select(0, 0);
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            if (_textEditor != null && ViewModel?.IsCanvasTextEditing == true)
                PlaceCaret(_textEditor, viewportPoint, allowRetry: false);
        });
    }

    private static int HitTestCharacterIndex(TextBox editor, Point local)
    {
        int length = editor.Text?.Length ?? 0;
        int best = 0;
        double bestDistance = double.MaxValue;
        bool found = false;
        for (int i = 0; i <= length; i++)
        {
            Rect rect;
            try
            {
                rect = editor.GetRectFromCharacterIndex(i, false);
            }
            catch (Exception ex) when (ex is COMException or ArgumentException)
            {
                return -1;
            }

            if (rect.Width <= 0 && rect.Height <= 0)
                continue;

            found = true;
            double dx = rect.X - local.X;
            double dy = rect.Y + (rect.Height / 2) - local.Y;
            double distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return found ? best : -1;
    }

    private static TextAlignment MapHorizontalAlignment(string? alignment) =>
        alignment?.ToLowerInvariant() switch
        {
            "left" or "start" => TextAlignment.Left,
            "right" or "end" => TextAlignment.Right,
            "justify" or "justified" => TextAlignment.Justify,
            _ => TextAlignment.Center,
        };

    private static Color ParseHexColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return Color.FromArgb(255, 255, 255, 255);

        string value = hex.Trim().TrimStart('#');
        if (value.Length == 6 && uint.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out uint rgb))
            return Color.FromArgb(255, (byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));

        if (value.Length == 8 && uint.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out uint argb))
        {
            return Color.FromArgb(
                (byte)((argb >> 24) & 0xFF),
                (byte)((argb >> 16) & 0xFF),
                (byte)((argb >> 8) & 0xFF),
                (byte)(argb & 0xFF));
        }

        return Color.FromArgb(255, 255, 255, 255);
    }
}
