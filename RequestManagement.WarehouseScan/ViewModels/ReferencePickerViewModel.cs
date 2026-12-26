using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RequestManagement.WarehouseScan.Models;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class ReferencePickerViewModel : ObservableObject
{
    private const int PageSize = 10;
    private readonly IReadOnlyList<ReferencePickerItem> _allItems;
    private IReadOnlyList<ReferencePickerItem> _matchingItems = [];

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

    public int CurrentPage { get; private set; } = 1;

    public int TotalPages => Math.Max(1, (int)Math.Ceiling(_matchingItems.Count / (double)PageSize));

    public string PageDisplay => $"Страница {CurrentPage} из {TotalPages}";

    public bool HasMultiplePages => TotalPages > 1;

    public bool CanGoPrevious => CurrentPage > 1;

    public bool CanGoNext => CurrentPage < TotalPages;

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
        ApplyFilter(resetToSelectedPage: true);
    }

    partial void OnSearchTextChanged(string value)
    {
        SelectedItem = null;
        ApplyFilter();
    }

    partial void OnSelectedItemChanged(ReferencePickerItem? value) =>
        OnPropertyChanged(nameof(CanSelect));

    public void MoveToPreviousPage() => ChangePage(CurrentPage - 1);

    public void MoveToNextPage() => ChangePage(CurrentPage + 1);

    private void ChangePage(int page)
    {
        var targetPage = Math.Clamp(page, 1, TotalPages);
        if (targetPage == CurrentPage)
        {
            return;
        }

        SelectedItem = null;
        CurrentPage = targetPage;
        RefreshPage();
    }

    private void ApplyFilter(bool resetToSelectedPage = false)
    {
        var query = SearchText.Trim();
        _matchingItems = _allItems
            .Where(item =>
                string.IsNullOrEmpty(query) ||
                Contains(item.Title, query) ||
                Contains(item.Subtitle, query) ||
                Contains(item.SearchText, query))
            .ToArray();

        CurrentPage = 1;
        if (resetToSelectedPage && SelectedItem is not null)
        {
            var selectedIndex = Array.FindIndex(
                _matchingItems.ToArray(),
                item => item.Id == SelectedItem.Id);
            if (selectedIndex >= 0)
            {
                CurrentPage = selectedIndex / PageSize + 1;
            }
        }

        ResultsSummary = string.IsNullOrEmpty(query)
            ? $"Всего вариантов: {_allItems.Count}"
            : $"Найдено: {_matchingItems.Count} из {_allItems.Count}";

        RefreshPage();
    }

    private void RefreshPage()
    {
        CurrentPage = Math.Clamp(CurrentPage, 1, TotalPages);

        FilteredItems.Clear();
        foreach (var item in _matchingItems
                     .Skip((CurrentPage - 1) * PageSize)
                     .Take(PageSize))
        {
            FilteredItems.Add(item);
        }

        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(PageDisplay));
        OnPropertyChanged(nameof(HasMultiplePages));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
    }

    private static bool Contains(string? source, string value) =>
        !string.IsNullOrEmpty(source) &&
        source.Contains(value, StringComparison.OrdinalIgnoreCase);
}
