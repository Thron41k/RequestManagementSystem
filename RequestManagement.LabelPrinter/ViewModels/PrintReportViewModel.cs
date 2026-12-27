using System.Collections.ObjectModel;
using System.Drawing.Printing;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Models.ExcelWriterModels;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.Services.ExcelTemplate;
using RequestManagement.LabelPrinter.Services.Interfaces;
using RequestManagement.LabelPrinter.Views;
using CommonExpense = RequestManagement.Common.Models.Expense;
using CommonStock = RequestManagement.Common.Models.Stock;
using CommonWarehouse = RequestManagement.Common.Models.Warehouse;
using CommonNomenclature = RequestManagement.Common.Models.Nomenclature;
using CommonDefect = RequestManagement.Common.Models.Defect;
using CommonDefectGroup = RequestManagement.Common.Models.DefectGroup;
using CommonEquipment = RequestManagement.Common.Models.Equipment;
using CommonDriver = RequestManagement.Common.Models.Driver;
using CommonCommissions = RequestManagement.Common.Models.Commissions;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class PrintReportViewModel : ObservableObject
{
    private readonly GrpcCommissionsService _commissionsService;
    private readonly GrpcDriverService _driverService;
    private readonly GrpcIncomingService _incomingService;
    private readonly IPrinterService _printerService;
    private readonly IExcelWriterService _excelWriterService;
    private DateTime _startDate = DateTime.Now;
    private DateTime _endDate = DateTime.Now;
    private List<CommonExpense> _expenses = [];

    [ObservableProperty] private CommonCommissions? _selectedCommissions = new();
    [ObservableProperty] private CommonDriver? _selectedFrp = new();
    [ObservableProperty] private ObservableCollection<string> _printerList = [];
    [ObservableProperty] private string _selectedPrinter = string.Empty;
    [ObservableProperty] private int _selectedTypeDocumentForPrint = -1;
    [ObservableProperty] private ObservableCollection<string> _docTypeList = [];
    [ObservableProperty] private bool _incomingMode;
    [ObservableProperty] private bool _showDateSelector = true;
    [ObservableProperty] private DateTime? _selectedDate;

    public Window? Owner { get; set; }

    public PrintReportViewModel(
        GrpcCommissionsService commissionsService,
        GrpcDriverService driverService,
        GrpcIncomingService incomingService,
        IPrinterService printerService,
        IExcelWriterService excelWriterService)
    {
        _commissionsService = commissionsService;
        _driverService = driverService;
        _incomingService = incomingService;
        _printerService = printerService;
        _excelWriterService = excelWriterService;
    }

    public void Init(IReadOnlyList<ExpenseListItem> selectedExpenses, DateTime startDate, DateTime endDate)
    {
        ArgumentNullException.ThrowIfNull(selectedExpenses);
        _startDate = startDate;
        _endDate = endDate;
        IncomingMode = false;
        DocTypeList =
        [
            "Акты",
            "Лимитные карты",
            "Дефектные ведомости",
            "Ведомости выдачи АКБ и Автошин",
            "Расходные материалы",
            "Эксплуатация",
            "Требования-накладные"
        ];
        PrinterList = new ObservableCollection<string>(PrinterSettings.InstalledPrinters.Cast<string>());
        SelectedPrinter = _printerService.GetDefaultPrinterName() ?? string.Empty;
        _expenses = selectedExpenses.Select(ToCommonExpense).ToList();
        SelectedTypeDocumentForPrint = -1;
    }

    [RelayCommand]
    private void ClearSelectedFrp() => SelectedFrp = new CommonDriver();

    [RelayCommand]
    private async Task SelectFrpAsync()
    {
        try
        {
            var drivers = await _driverService.GetAllAsync();
            var picker = new DriverPickerWindow(drivers, SelectedFrp) { Owner = Owner };
            if (picker.ShowDialog() == true && picker.SelectedDriver is not null)
                SelectedFrp = picker.SelectedDriver;
        }
        catch (Exception exception)
        {
            ShowError("Не удалось загрузить список сотрудников.", exception);
        }
    }

    [RelayCommand]
    private void ClearSelectedCommissions() => SelectedCommissions = new CommonCommissions();

    [RelayCommand]
    private async Task SelectCommissionsAsync()
    {
        try
        {
            var picker = new CommissionsPickerWindow(
                _commissionsService,
                _driverService,
                SelectedCommissions)
            {
                Owner = Owner
            };
            if (picker.ShowDialog() == true && picker.SelectedCommissions is not null)
                SelectedCommissions = picker.SelectedCommissions;
        }
        catch (Exception exception)
        {
            ShowError("Не удалось загрузить список комиссий.", exception);
        }
    }

    [RelayCommand]
    private async Task SaveToFileAsync()
    {
        var document = await CreateDocumentAsync();
        if (document is null) return;
        try
        {
            switch (document.Data)
            {
                case ActPartsModel parts:
                    _excelWriterService.ExportAndSave(document.Template, parts, document.FileName);
                    break;
                case IncomingPrintModel incoming:
                    _excelWriterService.ExportAndSave(document.Template, incoming, document.FileName);
                    break;
            }
        }
        catch (Exception exception)
        {
            ShowError("Не удалось сохранить документ.", exception);
        }
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        var document = await CreateDocumentAsync();
        if (document is null) return;
        try
        {
            switch (document.Data)
            {
                case ActPartsModel parts:
                    _excelWriterService.ExportAndPrint(document.Template, parts);
                    break;
                case IncomingPrintModel incoming:
                    _excelWriterService.ExportAndPrint(document.Template, incoming);
                    break;
            }
        }
        catch (Exception exception)
        {
            ShowError("Не удалось напечатать документ.", exception);
        }
    }

    private async Task<ExpensePrintDocument?> CreateDocumentAsync()
    {
        if (_expenses.Count == 0)
        {
            MessageBox.Show(Owner, "Нет выбранных расходов для формирования документа.",
                "Печать отчётов", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        if (SelectedCommissions is null && SelectedFrp is null)
        {
            MessageBox.Show(Owner, "Выберите комиссию или материально-ответственное лицо.",
                "Печать отчётов", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        var model = new ActPartsModel
        {
            Commissions = SelectedCommissions,
            Frp = SelectedFrp,
            Expenses = _expenses,
            StartDate = _startDate,
            EndDate = _endDate
        };

        return SelectedTypeDocumentForPrint switch
        {
            0 => new ExpensePrintDocument(ExcelTemplateType.ActParts, model, "Акты"),
            1 => new ExpensePrintDocument(ExcelTemplateType.LimitParts, model, "Лимитные карты"),
            2 => new ExpensePrintDocument(ExcelTemplateType.DefectParts, model, "Дефектные ведомости"),
            3 => new ExpensePrintDocument(ExcelTemplateType.Mb7Parts, model, "Ведомость учета выдачи автошин и АКБ"),
            4 => new ExpensePrintDocument(ExcelTemplateType.Consumables, model, "Расходные материалы"),
            5 => new ExpensePrintDocument(ExcelTemplateType.Operations, model, "Передача в эксплуатацию"),
            6 => await CreateExpenseRequisitionInvoicesAsync(),
            _ => InvalidDocumentType()
        };
    }

    private async Task<ExpensePrintDocument?> CreateExpenseRequisitionInvoicesAsync()
    {
        var expenseCodes = _expenses
            .Select(expense => expense.Code?.Trim())
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var issueIds = _expenses
            .Where(expense => expense.ClientIssueId.HasValue)
            .Select(expense => expense.ClientIssueId!.Value)
            .ToHashSet();

        if (expenseCodes.Count == 0 && issueIds.Count == 0)
        {
            MessageBox.Show(Owner,
                "У выбранных расходов отсутствуют номера и связи с выдачами WarehouseScan.",
                "Печать требования-накладной", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        IReadOnlyList<Incoming> incomings;
        try
        {
            incomings = await _incomingService.GetAllAsync(string.Empty, 0, _startDate, _endDate);
        }
        catch (Exception exception)
        {
            ShowError("Не удалось получить приходные строки для печати требования-накладной.", exception);
            return null;
        }

        var matching = incomings.Where(incoming =>
                ((incoming.ClientIssueId.HasValue && issueIds.Contains(incoming.ClientIssueId.Value)) ||
                 (!string.IsNullOrWhiteSpace(incoming.Code) && expenseCodes.Contains(incoming.Code))) &&
                incoming.DocType.Contains("Перемещение", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matching.Count == 0)
        {
            MessageBox.Show(Owner,
                "Для выбранных расходов не найдены связанные приходные строки. Требование-накладная формируется только для расходов, у которых есть соответствующий документ перемещения.",
                "Печать требования-накладной", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        var matchedCodes = matching.Select(x => x.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matchedIssues = matching.Where(x => x.ClientIssueId.HasValue)
            .Select(x => x.ClientIssueId!.Value).ToHashSet();
        var missing = _expenses.Where(expense =>
                expense.ClientIssueId is Guid issueId
                    ? !matchedIssues.Contains(issueId)
                    : string.IsNullOrWhiteSpace(expense.Code) || !matchedCodes.Contains(expense.Code))
            .Select(expense => expense.Id)
            .ToList();

        if (missing.Count > 0)
        {
            MessageBox.Show(Owner,
                "Для некоторых расходов не найдены связанные приходы. В документ попадут только найденные строки. ID расходов:\n" +
                string.Join(", ", missing),
                "Печать требования-накладной", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        var printModel = new IncomingPrintModel
        {
            Commissions = SelectedCommissions,
            StartDate = _startDate,
            EndDate = _endDate,
            Incomings = matching
        };

        return new ExpensePrintDocument(ExcelTemplateType.RequisitionInvoice, printModel, "Требования-накладные");
    }

    private ExpensePrintDocument? InvalidDocumentType()
    {
        MessageBox.Show(Owner, "Выберите тип документа.", "Печать отчётов",
            MessageBoxButton.OK, MessageBoxImage.Warning);
        return null;
    }

    private static CommonExpense ToCommonExpense(ExpenseListItem source) => new()
    {
        Id = source.Id,
        Code = source.Code,
        ClientIssueId = source.ClientIssueId,
        StockId = source.StockId,
        Stock = new CommonStock
        {
            Id = source.StockId,
            WarehouseId = source.WarehouseId,
            Warehouse = new CommonWarehouse { Id = source.WarehouseId, Name = source.WarehouseName },
            NomenclatureId = source.NomenclatureId,
            Nomenclature = new CommonNomenclature
            {
                Id = source.NomenclatureId,
                Code = source.NomenclatureCode,
                Name = source.NomenclatureName,
                Article = source.NomenclatureArticle,
                UnitOfMeasure = source.UnitOfMeasure
            }
        },
        Quantity = source.Quantity,
        Term = source.Term,
        EquipmentId = source.EquipmentId,
        Equipment = new CommonEquipment
        {
            Id = source.EquipmentId,
            Name = source.EquipmentName,
            StateNumber = source.EquipmentStateNumber
        },
        DriverId = source.DriverId,
        Driver = new CommonDriver
        {
            Id = source.DriverId,
            FullName = source.DriverFullName,
            ShortName = source.DriverName
        },
        DefectId = source.DefectId,
        Defect = new CommonDefect
        {
            Id = source.DefectId,
            Name = source.DefectName,
            DefectGroupId = source.DefectGroupId,
            DefectGroup = new CommonDefectGroup
            {
                Id = source.DefectGroupId,
                Name = source.DefectGroupName
            }
        },
        Date = source.Date
    };

    private void ShowError(string message, Exception exception) =>
        MessageBox.Show(Owner, $"{message}\n{exception.Message}",
            "Печать отчётов", MessageBoxButton.OK, MessageBoxImage.Error);

    private sealed record ExpensePrintDocument(ExcelTemplateType Template, object Data, string FileName);
}