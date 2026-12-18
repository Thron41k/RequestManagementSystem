using System.Windows;
using System.Windows.Controls.Primitives;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class IncomingImportWindow : Window
{
    private readonly IncomingImportViewModel _viewModel;

    public IncomingImportWindow(IncomingImportViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    private void DocumentPathTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is ButtonBase)
        {
            return;
        }

        _viewModel.SelectDocumentPathCommand.Execute(null);
        e.Handled = true;
    }

    private void WarehouseTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is ButtonBase)
        {
            return;
        }

        var picker = new WarehousePickerWindow(
            _viewModel.Warehouses,
            _viewModel.SelectedWarehouse)
        {
            Owner = this
        };

        if (picker.ShowDialog() == true && picker.SelectedWarehouse is not null)
        {
            _viewModel.SetSelectedWarehouse(picker.SelectedWarehouse);
        }

        e.Handled = true;
    }
}