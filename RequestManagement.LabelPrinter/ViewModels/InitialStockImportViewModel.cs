using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class InitialStockImportViewModel(
    InitialStockExcelReader excelReader,
    GrpcWarehouseService warehouseService,
    GrpcStockService stockService) : ObservableObject
{
    private InitialStockDocument? _document;

    [ObservableProperty] private string _documentPath = string.Empty;
    [ObservableProperty] private int _materialCount;
    [ObservableProperty] private Warehouse? _selectedWarehouse;
    [ObservableProperty] private DateTime _stockDate = DateTime.Today;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isShowResultDialog;
    [ObservableProperty] private string _resultDialogText = string.Empty;
    [ObservableProperty] private string _statusText = "Выберите ведомость начальных остатков из 1С.";

    public string SelectedWarehouseName => SelectedWarehouse?.Name ?? string.Empty;

    public bool CanUpload =>
        !IsBusy &&
        _document is not null &&
        _document.Materials.Count > 0 &&
        SelectedWarehouse is not null;

    public bool CanClearWarehouse =>
        !IsBusy &&
        SelectedWarehouse is not null;

    partial void OnSelectedWarehouseChanged(Warehouse? value)
    {
        OnPropertyChanged(nameof(SelectedWarehouseName));
        OnPropertyChanged(nameof(CanUpload));
        OnPropertyChanged(nameof(CanClearWarehouse));
        UploadMaterialsCommand.NotifyCanExecuteChanged();
        ClearWarehouseCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanUpload));
        OnPropertyChanged(nameof(CanClearWarehouse));
        UploadMaterialsCommand.NotifyCanExecuteChanged();
        ClearWarehouseCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async Task SelectDocumentPathAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите ведомость начальных остатков",
            Filter = "Файлы Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsBusy = true;
        ResetImportedDocument();

        try
        {
            // Validate the entire workbook before creating/selecting a warehouse
            // and, most importantly, before making any stock-changing request.
            var parsed = excelReader.Read(dialog.FileName);
            var warehouse = await warehouseService.GetOrCreateAsync(parsed.WarehouseName);

            _document = parsed;
            DocumentPath = dialog.FileName;
            MaterialCount = parsed.Materials.Count;
            StockDate = parsed.Date;
            SelectedWarehouse = warehouse;

            StatusText =
                $"Документ проверен. Склад: {parsed.WarehouseName}. " +
                $"Позиций: {MaterialCount:N0}. Дата остатков: {StockDate:dd.MM.yyyy}.";
            ResultDialogText = "Документ успешно проверен.";
            IsShowResultDialog = true;
        }
        catch (Exception exception)
        {
            ResetImportedDocument();
            StatusText = $"Документ не принят: {exception.Message}";
            ResultDialogText = StatusText;
            IsShowResultDialog = true;
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    public void SetSelectedWarehouse(Warehouse warehouse)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        SelectedWarehouse = warehouse;
        StatusText = $"Выбран склад: {warehouse.Name}.";
    }

    [RelayCommand]
    private void ClearSelectedWarehouse()
    {
        SelectedWarehouse = null;
        StatusText = "Выберите склад для загрузки или очистки.";
    }

    [RelayCommand]
    private void ClearDocumentPath()
    {
        ResetImportedDocument();
        StatusText = "Выберите ведомость начальных остатков из 1С.";
        NotifyCommands();
    }

    [RelayCommand]
    private void HideResultDialog() => IsShowResultDialog = false;

    private bool CanUploadMaterials() => CanUpload;

    private bool CanClearWarehouseCommand() => CanClearWarehouse;

    [RelayCommand(CanExecute = nameof(CanUploadMaterials))]
    private async Task UploadMaterialsAsync()
    {
        if (_document is null || SelectedWarehouse is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            // The existing server operation clears all balances for the selected
            // warehouse first, then applies this complete validated list.
            var success = await stockService.UploadInitialBalancesAsync(
                _document.Materials,
                SelectedWarehouse.Id,
                StockDate);

            if (!success)
            {
                throw new InvalidOperationException("Сервер не подтвердил загрузку начальных остатков.");
            }

            StatusText =
                $"Загружено позиций: {MaterialCount:N0}. Склад «{SelectedWarehouse.Name}» очищен и заполнен данными документа.";
            ResultDialogText = "Начальные остатки успешно загружены.";
            IsShowResultDialog = true;
        }
        catch (Exception exception)
        {
            StatusText = $"Ошибка загрузки начальных остатков: {exception.Message}";
            ResultDialogText = StatusText;
            IsShowResultDialog = true;
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    [RelayCommand(CanExecute = nameof(CanClearWarehouseCommand))]
    private async Task ClearWarehouseAsync()
    {
        if (SelectedWarehouse is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var success = await stockService.ClearWarehouseAsync(
                SelectedWarehouse.Id,
                StockDate);

            if (!success)
            {
                throw new InvalidOperationException("Сервер не подтвердил очистку склада.");
            }

            StatusText = $"Остатки склада «{SelectedWarehouse.Name}» обнулены.";
            ResultDialogText = "Склад успешно очищен.";
            IsShowResultDialog = true;
        }
        catch (Exception exception)
        {
            StatusText = $"Не удалось очистить склад: {exception.Message}";
            ResultDialogText = StatusText;
            IsShowResultDialog = true;
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    private void ResetImportedDocument()
    {
        _document = null;
        DocumentPath = string.Empty;
        MaterialCount = 0;
        OnPropertyChanged(nameof(CanUpload));
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanUpload));
        OnPropertyChanged(nameof(CanClearWarehouse));
        UploadMaterialsCommand.NotifyCanExecuteChanged();
        ClearWarehouseCommand.NotifyCanExecuteChanged();
    }
}
