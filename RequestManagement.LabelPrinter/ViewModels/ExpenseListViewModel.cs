using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class ExpenseListViewModel(
    GrpcExpenseService expenseService,
    GrpcWarehouseService warehouseService,
    GrpcEquipmentService equipmentService) : ObservableObject
{
    private bool _isInitialized;

    [ObservableProperty] private ObservableCollection<ExpenseListItem> _expenses = [];
    [ObservableProperty] private Warehouse? _selectedWarehouse;
    [ObservableProperty] private Equipment? _selectedEquipment;
    [ObservableProperty] private DateTime _fromDate = DateTime.Today.AddDays(-14);
    [ObservableProperty] private DateTime _toDate = DateTime.Today;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _statusText = "Загрузка...";
    [ObservableProperty] private bool _isBusy;

    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public IReadOnlyList<Equipment> Equipment { get; private set; } = [];

    public bool HasSelectedExpenses => Expenses.Any(item => item.IsSelected);

    public string SelectionSummary =>
        $"Выбрано: {Expenses.Count(item => item.IsSelected)} из {Expenses.Count}";

    public async Task InitializeAsync()
    {
        if (_isInitialized)
        {
            return;
        }

        IsBusy = true;
        StatusText = "Загрузка справочников...";
        try
        {
            var warehousesTask = warehouseService.GetAllAsync();
            var equipmentTask = equipmentService.GetAllAsync();
            await Task.WhenAll(warehousesTask, equipmentTask);

            Warehouses = warehousesTask.Result;
            Equipment = equipmentTask.Result;
            OnPropertyChanged(nameof(Warehouses));
            OnPropertyChanged(nameof(Equipment));
            _isInitialized = true;

            await LoadExpensesCoreAsync();
        }
        catch (Exception exception)
        {
            SetErrorStatus(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task ReloadAsync() => LoadAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (FromDate.Date > ToDate.Date)
        {
            StatusText = "Дата начала периода не может быть позже даты окончания.";
            return;
        }

        IsBusy = true;
        StatusText = "Загрузка расходов...";
        try
        {
            await LoadExpensesCoreAsync();
        }
        catch (Exception exception)
        {
            SetErrorStatus(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadExpensesCoreAsync()
    {
        var items = await expenseService.GetAllAsync(
            SearchText,
            SelectedWarehouse?.Id ?? 0,
            SelectedEquipment?.Id ?? 0,
            FromDate,
            ToDate);

        foreach (var item in items)
        {
            item.PropertyChanged += OnExpensePropertyChanged;
        }

        Expenses = new ObservableCollection<ExpenseListItem>(
            items.OrderByDescending(item => item.Date).ThenBy(item => item.NomenclatureName));

        OnSelectionChanged();
        StatusText = $"Загружено расходов: {Expenses.Count}.";
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        var selected = Expenses.Where(item => item.IsSelected).ToArray();
        if (selected.Length == 0 || IsBusy)
        {
            return;
        }

        var answer = MessageBox.Show(
            $"Удалить выбранные строки расходов ({selected.Length})?\\n\\n" +
            "Для выдач WarehouseScan будут также удалены связанные строки перемещения.",
            "Удаление расходов",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await DeleteAsync(selected.Select(item => item.Id), selected.Length);
    }

    [RelayCommand]
    private async Task DeleteExpenseAsync(ExpenseListItem? expense)
    {
        if (expense is null || IsBusy)
        {
            return;
        }

        var answer = MessageBox.Show(
            $"Удалить расход «{expense.NomenclatureName}» от {expense.Date:dd.MM.yyyy}?\\n\\n" +
            "Для выдач WarehouseScan будут также удалены связанные строки перемещения.",
            "Удаление расхода",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await DeleteAsync([expense.Id], 1);
    }

    private async Task DeleteAsync(IEnumerable<int> ids, int count)
    {
        IsBusy = true;
        try
        {
            var success = await expenseService.DeleteAsync(ids);
            if (!success)
            {
                StatusText = "Сервер не подтвердил удаление расходов.";
                return;
            }

            await LoadExpensesCoreAsync();
            StatusText = $"Удалено строк расходов: {count}.";
        }
        catch (Exception exception)
        {
            SetErrorStatus(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var item in Expenses)
        {
            item.IsSelected = true;
        }

        OnSelectionChanged();
    }

    [RelayCommand]
    private void DeselectAll()
    {
        foreach (var item in Expenses)
        {
            item.IsSelected = false;
        }

        OnSelectionChanged();
    }

    [RelayCommand]
    private void ClearWarehouse() => SelectedWarehouse = null;

    [RelayCommand]
    private void ClearEquipment() => SelectedEquipment = null;

    private void OnExpensePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExpenseListItem.IsSelected))
        {
            OnSelectionChanged();
        }
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(HasSelectedExpenses));
        OnPropertyChanged(nameof(SelectionSummary));
    }

    private void SetErrorStatus(Exception exception)
    {
        StatusText = exception is RpcException { StatusCode: StatusCode.Unauthenticated }
            ? "Сессия завершена. Закройте окно и выполните вход повторно."
            : $"Не удалось загрузить расходы: {exception.Message}";
    }
}