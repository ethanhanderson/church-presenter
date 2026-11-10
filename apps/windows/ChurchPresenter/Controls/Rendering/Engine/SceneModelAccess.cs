#nullable enable

using System.Reflection;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Reads optional compiled fields that may be added to Application scene models without
/// requiring the WinUI host to take a hard dependency on every new property.
/// </summary>
internal static class SceneModelAccess
{
    public static double? TryGetDouble(object target, string propertyName)
    {
        PropertyInfo? property = target.GetType().GetProperty(propertyName);
        if (property == null)
            return null;

        return property.GetValue(target) switch
        {
            double value => value,
            float value => value,
            int value => value,
            _ => null,
        };
    }

    public static int? TryGetInt(object target, string propertyName)
    {
        PropertyInfo? property = target.GetType().GetProperty(propertyName);
        if (property == null)
            return null;

        return property.GetValue(target) switch
        {
            int value => value,
            double value => (int)Math.Round(value),
            float value => (int)Math.Round(value),
            _ => null,
        };
    }

    public static string? TryGetString(object target, string propertyName)
    {
        PropertyInfo? property = target.GetType().GetProperty(propertyName);
        return property?.GetValue(target) as string;
    }

    public static IReadOnlyList<double>? TryGetDashPattern(object target)
    {
        PropertyInfo? property = target.GetType().GetProperty("DashPattern")
            ?? target.GetType().GetProperty("Dash");
        if (property?.GetValue(target) is not IEnumerable<double> values)
            return null;

        double[] pattern = values.Select(static value => Math.Max(0, value)).ToArray();
        return pattern.Length > 0 ? pattern : null;
    }
}
