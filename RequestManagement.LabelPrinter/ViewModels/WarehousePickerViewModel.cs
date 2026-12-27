using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class WarehousePickerViewModel : ObservableObject
{
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcDriverService _driverService;
    private readonly DispatcherTimer _filterTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private bool _isLoading;
    private Window? _owner;

    [ObservableProperty] private Warehouse? _selectedWarehouse;
    [ObservableProperty] private string _newWarehouseName = string.Empty;
    [ObservableProperty] private string _newWarehouseCode = string.Empty;
    [ObservableProperty] private Driver? _selectedFinanciallyResponsiblePerson;
    [ObservableProperty] private string _filterText = string.Empty;
    [ObservableProperty] private ObservableCollection<Warehouse> _warehouseList = [];
    [ObservableProperty] private CollectionViewSource _warehouseViewSource = new();
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = string.Empty;

    public event EventHandler? CloseWindowRequested;
    public bool DialogResult { get; private set; }
    public IReadOnlyList<Driver> Drivers { get; private set; } = [];

    public WarehousePickerViewModel(
        GrpcWarehouseService warehouseService,
        GrpcDriverService driverService)
    {
        _warehouseService = warehouseService;
        _driverService = driverService;
        WarehouseViewSource = new CollectionViewSource { Source = WarehouseList };
        _filterTimer.Tick += async (_, _) =>
        {
            _filterTimer.Stop();
            await LoadWarehouseAsync();
        };
    }

    partial void OnFilterTextChanged(string value)
    {
        if (_isLoading) return;
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    partial void OnSelectedWarehouseChanged(Warehouse? value)
    {
        if (value is null) return;
        NewWarehouseName = value.Name;
        NewWarehouseCode = value.Code ?? string.Empty;
        SelectedFinanciallyResponsiblePerson = value.FinanciallyResponsiblePerson;
    }

    public async Task InitializeAsync(Warehouse? initialWarehouse, Window owner)
    {
        _owner = owner;
        IsBusy = true;
        try
        {
            var driversTask = _driverService.GetAllAsync();
            var warehousesTask = _warehouseService.GetAllAsync();
            await Task.WhenAll(driversTask, warehousesTask);
            Drivers = driversTask.Result;
            OnPropertyChanged(nameof(Drivers));
            WarehouseList = new ObservableCollection<Warehouse>(warehousesTask.Result);
            WarehouseViewSource = new CollectionViewSource { Source = WarehouseList };
            SelectedWarehouse = initialWarehouse is null
                ? null
                : WarehouseList.FirstOrDefault(x => x.Id == initialWarehouse.Id);
        }
        catch (Exception exception)
        {
            StatusText = $"Не удалось загрузить склады: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadWarehouseAsync()
    {
        if (_isLoading) return;
        _isLoading = true;
        var selectedId = SelectedWarehouse?.Id;
        var sorts = WarehouseViewSource.View?.SortDescriptions.ToArray() ?? [];
        IsBusy = true;
        try
        {
            var items = await _warehouseService.GetAllAsync(FilterText);
            WarehouseList = new ObservableCollection<Warehouse>(items);
            WarehouseViewSource = new CollectionViewSource { Source = WarehouseList };
            foreach (var sort in sorts)
                WarehouseViewSource.View?.SortDescriptions.Add(sort);

            if (selectedId is not null)
                SelectedWarehouse = WarehouseList.FirstOrDefault(x => x.Id == selectedId);
        }
        catch (Exception exception)
        {
            StatusText = $"Не удалось обновить список складов: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            _isLoading = false;
        }
    }

    [RelayCommand]
    private async Task AddWarehouseAsync()
    {
        if (!ValidateInput()) return;
        IsBusy = true;
        try
        {
            var newWarehouse = new Warehouse
            {
                Name = NewWarehouseName.Trim(),
                Code = NewWarehouseCode.Trim(),
                FinanciallyResponsiblePerson = SelectedFinanciallyResponsiblePerson
            };
            var id = await _warehouseService.CreateAsync(newWarehouse);
            await LoadWarehouseAsync();
            SelectedWarehouse = WarehouseList.FirstOrDefault(x => x.Id == id);
        }
        catch (Exception exception)
        {
            MessageBox.Show(_owner, $"Не удалось добавить склад.\n{exception.Message}",
                "Склады", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UpdateWarehouseAsync()
    {
        if (SelectedWarehouse is null || !ValidateInput()) return;
        IsBusy = true;
        try
        {
            var updated = new Warehouse
            {
                Id = SelectedWarehouse.Id,
                Name = NewWarehouseName.Trim(),
                Code = NewWarehouseCode.Trim(),
                FinanciallyResponsiblePerson = SelectedFinanciallyResponsiblePerson
            };
            if (!await _warehouseService.UpdateAsync(updated))
                throw new InvalidOperationException("Сервер не подтвердил сохранение склада.");
            await LoadWarehouseAsync();
            SelectedWarehouse = WarehouseList.FirstOrDefault(x => x.Id == updated.Id);
        }
        catch (Exception exception)
        {
            MessageBox.Show(_owner, $"Не удалось сохранить склад.\n{exception.Message}",
                "Склады", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteWarehouseAsync()
    {
        if (SelectedWarehouse is null) return;
        var answer = MessageBox.Show(_owner,
            $"Удалить склад «{SelectedWarehouse.Name}»?",
            "Склады", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        IsBusy = true;
        try
        {
            await _warehouseService.DeleteAsync(SelectedWarehouse.Id);
            SelectedWarehouse = null;
            NewWarehouseName = string.Empty;
            NewWarehouseCode = string.Empty;
            SelectedFinanciallyResponsiblePerson = null;
            await LoadWarehouseAsync();
        }
        catch (Exception exception)
        {
            MessageBox.Show(_owner, $"Не удалось удалить склад.\n{exception.Message}",
                "Склады", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void SelectAndClose()
    {
        if (SelectedWarehouse is null) return;
        DialogResult = true;
        CloseWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ClearWarehouseName() => NewWarehouseName = string.Empty;

    [RelayCommand]
    private void ClearWarehouseCode() => NewWarehouseCode = string.Empty;

    [RelayCommand]
    private void ClearSelectedFinanciallyResponsiblePerson() => SelectedFinanciallyResponsiblePerson = null;

    [RelayCommand]
    private void ClearFilterText() => FilterText = string.Empty;

    [RelayCommand]
    private void SelectFinanciallyResponsiblePerson()
    {
        var picker = new RequestManagement.LabelPrinter.Views.DriverPickerWindow(Drivers, SelectedFinanciallyResponsiblePerson)
        {
            Owner = _owner
        };
        if (picker.ShowDialog() == true && picker.SelectedDriver is not null)
            SelectedFinanciallyResponsiblePerson = picker.SelectedDriver;
    }

    private bool ValidateInput()
    {
        if (string.IsNullOrWhiteSpace(NewWarehouseName) || string.IsNullOrWhiteSpace(NewWarehouseCode))
        {
            MessageBox.Show(_owner, "Укажите наименование и код склада.",
                "Склады", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (SelectedFinanciallyResponsiblePerson is null || SelectedFinanciallyResponsiblePerson.Id <= 0)
        {
            MessageBox.Show(_owner, "Выберите материально-ответственное лицо.",
                "Склады", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        return true;
    }
}