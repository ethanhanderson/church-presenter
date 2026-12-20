using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Pages.Edit;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages;

public sealed partial class EditPage : Page
{
    /// <summary>The editor the page opens next; set by <see cref="Open"/>. The last editor used is remembered across visits.</summary>
    static EditorKind _pending = EditorKind.Slides;
    static string? _pendingLayout;

    readonly Dictionary<EditorKind, UserControl> _editors = [];

    /// <summary>Opens the Edit page at an editor; for Stage, at a layout by name.</summary>
    public static void Open(EditorKind kind, string? layout = null)
    {
        _pending = kind;
        _pendingLayout = layout;
        if (App.Window?.Content is FrameworkElement root && root.FindName("Nav") is NavigationView nav) nav.SelectedItem = nav.MenuItems[1];
    }

    public EditPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { EditorSwitch.Requested += Show; Show(_pending); };
        Unloaded += (_, _) => EditorSwitch.Requested -= Show;
    }

    void Show(EditorKind kind)
    {
        _pending = kind;
        if (!_editors.TryGetValue(kind, out var editor))
        {
            editor = kind switch
            {
                EditorKind.Slides => new SlidesEditor(),
                EditorKind.Reflow => new ReflowEditor(),
                EditorKind.Props => new PropsEditor(),
                EditorKind.Themes => new ThemesEditor(),
                _ => new StageEditor(),
            };
            _editors[kind] = editor;
            Host.Children.Add(editor);
        }
        foreach (var (k, e) in _editors) e.Visibility = k == kind ? Visibility.Visible : Visibility.Collapsed;
        if (kind == EditorKind.Stage && _pendingLayout is { } layout) { ((StageEditor)editor).OpenLayout(layout); _pendingLayout = null; }
        ((IEditorView)editor).Activated();
    }
}
