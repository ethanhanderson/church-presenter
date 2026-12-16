using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Themes;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using System.Collections.ObjectModel;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    public ObservableCollection<BuildStepItemViewModel> BuildInSteps { get; } = new();

    public ObservableCollection<BuildStepItemViewModel> BuildOutSteps { get; } = new();

    public IReadOnlyList<BuildChoice> BuildTransitionChoices { get; } =
        TransitionCatalog.All
            .Select(definition => new BuildChoice(definition.Key, definition.Name))
            .ToArray();

    public IReadOnlyList<BuildChoice> BuildTriggerChoices { get; } =
    (BuildChoice[])[
        new("withSlide", "With slide"),
        new("onClick", "On click"),
        new("withPrevious", "With previous"),
        new("afterPrevious", "After previous"),
        new("afterTransition", "After transition"),
    ];

    public IReadOnlyList<BuildChoice> BuildDeliveryChoices { get; } =
    (BuildChoice[])[
        new("all", "All at once"),
        new("byBullet", "By bullet"),
        new("underline", "By underline"),
    ];

    private void RefreshBuildStepCollections()
    {
        BuildInSteps.Clear();
        BuildOutSteps.Clear();

        if (SelectedSlide == null || SelectedLayer == null)
            return;

        bool showDelivery = SelectedLayer is TextLayer;
        foreach (SlideBuildStep step in SelectedSlide.BuildSteps)
        {
            if (!string.Equals(step.LayerId, SelectedLayer.Id, StringComparison.OrdinalIgnoreCase))
                continue;

            BuildStepItemViewModel item = new(step, showDelivery, UpdateBuildStep);
            if (string.Equals(step.Direction, "out", StringComparison.OrdinalIgnoreCase))
                BuildOutSteps.Add(item);
            else if (!string.Equals(step.Direction, "emphasis", StringComparison.OrdinalIgnoreCase))
                BuildInSteps.Add(item);
        }
    }

    [RelayCommand]
    private void AddBuildInStep() => AddBuildStep("in");

    [RelayCommand]
    private void AddBuildOutStep() => AddBuildStep("out");

    private void AddBuildStep(string direction)
    {
        if (SelectedSlide == null || SelectedLayer == null)
            return;

        string layerId = SelectedLayer.Id;
        CommitSlideMutation(slide =>
        {
            slide.BuildSteps.Add(new SlideBuildStep
            {
                Id = Guid.NewGuid().ToString("N"),
                LayerId = layerId,
                Preset = "fade",
                Trigger = "onClick",
                Duration = 500,
                Direction = direction,
                Delivery = "all",
            });
        });
        RefreshBuildStepCollections();
    }

    [RelayCommand]
    private void RemoveBuildStep(BuildStepItemViewModel? step)
    {
        if (step == null || SelectedSlide == null)
            return;

        string stepId = step.Id;
        CommitSlideMutation(slide =>
        {
            slide.BuildSteps.RemoveAll(candidate =>
                string.Equals(candidate.Id, stepId, StringComparison.OrdinalIgnoreCase));
        });
        RefreshBuildStepCollections();
    }

    private void UpdateBuildStep(string stepId, Action<SlideBuildStep> apply)
    {
        if (SelectedSlide == null)
            return;

        SlideBuildStep? step = SelectedSlide.BuildSteps.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, stepId, StringComparison.OrdinalIgnoreCase));
        if (step == null)
            return;

        apply(step);
        SelectedSlide.UpdatedAt = DateTime.UtcNow.ToString("O");
        MarkDirty("Updated build");
    }
}

public sealed record BuildChoice(string Key, string Label);

public sealed partial class BuildStepItemViewModel : ObservableObject
{
    private readonly SlideBuildStep _step;
    private readonly Action<string, Action<SlideBuildStep>> _update;

    public BuildStepItemViewModel(
        SlideBuildStep step,
        bool showDelivery,
        Action<string, Action<SlideBuildStep>> update)
    {
        _step = step;
        _update = update;
        ShowDelivery = showDelivery;
    }

    public string Id => _step.Id;

    public bool ShowDelivery { get; }

    public string Preset
    {
        get => string.IsNullOrWhiteSpace(_step.Preset) ? "fade" : _step.Preset;
        set
        {
            if (string.Equals(Preset, value, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(value))
                return;

            _update(_step.Id, step => step.Preset = value);
            OnPropertyChanged();
        }
    }

    public string Trigger
    {
        get => string.IsNullOrWhiteSpace(_step.Trigger) ? "onClick" : _step.Trigger;
        set
        {
            if (string.Equals(Trigger, value, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(value))
                return;

            _update(_step.Id, step => step.Trigger = value);
            OnPropertyChanged();
        }
    }

    public string Delivery
    {
        get => string.IsNullOrWhiteSpace(_step.Delivery) ? "all" : _step.Delivery;
        set
        {
            if (string.Equals(Delivery, value, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(value))
                return;

            _update(_step.Id, step => step.Delivery = value);
            OnPropertyChanged();
        }
    }
}
