using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RequestManagement.WarehouseScan.Models;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class WarehousePickerViewModel : ObservableObject
{
    private readonly IReadOnlyList<LocalWarehouse> _allWarehouses;

    public ObservableCollection<LocalWarehouse> FilteredWarehouses { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private LocalWarehouse? _selectedWarehouse;

    [ObservableProperty]
    private string _resultsSummary = string.Empty;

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

        ApplyFilter();
    }

    partial void OnSearchTextChanged(string value)
    {
        // Typing a new query must not leave a previously selected, now hidden
        // warehouse available for accidental confirmation.
        SelectedWarehouse = null;
        ApplyFilter();
    }

    partial void OnSelectedWarehouseChanged(LocalWarehouse? value) =>
        OnPropertyChanged(nameof(CanSelect));

    private void ApplyFilter()
    {
        var query = SearchText.Trim();

        var filtered = string.IsNullOrEmpty(query)
            ? _allWarehouses
            : _allWarehouses
                .Where(item =>
                    Contains(item.Name, query) ||
                    Contains(item.Code, query))
                .ToArray();

        FilteredWarehouses.Clear();
        foreach (var warehouse in filtered)
        {
            FilteredWarehouses.Add(warehouse);
        }

        ResultsSummary = string.IsNullOrEmpty(query)
            ? $"Всего складов: {_allWarehouses.Count}"
            : $"Найдено: {filtered.Count} из {_allWarehouses.Count}";
    }

    private static bool Contains(string? source, string value) =>
        !string.IsNullOrEmpty(source) &&
        source.Contains(value, StringComparison.OrdinalIgnoreCase);
}