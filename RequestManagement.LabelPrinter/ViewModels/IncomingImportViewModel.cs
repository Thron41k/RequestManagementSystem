using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class IncomingImportViewModel(
    IncomingExcelReader excelReader,
    GrpcWarehouseService warehouseService,
    GrpcIncomingService incomingService) : ObservableObject
{
    private MaterialIncoming? _materialIncoming;

    [ObservableProperty] private ObservableCollection<Warehouse> _warehouses = [];
    [ObservableProperty] private Warehouse? _selectedWarehouse;
    [ObservableProperty] private string _documentPath = string.Empty;
    [ObservableProperty] private int _materialIncomingCount;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isShowResultDialog;
    [ObservableProperty] private string _resultDialogText = string.Empty;
    [ObservableProperty] private string _statusText = "Выберите Excel-файл с поступлениями.";

    public string SelectedWarehouseName => SelectedWarehouse?.Name ?? string.Empty;

    partial void OnDocumentPathChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value) && _materialIncoming is not null)
        {
            _materialIncoming = null;
            SelectedWarehouse = null;
            MaterialIncomingCount = 0;
            UploadMaterialsCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnSelectedWarehouseChanged(Warehouse? value)
    {
        if (_materialIncoming is not null)
        {
            _materialIncoming.WarehouseName = value?.Name ?? string.Empty;
        }

        OnPropertyChanged(nameof(SelectedWarehouseName));
        UploadMaterialsCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        UploadMaterialsCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async Task SelectDocumentPathAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите файл поступлений",
            Filter = "Файлы Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var parsed = excelReader.Read(dialog.FileName);
            var positionsCount = parsed.Items.Sum(item => item.Items.Count);
            if (parsed.Items.Count == 0 || positionsCount == 0)
            {
                throw new InvalidDataException("В выбранном файле не найдены строки поступлений.");
            }

            var warehouseName = parsed.WarehouseName?.Trim();
            if (string.IsNullOrWhiteSpace(warehouseName))
            {
                throw new InvalidDataException("В Excel не указано наименование склада.");
            }

            var warehousesTask = warehouseService.GetAllAsync();
            var warehouseTask = warehouseService.GetOrCreateAsync(warehouseName);
            await Task.WhenAll(warehousesTask, warehouseTask);

            Warehouses = new ObservableCollection<Warehouse>(warehousesTask.Result);
            var warehouse = Warehouses.FirstOrDefault(item =>
                string.Equals(item.Name, warehouseTask.Result.Name, StringComparison.OrdinalIgnoreCase));

            if (warehouse is null)
            {
                warehouse = warehouseTask.Result;
                Warehouses.Add(warehouse);
            }

            _materialIncoming = parsed;
            SelectedWarehouse = warehouse;
            DocumentPath = dialog.FileName;
            MaterialIncomingCount = positionsCount;
            StatusText = $"Найдено документов: {parsed.Items.Count}. Позиций: {positionsCount}.";
            ResultDialogText = "Файл успешно прочитан.";
            IsShowResultDialog = true;
            UploadMaterialsCommand.NotifyCanExecuteChanged();
        }
        catch (Exception exception)
        {
            ClearImportedFile();
            StatusText = $"Ошибка чтения Excel: {exception.Message}";
            ResultDialogText = StatusText;
            IsShowResultDialog = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SetSelectedWarehouse(Warehouse warehouse)
    {
        SelectedWarehouse = warehouse;
    }

    private bool CanUploadMaterials() =>
        !IsBusy &&
        _materialIncoming is not null &&
        SelectedWarehouse is not null &&
        _materialIncoming.Items.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUploadMaterials))]
    private async Task UploadMaterialsAsync()
    {
        if (_materialIncoming is null || SelectedWarehouse is null)
        {
            StatusText = "Сначала выберите Excel-файл и склад.";
            return;
        }

        IsBusy = true;
        try
        {
            _materialIncoming.WarehouseName = SelectedWarehouse.Name;
            var documentCount = _materialIncoming.Items.Count;

            var success = await incomingService.UploadAsync(_materialIncoming);
            if (!success)
            {
                throw new InvalidOperationException("Сервер не подтвердил загрузку поступлений.");
            }

            StatusText = $"Загружено документов: {documentCount}. Позиций: {MaterialIncomingCount}.";
            ResultDialogText = "Поступления успешно загружены.";
            IsShowResultDialog = true;
            ClearImportedFile();
        }
        catch (Exception exception)
        {
            StatusText = $"Ошибка загрузки: {exception.Message}";
            ResultDialogText = StatusText;
            IsShowResultDialog = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void HideResultDialog() => IsShowResultDialog = false;

    [RelayCommand]
    private void ClearDocumentPath()
    {
        ClearImportedFile();
        StatusText = "Выберите Excel-файл с поступлениями.";
    }

    [RelayCommand]
    private void ClearWarehouseName()
    {
        SelectedWarehouse = null;
        StatusText = "Выберите склад из справочника.";
    }

    private void ClearImportedFile()
    {
        _materialIncoming = null;
        DocumentPath = string.Empty;
        MaterialIncomingCount = 0;
        SelectedWarehouse = null;
        UploadMaterialsCommand.NotifyCanExecuteChanged();
    }
}