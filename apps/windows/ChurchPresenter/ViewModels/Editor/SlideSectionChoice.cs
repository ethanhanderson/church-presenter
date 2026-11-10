namespace ChurchPresenter.ViewModels;

/// <summary>Slide Inspector section picker: stored lowercase key plus Title Case display.</summary>
public sealed record SlideSectionChoice(string Value, string DisplayName)
{
    public override string ToString() => DisplayName;
}
