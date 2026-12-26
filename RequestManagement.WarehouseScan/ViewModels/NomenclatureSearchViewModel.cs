using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.Services;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class NomenclatureSearchViewModel(LocalDatabaseService localDatabase) : ObservableObject
{
    private const int MinimumSearchLength = 2;
    private const int PageSize = 30;

    private readonly LocalDatabaseService _localDatabase =
        localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));

    private List<LocalNomenclature> _allNomenclatures = [];
    private List<LocalNomenclature> _filteredNomenclatures = [];
    private Dictionary<int, double> _warehouseBalances = [];
    private bool _initialized;
    private string? _loadError;
    private int? _warehouseId;

    public ObservableCollection<LocalNomenclature> Results { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _resultsSummary = "Загрузка локального каталога...";

    [ObservableProperty]
    private string _stockFilterLabel = "Только в наличии";

    [ObservableProperty]
    private string _stockFilterStatus = "Выберите склад на главном экране, чтобы включить фильтр.";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _hasSearchQuery;

    [ObservableProperty]
    private bool _canFilterByStock;

    [ObservableProperty]
    private bool _isOnlyInStock = true;

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private int _totalPages = 1;

    public string PageDisplay => $"Страница {CurrentPage} из {TotalPages}";

    public bool CanGoToPreviousPage => CurrentPage > 1;

    public bool CanGoToNextPage => CurrentPage < TotalPages;

    public async Task InitializeAsync(int? warehouseId, string warehouseName)
    {
        if (_initialized || IsLoading)
        {
            return;
        }

        _warehouseId = warehouseId is > 0 ? warehouseId : null;
        CanFilterByStock = _warehouseId.HasValue;

        if (_warehouseId.HasValue)
        {
            StockFilterLabel = $"Только в наличии на складе «{warehouseName}»";
            StockFilterStatus = "Учитывается суммарный положительный остаток.";
        }

        IsLoading = true;
        ResultsSummary = "Загрузка локального каталога...";

        try
        {
            _allNomenclatures = await _localDatabase.GetNomenclaturesAsync();

            if (_warehouseId is int selectedWarehouseId)
            {
                try
                {
                    _warehouseBalances = await _localDatabase.GetAvailableStockBalancesAsync(selectedWarehouseId);
                }
                catch (Exception exception)
                {
                    CanFilterByStock = false;
                    IsOnlyInStock = false;
                    StockFilterStatus = $"Не удалось загрузить остатки: {exception.Message}";
                }
            }
        }
        catch (Exception exception)
        {
            _loadError = $"Не удалось загрузить локальный каталог: {exception.Message}";
        }
        finally
        {
            _initialized = true;
            IsLoading = false;
            ApplyFilter();
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnIsOnlyInStockChanged(bool value)
    {
        if (_initialized)
        {
            ApplyFilter();
        }
    }

    [RelayCommand]
    private void PreviousPage()
    {
        if (!CanGoToPreviousPage)
        {
            return;
        }

        CurrentPage--;
        ShowCurrentPage();
    }

    [RelayCommand]
    private void NextPage()
    {
        if (!CanGoToNextPage)
        {
            return;
        }

        CurrentPage++;
        ShowCurrentPage();
    }

    private static bool Contains(string? value, string term) =>
        value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private void ApplyFilter()
    {
        if (!_initialized)
        {
            return;
        }

        Results.Clear();

        if (_loadError is not null)
        {
            HasSearchQuery = false;
            ResultsSummary = _loadError;
            TotalPages = 1;
            CurrentPage = 1;
            NotifyPaginationChanged();
            return;
        }

        var term = SearchText.Trim();
        if (term.Length < MinimumSearchLength)
        {
            HasSearchQuery = false;
            ResultsSummary = term.Length == 0
                ? "Введите не менее двух символов для поиска."
                : "Введите ещё один символ, чтобы начать поиск.";
            _filteredNomenclatures = [];
            TotalPages = 1;
            CurrentPage = 1;
            NotifyPaginationChanged();
            return;
        }

        IEnumerable<LocalNomenclature> query = _allNomenclatures.Where(item =>
            Contains(item.Name, term) ||
            Contains(item.Article, term) ||
            Contains(item.Code, term));

        if (IsOnlyInStock && CanFilterByStock && _warehouseId.HasValue)
        {
            query = query.Where(item =>
                _warehouseBalances.TryGetValue(item.Id, out var balance) &&
                balance > 0);
        }

        _filteredNomenclatures = query.ToList();
        HasSearchQuery = true;
        ResultsSummary = $"Найдено: {_filteredNomenclatures.Count}";

        TotalPages = Math.Max(
            1,
            (int)Math.Ceiling(_filteredNomenclatures.Count / (double)PageSize));
        CurrentPage = 1;
        ShowCurrentPage();
    }

    private void ShowCurrentPage()
    {
        Results.Clear();

        var pageItems = _filteredNomenclatures
            .Skip((CurrentPage - 1) * PageSize)
            .Take(PageSize);

        foreach (var item in pageItems)
        {
            Results.Add(item);
        }

        NotifyPaginationChanged();
    }

    private void NotifyPaginationChanged()
    {
        OnPropertyChanged(nameof(PageDisplay));
        OnPropertyChanged(nameof(CanGoToPreviousPage));
        OnPropertyChanged(nameof(CanGoToNextPage));
    }
}
