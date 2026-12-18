using System.IO;
using System.Collections.ObjectModel;
using Microsoft.Win32;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly GrpcIncomingService _incomingService;
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcEquipmentService _equipmentService;
    private readonly QrCodeService _qrCodeService;
    private readonly ILabelPrintService _printService;
    private readonly AuthTokenStore _tokenStore;
    private readonly IncomingExcelReader _incomingExcelReader;
    private MaterialIncoming? _pendingExcelImport;
    private bool _isInitialized;

    [ObservableProperty] private ObservableCollection<Warehouse> _warehouses = [];
    [ObservableProperty] private ObservableCollection<Equipment> _equipment = [];
    [ObservableProperty] private ObservableCollection<LabelQueueItem> _incomingItems = [];
    [ObservableProperty] private ObservableCollection<LabelQueueItem> _previewItems = [];
    [ObservableProperty] private Warehouse? _selectedWarehouse;
    [ObservableProperty] private DateTime? _fromDate = DateTime.Today.AddDays(-30);
    [ObservableProperty] private DateTime? _toDate = DateTime.Today;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _statusText = "Готово к работе";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private int _printScale = 84;
    [ObservableProperty] private string _excelFilePath = string.Empty;

    public bool CanInteract => !IsBusy;

    public int SelectedCopiesCount { get; private set; }

    public event EventHandler? LogoutRequested;

    public MainViewModel(
        GrpcIncomingService incomingService,
        GrpcWarehouseService warehouseService,
        GrpcEquipmentService equipmentService,
        QrCodeService qrCodeService,
        ILabelPrintService printService,
        AuthTokenStore tokenStore,
        IncomingExcelReader incomingExcelReader)
    {
        _incomingService = incomingService;
        _warehouseService = warehouseService;
        _equipmentService = equipmentService;
        _qrCodeService = qrCodeService;
        _printService = printService;
        _tokenStore = tokenStore;
        _incomingExcelReader = incomingExcelReader;
    }

    public async Task InitializeAsync()
    {
        try
        {
            IsBusy = true;
            StatusText = "Загрузка справочников...";

            var warehousesTask = _warehouseService.GetAllAsync();
            var equipmentTask = _equipmentService.GetAllAsync();
            await Task.WhenAll(warehousesTask, equipmentTask);

            Warehouses = new ObservableCollection<Warehouse>(warehousesTask.Result);
            Equipment = new ObservableCollection<Equipment>(equipmentTask.Result);
            SelectedWarehouse = Warehouses.FirstOrDefault();
            _isInitialized = true;

            if (SelectedWarehouse is not null)
            {
                IsBusy = false;
                await LoadAsync();
            }
            else
            {
                StatusText = "На сервере не найдены склады.";
            }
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

    partial void OnSearchTextChanged(string value) => RefreshPreview();

    partial void OnSelectedWarehouseChanged(Warehouse? value)
    {
        UploadExcelCommand.NotifyCanExecuteChanged();

        if (!_isInitialized || value is null || IsBusy)
        {
            return;
        }

        LoadCommand.Execute(null);
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanInteract));
        UploadExcelCommand.NotifyCanExecuteChanged();
    }

    private bool CanUploadExcel() =>
        _pendingExcelImport is not null &&
        SelectedWarehouse is not null &&
        !IsBusy &&
        string.Equals(
            _pendingExcelImport.WarehouseName?.Trim(),
            SelectedWarehouse.Name.Trim(),
            StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (SelectedWarehouse is null)
        {
            StatusText = "Выберите склад.";
            return;
        }

        if (FromDate is null || ToDate is null || FromDate > ToDate)
        {
            StatusText = "Укажите корректный период.";
            return;
        }

        IsBusy = true;
        StatusText = "Загрузка поступлений...";

        try
        {
            var incomings = await _incomingService.GetAllAsync(
                SearchText.Trim(),
                SelectedWarehouse.Id,
                FromDate.Value,
                ToDate.Value);

            var items = incomings
                .Where(incoming => incoming.Stock?.Nomenclature is not null)
                .Select(incoming =>
                {
                    var selectedEquipment = incoming.Application?.Equipment;
                    if (selectedEquipment is not null)
                    {
                        selectedEquipment = Equipment.FirstOrDefault(
                            item => item.Id == selectedEquipment.Id) ?? selectedEquipment;
                    }

                    return new LabelQueueItem(
                        incoming,
                        _qrCodeService.CreateForIncoming(incoming.Id),
                        selectedEquipment);
                })
                .ToList();

            foreach (var item in items)
            {
                item.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(LabelQueueItem.IsSelected)
                        or nameof(LabelQueueItem.Copies)
                        or nameof(LabelQueueItem.SelectedEquipment))
                    {
                        RefreshPreview();
                    }
                };
            }

            IncomingItems = new ObservableCollection<LabelQueueItem>(items);
            RefreshPreview();
            StatusText = $"Загружено позиций: {IncomingItems.Count}. Выберите позиции для печати.";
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
    private void SelectExcelFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите файл поступлений",
            Filter = "Книги Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        _pendingExcelImport = null;
        ExcelFilePath = string.Empty;
        UploadExcelCommand.NotifyCanExecuteChanged();

        try
        {
            var materialIncoming = _incomingExcelReader.Read(dialog.FileName);
            var documentCount = materialIncoming.Items.Count;
            var materialCount = materialIncoming.Items.Sum(item => item.Items.Count);

            if (documentCount == 0 || materialCount == 0)
            {
                throw new InvalidDataException("В выбранном файле не найдены строки поступлений.");
            }

            _pendingExcelImport = materialIncoming;
            ExcelFilePath = dialog.FileName;
            UploadExcelCommand.NotifyCanExecuteChanged();

            var fileWarehouseName = materialIncoming.WarehouseName?.Trim() ?? string.Empty;
            var summary = $"Excel: {documentCount} документов, {materialCount} позиций. Склад в файле: «{fileWarehouseName}».";

            if (SelectedWarehouse is null)
            {
                StatusText = summary + " Выберите склад.";
            }
            else if (!string.Equals(
                         fileWarehouseName,
                         SelectedWarehouse.Name,
                         StringComparison.OrdinalIgnoreCase))
            {
                StatusText = summary + $" Выбран склад «{SelectedWarehouse.Name}». Выберите склад из файла для импорта.";
            }
            else
            {
                StatusText = summary + " Нажмите «Импортировать» для отправки на сервер.";
            }
        }
        catch (Exception exception)
        {
            _pendingExcelImport = null;
            ExcelFilePath = string.Empty;
            UploadExcelCommand.NotifyCanExecuteChanged();
            StatusText = $"Ошибка чтения Excel: {exception.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanUploadExcel))]
    private async Task UploadExcelAsync()
    {
        if (_pendingExcelImport is null || SelectedWarehouse is null)
        {
            return;
        }

        if (!string.Equals(
                _pendingExcelImport.WarehouseName?.Trim(),
                SelectedWarehouse.Name,
                StringComparison.OrdinalIgnoreCase))
        {
            StatusText = $"Склад в Excel «{_pendingExcelImport.WarehouseName}» не совпадает с выбранным складом «{SelectedWarehouse.Name}».";
            return;
        }

        var documentCount = _pendingExcelImport.Items.Count;
        var materialCount = _pendingExcelImport.Items.Sum(item => item.Items.Count);
        var importSummary = $"Импорт завершён: {documentCount} документов, {materialCount} позиций.";

        IsBusy = true;
        var imported = false;

        try
        {
            // Use the selected directory entry as the authoritative destination.
            _pendingExcelImport.WarehouseName = SelectedWarehouse.Name;

            var success = await _incomingService.UploadAsync(_pendingExcelImport);
            if (!success)
            {
                throw new InvalidOperationException("Сервер не подтвердил загрузку поступлений.");
            }

            _pendingExcelImport = null;
            ExcelFilePath = string.Empty;
            UploadExcelCommand.NotifyCanExecuteChanged();
            StatusText = importSummary;
            imported = true;
        }
        catch (Exception exception)
        {
            HandleException(exception);
        }
        finally
        {
            IsBusy = false;
        }

        if (imported)
        {
            await LoadAsync();
            StatusText = importSummary + " " + StatusText;
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var item in IncomingItems)
        {
            item.IsSelected = true;
        }

        RefreshPreview();
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var item in IncomingItems)
        {
            item.IsSelected = false;
        }

        RefreshPreview();
    }

    [RelayCommand]
    private void Print()
    {
        var selected = PreviewItems.Where(item => item.Copies > 0).ToArray();
        if (selected.Length == 0)
        {
            StatusText = "Нет выбранных этикеток для печати.";
            return;
        }

        try
        {
            _printService.Print(selected, PrintScale);
            StatusText = $"Подготовлено этикеток: {selected.Sum(item => item.Copies)}.";
        }
        catch (Exception exception)
        {
            StatusText = $"Ошибка печати: {exception.Message}";
        }
    }

    [RelayCommand]
    private void Logout()
    {
        _tokenStore.Clear();
        LogoutRequested?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshPreview()
    {
        var search = SearchText.Trim();
        var filtered = IncomingItems
            .Where(item => item.IsSelected && item.Copies > 0)
            .Where(item =>
                search.Length == 0 ||
                item.NomenclatureName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                item.Article.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToList();

        PreviewItems = new ObservableCollection<LabelQueueItem>(filtered);
        SelectedCopiesCount = filtered.Sum(item => item.Copies);
        OnPropertyChanged(nameof(SelectedCopiesCount));
    }

    private void HandleException(Exception exception)
    {
        if (exception is RpcException { StatusCode: StatusCode.Unauthenticated })
        {
            StatusText = "Сессия завершена. Выполните вход повторно.";
            Logout();
            return;
        }

        StatusText = $"Ошибка обращения к серверу: {exception.Message}";
    }
}
