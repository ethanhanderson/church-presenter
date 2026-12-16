using System.Collections.Generic;
using System.Linq;

using ChurchPresenter.Services.Output;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Common;

internal sealed record PresentationSizeChoice(string Name, string SourceLabel, string AspectRatio, SlideSizeDto Size);

internal static class PresentationSizeChoices
{
    public static IReadOnlyList<PresentationSizeChoice> Common { get; } =
    (PresentationSizeChoice[])[
        Create("4K UHD", 3840, 2160),
        Create("Full HD", 1920, 1080),
        Create("HD", 1280, 720),
        Create("WUXGA", 1920, 1200),
        Create("SXGA+", 1400, 1050),
        Create("4:3 Standard", 1440, 1080),
    ];

    public static PresentationSizeChoice Create(
        string sourceLabel,
        int width,
        int height,
        bool includeSourceLabel = false)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var aspectRatio = FormatAspectRatio(width, height);
        var sizeLabel = $"{width} x {height}";
        return new PresentationSizeChoice(
            includeSourceLabel ? $"{sourceLabel} - {sizeLabel}" : sizeLabel,
            sourceLabel,
            aspectRatio,
            new SlideSizeDto { Width = width, Height = height });
    }

    public static string FormatMenuLabel(PresentationSizeChoice choice, bool includeSourceLabel)
    {
        var size = $"{choice.Size.Width} x {choice.Size.Height}";
        return includeSourceLabel ? $"{choice.SourceLabel} - {size}" : size;
    }

    public static string FormatAspectRatio(int width, int height)
    {
        var divisor = GreatestCommonDivisor(Math.Abs(width), Math.Abs(height));
        return divisor == 0 ? "16:9" : $"{width / divisor}:{height / divisor}";
    }

    public static bool SizeMatches(PresentationSizeChoice left, SlideSizeDto size) =>
        left.Size.Width == size.Width && left.Size.Height == size.Height;

    public static IReadOnlyList<PresentationSizeChoice> FromConfiguredScreens(IOutputTopologyService? topology)
    {
        if (topology == null)
            return [];

        var snapshot = topology.GetSnapshot();
        var choices = new List<PresentationSizeChoice>();
        foreach (var screen in snapshot.Screens.Values.OrderBy(screen => screen.Kind).ThenBy(screen => screen.Name))
        {
            var targets = snapshot.GetLocalDisplayTargets(screen.Id)
                .Where(target => target.Monitor != null)
                .ToList();
            if (targets.Count == 0)
            {
                choices.Add(Create(
                    $"{screen.Name} screen",
                    screen.RenderSize.Width,
                    screen.RenderSize.Height,
                    includeSourceLabel: true));
                continue;
            }

            foreach (var target in targets)
            {
                var monitor = target.Monitor!;
                choices.Add(Create(
                    $"{screen.Name} screen - {monitor.Name}",
                    monitor.Width,
                    monitor.Height,
                    includeSourceLabel: true));
            }
        }

        return choices
            .GroupBy(choice => $"{choice.SourceLabel}|{choice.Size.Width}x{choice.Size.Height}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
    }

    public static async Task<PresentationSizeChoice?> PromptCustomAsync(
        FrameworkElement owner,
        PresentationSizeChoice currentSize)
    {
        var widthBox = new NumberBox
        {
            Header = "Width",
            Minimum = 1,
            Maximum = 16384,
            Value = currentSize.Size.Width,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var heightBox = new NumberBox
        {
            Header = "Height",
            Minimum = 1,
            Maximum = 16384,
            Value = currentSize.Size.Height,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var validationText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };

        var dialog = new ContentDialog
        {
            Title = "Custom Slide Size",
            PrimaryButtonText = "Use Size",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            Content = new StackPanel
            {
                MinWidth = 320,
                Spacing = 12,
                Children =
                {
                    widthBox,
                    heightBox,
                    validationText,
                },
            },
        }.ConfigureForPage(owner);

        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (double.IsNaN(widthBox.Value)
                || double.IsNaN(heightBox.Value)
                || widthBox.Value < 1
                || heightBox.Value < 1)
            {
                validationText.Text = "Enter a width and height greater than zero.";
                validationText.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return null;

        return Create(
            "Custom",
            (int)Math.Round(widthBox.Value),
            (int)Math.Round(heightBox.Value),
            includeSourceLabel: true);
    }

    public static void FillResizeMenu(
        IList<MenuFlyoutItemBase> items,
        IReadOnlyList<PresentationSizeChoice> screenChoices,
        Action<PresentationSizeChoice> apply,
        Func<Task> applyCustom)
    {
        foreach (var choice in screenChoices)
        {
            items.Add(CreateItem(FormatMenuLabel(choice, includeSourceLabel: true), choice, apply));
        }

        if (items.Count > 0)
            items.Add(new MenuFlyoutSeparator());

        foreach (var choice in Common)
        {
            items.Add(CreateItem(FormatMenuLabel(choice, includeSourceLabel: false), choice, apply));
        }

        items.Add(new MenuFlyoutSeparator());
        var customItem = new MenuFlyoutItem { Text = "Custom size..." };
        customItem.Click += async (_, _) => await applyCustom().ConfigureAwait(true);
        items.Add(customItem);
    }

    public static void FillResizeSubItem(
        MenuFlyoutSubItem menu,
        IReadOnlyList<PresentationSizeChoice> screenChoices,
        Action<PresentationSizeChoice> apply,
        Func<Task> applyCustom) =>
        FillResizeMenu(menu.Items, screenChoices, apply, applyCustom);

    private static MenuFlyoutItem CreateItem(
        string text,
        PresentationSizeChoice choice,
        Action<PresentationSizeChoice> apply)
    {
        var item = new MenuFlyoutItem { Text = text, Tag = choice };
        item.Click += (_, _) => apply(choice);
        return item;
    }

    public static void MarkSelected(IList<MenuFlyoutItemBase> items, SlideSizeDto? size)
    {
        foreach (var item in items.OfType<MenuFlyoutItem>())
        {
            item.Icon = item.Tag is PresentationSizeChoice choice && size != null && SizeMatches(choice, size)
                ? new SymbolIcon(Symbol.Accept)
                : null;
        }
    }

    private static int GreatestCommonDivisor(int left, int right)
    {
        while (right != 0)
        {
            var next = left % right;
            left = right;
            right = next;
        }

        return left;
    }
}
