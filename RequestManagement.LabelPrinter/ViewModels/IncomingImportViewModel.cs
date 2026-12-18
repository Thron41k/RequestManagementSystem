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

    [ObservableProperty] private string _documentPath = string.Empty;
    [ObservableProperty] private string _selectedWarehouseName = string.Empty;
    [ObservableProperty] private int _materialIncomingCount;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isShowResultDialog;
    [ObservableProperty] private string _resultDialogText = string.Empty;
    [ObservableProperty] private string _statusText = "Выберите Excel-файл с поступлениями.";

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

            var warehouse = await warehouseService.GetOrCreateAsync(warehouseName);
            if (warehouse.Id <= 0 || string.IsNullOrWhiteSpace(warehouse.Name))
            {
                throw new InvalidOperationException($"Не удалось определить склад «{warehouseName}» на сервере.");
            }

            parsed.WarehouseName = warehouse.Name;
            _materialIncoming = parsed;
            DocumentPath = dialog.FileName;
            SelectedWarehouseName = warehouse.Name;
            MaterialIncomingCount = positionsCount;
            StatusText = $"Найдено документов: {parsed.Items.Count}. Позиций: {positionsCount}.";
            ResultDialogText = "Файл успешно прочитан.";
            IsShowResultDialog = true;
        }
        catch (Exception exception)
        {
            _materialIncoming = null;
            DocumentPath = string.Empty;
            SelectedWarehouseName = string.Empty;
            MaterialIncomingCount = 0;
            StatusText = $"Ошибка чтения Excel: {exception.Message}";
            ResultDialogText = StatusText;
            IsShowResultDialog = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UploadMaterialsAsync()
    {
        if (IsBusy || _materialIncoming is null || string.IsNullOrWhiteSpace(SelectedWarehouseName))
        {
            StatusText = "Сначала выберите корректный Excel-файл.";
            return;
        }

        IsBusy = true;
        try
        {
            var success = await incomingService.UploadAsync(_materialIncoming);
            if (!success)
            {
                throw new InvalidOperationException("Сервер не подтвердил загрузку поступлений.");
            }

            var documents = _materialIncoming.Items.Count;
            StatusText = $"Загружено документов: {documents}. Позиций: {MaterialIncomingCount}.";
            ResultDialogText = "Поступления успешно загружены.";
            IsShowResultDialog = true;

            _materialIncoming = null;
            DocumentPath = string.Empty;
            SelectedWarehouseName = string.Empty;
            MaterialIncomingCount = 0;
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
        _materialIncoming = null;
        DocumentPath = string.Empty;
        SelectedWarehouseName = string.Empty;
        MaterialIncomingCount = 0;
        StatusText = "Выберите Excel-файл с поступлениями.";
    }
}