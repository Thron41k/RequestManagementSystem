using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.Services;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class NomenclatureSearchViewModel(LocalDatabaseService localDatabase) : ObservableObject
{
    private const int MinimumSearchLength = 2;

    private readonly LocalDatabaseService _localDatabase =
        localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));

    private List<LocalNomenclature> _allNomenclatures = [];
    private bool _initialized;
    private string? _loadError;

    public ObservableCollection<LocalNomenclature> Results { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _resultsSummary = "Загрузка локального каталога...";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _hasSearchQuery;

    public async Task InitializeAsync()
    {
        if (_initialized || IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            _allNomenclatures = await _localDatabase.GetNomenclaturesAsync();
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
            return;
        }

        var term = SearchText.Trim();
        if (term.Length < MinimumSearchLength)
        {
            HasSearchQuery = false;
            ResultsSummary = term.Length == 0
                ? "Введите не менее двух символов для поиска."
                : "Введите ещё один символ, чтобы начать поиск.";
            return;
        }

        var filtered = _allNomenclatures
            .Where(item =>
                Contains(item.Name, term) ||
                Contains(item.Article, term) ||
                Contains(item.Code, term))
            .ToList();

        HasSearchQuery = true;
        foreach (var item in filtered)
        {
            Results.Add(item);
        }

        ResultsSummary = $"Найдено: {filtered.Count}";
    }
}
