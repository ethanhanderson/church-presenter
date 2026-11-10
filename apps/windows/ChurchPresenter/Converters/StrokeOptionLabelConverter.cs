using Microsoft.UI.Xaml.Data;

namespace ChurchPresenter.Converters;

public sealed class StrokeOptionLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is not string raw)
            return string.Empty;

        string kind = parameter as string ?? string.Empty;
        return kind.Equals("style", StringComparison.OrdinalIgnoreCase)
            ? FormatStrokeStyleLabel(raw)
            : kind.Equals("profile", StringComparison.OrdinalIgnoreCase)
                ? FormatStrokeWidthProfileLabel(raw)
                : kind.Equals("join", StringComparison.OrdinalIgnoreCase)
                    ? FormatStrokeJoinLabel(raw)
                    : FormatStrokePositionLabel(raw);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotSupportedException();

    internal static string FormatStrokePositionLabel(string position) => position switch
    {
        "center" => "Center",
        "inside" => "Inside",
        "outside" => "Outside",
        _ => string.IsNullOrWhiteSpace(position) ? "Center" : position,
    };

    internal static string FormatStrokeStyleLabel(string style) => style switch
    {
        "solid" => "Solid",
        "squareDash" => "Square dash",
        "shortDash" => "Short dash",
        "longDash" => "Long dash",
        _ => string.IsNullOrWhiteSpace(style) ? "Solid" : style,
    };

    internal static string FormatStrokeWidthProfileLabel(string profile) => profile switch
    {
        "wedge" => "Wedge",
        "taper" => "Taper",
        "quarterTaper" => "Quarter taper",
        "eye" => "Eye",
        "mirroredTaper" => "Mirrored taper",
        _ => "Uniform",
    };

    internal static string FormatStrokeJoinLabel(string join) => join switch
    {
        "miter" => "Miter",
        "bevel" => "Bevel",
        _ => "Round",
    };
}
