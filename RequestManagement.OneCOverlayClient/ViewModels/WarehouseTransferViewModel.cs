using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OneCOverlayClient.Services.Interfaces;
using RequestManagement.Common.Models;

namespace OneCOverlayClient.ViewModels;

public partial class WarehouseTransferViewModel : ObservableObject
{
    private readonly IWarehouseTransferService _warehouseTransferService;
    private readonly List<TransferDocument> _documents = [];

    private int _documentIndex;
    private int _itemIndex;
    private int _warehouseId;

    private TransferDocument? CurrentDocument =>
        _documents.Count == 0 ? null : _documents[_documentIndex];

    [ObservableProperty]
    private Expense? _mainSelectedExpense;

    [ObservableProperty]
    private Expense? _selectedExpense;

    private string _documentNumber = string.Empty;

    public string DocumentNumber
    {
        get => _documentNumber;
        set => SetProperty(ref _documentNumber, value ?? string.Empty);
    }

    [ObservableProperty]
    private string _destinationWarehouseName = "Не определён";

    [ObservableProperty]
    private string _destinationWarehouseCode = string.Empty;

    [ObservableProperty]
    private string _mainProgress = "0/0";

    [ObservableProperty]
    private string _progress = "0/0";

    public event EventHandler? CloseWindowRequested;

    public WarehouseTransferViewModel(IWarehouseTransferService warehouseTransferService)
    {
        _warehouseTransferService = warehouseTransferService
            ?? throw new ArgumentNullException(nameof(warehouseTransferService));
    }

    public async Task Init(
        Warehouse warehouse,
        DateTime dateFrom,
        DateTime dateTo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        if (warehouse.Id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(warehouse));
        }

        if (dateFrom.Date > dateTo.Date)
        {
            throw new ArgumentException(
                "Начало периода не может быть позже его окончания.",
                nameof(dateFrom));
        }

        _warehouseId = warehouse.Id;
        _documents.Clear();
        MainSelectedExpense = null;
        SelectedExpense = null;
        DocumentNumber = string.Empty;
        MainProgress = "0/0";
        Progress = "0/0";

        var expenses = await _warehouseTransferService.GetTransfersAsync(
            warehouse.Id,
            dateFrom.Date,
            dateTo.Date,
            cancellationToken);

        var documents = expenses
            .GroupBy(GetDocumentKey, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var items = group
                    .OrderBy(expense => expense.Date)
                    .ThenBy(expense => expense.Id)
                    .ToList();

                return new TransferDocument(
                    group.Key,
                    items,
                    items.FirstOrDefault()?.Code ?? string.Empty);
            })
            .OrderBy(document => document.Items.Min(expense => expense.Date))
            .ThenBy(document => document.DocumentNumber, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        _documents.AddRange(documents);
        _documentIndex = 0;
        _itemIndex = 0;

        if (_documents.Count == 0)
        {
            return;
        }

        UpdateDocumentField();
    }

    private static string GetDocumentKey(Expense expense)
    {
        if (!string.IsNullOrWhiteSpace(expense.Code))
        {
            return $"number:{expense.Code.Trim()}";
        }

        if (expense.ClientIssueId is Guid clientIssueId)
        {
            return $"issue:{clientIssueId:N}";
        }

        return $"expense:{expense.Id}";
    }

    private void UpdateDocumentField()
    {
        if (_documents.Count == 0)
        {
            MainSelectedExpense = null;
            SelectedExpense = null;
            DocumentNumber = string.Empty;
            DestinationWarehouseName = "Не определён";
            DestinationWarehouseCode = string.Empty;
            MainProgress = "0/0";
            Progress = "0/0";
            return;
        }

        if (_documentIndex >= _documents.Count)
        {
            _documentIndex = 0;
        }
        else if (_documentIndex < 0)
        {
            _documentIndex = _documents.Count - 1;
        }

        var document = _documents[_documentIndex];
        MainSelectedExpense = document.Items[0];
        var destinationWarehouses = document.Items
            .Select(expense => expense.DestinationWarehouse)
            .Where(warehouse => warehouse is not null)
            .DistinctBy(warehouse => warehouse.Id)
            .ToArray();

        DestinationWarehouseName = destinationWarehouses.Length switch
        {
            0 => "Склад получателя не определён",
            1 => destinationWarehouses[0].Name,
            _ => "Несколько складов получателей"
        };
        DestinationWarehouseCode = destinationWarehouses.Length == 1
            ? destinationWarehouses[0].Code ?? string.Empty
            : string.Empty;
        DocumentNumber = document.DocumentNumber;
        MainProgress = $"{_documentIndex + 1}/{_documents.Count}";
        _itemIndex = 0;
        UpdateItemField();
    }

    private void UpdateItemField()
    {
        var document = CurrentDocument;
        if (document is null || document.Items.Count == 0)
        {
            SelectedExpense = null;
            Progress = "0/0";
            return;
        }

        if (_itemIndex >= document.Items.Count)
        {
            _itemIndex = 0;
        }
        else if (_itemIndex < 0)
        {
            _itemIndex = document.Items.Count - 1;
        }

        SelectedExpense = document.Items[_itemIndex];
        Progress = $"{_itemIndex + 1}/{document.Items.Count}";
    }

    [RelayCommand]
    private void PrevDocument()
    {
        _documentIndex--;
        UpdateDocumentField();
    }

    [RelayCommand]
    private void NextDocument()
    {
        _documentIndex++;
        UpdateDocumentField();
    }

    [RelayCommand]
    private void PrevItem()
    {
        _itemIndex--;
        UpdateItemField();
    }

    [RelayCommand]
    private void NextItem()
    {
        _itemIndex++;
        UpdateItemField();
    }

    [RelayCommand]
    private async Task SaveDocumentNumberAsync()
    {
        var document = CurrentDocument;
        if (document is null || document.Items.Count == 0)
        {
            return;
        }

        var documentNumber = DocumentNumber.Trim();

        try
        {
            var saved = await _warehouseTransferService.SaveDocumentNumberAsync(
                _warehouseId,
                document.Items.Select(expense => expense.Id).ToArray(),
                documentNumber);

            if (!saved)
            {
                throw new InvalidOperationException("Сервер не подтвердил сохранение номера документа перемещения.");
            }

            document.DocumentNumber = documentNumber;
            foreach (var expense in document.Items)
            {
                expense.Code = documentNumber;
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось сохранить номер документа перемещения.\n{exception.Message}",
                "Перемещение",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private void CloseWindow()
    {
        CloseWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CopyWarehouseNameToClipboard()
    {
        CopyToClipboard(MainSelectedExpense?.Stock.Warehouse.Name);
    }

    [RelayCommand]
    private void CopyWarehouseCodeToClipboard()
    {
        CopyToClipboard(MainSelectedExpense?.Stock.Warehouse.Code);
    }

    [RelayCommand]
    private void CopyDestinationWarehouseNameToClipboard()
    {
        CopyToClipboard(DestinationWarehouseName);
    }

    [RelayCommand]
    private void CopyDestinationWarehouseCodeToClipboard()
    {
        CopyToClipboard(DestinationWarehouseCode);
    }

    [RelayCommand]
    private void CopyNomenclatureNameToClipboard()
    {
        CopyToClipboard(SelectedExpense?.Stock.Nomenclature.Name);
    }

    [RelayCommand]
    private void CopyNomenclatureCodeToClipboard()
    {
        CopyToClipboard(SelectedExpense?.Stock.Nomenclature.Code);
    }

    [RelayCommand]
    private void CopyNomenclatureQuantityToClipboard()
    {
        if (SelectedExpense is not null)
        {
            CopyToClipboard(SelectedExpense.Quantity.ToString(CultureInfo.InvariantCulture));
        }
    }

    [RelayCommand]
    private void CopyEquipmentNameToClipboard()
    {
        CopyToClipboard(MainSelectedExpense?.Equipment.FullName);
    }

    [RelayCommand]
    private void CopyDriverNameToClipboard()
    {
        CopyToClipboard(MainSelectedExpense?.Driver.ShortName);
    }

    [RelayCommand]
    private void CopyDocumentDateToClipboard()
    {
        if (MainSelectedExpense is not null)
        {
            var date = MainSelectedExpense.Date.Date.AddHours(17);
            CopyToClipboard(date.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture));
        }
    }

    private static void CopyToClipboard(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Clipboard.SetText(value);
        }
    }

    private sealed class TransferDocument(
        string key,
        List<Expense> items,
        string documentNumber)
    {
        public string Key { get; } = key;
        public List<Expense> Items { get; } = items;
        public string DocumentNumber { get; set; } = documentNumber;
    }
}