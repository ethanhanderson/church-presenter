using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>Asks for the name, the date and the time of a service, and for a new one also what it starts with.</summary>
public static class PlanDialog
{
    /// <summary>Makes a service. Returns null when the user cancels.</summary>
    public static async Task<ServicePlan?> NewAsync(XamlRoot root, ServicePlan? from = null)
    {
        // A copy of the last service is the usual start, but it is not chosen here: most new weeks start from a template.
        var starts = new List<(string Text, ServicePlan? Plan)> { ("Nothing", null) };
        starts.AddRange(Plans.All.Where(p => p.IsTemplate).Select(p => ($"Template: {p.Name}", (ServicePlan?)p)));
        starts.AddRange(Plans.All.Where(p => !p.IsTemplate).OrderByDescending(p => p.IsCurrent).ThenByDescending(p => p.Date).Take(12).Select(p => ($"Copy of {p.ShortName}", (ServicePlan?)p)));
        int at = Math.Max(0, starts.FindIndex(s => s.Plan == (from ?? Plans.All.FirstOrDefault(p => p.IsTemplate))));
        var start = new ComboBox { Header = "Start with", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = starts.Select(s => s.Text).ToList(), SelectedIndex = at };
        AutomationProperties.SetAutomationId(start, "PlanStart");
        // The service starts with the group of what it is made from. Another one brings the versions of that group.
        var folders = new List<(string Name, Guid? Id)> { ("None", null) };
        var groups = SongVersions.Groups(from?.SongFolder);
        folders.AddRange(groups.Select(f => (f.Name, (Guid?)f.Id)));
        var group = new ComboBox { Header = "Music group", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = folders.Select(f => f.Name).ToList(), Description = "A song that has a version for this group comes in that version." };
        AutomationProperties.SetAutomationId(group, "PlanGroup");
        void Follow() => group.SelectedIndex = Math.Max(0, folders.FindIndex(f => f.Id == starts[Math.Max(0, start.SelectedIndex)].Plan?.SongFolder));
        start.SelectionChanged += (_, _) => Follow();
        Follow();
        var source = from ?? Plans.Current;
        var date = FreeSunday(source.IsTemplate ? AppLibrary.NextSunday() : source.Date);
        if (await AskAsync(root, "New service", "Create", from is { IsTemplate: true } ? from.Name : source.Name, date, groups.Count > 0 ? [start, group] : [start]) is not var (name, when)) return null;
        var plan = Plans.Create(name, when, starts[start.SelectedIndex].Plan);
        if (groups.Count > 0 && folders[group.SelectedIndex].Id is var chosen && chosen != plan.SongFolder) SongVersions.UseFolder(plan, chosen);
        return plan;
    }

    /// <summary>Changes the name and the date of a service, or the name of a template, as one undo step. Returns false when nothing changed.</summary>
    public static async Task<bool> EditAsync(XamlRoot root, ServicePlan plan)
    {
        if (await AskAsync(root, plan.IsTemplate ? "Rename template" : "Name and date", "Save", plan.Name, plan.IsTemplate ? null : plan.Date) is not var (name, when)) return false;
        var (oldName, oldDate) = (plan.Name, plan.Date);
        if (plan.IsTemplate) when = oldDate;
        if ((name, when) == (oldName, oldDate)) return false;
        void Set(string n, DateTime d) { (plan.Name, plan.Date) = (n, d); Library.RaiseChanged(); }
        UndoStack.Edit.Do(plan.IsTemplate ? "Rename template" : "Name and date of the service", () => Set(name, when), () => Set(oldName, oldDate), about: plan);
        return true;
    }

    /// <summary>The next week, at the same time, that has no service at that time yet.</summary>
    static DateTime FreeSunday(DateTime last)
    {
        var next = last.Date < DateTime.Today ? DateTime.Today.AddDays(((int)last.DayOfWeek - (int)DateTime.Today.DayOfWeek + 7) % 7) + last.TimeOfDay : last;
        while (Plans.All.Any(p => !p.IsTemplate && p.Date == next)) next = next.AddDays(7);
        return next;
    }

    static async Task<(string Name, DateTime When)?> AskAsync(XamlRoot root, string title, string action, string name, DateTime? when, params FrameworkElement[] more)
    {
        var box = new TextBox { Header = "Name", Text = name };
        AutomationProperties.SetAutomationId(box, "PlanNameBox");
        var panel = new StackPanel { Spacing = 16, MinWidth = 340, Children = { box } };
        CalendarDatePicker? day = null;
        TimePicker? time = null;
        if (when is { } w)
        {
            day = new CalendarDatePicker { Header = "Date", Date = new DateTimeOffset(DateTime.SpecifyKind(w.Date, DateTimeKind.Local)), HorizontalAlignment = HorizontalAlignment.Stretch };
            time = new TimePicker { Header = "Time", SelectedTime = w.TimeOfDay, MinuteIncrement = 5, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(day, "PlanDate");
            AutomationProperties.SetAutomationId(time, "PlanTime");
            panel.Children.Add(day);
            panel.Children.Add(time);
        }
        foreach (var m in more) panel.Children.Add(m);
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = title, Content = panel, PrimaryButtonText = action, CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            // A dialog sits in the popup layer, so it does not inherit the theme that Settings puts on the window content.
            RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        };
        void Check() => dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0 && (day is null || day.Date is not null);
        box.TextChanged += (_, _) => Check();
        if (day is not null) day.DateChanged += (_, _) => Check();
        box.Loaded += (_, _) => box.SelectAll();
        if (await dialog.AskAsync() != ContentDialogResult.Primary) return null;
        return (box.Text.Trim(), day?.Date is { } d ? d.Date + (time?.SelectedTime ?? TimeSpan.FromHours(9)) : default);
    }
}
