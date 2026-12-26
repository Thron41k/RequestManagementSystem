using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RequestManagement.WarehouseScan.Models;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class ReferencePickerViewModel : ObservableObject
{
    private readonly IReadOnlyList<ReferencePickerItem> _allItems;

    public ObservableCollection<ReferencePickerItem> FilteredItems { get; } = [];

    public string PageTitle { get; }

    public string Description { get; }

    public string SearchPlaceholder { get; }

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private ReferencePickerItem? _selectedItem;

    [ObservableProperty]
    private string _resultsSummary = string.Empty;

    public bool CanSelect => SelectedItem is not null;

    public ReferencePickerViewModel(
        string pageTitle,
        string description,
        string searchPlaceholder,
        IEnumerable<ReferencePickerItem> items,
        int? selectedId)
    {
        PageTitle = string.IsNullOrWhiteSpace(pageTitle)
            ? throw new ArgumentException("Заголовок экрана обязателен.", nameof(pageTitle))
            : pageTitle;
        Description = description ?? string.Empty;
        SearchPlaceholder = string.IsNullOrWhiteSpace(searchPlaceholder)
            ? "Поиск..."
            : searchPlaceholder;

        ArgumentNullException.ThrowIfNull(items);

        _allItems = items
            .OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Subtitle, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        _selectedItem = _allItems.FirstOrDefault(item => item.Id == selectedId);
        ApplyFilter();
    }

    partial void OnSearchTextChanged(string value)
    {
        SelectedItem = null;
        ApplyFilter();
    }

    partial void OnSelectedItemChanged(ReferencePickerItem? value) =>
        OnPropertyChanged(nameof(CanSelect));

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        var filtered = _allItems
            .Where(item =>
                string.IsNullOrEmpty(query) ||
                Contains(item.Title, query) ||
                Contains(item.Subtitle, query) ||
                Contains(item.SearchText, query))
            .ToArray();

        FilteredItems.Clear();
        foreach (var item in filtered)
        {
            FilteredItems.Add(item);
        }

        ResultsSummary = string.IsNullOrEmpty(query)
            ? $"Всего вариантов: {_allItems.Count}"
            : $"Найдено: {filtered.Length} из {_allItems.Count}";
    }

    private static bool Contains(string? source, string value) =>
        !string.IsNullOrEmpty(source) &&
        source.Contains(value, StringComparison.OrdinalIgnoreCase);
}
