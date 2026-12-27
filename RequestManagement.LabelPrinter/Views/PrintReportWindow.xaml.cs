using System.Windows;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class PrintReportWindow : Window
{
    private readonly PrintReportViewModel _viewModel;

    public PrintReportWindow(PrintReportViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _viewModel.Owner = this;
        Content = new PrintReportView(viewModel);
    }

    public void Initialize(IReadOnlyList<ExpenseListItem> expenses, DateTime fromDate, DateTime toDate) =>
        _viewModel.Init(expenses, fromDate, toDate);
}