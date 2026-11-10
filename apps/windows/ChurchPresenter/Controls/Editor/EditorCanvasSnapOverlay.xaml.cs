using ChurchPresenter.Services.Editor;

using ChurchPresenter.ViewModels;



using Microsoft.UI.Xaml;

using Microsoft.UI.Xaml.Controls;

using Microsoft.UI.Xaml.Media;

using Microsoft.UI.Xaml.Shapes;



using Windows.UI;



namespace ChurchPresenter.Controls.Editor;



public sealed partial class EditorCanvasSnapOverlay : UserControl

{

    public EditorCanvasSnapOverlay()

    {

        InitializeComponent();

    }



    public void Update(EditorWorkspaceViewModel? viewModel, EditorViewportLayout? layout)

    {

        SnapCanvas.Children.Clear();

        if (viewModel == null || layout == null)

            return;



        Brush guideBrush = new SolidColorBrush(Color.FromArgb(220, 0, 120, 212));

        foreach (EditorSnapGuideSegment segment in viewModel.ActiveSnapGuideSegments)

        {

            if (segment.IsHorizontal)

            {

                (double startX, double y) = EditorCanvasCoordinateMapper.MapPresentationPoint(

                    segment.Start,

                    segment.FixedCoord,

                    layout,

                    EditorCanvasSurfaceKind.ContentViewport);

                (double endX, _) = EditorCanvasCoordinateMapper.MapPresentationPoint(

                    segment.End,

                    segment.FixedCoord,

                    layout,

                    EditorCanvasSurfaceKind.ContentViewport);



                SnapCanvas.Children.Add(new Line

                {

                    X1 = startX,

                    X2 = endX,

                    Y1 = y,

                    Y2 = y,

                    Stroke = guideBrush,

                    StrokeThickness = 1,

                });

            }

            else

            {

                (double x, double startY) = EditorCanvasCoordinateMapper.MapPresentationPoint(

                    segment.FixedCoord,

                    segment.Start,

                    layout,

                    EditorCanvasSurfaceKind.ContentViewport);

                (_, double endY) = EditorCanvasCoordinateMapper.MapPresentationPoint(

                    segment.FixedCoord,

                    segment.End,

                    layout,

                    EditorCanvasSurfaceKind.ContentViewport);



                SnapCanvas.Children.Add(new Line

                {

                    X1 = x,

                    X2 = x,

                    Y1 = startY,

                    Y2 = endY,

                    Stroke = guideBrush,

                    StrokeThickness = 1,

                });

            }

        }



        foreach (EditorDistanceMarker marker in viewModel.ActiveDistanceMarkers)

        {

            (double x, double y) = EditorCanvasCoordinateMapper.MapPresentationPoint(

                marker.LabelX,

                marker.LabelY,

                layout,

                EditorCanvasSurfaceKind.ContentViewport);

            var chip = new Border

            {

                Padding = new Thickness(4, 1, 4, 1),

                Background = (Brush)Application.Current.Resources["AcrylicBackgroundFillColorDefaultBrush"],

                BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],

                BorderThickness = new Thickness(1),

                CornerRadius = new CornerRadius(3),

                Child = new TextBlock

                {

                    Text = marker.Label,

                    FontSize = 10,

                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],

                },

            };

            Canvas.SetLeft(chip, x);

            Canvas.SetTop(chip, y);

            SnapCanvas.Children.Add(chip);

        }

    }

}


