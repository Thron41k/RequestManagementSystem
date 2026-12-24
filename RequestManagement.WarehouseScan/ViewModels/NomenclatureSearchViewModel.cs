using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.Services;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class NomenclatureSearchViewModel(LocalDatabaseService localDatabase) : ObservableObject
{
    private readonly LocalDatabaseService _localDatabase =
        localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));

    private List<LocalNomenclature> _allNomenclatures = [];
    private bool _initialized;

    public ObservableCollection<LocalNomenclature> Results { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _resultsSummary = "Загрузка локального каталога...";

    [ObservableProperty]
    private bool _isLoading;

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
            _initialized = true;
            ApplyFilter();
        }
        catch (Exception exception)
        {
            ResultsSummary = $"Не удалось загрузить локальный каталог: {exception.Message}";
        }
        finally
        {
            IsLoading = false;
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

        var term = SearchText.Trim();
        var filtered = string.IsNullOrEmpty(term)
            ? _allNomenclatures
            : _allNomenclatures.Where(item =>
                    Contains(item.Name, term) ||
                    Contains(item.Article, term) ||
                    Contains(item.Code, term))
                .ToList();

        Results.Clear();
        foreach (var item in filtered)
        {
            Results.Add(item);
        }

        ResultsSummary = string.IsNullOrEmpty(term)
            ? $"Номенклатур в локальной базе: {_allNomenclatures.Count}"
            : $"Найдено: {filtered.Count}";
    }
}
