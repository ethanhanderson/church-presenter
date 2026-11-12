namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>One entry in the Add Action menu. <see cref="Create"/> builds a new action record each time.</summary>
public sealed record SidebarActionChoice(string Label, Func<SlideActionDefinition> Create);

/// <summary>A submenu of the Add Action menu, for example Clear or Timer.</summary>
public sealed record SidebarActionGroup(string Title, IReadOnlyList<SidebarActionChoice> Choices);

/// <summary>
/// Builds the Add Action menu for cue and header rows from the action kinds that
/// <c>SlideActionExecutionService</c> runs today (LIB-009a, LIB-070). Look, stage layout, and macro actions are not
/// offered because the executor ignores the first two and a macro action needs embedded commands.
/// </summary>
public static class SidebarActionCatalog
{
    /// <summary>Builds the groups. Empty groups (for example no timers) are left out.</summary>
    public static IReadOnlyList<SidebarActionGroup> Build(ShowControlsSnapshot controls)
    {
        ArgumentNullException.ThrowIfNull(controls);
        var groups = new List<SidebarActionGroup> { ClearGroup() };

        AddIfAny(groups, "Message", controls.Messages.SelectMany(m => MessageChoices(m)));
        AddIfAny(groups, "Prop", controls.Props.SelectMany(p => PropChoices(p)));
        AddIfAny(groups, "Timer", TimerChoices(controls));
        return groups;
    }

    /// <summary>Display text for a stored action, for the Remove Action menu.</summary>
    public static string Describe(SlideActionDefinition action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!string.IsNullOrWhiteSpace(action.Label))
            return action.Label!;

        return action.Type switch
        {
            "clearPresentation" => "Clear Slide",
            "clearMedia" => "Clear Media",
            "clearAll" => "Clear All",
            "clearMessages" => "Clear Messages",
            "clearProps" => "Clear Props",
            "clearAnnouncements" => "Clear Announcements",
            "stopTimer" => "Stop Timer",
            _ => action.Type,
        };
    }

    private static SidebarActionGroup ClearGroup() => new("Clear", new[]
    {
        Simple("Clear Slide", "clearPresentation"),
        Simple("Clear Media", "clearMedia"),
        Simple("Clear Messages", "clearMessages"),
        Simple("Clear Props", "clearProps"),
        Simple("Clear Announcements", "clearAnnouncements"),
        Simple("Clear All", "clearAll"),
    });

    private static SidebarActionChoice Simple(string label, string type) =>
        new(label, () => new SlideActionDefinition { Type = type, Label = label });

    private static IEnumerable<SidebarActionChoice> MessageChoices(ShowMessagePanelItem message)
    {
        var text = string.IsNullOrWhiteSpace(message.PreviewText) ? message.Template : message.PreviewText;
        yield return new($"Show {message.Name}", () => new SlideActionDefinition { Type = "message", Id = message.Id, Label = message.Name, Value = text });
        yield return new($"Hide {message.Name}", () => new SlideActionDefinition { Type = "hideMessage", Id = message.Id, Label = message.Name });
    }

    private static IEnumerable<SidebarActionChoice> PropChoices(ShowPropPanelItem prop)
    {
        yield return new($"Show {prop.Name}", () => new SlideActionDefinition { Type = "prop", Id = prop.Id, Label = prop.Name, Value = prop.Text ?? prop.Name });
        yield return new($"Hide {prop.Name}", () => new SlideActionDefinition { Type = "hideProp", Id = prop.Id, Label = prop.Name });
    }

    private static IEnumerable<SidebarActionChoice> TimerChoices(ShowControlsSnapshot controls)
    {
        foreach (var timer in controls.Timers)
            yield return new($"Start {timer.Name}", () => new SlideActionDefinition { Type = "timer", Label = $"Start {timer.Name}", Value = timer.Id });

        if (controls.Timers.Count > 0)
            yield return Simple("Stop Timer", "stopTimer");
    }

    private static void AddIfAny(List<SidebarActionGroup> groups, string title, IEnumerable<SidebarActionChoice> choices)
    {
        var list = choices.ToList();
        if (list.Count > 0)
            groups.Add(new SidebarActionGroup(title, list));
    }
}
