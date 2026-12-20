using System.Globalization;

namespace ChurchPresenter.Data;

/// <summary>One service plan: a dated running order, or a template that new services start from.</summary>
public sealed class ServicePlan
{
    public string Name { get; init; } = "";
    public DateTime Date { get; init; }
    public int Items { get; init; }
    public bool IsTemplate { get; init; }
    public bool IsCurrent { get; set; }

    public string Month => IsTemplate ? "Templates" : Date.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    public string DayText => IsTemplate ? "" : Date.Day.ToString();
    public string WeekdayText => IsTemplate ? "" : Date.ToString("ddd", CultureInfo.CurrentCulture).ToUpperInvariant();
    public string DateText => IsTemplate ? "Template" : Date.ToString("ddd, MMM d", CultureInfo.CurrentCulture);
    public string Detail => $"{DateText} · {Items} items";
    /// <summary>The item count alone, for places that already show the date.</summary>
    public string ItemsText => $"{Items} items";
    public string Glyph => IsTemplate ? "\uE8A1" : "";
    public Microsoft.UI.Xaml.Visibility CurrentVisibility => IsCurrent ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility DateVisibility => IsTemplate ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
    public Microsoft.UI.Xaml.Visibility TemplateVisibility => IsTemplate ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
}

public sealed class PlanMonth : List<ServicePlan>
{
    public PlanMonth(string name, IEnumerable<ServicePlan> plans) : base(plans) => Name = name;
    public string Name { get; }
}

public static class Plans
{
    /// <summary>The prototype's "today", so Upcoming and Past stay stable.</summary>
    public static readonly DateTime Today = new(2026, 12, 17);

    public static List<ServicePlan> All { get; } = Build();

    static List<ServicePlan> Build()
    {
        var list = new List<ServicePlan>();
        var rng = new Random(7);
        for (var d = new DateTime(2026, 10, 4); d <= new DateTime(2027, 1, 31); d = d.AddDays(7))
        {
            list.Add(new() { Name = "Sunday 9:00", Date = d.AddHours(9), Items = 8 + rng.Next(4) });
            list.Add(new() { Name = "Sunday 11:00", Date = d.AddHours(11), Items = 8 + rng.Next(4) });
            var wed = d.AddDays(3);
            if (wed.Month is 11 or 12) list.Add(new() { Name = "Midweek prayer", Date = wed.AddHours(19), Items = 4 + rng.Next(3) });
        }
        list.Add(new() { Name = "Christmas Eve 4:00", Date = new DateTime(2026, 12, 24, 16, 0, 0), Items = 14 });
        list.Add(new() { Name = "Christmas Eve candlelight", Date = new DateTime(2026, 12, 24, 18, 0, 0), Items = 16 });
        list.Add(new() { Name = "Baptism Sunday", Date = new DateTime(2026, 11, 29, 13, 0, 0), Items = 9 });
        list.Add(new() { Name = "Youth night", Date = new DateTime(2026, 12, 18, 19, 0, 0), Items = 7 });
        list.Add(new() { Name = "New Year's Eve", Date = new DateTime(2026, 12, 31, 21, 0, 0), Items = 10 });
        list.Add(new() { Name = "Sunday service", IsTemplate = true, Items = 9 });
        list.Add(new() { Name = "Christmas Eve", IsTemplate = true, Items = 14 });
        list.Add(new() { Name = "Baptism Sunday", IsTemplate = true, Items = 9 });
        list.Add(new() { Name = "Midweek prayer", IsTemplate = true, Items = 5 });
        var current = list.First(p => p.Name == "Sunday 9:00" && p.Date.Date == new DateTime(2026, 12, 20));
        current.IsCurrent = true;
        current = new ServicePlan { Name = current.Name, Date = current.Date, Items = 10, IsCurrent = true };
        list[list.FindIndex(p => p.IsCurrent)] = current;
        return list;
    }

    public static ServicePlan Current => All.First(p => p.IsCurrent);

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
