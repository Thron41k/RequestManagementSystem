using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OneCOverlayClient.Messages.Models;
using OneCOverlayClient.Services.Interfaces;
using OneCOverlayClient.Views;
using RequestManagement.Common.Models;

namespace OneCOverlayClient.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly MaterialsInUseViewModel _materialsInUseViewModel;\n    private readonly WarehouseTransferViewModel _warehouseTransferViewModel;
    private readonly IWindowService _windowService;
    private readonly IMessageBus _messageBus;
    private readonly IWarehouseLookupService _warehouseLookupService;
    private CancellationTokenSource? _warehouseLoadCancellation;
    private Task _warehouseLoadTask = Task.CompletedTask;

    public ObservableCollection<Warehouse> Warehouses { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MaterialsInUseCommand))]
    private Driver? _selectedFinanciallyResponsiblePerson;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MaterialsInUseCommand))]
    private DateTime? _startDate = DateTime.Today;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MaterialsInUseCommand))]
    private DateTime? _endDate = DateTime.Today;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveCommand))]
    private Warehouse? _selectedWarehouse;

    [ObservableProperty]
    private bool _isLoadingWarehouses;

    [ObservableProperty]
    private string _warehouseLoadStatus = string.Empty;

    public bool CanSelectWarehouse =>
        SelectedFinanciallyResponsiblePerson is not null &&
        Warehouses.Count > 0 &&
        !IsLoadingWarehouses;

    private bool CanStartMaterialsInUse() =>
        SelectedFinanciallyResponsiblePerson is not null &&
        StartDate.HasValue &&
        EndDate.HasValue &&
        StartDate.Value.Date <= EndDate.Value.Date;

    private bool CanMove() =>
        SelectedWarehouse is not null &&
        StartDate.HasValue &&
        EndDate.HasValue &&
        StartDate.Value.Date <= EndDate.Value.Date;

    public MainWindowViewModel(
        MaterialsInUseViewModel materialsInUseViewModel,
        IWindowService windowService,
        IMessageBus messageBus,
        IWarehouseLookupService warehouseLookupService)
    {
        _materialsInUseViewModel = materialsInUseViewModel;\n        _warehouseTransferViewModel = warehouseTransferViewModel;
        _windowService = windowService;
        _messageBus = messageBus;
        _warehouseLookupService = warehouseLookupService;

        _messageBus.Subscribe<SelectDriverTaskModel>(OnSelect);
    }

    private Task OnSelect(SelectDriverTaskModel selectDriverTaskModel)
    {
        if (selectDriverTaskModel.Caller != typeof(MainWindowViewModel) ||
            !selectDriverTaskModel.Result ||
            selectDriverTaskModel.Driver is not { } driver)
        {
            return Task.CompletedTask;
        }

        SelectedFinanciallyResponsiblePerson = driver;
        return _warehouseLoadTask;
    }

    partial void OnSelectedFinanciallyResponsiblePersonChanged(Driver? value)
    {
        _warehouseLoadCancellation?.Cancel();
        Warehouses.Clear();
        SelectedWarehouse = null;
        WarehouseLoadStatus = string.Empty;
        OnPropertyChanged(nameof(CanSelectWarehouse));

        if (value is null)
        {
            IsLoadingWarehouses = false;
            _warehouseLoadTask = Task.CompletedTask;
            return;
        }

        _warehouseLoadTask = LoadWarehousesAsync(value.Id);
    }

    partial void OnIsLoadingWarehousesChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSelectWarehouse));
    }

    private async Task LoadWarehousesAsync(int molId)
    {
        _warehouseLoadCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _warehouseLoadCancellation = cancellation;

        IsLoadingWarehouses = true;
        WarehouseLoadStatus = "Загрузка складов...";

        try
        {
            var warehouses = await _warehouseLookupService.GetByMolIdAsync(
                molId,
                cancellation.Token);

            if (cancellation.IsCancellationRequested ||
                SelectedFinanciallyResponsiblePerson?.Id != molId)
            {
                return;
            }

            Warehouses.Clear();
            foreach (var warehouse in warehouses)
            {
                Warehouses.Add(warehouse);
            }

            WarehouseLoadStatus = warehouses.Count == 0
                ? "За выбранным МОЛ не закреплены склады."
                : string.Empty;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // A newer MOL selection superseded this request.
        }
        catch (Exception exception)
        {
            if (!cancellation.IsCancellationRequested &&
                SelectedFinanciallyResponsiblePerson?.Id == molId)
            {
                WarehouseLoadStatus = $"Не удалось загрузить склады: {exception.Message}";
            }
        }
        finally
        {
            if (ReferenceEquals(_warehouseLoadCancellation, cancellation))
            {
                _warehouseLoadCancellation = null;
                IsLoadingWarehouses = false;
            }

            cancellation.Dispose();
        }

        OnPropertyChanged(nameof(CanSelectWarehouse));
    }

    [RelayCommand]
    private void ClearSelectedFinanciallyResponsiblePerson()
    {
        SelectedFinanciallyResponsiblePerson = null;
    }

    [RelayCommand]
    private async Task SelectFinanciallyResponsiblePerson()
    {
        await _messageBus.Publish(new SelectDriverTaskModel
        {
            Caller = typeof(MainWindowViewModel),
            EditMode = false
        });
    }

    [RelayCommand(CanExecute = nameof(CanStartMaterialsInUse))]
    private async Task MaterialsInUse()
    {
        if (SelectedFinanciallyResponsiblePerson is not { } mol ||
            StartDate is not { } startDate ||
            EndDate is not { } endDate)
        {
            return;
        }

        var materialsInUseView = new MaterialsInUseView(_materialsInUseViewModel);
        var window = new Window
        {
            Content = materialsInUseView,
            Title = string.Empty,
            Width = 729,
            Height = 118,
            Left = 1130,
            Top = 50,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.None,
            Topmost = true,
            ShowInTaskbar = false
        };

        window.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                window.DragMove();
            }
        };

        _windowService.Hide(this);
        try
        {
            await _materialsInUseViewModel.Init(
                startDate.Date,
                endDate.Date,
                mol);

            window.ShowDialog();
        }
        finally
        {
            _windowService.Show(this);
        }
    }

    [RelayCommand(CanExecute = nameof(CanMove))]
    private async Task Move()
    {
        if (SelectedWarehouse is not { } warehouse ||
            StartDate is not { } startDate ||
            EndDate is not { } endDate)
        {
            return;
        }

        var transferView = new WarehouseTransferView(_warehouseTransferViewModel);
        var window = new Window
        {
            Content = transferView,
            Title = string.Empty,
            Width = 729,
            Height = 118,
            Left = 1130,
            Top = 50,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.None,
            Topmost = true,
            ShowInTaskbar = false
        };

        window.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                window.DragMove();
            }
        };

        _windowService.Hide(this);
        try
        {
            await _warehouseTransferViewModel.Init(
                warehouse,
                startDate.Date,
                endDate.Date);

            window.ShowDialog();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось загрузить перемещения.\\n{exception.Message}",
                "Перемещение",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _windowService.Show(this);
        }
    }
}