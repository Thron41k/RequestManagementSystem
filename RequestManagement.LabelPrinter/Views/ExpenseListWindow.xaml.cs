using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class ExpenseListWindow : Window
{
    private readonly ExpenseListViewModel _viewModel;
    private readonly GrpcExpenseService _expenseService;
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcEquipmentService _equipmentService;
    private readonly GrpcDriverService _driverService;
    private readonly GrpcDefectService _defectService;
    private readonly GrpcDefectGroupService _defectGroupService;
    private readonly GrpcEquipmentGroupService _equipmentGroupService;

    public ExpenseListWindow(
        ExpenseListViewModel viewModel,
        GrpcExpenseService expenseService,
        GrpcWarehouseService warehouseService,
        GrpcEquipmentService equipmentService,
        GrpcDriverService driverService,
        GrpcDefectService defectService,
        GrpcDefectGroupService defectGroupService,
        GrpcEquipmentGroupService equipmentGroupService)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _expenseService = expenseService;
        _warehouseService = warehouseService;
        _equipmentService = equipmentService;
        _driverService = driverService;
        _defectService = defectService;
        _defectGroupService = defectGroupService;
        _equipmentGroupService = equipmentGroupService;
        DataContext = viewModel;

        _viewModel.EditRequested += OnEditRequested;
        _viewModel.DocumentEditRequested += OnDocumentEditRequested;
        _viewModel.PrintRequested += OnPrintRequested;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await _viewModel.InitializeAsync();
    }

    private async void FilterDate_SelectedDateChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        await _viewModel.LoadExpensesAsync();
    }

    private async void WarehouseTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (IsClearButtonClick(e)) return;
        var picker = new WarehousePickerWindow(_warehouseService, _driverService) { Owner = this };
        picker.Initialize(_viewModel.SelectedWarehouse);
        if (picker.ShowDialog() == true && picker.SelectedWarehouse is not null)
        {
            _viewModel.SelectedWarehouse = picker.SelectedWarehouse;
            await _viewModel.LoadExpensesAsync();
        }
    }

    private async void DefectTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (IsClearButtonClick(e)) return;
        var picker = new DefectPickerWindow(
            _defectService,
            _defectGroupService,
            _viewModel.SelectedDefect)
        {
            Owner = this
        };
        if (picker.ShowDialog() == true && picker.SelectedDefect is not null)
        {
            _viewModel.SelectedDefect = picker.SelectedDefect;
            await _viewModel.LoadExpensesAsync();
        }
    }

    private async void EquipmentTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (IsClearButtonClick(e)) return;
        var picker = new EquipmentPickerWindow(
            _equipmentService,
            _equipmentGroupService,
            _viewModel.SelectedEquipment)
        {
            Owner = this
        };
        if (picker.ShowDialog() == true && picker.SelectedEquipment is not null)
        {
            _viewModel.SelectedEquipment = picker.SelectedEquipment;
            await _viewModel.LoadExpensesAsync();
        }
    }

    private async void DriverTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (IsClearButtonClick(e)) return;
        var picker = new DriverPickerWindow(_driverService, _viewModel.SelectedDriver) { Owner = this };
        if (picker.ShowDialog() == true && picker.SelectedDriver is not null)
        {
            _viewModel.SelectedDriver = picker.SelectedDriver;
            await _viewModel.LoadExpensesAsync();
        }
    }

    private void DocumentSelectionCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox
            {
                DataContext: ExpenseDocumentListItem document
            })
        {
            return;
        }

        // A partial selection is treated as "select all" on the next click.
        document.AreAllItemsSelected = document.AreAllItemsSelected != true;
    }

    private void OnPrintRequested(IReadOnlyList<ExpenseListItem> expenses, DateTime fromDate, DateTime toDate)
    {
        var printWindow = ((App)Application.Current).Services
            .GetRequiredService<PrintReportWindow>();
        printWindow.Owner = this;
        printWindow.Initialize(expenses, fromDate, toDate);
        printWindow.ShowDialog();
    }

    private async void OnEditRequested(ExpenseListItem expense)
    {
        var editor = new ExpenseEditWindow(
            expense,
            _expenseService,
            _warehouseService,
            _equipmentService,
            _driverService,
            _defectService,
            _defectGroupService,
            _equipmentGroupService)
        {
            Owner = this
        };

        if (editor.ShowDialog() == true)
        {
            await _viewModel.LoadExpensesAsync();
        }
    }

    private async void OnDocumentEditRequested(ExpenseDocumentListItem document)
    {
        var editor = new ExpenseDocumentEditWindow(
            document,
            _expenseService,
            _warehouseService,
            _equipmentService,
            _driverService,
            _equipmentGroupService)
        {
            Owner = this
        };

        if (editor.ShowDialog() == true)
        {
            await _viewModel.LoadExpensesAsync();
        }
    }

    private static bool IsClearButtonClick(System.Windows.Input.MouseButtonEventArgs e)
    {
        DependencyObject? current = e.OriginalSource as DependencyObject;

        while (current is not null)
        {
            if (current is System.Windows.Controls.Button)
            {
                return true;
            }

            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.EditRequested -= OnEditRequested;
        _viewModel.DocumentEditRequested -= OnDocumentEditRequested;
        _viewModel.PrintRequested -= OnPrintRequested;
        base.OnClosed(e);
    }
}
