using System.Collections.ObjectModel;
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

    public int SelectedCopiesCount { get; private set; }

    public event EventHandler? LogoutRequested;

    public MainViewModel(
        GrpcIncomingService incomingService,
        GrpcWarehouseService warehouseService,
        GrpcEquipmentService equipmentService,
        QrCodeService qrCodeService,
        ILabelPrintService printService,
        AuthTokenStore tokenStore)
    {
        _incomingService = incomingService;
        _warehouseService = warehouseService;
        _equipmentService = equipmentService;
        _qrCodeService = qrCodeService;
        _printService = printService;
        _tokenStore = tokenStore;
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
