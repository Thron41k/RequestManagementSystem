using System.ComponentModel;
using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.Views;

public partial class ExpenseEditWindow : Window, INotifyPropertyChanged
{
    private const string TransferDefectName = "Перемещение";

    private readonly ExpenseListItem _expense;
    private readonly GrpcExpenseService _expenseService;
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcEquipmentService _equipmentService;
    private readonly GrpcDriverService _driverService;
    private readonly GrpcDefectService _defectService;
    private readonly GrpcDefectGroupService _defectGroupService;
    private readonly GrpcEquipmentGroupService _equipmentGroupService;
    private readonly bool _isWarehouseTransfer;

    private Equipment _selectedEquipment;
    private Driver _selectedDriver;
    private Defect _selectedDefect;
    private Warehouse? _selectedDestinationWarehouse;
    private string _quantityForExpense;
    private string _termForOperations;
    private DateTime? _selectedDate;

    public event PropertyChangedEventHandler? PropertyChanged;

    public RelayCommand SelectEquipmentCommand { get; }
    public RelayCommand ClearSelectedEquipmentCommand { get; }
    public RelayCommand SelectDriverCommand { get; }
    public RelayCommand ClearSelectedDriverCommand { get; }
    public RelayCommand SelectDefectCommand { get; }
    public RelayCommand ClearSelectedDefectCommand { get; }
    public RelayCommand SelectDestinationWarehouseCommand { get; }
    public RelayCommand ClearDestinationWarehouseCommand { get; }
    public RelayCommand SetMaxQuantityCommand { get; }
    public AsyncRelayCommand SaveExpenseToDatabaseCommand { get; }

    public string NomenclatureName { get; }
    public string NomenclatureArticle { get; }
    public string NomenclatureCode { get; }
    public string UnitOfMeasure { get; }
    public decimal AvailableQuantity { get; }

    public Equipment SelectedEquipment
    {
        get => _selectedEquipment;
        private set
        {
            if (ReferenceEquals(_selectedEquipment, value)) return;
            _selectedEquipment = value;
            OnPropertyChanged(nameof(SelectedEquipment));
            OnPropertyChanged(nameof(SelectedEquipmentText));
        }
    }

    public string SelectedEquipmentText => string.IsNullOrWhiteSpace(SelectedEquipment.Name)
        ? string.Empty
        : string.IsNullOrWhiteSpace(SelectedEquipment.StateNumber)
            ? SelectedEquipment.Name
            : $"{SelectedEquipment.Name} ({SelectedEquipment.StateNumber})";

    public Driver SelectedDriver
    {
        get => _selectedDriver;
        private set
        {
            if (ReferenceEquals(_selectedDriver, value)) return;
            _selectedDriver = value;
            OnPropertyChanged(nameof(SelectedDriver));
        }
    }

    public Defect SelectedDefect
    {
        get => _selectedDefect;
        private set
        {
            if (ReferenceEquals(_selectedDefect, value)) return;
            _selectedDefect = value;
            OnPropertyChanged(nameof(SelectedDefect));
            OnPropertyChanged(nameof(IsTermVisible));
        }
    }

    public bool IsTermVisible => SelectedDefect.Id == 4;
    public bool IsDestinationWarehouseVisible => _isWarehouseTransfer;

    public Warehouse? SelectedDestinationWarehouse
    {
        get => _selectedDestinationWarehouse;
        private set
        {
            if (ReferenceEquals(_selectedDestinationWarehouse, value)) return;
            _selectedDestinationWarehouse = value;
            OnPropertyChanged(nameof(SelectedDestinationWarehouse));
            OnPropertyChanged(nameof(SelectedDestinationWarehouseName));
        }
    }

    public string SelectedDestinationWarehouseName =>
        SelectedDestinationWarehouse?.Name ?? string.Empty;

    public string QuantityForExpense
    {
        get => _quantityForExpense;
        set
        {
            if (_quantityForExpense == value) return;
            _quantityForExpense = value;
            OnPropertyChanged(nameof(QuantityForExpense));
        }
    }

    public string TermForOperations
    {
        get => _termForOperations;
        set
        {
            if (_termForOperations == value) return;
            _termForOperations = value;
            OnPropertyChanged(nameof(TermForOperations));
        }
    }

    public DateTime? SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (_selectedDate == value) return;
            _selectedDate = value;
            OnPropertyChanged(nameof(SelectedDate));
        }
    }

    public ExpenseEditWindow(
        ExpenseListItem expense,
        GrpcExpenseService expenseService,
        GrpcWarehouseService warehouseService,
        GrpcEquipmentService equipmentService,
        GrpcDriverService driverService,
        GrpcDefectService defectService,
        GrpcDefectGroupService defectGroupService,
        GrpcEquipmentGroupService equipmentGroupService)
    {
        ArgumentNullException.ThrowIfNull(expense);

        InitializeComponent();

        _expense = expense;
        _expenseService = expenseService;
        _warehouseService = warehouseService;
        _equipmentService = equipmentService;
        _driverService = driverService;
        _defectService = defectService;
        _defectGroupService = defectGroupService;
        _equipmentGroupService = equipmentGroupService;
        _isWarehouseTransfer = string.Equals(
            expense.DefectName,
            TransferDefectName,
            StringComparison.OrdinalIgnoreCase);

        NomenclatureName = expense.NomenclatureName;
        NomenclatureArticle = expense.NomenclatureArticle;
        NomenclatureCode = expense.NomenclatureCode;
        UnitOfMeasure = expense.UnitOfMeasure;
        AvailableQuantity = expense.AvailableQuantity;

        _selectedEquipment = new Equipment
        {
            Id = expense.EquipmentId,
            Name = expense.EquipmentName,
            StateNumber = expense.EquipmentStateNumber
        };
        _selectedDriver = new Driver
        {
            Id = expense.DriverId,
            FullName = expense.DriverFullName,
            ShortName = expense.DriverName
        };
        _selectedDefect = new Defect
        {
            Id = expense.DefectId,
            Name = expense.DefectName
        };
        _quantityForExpense = expense.Quantity.ToString(CultureInfo.CurrentCulture);
        _termForOperations = expense.Term == 0
            ? string.Empty
            : expense.Term.ToString(CultureInfo.InvariantCulture);
        _selectedDate = expense.Date;

        SelectEquipmentCommand = new RelayCommand(SelectEquipment);
        ClearSelectedEquipmentCommand = new RelayCommand(() => SelectedEquipment = new Equipment());
        SelectDriverCommand = new RelayCommand(SelectDriver);
        ClearSelectedDriverCommand = new RelayCommand(() => SelectedDriver = new Driver());
        SelectDefectCommand = new RelayCommand(SelectDefect);
        ClearSelectedDefectCommand = new RelayCommand(() => SelectedDefect = new Defect());
        SelectDestinationWarehouseCommand = new RelayCommand(SelectDestinationWarehouse);
        ClearDestinationWarehouseCommand = new RelayCommand(() => SelectedDestinationWarehouse = null);
        SetMaxQuantityCommand = new RelayCommand(
            () => QuantityForExpense = AvailableQuantity.ToString(CultureInfo.CurrentCulture));
        SaveExpenseToDatabaseCommand = new AsyncRelayCommand(SaveExpenseAsync);

        DataContext = this;

        if (_isWarehouseTransfer)
        {
            Height = 610;
            MinHeight = 610;
        }

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;

        try
        {
            var equipmentTask = _equipmentService.GetAllAsync();
            var driversTask = _driverService.GetAllAsync();
            var defectsTask = _defectService.GetAllAsync();

            Task<Warehouse?>? destinationTask = _isWarehouseTransfer
                ? _expenseService.GetTransferDestinationWarehouseAsync(
                    _expense.WarehouseId,
                    _expense.Date,
                    _expense.Id)
                : null;

            if (destinationTask is null)
            {
                await Task.WhenAll(equipmentTask, driversTask, defectsTask);
            }
            else
            {
                await Task.WhenAll(equipmentTask, driversTask, defectsTask, destinationTask);
            }

            _selectedEquipment = equipmentTask.Result.FirstOrDefault(item => item.Id == _expense.EquipmentId)
                ?? _selectedEquipment;
            _selectedDriver = driversTask.Result.FirstOrDefault(item => item.Id == _expense.DriverId)
                ?? _selectedDriver;
            _selectedDefect = defectsTask.Result.FirstOrDefault(item => item.Id == _expense.DefectId)
                ?? _selectedDefect;

            if (destinationTask is not null)
            {
                SelectedDestinationWarehouse = await destinationTask;
            }

            NotifySelectionChanged();

            if (_isWarehouseTransfer && SelectedDestinationWarehouse is null)
            {
                MessageBox.Show(
                    "Не удалось автоматически определить склад получателя. Выберите его перед сохранением.",
                    "Склад получателя",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось загрузить данные для редактирования: {exception.Message}",
                "Редактирование расхода",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void SelectEquipment()
    {
        var picker = new EquipmentPickerWindow(
            _equipmentService,
            _equipmentGroupService,
            SelectedEquipment)
        {
            Owner = this
        };

        if (picker.ShowDialog() == true && picker.SelectedEquipment is not null)
        {
            SelectedEquipment = picker.SelectedEquipment;
        }
    }

    private void SelectDriver()
    {
        var picker = new DriverPickerWindow(_driverService, SelectedDriver)
        {
            Owner = this
        };

        if (picker.ShowDialog() == true && picker.SelectedDriver is not null)
        {
            SelectedDriver = picker.SelectedDriver;
        }
    }

    private void SelectDefect()
    {
        var picker = new DefectPickerWindow(
            _defectService,
            _defectGroupService,
            SelectedDefect)
        {
            Owner = this
        };

        if (picker.ShowDialog() == true && picker.SelectedDefect is not null)
        {
            SelectedDefect = picker.SelectedDefect;
        }
    }

    private void SelectDestinationWarehouse()
    {
        var picker = new WarehousePickerWindow(_warehouseService, _driverService)
        {
            Owner = this
        };
        picker.Initialize(SelectedDestinationWarehouse);

        if (picker.ShowDialog() == true && picker.SelectedWarehouse is not null)
        {
            SelectedDestinationWarehouse = picker.SelectedWarehouse;
        }
    }

    private async Task SaveExpenseAsync()
    {
        if (SelectedEquipment.Id <= 0 || SelectedDriver.Id <= 0 || SelectedDefect.Id <= 0)
        {
            MessageBox.Show(
                "Выберите технику, водителя и дефект.",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if ((!decimal.TryParse(
                 QuantityForExpense,
                 NumberStyles.Number,
                 CultureInfo.CurrentCulture,
                 out var quantity) &&
             !decimal.TryParse(
                 QuantityForExpense,
                 NumberStyles.Number,
                 CultureInfo.InvariantCulture,
                 out quantity)) ||
            quantity <= 0)
        {
            MessageBox.Show(
                "Укажите корректное количество.",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (quantity > AvailableQuantity + _expense.Quantity)
        {
            MessageBox.Show(
                "Введенное количество больше остатка на складе!",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (SelectedDate is null)
        {
            MessageBox.Show(
                "Укажите дату расхода.",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var term = 0;
        if (!string.IsNullOrWhiteSpace(TermForOperations) &&
            !int.TryParse(TermForOperations, NumberStyles.Integer, CultureInfo.InvariantCulture, out term))
        {
            MessageBox.Show(
                "Срок эксплуатации должен быть целым числом.",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (_isWarehouseTransfer && SelectedDestinationWarehouse is null)
        {
            MessageBox.Show(
                "Выберите склад получателя.",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        try
        {
            var success = await _expenseService.UpdateAsync(
                _expense.Id,
                _expense.StockId,
                quantity,
                SelectedEquipment.Id,
                SelectedDriver.Id,
                SelectedDefect.Id,
                SelectedDate.Value,
                term,
                destinationWarehouseId: _isWarehouseTransfer ? SelectedDestinationWarehouse!.Id : 0);

            if (!success)
            {
                MessageBox.Show(
                    "Сервер не подтвердил сохранение расхода.",
                    "Ошибка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            DialogResult = true;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось сохранить расход: {exception.Message}",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedEquipment));
        OnPropertyChanged(nameof(SelectedEquipmentText));
        OnPropertyChanged(nameof(SelectedDriver));
        OnPropertyChanged(nameof(SelectedDefect));
        OnPropertyChanged(nameof(IsTermVisible));
        OnPropertyChanged(nameof(SelectedDestinationWarehouse));
        OnPropertyChanged(nameof(SelectedDestinationWarehouseName));
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
