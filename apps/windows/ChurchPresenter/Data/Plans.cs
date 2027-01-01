using System.Globalization;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Data;

/// <summary>One item of a plan: which presentation, and the arrangement this service plays. Title is a copy, for when the presentation is gone.</summary>
public sealed record PlanEntry(Guid Presentation, string Title, Guid? Arrangement = null);

/// <summary>A header of a service with its items. A header with no color is a plain one.</summary>
public sealed record PlanSection(string Name, PlanEntry[] Items, Windows.UI.Color? Color = null);

/// <summary>One service plan: a dated running order, or a template that new services start from.</summary>
public sealed class ServicePlan : IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";
    DateTime _date;
    /// <summary>The time on the wall clock where the service is, with no time zone, so it does not move when the PC travels.</summary>
    public DateTime Date { get => _date; set => _date = DateTime.SpecifyKind(value, DateTimeKind.Unspecified); }
    public bool IsTemplate { get; init; }
    public PlanSection[] Sections { get; set; } = [];
    /// <summary>The folder of the music group of this service: a song that has a version there comes in that version. Null when nobody chose one, or when the folder is gone.</summary>
    public Guid? SongFolder { get; set; }
    public string SongFolderName => Library.FolderName(SongFolder);

    [JsonIgnore] public bool IsCurrent { get; set; }
    public int Items => Sections.Sum(s => s.Items.Length);
    /// <summary>The name with its date, because most services have the same name every week.</summary>
    public string ShortName => IsTemplate ? Name : $"{Name} · {Date.ToString("MMM d", CultureInfo.CurrentCulture)}";

    /// <summary>What a screen reader says for its row.</summary>
    public string SpokenName => $"{Name}, {DateText}, {RowText}{(IsCurrent ? ", open" : "")}";

    public string MoreName => $"More options for {ShortName}";
    public string Month => IsTemplate ? "Templates" : Date.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    public string DayText => IsTemplate ? "" : Date.Day.ToString();
    public string WeekdayText => IsTemplate ? "" : Date.ToString("ddd", CultureInfo.CurrentCulture).ToUpperInvariant();
    public string DateText => IsTemplate ? "Template" : Date.ToString("ddd, MMM d", CultureInfo.CurrentCulture);
    public string Detail => $"{DateText} · {RowText}";
    /// <summary>The item count alone, for places that already show the date.</summary>
    public string ItemsText => Items == 1 ? "1 item" : $"{Items} items";
    /// <summary>The same with the music group.</summary>
    public string RowText => SongFolderName is { Length: > 0 } group ? $"{ItemsText} · {group}" : ItemsText;
    public string Glyph => IsTemplate ? "\uE8A1" : "";
    public Microsoft.UI.Xaml.Visibility CurrentVisibility => IsCurrent ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility DateVisibility => IsTemplate ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
    public Microsoft.UI.Xaml.Visibility TemplateVisibility => IsTemplate ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
}

public sealed class PlanMonth : List<ServicePlan>
{
    public PlanMonth(string name, IEnumerable<ServicePlan> plans) : base(plans) => Name = name;
    public string Name { get; }
    /// <summary>A screen reader takes the name of a group from here.</summary>
    public override string ToString() => Name;
}

public static class Plans
{
    public static DateTime Today => DateTime.Today;

    public static List<ServicePlan> All { get; } = [];

    /// <summary>The open service. Requires: a library or a scenario is open.</summary>
    public static ServicePlan Current => All.First(p => p.IsCurrent);

    public static IEnumerable<ServicePlan> Using(Guid presentation) => All.Where(p => p.Sections.Any(s => s.Items.Any(i => i.Presentation == presentation)));

    /// <summary>The service to open first: the next one, or the last one when none is ahead.</summary>
    public static ServicePlan? Nearest => All.Where(p => !p.IsTemplate && p.Date >= Today).MinBy(p => p.Date) ?? All.Where(p => !p.IsTemplate).MaxBy(p => p.Date);

    /// <summary>Makes a service. Its items come from a template or another service, or it has one empty section.</summary>
    public static ServicePlan Create(string name, DateTime date, ServicePlan? from, bool template = false)
    {
        AppLibrary.ReadCurrentPlan();
        var plan = new ServicePlan
        {
            Name = name.Trim().Length > 0 ? name.Trim() : "New service", Date = date, IsTemplate = template, SongFolder = from?.SongFolder,
            Sections = from is { Sections.Length: > 0 } ? [.. from.Sections] : [new("Service", [])],
        };
        All.Add(plan);
        return plan;
    }

    /// <summary>Makes a template with the running order that a service has now.</summary>
    public static ServicePlan SaveAsTemplate(ServicePlan plan) =>
        Create(Library.FreeName(plan.Name, All.Where(p => p.IsTemplate).Select(p => p.Name)), default, plan, template: true);

    /// <summary>Deletes a service or a template, not its presentations. The open service cannot go. Ctrl+Z puts it back.</summary>
    public static bool Delete(ServicePlan plan)
    {
        int at = All.IndexOf(plan);
        if (at < 0 || plan.IsCurrent) return false;
        All.RemoveAt(at);
        Trash.Push("plans", plan.Name, () => { if (!All.Contains(plan)) All.Insert(Trash.At(at, All.Count), plan); }, plan.Id);
        return true;
    }

    /// <summary>
    /// Plans for one picker tab, grouped by month. Upcoming runs soonest first; Past runs latest first.
    /// A search ignores the tab: the user who types knows the service, not whether it is past or upcoming.
    /// </summary>
    public static List<PlanMonth> Query(int tab, string q)
    {
        var upcoming = All.Where(p => !p.IsTemplate && p.Date >= Today).OrderBy(p => p.Date);
        var past = All.Where(p => !p.IsTemplate && p.Date < Today).OrderByDescending(p => p.Date);
        var templates = All.Where(p => p.IsTemplate);
        IEnumerable<ServicePlan> plans = q.Length > 0
            ? upcoming.Concat(past).Concat(templates).Where(p => Matches(p, q))
            : tab switch { 0 => upcoming, 1 => past, _ => templates };
        return plans.GroupBy(p => p.Month).Select(g => new PlanMonth(g.Key, g)).ToList();
    }

    static bool Matches(ServicePlan p, string q) =>
        q.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w =>
            p.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || p.DateText.Contains(w, StringComparison.OrdinalIgnoreCase) || p.Month.Contains(w, StringComparison.OrdinalIgnoreCase));
}
