using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Inspector.Sections;

public sealed partial class BlendModeSectionView : UserControl
{
    public BlendModeSectionView()
    {
        InitializeComponent();
    }

    private void BlendModeFlyout_Opening(object sender, object e)
    {
        if (sender is not MenuFlyout flyout || DataContext is not EditorWorkspaceViewModel viewModel)
            return;

        flyout.Items.Clear();
        string selected = viewModel.SelectedBlendMode;
        foreach (string mode in viewModel.BlendModeOptions)
        {
            var item = new MenuFlyoutItem
            {
                Text = FormatBlendModeLabel(mode),
                Tag = mode,
            };

            if (string.Equals(selected, mode, StringComparison.OrdinalIgnoreCase))
            {
                item.Icon = new FontIcon
                {
                    Glyph = "\uE73E",
                    FontSize = 16,
                };
            }

            item.Click += (_, _) => viewModel.SelectedBlendMode = mode;
            flyout.Items.Add(item);
        }
    }

    private static string FormatBlendModeLabel(string mode) => mode switch
    {
        "normal" => "Normal",
        "multiply" => "Multiply",
        "screen" => "Screen",
        "overlay" => "Overlay",
        "darken" => "Darken",
        "lighten" => "Lighten",
        "plusLighter" => "Plus lighter",
        _ => string.IsNullOrWhiteSpace(mode) ? "Normal" : mode,
    };
}
