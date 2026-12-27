using System.Windows;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class PrintReportView
{
    private readonly PrintReportViewModel _viewModel;
    public PrintReportView(PrintReportViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += (_, _) => _viewModel.Owner = Window.GetWindow(this);
    }
}