using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;

namespace ChurchPresenter.Services.Editor;

public interface IEditorCanvasGuideStore
{
    IReadOnlyList<SlideGuide> GetGuides(PresentationSlide? slide);

    void AddGuide(PresentationSlide slide, SlideGuideAxis axis, double positionPresentation);

    void RemoveGuide(PresentationSlide slide, string guideId);

    void MoveGuide(PresentationSlide slide, string guideId, double positionPresentation);
}

/// <inheritdoc />
public sealed class EditorCanvasGuideStore : IEditorCanvasGuideStore
{
    public IReadOnlyList<SlideGuide> GetGuides(PresentationSlide? slide) =>
        slide?.Guides ?? (IReadOnlyList<SlideGuide>)Array.Empty<SlideGuide>();

    public void AddGuide(PresentationSlide slide, SlideGuideAxis axis, double positionPresentation)
    {
        slide.Guides ??= new List<SlideGuide>();
        slide.Guides.Add(new SlideGuide
        {
            Axis = axis.ToWireValue(),
            Position = positionPresentation,
        });
    }

    public void RemoveGuide(PresentationSlide slide, string guideId)
    {
        if (slide.Guides == null)
            return;

        slide.Guides.RemoveAll(g => string.Equals(g.Id, guideId, StringComparison.OrdinalIgnoreCase));
    }

    public void MoveGuide(PresentationSlide slide, string guideId, double positionPresentation)
    {
        SlideGuide? guide = slide.Guides?.FirstOrDefault(g =>
            string.Equals(g.Id, guideId, StringComparison.OrdinalIgnoreCase));
        if (guide != null)
            guide.Position = positionPresentation;
    }
}
