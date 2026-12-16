namespace ChurchPresenter.Rendering.Benchmarks;

/// <summary>Builds the synthetic slide projects that the benchmarks compile.</summary>
internal static class RenderingBenchmarkFixtures
{
    /// <summary>
    /// Builds a one-slide 1920x1080 project.
    /// Requires: <paramref name="layerCount"/> is 0 or more.
    /// Ensures: the slide has <paramref name="layerCount"/> layers that cycle text, shape, media, and vector.
    /// </summary>
    public static PresentationProject CreateProject(int layerCount)
    {
        PresentationSlide slide = new()
        {
            Id = "benchmark-slide",
            UpdatedAt = "2026-05-04T00:00:00Z",
            Background = new TransparentSlideBackground(),
        };

        for (int index = 0; index < layerCount; index++)
        {
            slide.Layers.Add((index % 4) switch
            {
                0 => CreateTextLayer(index),
                1 => CreateShapeLayer(index),
                2 => CreateMediaLayer(index),
                _ => CreateVectorLayer(index),
            });
        }

        return new PresentationProject
        {
            SourcePath = "C:/benchmarks/benchmark.cpres",
            Manifest = new PresentationManifest
            {
                PresentationId = "benchmark-presentation",
                Title = "Benchmark Presentation",
                UpdatedAt = "2026-05-04T00:00:00Z",
                SlideSize = new SlideSizeDto { Width = 1920, Height = 1080 },
            },
            Slides = [slide],
        };
    }

    private static TextLayer CreateTextLayer(int index)
    {
        return new TextLayer
        {
            Id = $"text-{index}",
            Name = $"Text {index}",
            Content = $"Benchmark lyric layer {index} {{{{clock}}}}",
            Transform = CreateTransform(index, width: 900, height: 120),
            Style = new TextStyleModel
            {
                Font = new TextFontModel { Family = "Segoe UI", Size = 64, Weight = 700 },
                Color = "#FFFFFF",
            },
        };
    }

    private static ShapeLayer CreateShapeLayer(int index)
    {
        return new ShapeLayer
        {
            Id = $"shape-{index}",
            Name = $"Shape {index}",
            ShapeType = index % 8 == 0 ? "ellipse" : "rectangle",
            Transform = CreateTransform(index, width: 600, height: 180),
            Style = new ShapeStyleModel
            {
                Fill = "#1D4ED8",
                Stroke = "#FFFFFF",
                StrokeWidth = 2,
            },
        };
    }

    private static MediaLayer CreateMediaLayer(int index)
    {
        return new MediaLayer
        {
            Id = $"media-{index}",
            Name = $"Media {index}",
            MediaId = $"asset-{index}",
            MediaType = index % 6 == 0 ? "video" : "image",
            Fit = "cover",
            Transform = CreateTransform(index, width: 640, height: 360),
        };
    }

    private static VectorLayer CreateVectorLayer(int index)
    {
        return new VectorLayer
        {
            Id = $"vector-{index}",
            Name = $"Vector {index}",
            Path = "M 0 0 L 100 0 L 100 100 L 0 100 Z",
            Transform = CreateTransform(index, width: 160, height: 160),
        };
    }

    private static LayerTransformModel CreateTransform(int index, double width, double height)
    {
        return new LayerTransformModel
        {
            X = 40 + (index * 37 % 1500),
            Y = 40 + (index * 29 % 820),
            Width = width,
            Height = height,
            Rotation = index % 9 == 0 ? 5 : 0,
            Opacity = 1,
        };
    }
}
