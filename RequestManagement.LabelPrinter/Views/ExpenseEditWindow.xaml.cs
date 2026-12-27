using System.ComponentModel;
using System.Globalization;
using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.Views;

public partial class ExpenseEditWindow : Window, INotifyPropertyChanged
{
    private readonly ExpenseListItem _expense;
    private readonly GrpcExpenseService _expenseService;
    private readonly GrpcEquipmentService _equipmentService;
    private readonly GrpcDriverService _driverService;
    private readonly GrpcDefectService _defectService;
    private readonly GrpcDefectGroupService _defectGroupService;
    private readonly GrpcEquipmentGroupService _equipmentGroupService;
    private IReadOnlyList<Equipment> _equipment = [];
    private IReadOnlyList<Driver> _drivers = [];
    private IReadOnlyList<Defect> _defects = [];

    private Equipment _selectedEquipment;
    private Driver _selectedDriver;
    private Defect _selectedDefect;
    private string _quantityText;
    private string _termText;
    private DateTime? _selectedDate;
    private string _statusText = string.Empty;

    public ExpenseEditWindow(
        ExpenseListItem expense,
        GrpcExpenseService expenseService,
        GrpcEquipmentService equipmentService,
        GrpcDriverService driverService,
        GrpcDefectService defectService,
        GrpcDefectGroupService defectGroupService,
        GrpcEquipmentGroupService equipmentGroupService)
    {
        InitializeComponent();

        _expense = expense;
        _expenseService = expenseService;
        _equipmentService = equipmentService;
        _driverService = driverService;
        _defectService = defectService;
        _defectGroupService = defectGroupService;
        _equipmentGroupService = equipmentGroupService;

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
        _selectedDefect = new Defect { Id = expense.DefectId, Name = expense.DefectName };
        _quantityText = expense.Quantity.ToString(CultureInfo.CurrentCulture);
        _termText = expense.Term == 0 ? string.Empty : expense.Term.ToString(CultureInfo.InvariantCulture);
        _selectedDate = expense.Date;

        DataContext = this;
        Loaded += OnLoaded;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string NomenclatureName { get; }
    public string NomenclatureArticle { get; }
    public string NomenclatureCode { get; }
    public string UnitOfMeasure { get; }
    public decimal AvailableQuantity { get; }

    public string EquipmentText => string.IsNullOrWhiteSpace(_selectedEquipment.Name)
        ? string.Empty
        : string.IsNullOrWhiteSpace(_selectedEquipment.StateNumber)
            ? _selectedEquipment.Name
            : $"{_selectedEquipment.Name} ({_selectedEquipment.StateNumber})";

    public string DriverText => _selectedDriver.FullName;
    public string DefectText => _selectedDefect.Name;
    public Visibility TermVisibility => _selectedDefect.Id == 4 ? Visibility.Visible : Visibility.Collapsed;

    public string QuantityText
    {
        get => _quantityText;
        set => SetField(ref _quantityText, value);
    }

    public string TermText
    {
        get => _termText;
        set => SetField(ref _termText, value);
    }

    public DateTime? SelectedDate
    {
        get => _selectedDate;
        set => SetField(ref _selectedDate, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        try
        {
            var equipmentTask = _equipmentService.GetAllAsync();
            var driversTask = _driverService.GetAllAsync();
            var defectsTask = _defectService.GetAllAsync();
            await Task.WhenAll(equipmentTask, driversTask, defectsTask);
            _equipment = equipmentTask.Result;
            _drivers = driversTask.Result;
            _defects = defectsTask.Result;

            _selectedEquipment = _equipment.FirstOrDefault(item => item.Id == _expense.EquipmentId) ?? _selectedEquipment;
            _selectedDriver = _drivers.FirstOrDefault(item => item.Id == _expense.DriverId) ?? _selectedDriver;
            _selectedDefect = _defects.FirstOrDefault(item => item.Id == _expense.DefectId) ?? _selectedDefect;
            NotifySelectionChanged();
        }
        catch (Exception exception)
        {
            StatusText = $"Не удалось загрузить справочники: {exception.Message}";
        }
    }

    private void SelectEquipment_Click(object sender, RoutedEventArgs e)
    {
        var picker = new EquipmentPickerWindow(
            _equipmentService,
            _equipmentGroupService,
            _selectedEquipment)
        {
            Owner = this
        };
        if (picker.ShowDialog() == true && picker.SelectedEquipment is not null)
        {
            _selectedEquipment = picker.SelectedEquipment;
            OnPropertyChanged(nameof(EquipmentText));
        }
    }

    private void SelectDriver_Click(object sender, RoutedEventArgs e)
    {
        var picker = new DriverPickerWindow(_driverService, _selectedDriver) { Owner = this };
        if (picker.ShowDialog() == true && picker.SelectedDriver is not null)
        {
            _selectedDriver = picker.SelectedDriver;
            OnPropertyChanged(nameof(DriverText));
        }
    }

    private void SelectDefect_Click(object sender, RoutedEventArgs e)
    {
        var picker = new DefectPickerWindow(
            _defectService,
            _defectGroupService,
            _selectedDefect)
        {
            Owner = this
        };
        if (picker.ShowDialog() == true && picker.SelectedDefect is not null)
        {
            _selectedDefect = picker.SelectedDefect;
            OnPropertyChanged(nameof(DefectText));
            OnPropertyChanged(nameof(TermVisibility));
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedEquipment.Id <= 0 || _selectedDriver.Id <= 0 || _selectedDefect.Id <= 0)
        {
            StatusText = "Выберите технику, водителя и дефект.";
            return;
        }

        if (!decimal.TryParse(QuantityText.Replace(',', '.'), NumberStyles.Number,
                CultureInfo.InvariantCulture, out var quantity) || quantity <= 0)
        {
            StatusText = "Укажите корректное количество.";
            return;
        }

        if (quantity > AvailableQuantity)
        {
            StatusText = "Введенное количество больше доступного остатка на складе.";
            return;
        }

        if (SelectedDate is null)
        {
            StatusText = "Укажите дату расхода.";
            return;
        }

        var term = 0;
        if (!string.IsNullOrWhiteSpace(TermText) &&
            !int.TryParse(TermText, NumberStyles.Integer, CultureInfo.InvariantCulture, out term))
        {
            StatusText = "Срок эксплуатации должен быть целым числом.";
            return;
        }

        try
        {
            var success = await _expenseService.UpdateAsync(
                _expense.Id,
                _expense.StockId,
                quantity,
                _selectedEquipment.Id,
                _selectedDriver.Id,
                _selectedDefect.Id,
                SelectedDate.Value,
                term);

            if (!success)
            {
                StatusText = "Сервер не подтвердил сохранение расхода.";
                return;
            }

            DialogResult = true;
        }
        catch (Exception exception)
        {
            StatusText = $"Не удалось сохранить расход: {exception.Message}";
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(EquipmentText));
        OnPropertyChanged(nameof(DriverText));
        OnPropertyChanged(nameof(DefectText));
        OnPropertyChanged(nameof(TermVisibility));
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(propertyName ?? string.Empty);
    }
}