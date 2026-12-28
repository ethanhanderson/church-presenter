using ChurchPresenter.Data;
using ChurchPresenter.Pages.Edit;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>The buttons that make a new object for a canvas. The editor adds the object, as one undo step.</summary>
public sealed partial class InsertBar : UserControl
{
    /// <summary>A slide cannot show slides, because it is one.</summary>
    public bool IsForSlide { get; set; }

    internal event Action<CanvasObject>? Inserted;

    public InsertBar()
    {
        InitializeComponent();
        void Add(CanvasObject o) => Inserted?.Invoke(o);
        InsertTextButton.Click += (_, _) => Add(new() { Kind = CanvasKind.Text, Name = "Text", Text = "New text", X = 560, Y = 440, W = 800, H = 200, FontSize = 72 });
        LiveMenu.Opening += (_, _) => InsertMenus.Live(LiveMenu.Items, IsForSlide, Add);
        MediaMenu.Opening += (_, _) => InsertMenus.Media(MediaMenu.Items, i => Add(InsertMenus.Picture(i)));
        ShapeFlyout.Opening += (_, _) => ShapeGallery.Fill();
        ShapeGallery.Picked += tile => { ShapeFlyout.Hide(); Add(ShaderCatalog.ShapeOf(tile.Effect)); };
        ShaderFlyout.Opening += (_, _) => ShaderGallery.Fill();
        ShaderGallery.Picked += tile => { ShaderFlyout.Hide(); Add(InsertMenus.Layer(tile)); };
        ShaderGallery.OwnClicked += () => { ShaderFlyout.Hide(); Add(InsertMenus.NewCode()); };
        FilterFlyout.Opening += (_, _) => FilterGallery.Fill();
        FilterGallery.Picked += tile => { FilterFlyout.Hide(); Add(ShaderCatalog.FilterLayer(tile.Name)); };
    }
}
