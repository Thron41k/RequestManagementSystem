using System.Collections.ObjectModel;
using System.Windows;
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
    private readonly DispatcherTimer _filterTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private bool _isInitialized;
    private bool _isLoading;

    [ObservableProperty] private string _menuDeleteItemText = "Удалить отмеченные";
    [ObservableProperty] private ExpenseListItem? _selectedExpense;
    [ObservableProperty] private ObservableCollection<ExpenseListItem> _expenses = [];
    [ObservableProperty] private ObservableCollection<ExpenseDocumentListItem> _documents = [];
    [NotifyCanExecuteChangedFor(nameof(EditDocumentCommand))]
    [ObservableProperty] private ExpenseDocumentListItem? _selectedDocument;
    [ObservableProperty] private Warehouse _selectedWarehouse = new();
    [ObservableProperty] private Defect _selectedDefect = new();
    [ObservableProperty] private Equipment _selectedEquipment = new();
    [ObservableProperty] private Driver _selectedDriver = new();
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private DateTime _fromDate;
    [ObservableProperty] private DateTime _toDate;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Выберите склад.";

    public event Action<ExpenseListItem>? EditRequested;
    public event Action<ExpenseDocumentListItem>? DocumentEditRequested;
    public event Action<IReadOnlyList<ExpenseListItem>, DateTime, DateTime>? PrintRequested;

    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public IReadOnlyList<Equipment> Equipment { get; private set; } = [];
    public IReadOnlyList<Driver> Drivers { get; private set; } = [];
    public IReadOnlyList<Defect> Defects { get; private set; } = [];

    public ExpenseListViewModel(
        GrpcExpenseService expenseService,
        GrpcWarehouseService warehouseService,
        GrpcEquipmentService equipmentService,
        GrpcDriverService driverService,
        GrpcDefectService defectService)
    {
        _expenseService = expenseService;
        _warehouseService = warehouseService;
        _equipmentService = equipmentService;
        _driverService = driverService;
        _defectService = defectService;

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

    partial void OnSelectedDocumentChanged(ExpenseDocumentListItem? value)
    {
        SelectedExpense = value?.Items.FirstOrDefault();
        EditDocumentCommand.NotifyCanExecuteChanged();
    }

    private void OnDocumentSelectionChanged(object? sender, EventArgs e) =>
        ExpenseListCheckedUpdate();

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

    [RelayCommand]
    private Task RefreshExpenses() => LoadExpensesAsync();

    public async Task LoadExpensesAsync()
    {
        if (!_isInitialized || _isLoading) return;

        if (!ValidateDates()) return;

        if (SelectedWarehouse.Id == 0)
        {
            Expenses = [];
            UnsubscribeDocumentSelectionEvents();
            Documents = [];
            SelectedDocument = null;
            SelectedExpense = null;
            StatusText = "Выберите склад.";
            ExpenseListCheckedUpdate();
            return;
        }

        _isLoading = true;
        IsBusy = true;
        StatusText = "Загрузка расходов...";
        var selectedExpenseId = SelectedDocument?.Items.FirstOrDefault()?.Id;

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
            UnsubscribeDocumentSelectionEvents();
            Documents = CreateDocuments(Expenses);

            foreach (var document in Documents)
            {
                document.SelectionChanged += OnDocumentSelectionChanged;
            }

            // Keep the same document selected after refresh, even if its header changed.
            SelectedDocument = Documents.FirstOrDefault(document =>
                                   selectedExpenseId.HasValue &&
                                   document.Items.Any(item => item.Id == selectedExpenseId.Value))
                               ?? Documents.FirstOrDefault();

            ExpenseListCheckedUpdate();
            StatusText = $"Загружено документов: {Documents.Count}. Позиций: {Expenses.Count}.";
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

    private static ObservableCollection<ExpenseDocumentListItem> CreateDocuments(
        IEnumerable<ExpenseListItem> expenses)
    {
        var documents = expenses
            .GroupBy(ExpenseDocumentListItem.CreateGroupingKey)
            .Select(group => new ExpenseDocumentListItem(group.Key, group))
            .OrderByDescending(document => document.Date)
            .ThenBy(document => document.Code, StringComparer.CurrentCultureIgnoreCase);

        return new ObservableCollection<ExpenseDocumentListItem>(documents);
    }

    private void UnsubscribeDocumentSelectionEvents()
    {
        foreach (var document in Documents)
        {
            document.SelectionChanged -= OnDocumentSelectionChanged;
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

    [RelayCommand(CanExecute = nameof(CanEditDocument))]
    private void EditDocument()
    {
        var document = SelectedDocument;
        if (document is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(SearchText) || SelectedDefect.Id > 0)
        {
            MessageBox.Show(
                "Перед редактированием документа очистите фильтр номенклатуры и фильтр дефекта. " +
                "Иначе часть строк документа может быть скрыта.",
                "Редактирование документа",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        if (document.HasMixedExpenseTypes)
        {
            MessageBox.Show(
                "В документе смешаны обычные расходы и перемещения. " +
                "Сначала необходимо проверить и разделить эти строки.",
                "Редактирование документа",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (document.IsWarehouseTransfer &&
            (!document.DestinationWarehouseId.HasValue || !document.SourceWarehouseId.HasValue))
        {
            MessageBox.Show(
                "Не удалось однозначно определить исходный склад или склад получателя. " +
                "Редактирование документа запрещено, чтобы не нарушить связь с приходом и остатками.",
                "Редактирование документа",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (document.IsWarehouseTransfer &&
            string.IsNullOrWhiteSpace(document.Code) &&
            document.HasUnlinkedRows)
        {
            MessageBox.Show(
                "У перемещения без номера отсутствует полный набор ClientIssueId. " +
                "Невозможно безопасно сопоставить все расходные строки с парными приходами.",
                "Редактирование документа",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        DocumentEditRequested?.Invoke(document);
    }

    private bool CanEditDocument() => SelectedDocument is not null && !IsBusy;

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

        PrintRequested?.Invoke(selected, FromDate, ToDate);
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
        ExpenseListCheckedUpdate();
    }

    [RelayCommand]
    private void DeselectAll()
    {
        foreach (var item in Expenses) item.IsSelected = false;
        ExpenseListCheckedUpdate();
    }

    [RelayCommand]
    private void InvertSelected()
    {
        foreach (var item in Expenses) item.IsSelected = !item.IsSelected;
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
