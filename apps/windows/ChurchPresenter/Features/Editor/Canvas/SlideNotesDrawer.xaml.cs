using System.ComponentModel;

using ChurchPresenter.ViewModels;

using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Canvas;

public sealed partial class SlideNotesDrawer : UserControl
{
    private EditorWorkspaceViewModel? _viewModel;
    private string? _loadedSlideId;
    private bool _suppressSave;

    public SlideNotesDrawer()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => BindViewModel();
        Unloaded += (_, _) => UnbindViewModel();
    }

    private void BindViewModel()
    {
        if (ReferenceEquals(_viewModel, DataContext))
        {
            LoadForCurrentSlide();
            return;
        }

        UnbindViewModel();
        _viewModel = DataContext as EditorWorkspaceViewModel;
        _loadedSlideId = null;
        if (_viewModel != null)
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;

        LoadForCurrentSlide();
    }

    private void UnbindViewModel()
    {
        if (_viewModel == null)
            return;

        _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _viewModel = null;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorWorkspaceViewModel.SelectedSlide)
            or nameof(EditorWorkspaceViewModel.ShowSlideNotesDrawer)
            or null)
            LoadForCurrentSlide();
    }

    private void LoadForCurrentSlide()
    {
        if (_viewModel == null)
            return;

        if (!_viewModel.ShowSlideNotesDrawer)
        {
            _loadedSlideId = null;
            return;
        }

        string? id = _viewModel.SelectedSlide?.Id;
        if (string.Equals(id, _loadedSlideId, StringComparison.OrdinalIgnoreCase))
            return;

        _suppressSave = true;
        _loadedSlideId = id;
        try
        {
            string? rtf = _viewModel.SelectedSlide?.NotesRtf;
            string plain = _viewModel.SelectedSlide?.Notes ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(rtf))
            {
                try
                {
                    NotesEditor.Document.SetText(TextSetOptions.FormatRtf, rtf);
                }
                catch (Exception)
                {
                    NotesEditor.Document.SetText(TextSetOptions.None, plain);
                }
            }
            else
            {
                NotesEditor.Document.SetText(TextSetOptions.None, plain);
            }
        }
        finally
        {
            _suppressSave = false;
        }

        UpdateFormatState();
    }

    private void NotesEditor_TextChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressSave || _viewModel == null)
            return;

        NotesEditor.Document.GetText(TextGetOptions.None, out string plain);
        NotesEditor.Document.GetText(TextGetOptions.FormatRtf, out string rtf);
        _viewModel.CommitSlideNotes(plain, rtf);
    }

    private void NotesEditor_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressSave)
            return;

        UpdateFormatState();
    }

    private void BoldButton_Click(object sender, RoutedEventArgs e) =>
        ApplyCharacter(format => format.Bold = BoldButton.IsChecked == true ? FormatEffect.On : FormatEffect.Off);

    private void ItalicButton_Click(object sender, RoutedEventArgs e) =>
        ApplyCharacter(format => format.Italic = ItalicButton.IsChecked == true ? FormatEffect.On : FormatEffect.Off);

    private void UnderlineButton_Click(object sender, RoutedEventArgs e) =>
        ApplyCharacter(format => format.Underline = UnderlineButton.IsChecked == true ? UnderlineType.Single : UnderlineType.None);

    private void BulletButton_Click(object sender, RoutedEventArgs e) =>
        ApplyList(BulletButton.IsChecked == true ? MarkerType.Bullet : MarkerType.None, MarkerStyle.Plain);

    private void NumberButton_Click(object sender, RoutedEventArgs e) =>
        ApplyList(NumberButton.IsChecked == true ? MarkerType.Arabic : MarkerType.None, MarkerStyle.Period);

    private void ApplyCharacter(Action<ITextCharacterFormat> edit)
    {
        ITextSelection selection = NotesEditor.Document.Selection;
        ITextCharacterFormat format = selection.CharacterFormat;
        edit(format);
        selection.CharacterFormat = format;
        NotesEditor.Focus(FocusState.Programmatic);
        UpdateFormatState();
    }

    private void ApplyList(MarkerType type, MarkerStyle style)
    {
        ITextSelection selection = NotesEditor.Document.Selection;
        ITextParagraphFormat paragraph = selection.ParagraphFormat;
        paragraph.ListType = type;
        if (type != MarkerType.None)
        {
            paragraph.ListStyle = style;
            if (type == MarkerType.Arabic)
                paragraph.ListStart = 1;
        }

        selection.ParagraphFormat = paragraph;
        NotesEditor.Focus(FocusState.Programmatic);
        UpdateFormatState();
    }

    private void UpdateFormatState()
    {
        ITextCharacterFormat format = NotesEditor.Document.Selection.CharacterFormat;
        BoldButton.IsChecked = CheckedState(format.Bold);
        ItalicButton.IsChecked = CheckedState(format.Italic);
        UnderlineButton.IsChecked = format.Underline == UnderlineType.None
            ? false
            : format.Underline == UnderlineType.Undefined ? null : true;

        MarkerType list = NotesEditor.Document.Selection.ParagraphFormat.ListType;
        BulletButton.IsChecked = list == MarkerType.Bullet;
        NumberButton.IsChecked = list == MarkerType.Arabic;
    }

    private static bool? CheckedState(FormatEffect effect) => effect switch
    {
        FormatEffect.On => true,
        FormatEffect.Off => false,
        _ => null,
    };
}
