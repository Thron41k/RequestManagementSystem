using System.Collections.ObjectModel;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class IncomingPrintViewModel(
    GrpcIncomingService incomingService,
    GrpcWarehouseService warehouseService,
    GrpcEquipmentService equipmentService,
    QrCodeService qrCodeService) : ObservableObject
{
    private List<Incoming> _allIncomings = [];
    private bool _isInitialized;
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };

    [ObservableProperty] private ObservableCollection<Warehouse> _warehouses = [];
    [ObservableProperty] private ObservableCollection<Equipment> _equipment = [];
    [ObservableProperty] private ObservableCollection<Incoming> _incomingDocuments = [];
    [ObservableProperty] private CollectionViewSource _incomingDocumentsViewSource = new();
    [ObservableProperty] private ObservableCollection<Incoming> _incomingItems = [];
    [ObservableProperty] private ObservableCollection<LabelQueueItem> _labelQueue = [];
    [ObservableProperty] private Warehouse? _selectedWarehouse;
    [ObservableProperty] private Incoming? _selectedIncomingDoc;
    [ObservableProperty] private Incoming? _selectedIncomingItem;
    [ObservableProperty] private DateTime _fromDate = DateTime.Today.AddDays(-30);
    [ObservableProperty] private DateTime _toDate = DateTime.Today;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Готово к работе";

    public int QueueLabelsCount => LabelQueue.Sum(item => item.Copies);

    public async Task InitializeAsync()
    {
        if (_isInitialized)
        {
            return;
        }

        LabelQueue.CollectionChanged += (_, _) => OnPropertyChanged(nameof(QueueLabelsCount));
        _searchTimer.Tick += async (_, _) =>
        {
            _searchTimer.Stop();
            await LoadAsync();
        };

        IsBusy = true;
        StatusText = "Загрузка справочников...";
        try
        {
            var warehousesTask = warehouseService.GetAllAsync();
            var equipmentTask = equipmentService.GetAllAsync();
            await Task.WhenAll(warehousesTask, equipmentTask);

            Warehouses = new ObservableCollection<Warehouse>(warehousesTask.Result);
            Equipment = new ObservableCollection<Equipment>(equipmentTask.Result);
            _isInitialized = true;
            SelectedWarehouse = Warehouses.FirstOrDefault();
        }
        catch (Exception exception)
        {
            HandleException(exception);
        }
        finally
        {
            IsBusy = false;
        }

        if (SelectedWarehouse is not null)
        {
            await LoadAsync();
        }
        else if (!StatusText.StartsWith("Ошибка", StringComparison.Ordinal))
        {
            StatusText = "На сервере не найдены склады.";
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_isInitialized)
        {
            return;
        }

        _searchTimer.Stop();
        _searchTimer.Start();
    }

    partial void OnSelectedWarehouseChanged(Warehouse? value)
    {
        OnPropertyChanged(nameof(SelectedWarehouseName));

        if (!_isInitialized || IsBusy)
        {
            return;
        }

        if (value is null)
        {
            _allIncomings = [];
            IncomingDocuments = [];
            IncomingDocumentsViewSource = new CollectionViewSource { Source = IncomingDocuments };
            IncomingItems = [];
            SelectedIncomingDoc = null;
            SelectedIncomingItem = null;
            StatusText = "Выберите склад.";
            return;
        }

        LoadCommand.Execute(null);
    }

    public string SelectedWarehouseName => SelectedWarehouse?.Name ?? string.Empty;

    partial void OnSelectedIncomingDocChanged(Incoming? value)
    {
        List<Incoming> items = value is null
            ? []
            : _allIncomings.Where(item => item.Code == value.Code).ToList();

        IncomingItems = new ObservableCollection<Incoming>(items);
        SelectedIncomingItem = IncomingItems.FirstOrDefault();
    }

    public void SetSelectedWarehouse(Warehouse warehouse)
    {
        SelectedWarehouse = warehouse;
    }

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

        if (FromDate > ToDate)
        {
            StatusText = "Дата начала периода не может быть позже даты окончания.";
            return;
        }

        IsBusy = true;
        StatusText = "Загрузка поступлений...";
        try
        {
            _allIncomings = (await incomingService.GetAllAsync(
                SearchText.Trim(),
                SelectedWarehouse.Id,
                FromDate,
                ToDate)).ToList();

            IncomingDocuments = new ObservableCollection<Incoming>(
                _allIncomings
                    .Where(item => !string.IsNullOrWhiteSpace(item.Code))
                    .DistinctBy(item => item.Code)
                    .OrderByDescending(item => item.Date));
            IncomingDocumentsViewSource = new CollectionViewSource { Source = IncomingDocuments };

            SelectedIncomingDoc = IncomingDocuments.FirstOrDefault();
            StatusText = $"Загружено документов: {IncomingDocuments.Count}. Позиций: {_allIncomings.Count}.";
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
    private void ClearSelectedWarehouse() => SelectedWarehouse = null;

    [RelayCommand]
    private void ClearSearchText() => SearchText = string.Empty;

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var incoming in IncomingDocuments)
        {
            incoming.IsSelected = true;
        }

        IncomingDocumentsViewSource.View?.Refresh();
    }

    [RelayCommand]
    private void DeselectAll()
    {
        foreach (var incoming in IncomingDocuments)
        {
            incoming.IsSelected = false;
        }

        IncomingDocumentsViewSource.View?.Refresh();
    }

    [RelayCommand]
    private void InvertSelected()
    {
        foreach (var incoming in IncomingDocuments)
        {
            incoming.IsSelected = !incoming.IsSelected;
        }

        IncomingDocumentsViewSource.View?.Refresh();
    }

    public IReadOnlyList<LabelQueueItem> CreateQueueItemsForDocument()
    {
        if (SelectedIncomingDoc is null)
        {
            return [];
        }

        return CreateQueueItems(_allIncomings.Where(item => item.Code == SelectedIncomingDoc.Code));
    }

    public IReadOnlyList<LabelQueueItem> CreateQueueItemsForSelectedItem() =>
        SelectedIncomingItem is null ? [] : CreateQueueItems([SelectedIncomingItem]);

    private IReadOnlyList<LabelQueueItem> CreateQueueItems(IEnumerable<Incoming> incomings)
    {
        return incomings
            .Where(item => item.Stock?.Nomenclature is not null)
            .Select(item =>
            {
                var equipmentItem = item.Application?.Equipment;
                if (equipmentItem is not null)
                {
                    equipmentItem = Equipment.FirstOrDefault(candidate => candidate.Id == equipmentItem.Id)
                                    ?? equipmentItem;
                }

                return new LabelQueueItem(
                    item,
                    qrCodeService.CreateForIncoming(item.Id),
                    equipmentItem)
                {
                    IsSelected = true
                };
            })
            .ToList();
    }

    public void AddToQueue(IEnumerable<LabelQueueItem> items)
    {
        foreach (var item in items)
        {
            item.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(LabelQueueItem.Copies))
                {
                    OnPropertyChanged(nameof(QueueLabelsCount));
                }
            };
            LabelQueue.Add(item);
        }

        OnPropertyChanged(nameof(QueueLabelsCount));
        StatusText = $"В очереди этикеток: {QueueLabelsCount}.";
    }

    private void HandleException(Exception exception)
    {
        if (exception is RpcException { StatusCode: StatusCode.Unauthenticated })
        {
            StatusText = "Сессия завершена. Закройте окно и выполните вход повторно.";
            return;
        }

        StatusText = $"Ошибка обращения к серверу: {exception.Message}";
    }
}