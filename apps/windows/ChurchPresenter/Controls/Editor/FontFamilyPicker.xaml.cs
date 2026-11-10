using System.ComponentModel;

using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

public sealed class FontFamilyRow : INotifyPropertyChanged
{
    private static Brush? _selectedBrush;
    private static Brush? _clearBrush;
    private bool _isSelected;

    public FontFamilyRow(string name, FontFamilyCategory category, bool drawsOwnName)
    {
        Name = name;
        Category = category;
        PreviewFace = drawsOwnName ? CreatePreviewFace(name) : new FontFamily("Segoe UI");
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; }

    public FontFamilyCategory Category { get; }

    public FontFamily PreviewFace { get; }

    public override string ToString() => Name;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
                return;

            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CheckVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RowBackground)));
        }
    }

    public Visibility CheckVisibility => _isSelected ? Visibility.Visible : Visibility.Collapsed;

    public Brush RowBackground => _isSelected ? SelectedBrush : ClearBrush;

    private static Brush SelectedBrush =>
        _selectedBrush ??= Application.Current.Resources["SubtleFillColorSecondaryBrush"] as Brush
            ?? ClearBrush;

    private static Brush ClearBrush => _clearBrush ??= new SolidColorBrush(Colors.Transparent);

    internal static FontFamily CreatePreviewFace(string family)
    {
        try
        {
            return new FontFamily(family + ", Segoe UI");
        }
        catch (Exception)
        {
            return new FontFamily("Segoe UI");
        }
    }
}

public sealed partial class FontFamilyPicker : UserControl
{
    private readonly List<FontFamilyRow> _rows = [];
    private bool _catalogReady;
    private bool _categoriesReady;
    private bool _syncingCategories;
    private bool _retainAfterNestedPopup;
    private bool _hideFromClose;
    private string _query = string.Empty;

    public FontFamilyPicker()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateTrigger();
    }

    public static readonly DependencyProperty SelectedFamilyProperty = DependencyProperty.Register(
        nameof(SelectedFamily),
        typeof(string),
        typeof(FontFamilyPicker),
        new PropertyMetadata(string.Empty, OnSelectedFamilyChanged));

    public static readonly DependencyProperty PresentationFamiliesProperty = DependencyProperty.Register(
        nameof(PresentationFamilies),
        typeof(IReadOnlyList<string>),
        typeof(FontFamilyPicker),
        new PropertyMetadata(null, OnPresentationFamiliesChanged));

    public string SelectedFamily
    {
        get => (string)GetValue(SelectedFamilyProperty);
        set => SetValue(SelectedFamilyProperty, value);
    }

    public IReadOnlyList<string>? PresentationFamilies
    {
        get => (IReadOnlyList<string>?)GetValue(PresentationFamiliesProperty);
        set => SetValue(PresentationFamiliesProperty, value);
    }

    private FontCategoryOption? CurrentCategory => CategoryBox.SelectedItem as FontCategoryOption;

    private static void OnSelectedFamilyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FontFamilyPicker picker)
            return;

        picker.UpdateTrigger();
        if (!picker._catalogReady)
            return;

        picker.IncludeNamedFamilies();
        picker.UpdateSelectionMarks();
    }

    private static void OnPresentationFamiliesChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FontFamilyPicker picker || !picker._catalogReady || !picker.FontFlyout.IsOpen)
            return;

        picker.IncludeNamedFamilies();
        if (picker.CurrentCategory?.PresentationOnly == true)
            picker.ApplyFilter(scrollToSelection: false);
        else
            picker.UpdateSelectionMarks();
    }

    private void FontFlyout_Opened(object sender, object e)
    {
        EnsureCatalog();
        EnsureCategories();
        IncludeNamedFamilies();
        ApplyFilter(scrollToSelection: true);
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void FontFlyout_Closing(FlyoutBase sender, FlyoutBaseClosingEventArgs args)
    {
        if (_hideFromClose)
        {
            _hideFromClose = false;
            return;
        }

        if (_retainAfterNestedPopup || CategoryBox.IsDropDownOpen || HasPointerCapture(FlyoutBody))
            args.Cancel = true;
    }

    private void FontFlyout_Closed(object sender, object e)
    {
        _hideFromClose = false;
        if (SearchBox.Text.Length > 0)
            SearchBox.Text = string.Empty;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        _hideFromClose = true;
        FontFlyout.Hide();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _query = SearchBox.Text ?? string.Empty;
        ClearSearchButton.Visibility = _query.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_catalogReady)
            ApplyFilter(scrollToSelection: false);
    }

    private void ClearSearchButton_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void CategoryBox_DropDownOpened(object sender, object e) =>
        _retainAfterNestedPopup = true;

    private void CategoryBox_DropDownClosed(object sender, object e)
    {
        _retainAfterNestedPopup = true;
        DispatcherQueue.TryEnqueue(() => _retainAfterNestedPopup = false);
    }

    private void CategoryBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingCategories || !_catalogReady)
            return;

        ApplyFilter(scrollToSelection: true);
    }

    private void FontList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not FontFamilyRow row)
            return;

        if (string.Equals(SelectedFamily, row.Name, StringComparison.Ordinal))
            return;

        SelectedFamily = row.Name;
    }

    private void EnsureCatalog()
    {
        if (_catalogReady)
            return;

        foreach (InstalledFontFamily font in InstalledFontCatalog.Catalog)
            _rows.Add(new FontFamilyRow(font.Name, font.Category, font.DrawsOwnName));

        _catalogReady = true;
        IncludeNamedFamilies();
    }

    private void EnsureCategories()
    {
        if (_categoriesReady)
            return;

        var options = new List<FontCategoryOption>
        {
            new("All fonts", null, false),
            new("In this presentation", null, true),
        };
        AddCategory(options, "Sans serif", FontFamilyCategory.SansSerif);
        AddCategory(options, "Serif", FontFamilyCategory.Serif);
        AddCategory(options, "Monospace", FontFamilyCategory.Monospace);
        AddCategory(options, "Script", FontFamilyCategory.Script);
        AddCategory(options, "Display", FontFamilyCategory.Display);
        AddCategory(options, "Symbol", FontFamilyCategory.Symbol);

        _syncingCategories = true;
        CategoryBox.ItemsSource = options;
        CategoryBox.SelectedIndex = 0;
        _syncingCategories = false;
        _categoriesReady = true;
    }

    private void AddCategory(List<FontCategoryOption> options, string label, FontFamilyCategory category)
    {
        if (_rows.Any(row => row.Category == category))
            options.Add(new FontCategoryOption(label, category, false));
    }

    private void IncludeNamedFamilies()
    {
        if (!string.IsNullOrWhiteSpace(SelectedFamily))
            IncludeFamily(SelectedFamily);

        IReadOnlyList<string>? presentation = PresentationFamilies;
        if (presentation == null)
            return;

        foreach (string family in presentation)
            IncludeFamily(family);
    }

    private void IncludeFamily(string name)
    {
        if (_rows.Any(row => string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase)))
            return;

        var row = new FontFamilyRow(name, FontFamilyCategory.Other, false);
        int insert = _rows.FindIndex(existing =>
            string.Compare(existing.Name, name, StringComparison.OrdinalIgnoreCase) > 0);
        if (insert < 0)
            _rows.Add(row);
        else
            _rows.Insert(insert, row);
    }

    private void ApplyFilter(bool scrollToSelection)
    {
        UpdateSelectionMarks();
        FontCategoryOption? category = CurrentCategory;
        string query = _query.Trim();
        HashSet<string>? presentation = null;
        if (category?.PresentationOnly == true)
        {
            presentation = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (PresentationFamilies != null)
            {
                foreach (string family in PresentationFamilies)
                {
                    if (!string.IsNullOrWhiteSpace(family))
                        presentation.Add(family);
                }
            }
        }

        var visible = new List<FontFamilyRow>();
        foreach (FontFamilyRow row in _rows)
        {
            if (category?.Category is FontFamilyCategory required && row.Category != required)
                continue;
            if (presentation != null && !presentation.Contains(row.Name))
                continue;
            if (query.Length > 0 && !row.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;

            visible.Add(row);
        }

        FontList.ItemsSource = visible;
        EmptyLabel.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FontList.Visibility = visible.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        if (!scrollToSelection)
            return;

        FontFamilyRow? selected = visible.FirstOrDefault(row => row.IsSelected);
        if (selected == null)
            return;

        DispatcherQueue.TryEnqueue(() => FontList.ScrollIntoView(selected));
    }

    private void UpdateSelectionMarks()
    {
        string selected = SelectedFamily ?? string.Empty;
        foreach (FontFamilyRow row in _rows)
        {
            row.IsSelected = !string.IsNullOrWhiteSpace(selected)
                && string.Equals(row.Name, selected, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void UpdateTrigger()
    {
        if (FamilyLabel == null)
            return;

        string family = SelectedFamily ?? string.Empty;
        if (string.IsNullOrWhiteSpace(family))
        {
            FamilyLabel.Text = "Font";
            FamilyLabel.ClearValue(TextBlock.FontFamilyProperty);
            FamilyLabel.Foreground = BrushOrDefault("TextFillColorSecondaryBrush");
            return;
        }

        FamilyLabel.Text = family;
        FamilyLabel.FontFamily = TriggerFace(family);
        FamilyLabel.Foreground = BrushOrDefault("TextFillColorPrimaryBrush");
    }

    private static FontFamily TriggerFace(string family)
    {
        foreach (InstalledFontFamily font in InstalledFontCatalog.Catalog)
        {
            if (!string.Equals(font.Name, family, StringComparison.OrdinalIgnoreCase))
                continue;

            return font.DrawsOwnName
                ? FontFamilyRow.CreatePreviewFace(family)
                : new FontFamily("Segoe UI");
        }

        return FontFamilyRow.CreatePreviewFace(family);
    }

    private static Brush BrushOrDefault(string key) =>
        Application.Current.Resources[key] as Brush ?? new SolidColorBrush(Colors.Black);

    private static bool HasPointerCapture(DependencyObject root)
    {
        if (root is UIElement { PointerCaptures.Count: > 0 })
            return true;

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            if (HasPointerCapture(VisualTreeHelper.GetChild(root, index)))
                return true;
        }

        return false;
    }

    private sealed record FontCategoryOption(string Label, FontFamilyCategory? Category, bool PresentationOnly)
    {
        public override string ToString() => Label;
    }
}
