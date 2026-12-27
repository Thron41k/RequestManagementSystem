using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Drawing.Printing;
using Azure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Interfaces;
using RequestManagement.Common.Models;
using RequestManagement.WpfClient.Messages;
using RequestManagement.WpfClient.Models;
using RequestManagement.WpfClient.Models.ExcelWriterModels;
using RequestManagement.WpfClient.Services.ExcelTemplate;
using RequestManagement.WpfClient.Services.Interfaces;

namespace RequestManagement.WpfClient.ViewModels;

public partial class PrintReportViewModel : ObservableObject
{
    private readonly IMessageBus _messageBus;
    private readonly IPrinterService _printerService;
    private readonly IExcelWriterService _excelWriterService;
    private readonly IIncomingService _incomingService;
    private DateTime _startDate = DateTime.Now;
    private DateTime _endDate = DateTime.Now;
    private List<Expense> _listExpense = new();
    private List<Incoming> _listIncoming = new();
    private List<MaterialsInUse> _listMaterialsInUse = new();
    private PrintDialogType _printDialogType = PrintDialogType.None;
    [ObservableProperty] private Commissions? _selectedCommissions = new();
    [ObservableProperty] private Driver? _selectedFrp = new();
    [ObservableProperty] private ObservableCollection<string> _printerList = [];
    [ObservableProperty] private string _selectedPrinter = "";
    [ObservableProperty] private int _selectedTypeDocumentForPrint = -1;
    [ObservableProperty] private ObservableCollection<string> _docTypeList = [];
    [ObservableProperty] private bool _incomingMode;
    [ObservableProperty] private bool _showDateSelector = true;
    [ObservableProperty] private DateTime? _selectedDate;
    public PrintReportViewModel()
    {

    }
    public PrintReportViewModel(
        IMessageBus messageBus,
        IPrinterService printerService,
        IExcelWriterService excelWriterService,
        IIncomingService incomingService)
    {
        _messageBus = messageBus;
        _printerService = printerService;
        _excelWriterService = excelWriterService;
        _incomingService = incomingService;
        _messageBus.Subscribe<SelectResultMessage>(OnSelect);
    }

    public void Init(List<Incoming> list, DateTime startDate, DateTime endDate)
    {
        _printDialogType = PrintDialogType.Incoming;
        IncomingMode = true;
        DocTypeList =
        [
            "Требования-накладные",
            "Перемещения между складами"
        ];
        PrinterList = new ObservableCollection<string>(PrinterSettings.InstalledPrinters);
        SelectedPrinter = _printerService.GetDefaultPrinterName();
        _listIncoming = list;
        _startDate = startDate;
        _endDate = endDate;
    }

    public void Init(List<Expense> list, DateTime startDate, DateTime endDate)
    {
        _printDialogType = PrintDialogType.Expense;
        IncomingMode = false;
        DocTypeList =
        [
            "Акты", "Лимитные карты", "Дефектные ведомости", "Ведомости выдачи АКБ и Автошин",
                "Расходные материалы", "Эксплуатация", "Требования-накладные"
        ];
        PrinterList = new ObservableCollection<string>(PrinterSettings.InstalledPrinters);
        SelectedPrinter = _printerService.GetDefaultPrinterName();
        _listExpense = list;
        _startDate = startDate;
        _endDate = endDate;
    }
    private Task OnSelect(SelectResultMessage arg)
    {
        if (arg.Caller == typeof(PrintReportViewModel) && arg.Item != null)
            switch (arg.Message)
            {
                case MessagesEnum.SelectDriver:
                    SelectedFrp = (Driver)arg.Item;
                    break;
                case MessagesEnum.SelectCommissions:
                    SelectedCommissions = (Commissions)arg.Item;
                    break;
            }
        return null!;
    }

    [RelayCommand]
    private void ClearSelectedFrp()
    {
        SelectedFrp = new();
    }
    [RelayCommand]
    private void SelectFrp()
    {
        _messageBus.Publish(new SelectTaskMessage(MessagesEnum.SelectDriver, typeof(PrintReportViewModel)));
    }
    [RelayCommand]
    private void ClearSelectedCommissions()
    {
        SelectedCommissions = new();
    }
    [RelayCommand]
    private void SelectCommissions()
    {
        _messageBus.Publish(new SelectTaskMessage(MessagesEnum.SelectCommissions, typeof(PrintReportViewModel)));
    }

    [RelayCommand]
    private async Task SaveToFile()
    {
        switch (_printDialogType)
        {
            case PrintDialogType.None:
                break;
            case PrintDialogType.Incoming:
                if (SelectedCommissions == null) return;
                switch (SelectedTypeDocumentForPrint)
                {
                    case 0:
                        var requisitionInvoices = new IncomingPrintModel
                        {
                            Commissions = SelectedCommissions,
                            StartDate = _startDate,
                            EndDate = _endDate,
                            Incomings = _listIncoming
                        };
                        _excelWriterService.ExportAndSave(ExcelTemplateType.RequisitionInvoice, requisitionInvoices,
                            "Перемещения");
                        break;
                    case 1:
                        var movingBetweenWarehouses = new IncomingPrintModel
                        {
                            Commissions = SelectedCommissions,
                            StartDate = _startDate,
                            EndDate = _endDate,
                            Incomings = _listIncoming.Where(x => x.DocType == "Перемещение").ToList()
                        };
                        _excelWriterService.ExportAndSave(ExcelTemplateType.MovingBetweenWarehouses,
                            movingBetweenWarehouses, "Перемещения между складами");
                        break;
                }

                break;
            case PrintDialogType.Expense:
                if (SelectedCommissions == null && SelectedFrp == null) return;
                switch (SelectedTypeDocumentForPrint)
                {
                    case 0:
                        var actParts = new ActPartsModel
                        {
                            Commissions = SelectedCommissions,
                            Frp = SelectedFrp,
                            Expenses = _listExpense
                        };
                        _excelWriterService.ExportAndSave(ExcelTemplateType.ActParts, actParts, "Акты");
                        break;
                    case 1:
                        var limitParts = new ActPartsModel
                        {
                            Commissions = SelectedCommissions,
                            Frp = SelectedFrp,
                            Expenses = _listExpense,
                            StartDate = _startDate,
                            EndDate = _endDate
                        };
                        _excelWriterService.ExportAndSave(ExcelTemplateType.LimitParts, limitParts, "Лимитные карты");
                        break;
                    case 2:
                        var defectParts = new ActPartsModel
                        {
                            Commissions = SelectedCommissions,
                            Frp = SelectedFrp,
                            Expenses = _listExpense,
                            StartDate = _startDate,
                            EndDate = _endDate
                        };
                        _excelWriterService.ExportAndSave(ExcelTemplateType.DefectParts, defectParts,
                            "Дефектные ведомости");
                        break;
                    case 3:
                        var mb7 = new ActPartsModel
                        {
                            Commissions = SelectedCommissions,
                            Frp = SelectedFrp,
                            Expenses = _listExpense,
                            StartDate = _startDate,
                            EndDate = _endDate
                        };
                        _excelWriterService.ExportAndSave(ExcelTemplateType.Mb7Parts, mb7,
                            "Ведомость учета выдачи автошин и АКБ");
                        break;
                    case 4:
                        var consumables = new ActPartsModel
                        {
                            Commissions = SelectedCommissions,
                            Frp = SelectedFrp,
                            Expenses = _listExpense,
                            StartDate = _startDate,
                            EndDate = _endDate
                        };
                        _excelWriterService.ExportAndSave(ExcelTemplateType.Consumables, consumables,
                            "Расходные материалы");
                        break;
                    case 5:
                        var operations = new ActPartsModel
                        {
                            Commissions = SelectedCommissions,
                            Frp = SelectedFrp,
                            Expenses = _listExpense,
                            StartDate = _startDate,
                            EndDate = _endDate
                        };
                        _excelWriterService.ExportAndSave(ExcelTemplateType.Operations, operations,
                            "Передача в эксплуатацию");
                        break;
                    case 6:
                        await SaveExpenseRequisitionInvoicesAsync();
                        break;
                }
                break;
            case PrintDialogType.MaterialsInUse:
                if (SelectedCommissions == null) return;
                switch (SelectedTypeDocumentForPrint)
                {
                    case 0:
                        {
                            if(SelectedDate == null) return;
                            var materialsInUseOffPrintModel = new MaterialsInUseOffPrintModel
                            {
                                Commissions = SelectedCommissions,
                                MaterialsInUse = _listMaterialsInUse.Where(x => x.ReasonForWriteOffId is 2 or 12 && x.DateForWriteOff == SelectedDate).ToList()
                            };
                            _excelWriterService.ExportAndSave(ExcelTemplateType.MaterialsInUseOffTemplateV2,
                                materialsInUseOffPrintModel,
                                "Списание АКБ и Автошин");
                            break;
                        }
                    case 1:
                        {
                            if (SelectedDate == null) return;
                            var materialsInUseOffPrintModel = new MaterialsInUseOffPrintModel
                            {
                                Commissions = SelectedCommissions,
                                MaterialsInUse = _listMaterialsInUse.Where(x => x.ReasonForWriteOffId != 2 && x.ReasonForWriteOffId != 12 && x.DateForWriteOff == SelectedDate).ToList()
                            };
                            _excelWriterService.ExportAndSave(ExcelTemplateType.MaterialsInUseOffTemplateV1,
                                materialsInUseOffPrintModel,
                                "Списание малоценки");
                            break;
                        }
                }
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private async Task SaveExpenseRequisitionInvoicesAsync()
    {
        var expenseCodes = _listExpense
            .Select(expense => expense.Code?.Trim())
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var issueIds = _listExpense
            .Where(expense => expense.ClientIssueId.HasValue)
            .Select(expense => expense.ClientIssueId!.Value)
            .ToHashSet();

        if (expenseCodes.Count == 0 && issueIds.Count == 0)
        {
            MessageBox.Show(
                "У выбранных расходов отсутствуют номера и связи с выдачами WarehouseScan.",
                "Печать требования-накладной",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        // An expense contains the issuing warehouse, while the paired incoming
        // contains the receiving warehouse. Load the incoming rows for the same
        // period and match them by the shared document code.
        List<Incoming> incomings;
        try
        {
            incomings = await _incomingService.GetAllIncomingsAsync(
                string.Empty,
                0,
                _startDate.ToString(CultureInfo.CurrentCulture),
                _endDate.ToString(CultureInfo.CurrentCulture));
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось получить приходные строки для печати требования-накладной.\n{exception.Message}",
                "Печать требования-накладной",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        var matchingIncomings = incomings
            .Where(incoming =>
                ((incoming.ClientIssueId.HasValue && issueIds.Contains(incoming.ClientIssueId.Value)) ||
                 (!string.IsNullOrWhiteSpace(incoming.Code) && expenseCodes.Contains(incoming.Code))) &&
                incoming.DocType.Contains("Перемещение", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matchingIncomings.Count == 0)
        {
            MessageBox.Show(
                "Для выбранных расходов не найдены связанные приходные строки. " +
                "Требование-накладная формируется только для расходов, у которых есть соответствующий документ перемещения.",
                "Печать требования-накладной",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var matchedCodes = matchingIncomings
            .Select(incoming => incoming.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matchedIssues = matchingIncomings
            .Where(incoming => incoming.ClientIssueId.HasValue)
            .Select(incoming => incoming.ClientIssueId!.Value)
            .ToHashSet();
        var missing = _listExpense.Where(expense =>
            expense.ClientIssueId is Guid issueId
                ? !matchedIssues.Contains(issueId)
                : string.IsNullOrWhiteSpace(expense.Code) || !matchedCodes.Contains(expense.Code))
            .Select(expense => expense.Id)
            .ToList();

        if (missing.Count > 0)
        {
            MessageBox.Show(
                "Для некоторых расходов не найдены связанные приходы. " +
                "В файл попадут только найденные документы. ID расходов:\n" +
                string.Join(", ", missing),
                "Печать требования-накладной",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        var requisitionInvoices = new IncomingPrintModel
        {
            Commissions = SelectedCommissions,
            StartDate = _startDate,
            EndDate = _endDate,
            Incomings = matchingIncomings
        };

        _excelWriterService.ExportAndSave(
            ExcelTemplateType.RequisitionInvoice,
            requisitionInvoices,
            "Требования-накладные");
    }

    public void Init(List<MaterialsInUse> messageMaterialsInUse)
    {
        ShowDateSelector = false;
        _listMaterialsInUse = messageMaterialsInUse;
        _printDialogType = PrintDialogType.MaterialsInUse;
        IncomingMode = true;
        DocTypeList =
        [
            "Списание АКБ и Автошин",
            "Списание малоценки"
        ];
        PrinterList = new ObservableCollection<string>(PrinterSettings.InstalledPrinters);
        SelectedPrinter = _printerService.GetDefaultPrinterName();
    }
}