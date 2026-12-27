using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using RequestManagement.Common.Models;
using RequestManagement.Common.Utilities;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class ExpenseListViewModel : ObservableObject
{
    private readonly GrpcExpenseService _expenseService;
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcEquipmentService _equipmentService;
    private readonly GrpcDriverService _driverService;
    private readonly GrpcDefectService _defectService;
    private readonly ExpensePrintService _printService;
    private readonly DispatcherTimer _filterTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private bool _isInitialized;
    private bool _isLoading;

    [ObservableProperty] private string _menuDeleteItemText = "Удалить отмеченные";
    [ObservableProperty] private ExpenseListItem? _selectedExpense;
    [ObservableProperty] private ObservableCollection<ExpenseListItem> _expenses = [];
    [ObservableProperty] private Warehouse _selectedWarehouse = new();
    [ObservableProperty] private Defect _selectedDefect = new();
    [ObservableProperty] private Equipment _selectedEquipment = new();
    [ObservableProperty] private Driver _selectedDriver = new();
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private DateTime _fromDate;
    [ObservableProperty] private DateTime _toDate;
    [ObservableProperty] private CollectionViewSource _expensesViewSource = new();
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Выберите склад.";

    public event Action<ExpenseListItem>? EditRequested;

    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public IReadOnlyList<Equipment> Equipment { get; private set; } = [];
    public IReadOnlyList<Driver> Drivers { get; private set; } = [];
    public IReadOnlyList<Defect> Defects { get; private set; } = [];

    public ExpenseListViewModel(
        GrpcExpenseService expenseService,
        GrpcWarehouseService warehouseService,
        GrpcEquipmentService equipmentService,
        GrpcDriverService driverService,
        GrpcDefectService defectService,
        ExpensePrintService printService)
    {
        _expenseService = expenseService;
        _warehouseService = warehouseService;
        _equipmentService = equipmentService;
        _driverService = driverService;
        _defectService = defectService;
        _printService = printService;

        var range = DateRangeHelper.GetCurrentHalfMonthRange();
        _fromDate = range.FromDate;
        _toDate = range.ToDate;

        _filterTimer.Tick += async (_, _) =>
        {
            _filterTimer.Stop();
            if (_isInitialized)
            {
                await LoadExpensesAsync();
            }
        };
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_isInitialized) return;
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    public async Task InitializeAsync()
    {
        if (_isInitialized) return;

        IsBusy = true;
        StatusText = "Загрузка справочников...";
        try
        {
            var warehousesTask = _warehouseService.GetAllAsync();
            var equipmentTask = _equipmentService.GetAllAsync();
            var driversTask = _driverService.GetAllAsync();
            var defectsTask = _defectService.GetAllAsync();

            await Task.WhenAll(warehousesTask, equipmentTask, driversTask, defectsTask);

            Warehouses = warehousesTask.Result;
            Equipment = equipmentTask.Result;
            Drivers = driversTask.Result;
            Defects = defectsTask.Result;

            OnPropertyChanged(nameof(Warehouses));
            OnPropertyChanged(nameof(Equipment));
            OnPropertyChanged(nameof(Drivers));
            OnPropertyChanged(nameof(Defects));

            _isInitialized = true;
            await LoadExpensesAsync();
        }
        catch (Exception exception)
        {
            HandleException(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task Load() => LoadExpensesAsync();

    public async Task LoadExpensesAsync()
    {
        if (!_isInitialized || _isLoading) return;

        if (!ValidateDates()) return;

        if (SelectedWarehouse.Id == 0)
        {
            Expenses = [];
            ExpensesViewSource = new CollectionViewSource { Source = Expenses };
            StatusText = "Выберите склад.";
            ExpenseListCheckedUpdate();
            return;
        }

        _isLoading = true;
        IsBusy = true;
        StatusText = "Загрузка расходов...";
        var sorts = ExpensesViewSource.View?.SortDescriptions.ToArray() ?? [];

        try
        {
            var items = await _expenseService.GetAllAsync(
                SearchText,
                SelectedWarehouse.Id,
                SelectedEquipment.Id,
                SelectedDriver.Id,
                SelectedDefect.Id,
                FromDate,
                ToDate);

            Expenses = new ObservableCollection<ExpenseListItem>(items);
            ExpensesViewSource = new CollectionViewSource { Source = Expenses };
            foreach (var sort in sorts)
            {
                ExpensesViewSource.View?.SortDescriptions.Add(sort);
            }

            ExpenseListCheckedUpdate();
            StatusText = $"Загружено расходов: {Expenses.Count}.";
        }
        catch (Exception exception)
        {
            HandleException(exception);
        }
        finally
        {
            _isLoading = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void DoubleClick()
    {
        if (SelectedExpense is not null)
        {
            EditRequested?.Invoke(SelectedExpense);
        }
    }

    [RelayCommand]
    private void ExpenseListCheckedUpdate()
    {
        MenuDeleteItemText = $"Удалить отмеченные({Expenses.Count(item => item.IsSelected)})";
    }

    [RelayCommand]
    private void Print()
    {
        var selected = Expenses.Where(item => item.IsSelected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Отметьте расходы, которые необходимо напечатать.",
                "Печать расходов", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            _printService.Print(selected);
        }
        catch (Exception exception)
        {
            MessageBox.Show($"Не удалось напечатать расходы.\n{exception.Message}",
                "Печать расходов", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private async Task ExpenseDeleteAsync()
    {
        if (SelectedExpense is null) return;

        var answer = MessageBox.Show(
            $"Удалить расход «{SelectedExpense.NomenclatureName}» от {SelectedExpense.Date:dd.MM.yyyy}?",
            "Удаление расхода", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (answer == MessageBoxResult.Yes)
        {
            await DeleteAsync([SelectedExpense.Id]);
        }
    }

    [RelayCommand]
    private async Task ExpenseDeleteRangeAsync()
    {
        var ids = Expenses.Where(item => item.IsSelected).Select(item => item.Id).ToArray();
        if (ids.Length == 0) return;

        var answer = MessageBox.Show(
            $"Удалить отмеченные расходы ({ids.Length})?",
            "Удаление расходов", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (answer == MessageBoxResult.Yes)
        {
            await DeleteAsync(ids);
        }
    }

    private async Task DeleteAsync(IEnumerable<int> ids)
    {
        if (IsBusy) return;

        IsBusy = true;
        try
        {
            var success = await _expenseService.DeleteAsync(ids);
            if (!success)
            {
                StatusText = "Сервер не подтвердил удаление расходов.";
                return;
            }

            await LoadExpensesAsync();
        }
        catch (Exception exception)
        {
            HandleException(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var item in Expenses) item.IsSelected = true;
        ExpensesViewSource.View?.Refresh();
        ExpenseListCheckedUpdate();
    }

    [RelayCommand]
    private void DeselectAll()
    {
        foreach (var item in Expenses) item.IsSelected = false;
        ExpensesViewSource.View?.Refresh();
        ExpenseListCheckedUpdate();
    }

    [RelayCommand]
    private void InvertSelected()
    {
        foreach (var item in Expenses) item.IsSelected = !item.IsSelected;
        ExpensesViewSource.View?.Refresh();
        ExpenseListCheckedUpdate();
    }

    [RelayCommand]
    private async Task ClearSelectedWarehouse()
    {
        SelectedWarehouse = new Warehouse();
        await LoadExpensesAsync();
    }

    [RelayCommand]
    private async Task ClearSelectedDefect()
    {
        SelectedDefect = new Defect();
        await LoadExpensesAsync();
    }

    [RelayCommand]
    private async Task ClearSelectedEquipment()
    {
        SelectedEquipment = new Equipment();
        await LoadExpensesAsync();
    }

    [RelayCommand]
    private async Task ClearSelectedDriver()
    {
        SelectedDriver = new Driver();
        await LoadExpensesAsync();
    }

    [RelayCommand]
    private void ClearSearchText() => SearchText = string.Empty;

    private bool ValidateDates()
    {
        if (FromDate == DateTime.MinValue || ToDate == DateTime.MinValue ||
            FromDate == DateTime.MaxValue || ToDate == DateTime.MaxValue)
        {
            StatusText = "Пожалуйста, выберите корректные даты.";
            return false;
        }

        if (FromDate.Date > ToDate.Date)
        {
            StatusText = "Дата начала не может быть позже даты окончания.";
            return false;
        }

        if (FromDate.Year < 2000 || ToDate.Year < 2000)
        {
            StatusText = "Даты не могут быть раньше 2000 года.";
            return false;
        }

        if ((ToDate.Date - FromDate.Date).TotalDays > 365)
        {
            StatusText = "Диапазон дат не должен превышать одного года.";
            return false;
        }

        return true;
    }

    private void HandleException(Exception exception)
    {
        StatusText = exception is RpcException { StatusCode: StatusCode.Unauthenticated }
            ? "Сессия завершена. Закройте окно и выполните вход повторно."
            : $"Не удалось загрузить расходы: {exception.Message}";
    }
}