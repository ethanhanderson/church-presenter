using Microsoft.UI.Xaml.Data;

namespace ChurchPresenter.Converters;

/// <summary>
/// Maps audience-visible <c>true</c> to the View glyph (&#xE890;),
/// <c>false</c> to the Hide glyph (&#xED1A;).
/// </summary>
public sealed class BoolToAudienceVisibilityGlyphConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true ? "\uE890" : "\uED1A";

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotImplementedException();
}
