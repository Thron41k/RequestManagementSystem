using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RequestManagement.WarehouseScan.Models;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class WarehousePickerViewModel : ObservableObject
{
    private const int PageSize = 10;
    private readonly IReadOnlyList<LocalWarehouse> _allWarehouses;
    private IReadOnlyList<LocalWarehouse> _matchingWarehouses = [];

    public ObservableCollection<LocalWarehouse> FilteredWarehouses { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private LocalWarehouse? _selectedWarehouse;

    [ObservableProperty]
    private string _resultsSummary = string.Empty;

    public int CurrentPage { get; private set; } = 1;

    public int TotalPages => Math.Max(1, (int)Math.Ceiling(_matchingWarehouses.Count / (double)PageSize));

    public string PageDisplay => $"Страница {CurrentPage} из {TotalPages}";

    public bool HasMultiplePages => TotalPages > 1;

    public bool CanGoPrevious => CurrentPage > 1;

    public bool CanGoNext => CurrentPage < TotalPages;

    public bool CanSelect => SelectedWarehouse is not null;

    public WarehousePickerViewModel(
        IEnumerable<LocalWarehouse> warehouses,
        LocalWarehouse? selectedWarehouse)
    {
        ArgumentNullException.ThrowIfNull(warehouses);

        _allWarehouses = warehouses
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Code, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        _selectedWarehouse = _allWarehouses
            .FirstOrDefault(item => item.Id == selectedWarehouse?.Id);

        ApplyFilter(resetToSelectedPage: true);
    }

    partial void OnSearchTextChanged(string value)
    {
        // A new query must not retain a selection hidden by filtering.
        SelectedWarehouse = null;
        ApplyFilter();
    }

    partial void OnSelectedWarehouseChanged(LocalWarehouse? value) =>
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

        SelectedWarehouse = null;
        CurrentPage = targetPage;
        RefreshPage();
    }

    private void ApplyFilter(bool resetToSelectedPage = false)
    {
        var query = SearchText.Trim();
        _matchingWarehouses = _allWarehouses
            .Where(item =>
                string.IsNullOrEmpty(query) ||
                Contains(item.Name, query) ||
                Contains(item.Code, query))
            .ToArray();

        CurrentPage = 1;
        if (resetToSelectedPage && SelectedWarehouse is not null)
        {
            var selectedIndex = Array.FindIndex(
                _matchingWarehouses.ToArray(),
                item => item.Id == SelectedWarehouse.Id);
            if (selectedIndex >= 0)
            {
                CurrentPage = selectedIndex / PageSize + 1;
            }
        }

        ResultsSummary = string.IsNullOrEmpty(query)
            ? $"Всего складов: {_allWarehouses.Count}"
            : $"Найдено: {_matchingWarehouses.Count} из {_allWarehouses.Count}";

        RefreshPage();
    }

    private void RefreshPage()
    {
        CurrentPage = Math.Clamp(CurrentPage, 1, TotalPages);

        FilteredWarehouses.Clear();
        foreach (var warehouse in _matchingWarehouses
                     .Skip((CurrentPage - 1) * PageSize)
                     .Take(PageSize))
        {
            FilteredWarehouses.Add(warehouse);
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
