using System.ComponentModel;
using System.Windows;
using Grpc.Core;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.Views;

public partial class ExpenseDocumentEditWindow : Window, INotifyPropertyChanged
{
    private readonly ExpenseDocumentListItem _document;
    private readonly GrpcExpenseService _expenseService;
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcEquipmentService _equipmentService;
    private readonly GrpcDriverService _driverService;
    private readonly GrpcEquipmentGroupService _equipmentGroupService;

    private string _documentNumber;
    private DateTime? _selectedDate;
    private Equipment _selectedEquipment;
    private Driver _selectedDriver;
    private Warehouse? _selectedDestinationWarehouse;
    private bool _isBusy;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string DocumentNumber
    {
        get => _documentNumber;
        set
        {
            if (_documentNumber == value) return;
            _documentNumber = value;
            OnPropertyChanged(nameof(DocumentNumber));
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
            OnPropertyChanged(nameof(CanSave));
        }
    }

    public Equipment SelectedEquipment
    {
        get => _selectedEquipment;
        private set
        {
            if (ReferenceEquals(_selectedEquipment, value)) return;
            _selectedEquipment = value;
            OnPropertyChanged(nameof(SelectedEquipment));
            OnPropertyChanged(nameof(SelectedEquipmentText));
            OnPropertyChanged(nameof(CanSave));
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
            OnPropertyChanged(nameof(CanSave));
        }
    }

    public Warehouse? SelectedDestinationWarehouse
    {
        get => _selectedDestinationWarehouse;
        private set
        {
            if (ReferenceEquals(_selectedDestinationWarehouse, value)) return;
            _selectedDestinationWarehouse = value;
            OnPropertyChanged(nameof(SelectedDestinationWarehouse));
            OnPropertyChanged(nameof(CanSave));
        }
    }

    public bool IsWarehouseTransfer => _document.IsWarehouseTransfer;
    public string DocumentSummary =>
        $"Строк документа: {_document.ItemsCount}. Изменения будут применены ко всем строкам.";

    public string StatusMessage
    {
        get
        {
            if (_document.HasMixedExpenseTypes)
            {
                return "Документ содержит обычные расходы и перемещения одновременно. " +
                       "Редактирование заблокировано, чтобы не нарушить связи с приходами.";
            }

            if (_document.IsWarehouseTransfer &&
                (!_document.DestinationWarehouseId.HasValue || !_document.SourceWarehouseId.HasValue))
            {
                return "Не удалось однозначно определить исходный склад или склад получателя. " +
                       "Редактирование документа заблокировано.";
            }

            if (_document.IsWarehouseTransfer &&
                string.IsNullOrWhiteSpace(_document.Code) &&
                _document.HasUnlinkedRows)
            {
                return "У перемещения без номера отсутствует полный набор ClientIssueId. " +
                       "Невозможно безопасно найти все парные приходы.";
            }

            return string.Empty;
        }
    }

    public bool CanSave =>
        !_isBusy &&
        !_document.HasMixedExpenseTypes &&
        !(_document.IsWarehouseTransfer &&
          string.IsNullOrWhiteSpace(_document.Code) &&
          _document.HasUnlinkedRows) &&
        (!_document.IsWarehouseTransfer ||
         (_document.DestinationWarehouseId.HasValue &&
          _document.SourceWarehouseId.HasValue &&
          SelectedDestinationWarehouse is { Id: > 0 }));

    public ExpenseDocumentEditWindow(
        ExpenseDocumentListItem document,
        GrpcExpenseService expenseService,
        GrpcWarehouseService warehouseService,
        GrpcEquipmentService equipmentService,
        GrpcDriverService driverService,
        GrpcEquipmentGroupService equipmentGroupService)
    {
        ArgumentNullException.ThrowIfNull(document);

        InitializeComponent();

        _document = document;
        _expenseService = expenseService;
        _warehouseService = warehouseService;
        _equipmentService = equipmentService;
        _driverService = driverService;
        _equipmentGroupService = equipmentGroupService;

        var first = document.Items[0];
        _documentNumber = document.Code;
        _selectedDate = document.Date;
        _selectedEquipment = new Equipment
        {
            Id = first.EquipmentId,
            Name = first.EquipmentName,
            StateNumber = first.EquipmentStateNumber
        };
        _selectedDriver = new Driver
        {
            Id = first.DriverId,
            FullName = first.DriverFullName,
            ShortName = first.DriverName
        };

        DataContext = this;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;

        try
        {
            var equipmentTask = _equipmentService.GetAllAsync();
            var driversTask = _driverService.GetAllAsync();
            var warehousesTask = _warehouseService.GetAllAsync();

            await Task.WhenAll(equipmentTask, driversTask, warehousesTask);

            SelectedEquipment = equipmentTask.Result.FirstOrDefault(item =>
                item.Id == _document.Items[0].EquipmentId) ?? SelectedEquipment;
            SelectedDriver = driversTask.Result.FirstOrDefault(item =>
                item.Id == _document.Items[0].DriverId) ?? SelectedDriver;

            if (_document.IsWarehouseTransfer && _document.DestinationWarehouseId is int destinationId)
            {
                SelectedDestinationWarehouse = warehousesTask.Result.FirstOrDefault(item =>
                    item.Id == destinationId);
            }

            OnPropertyChanged(nameof(StatusMessage));
            OnPropertyChanged(nameof(CanSave));
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось загрузить справочники для редактирования: {exception.Message}",
                "Редактирование документа",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            DialogResult = false;
        }
    }

    private void Equipment_OnPreviewMouseLeftButtonDown(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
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

    private void Driver_OnPreviewMouseLeftButtonDown(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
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

    private void DestinationWarehouse_OnPreviewMouseLeftButtonDown(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_document.IsWarehouseTransfer)
        {
            return;
        }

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

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanSave || SelectedDate is null ||
            SelectedEquipment.Id <= 0 || SelectedDriver.Id <= 0)
        {
            MessageBox.Show(
                "Проверьте дату, технику, водителя и склад получателя.",
                "Редактирование документа",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (_document.IsWarehouseTransfer &&
            SelectedDestinationWarehouse!.Id == _document.SourceWarehouseId)
        {
            MessageBox.Show(
                "Склад получателя не может совпадать со складом отправителя.",
                "Редактирование документа",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var destinationWarehouseId = _document.IsWarehouseTransfer
            ? SelectedDestinationWarehouse!.Id
            : 0;

        var summary = $"Изменения будут применены ко всем {_document.ItemsCount} строкам документа.";
        if (_document.IsWarehouseTransfer &&
            destinationWarehouseId != _document.DestinationWarehouseId)
        {
            summary += Environment.NewLine +
                       "Все связанные приходные строки будут перенесены на новый склад, " +
                       "а остатки старого и нового складов будут скорректированы.";
        }
        else if (_document.IsWarehouseTransfer)
        {
            summary += Environment.NewLine +
                       "Связанные приходные строки сохранятся, их номер и дата будут синхронизированы.";
        }

        if (MessageBox.Show(
                summary + Environment.NewLine + Environment.NewLine + "Продолжить?",
                "Подтверждение изменения документа",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            SetBusy(true);

            var success = await _expenseService.UpdateDocumentHeaderAsync(
                _document.Items.Select(item => item.Id),
                DocumentNumber,
                SelectedDate.Value,
                SelectedEquipment.Id,
                SelectedDriver.Id,
                destinationWarehouseId);

            if (!success)
            {
                MessageBox.Show(
                    "Сервер не подтвердил изменение документа.",
                    "Редактирование документа",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            DialogResult = true;
        }
        catch (RpcException exception)
        {
            MessageBox.Show(
                exception.Status.Detail,
                "Не удалось изменить документ",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось изменить документ: {exception.Message}",
                "Редактирование документа",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool value)
    {
        _isBusy = value;
        OnPropertyChanged(nameof(CanSave));
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
