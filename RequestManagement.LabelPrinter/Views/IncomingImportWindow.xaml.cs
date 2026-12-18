using System.Windows;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class IncomingImportWindow : Window
{
    public IncomingImportWindow(IncomingImportViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}