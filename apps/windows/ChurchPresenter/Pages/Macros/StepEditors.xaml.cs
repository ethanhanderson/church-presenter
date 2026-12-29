using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Macros;

/// <summary>The editor of each kind of step. The Macros page and the cue dialog use the same ones.</summary>
public sealed partial class StepEditors : ResourceDictionary
{
    public StepEditors() => InitializeComponent();

    void OnConditions(object? sender, object e)
    {
        if (sender is MenuFlyout { Target.Tag: IConditionRow row } menu) ConditionMenu.Fill(menu, row);
    }
}
