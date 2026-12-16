using Microsoft.UI.Xaml;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

/// <summary>The shared macro field template, merged by the macro editor and the Macros panel (C825).</summary>
public sealed partial class MacroFieldTemplates : ResourceDictionary
{
    /// <summary>Loads the XAML. Without this call a merged instance is empty and every lookup of MacroFieldTemplate fails.</summary>
    public MacroFieldTemplates() => InitializeComponent();
}
