using ChurchPresenter.Models.Output;

using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show;

/// <summary>
/// Builds the "Play on layer" submenu of a library media item. The Media drawer and the Show sidebar both use it, so the entries,
/// the check mark, and the automation ids stay the same in both places (C743).
/// </summary>
internal static class PlayOnLayerMenu
{
    /// <summary>Text of the submenu.</summary>
    public const string Title = "Play on layer";

    /// <summary>
    /// Fills <paramref name="sub"/> with one radio entry per choice. The checked entry is the stored destination.
    /// Ensures: the submenu is disabled when there are no choices. A click calls <paramref name="onChosen"/> with the choice id;
    /// <see cref="MediaDestinationResolver.DefaultLayerChoiceId"/> means "Default layer".
    /// </summary>
    public static void Fill(MenuFlyoutSubItem sub, IReadOnlyList<LayerDestinationChoice> choices, string automationPrefix, Action<string> onChosen)
    {
        ArgumentNullException.ThrowIfNull(sub);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(onChosen);

        sub.Items.Clear();
        foreach (LayerDestinationChoice choice in choices)
        {
            string id = choice.Id;
            var entry = new RadioMenuFlyoutItem { Text = choice.Label, GroupName = automationPrefix, IsChecked = choice.IsChecked };
            AutomationProperties.SetAutomationId(entry, $"{automationPrefix}.{(id.Length == 0 ? "default" : id)}");
            AutomationProperties.SetName(entry, choice.Label);
            entry.Click += (_, _) => onChosen(id);
            sub.Items.Add(entry);
        }

        sub.IsEnabled = sub.Items.Count > 0;
    }
}
