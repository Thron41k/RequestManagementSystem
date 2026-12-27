using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RequestManagement.LabelPrinter.ViewModels;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.Views;

public partial class IncomingImportWindow : Window
{
    private readonly IncomingImportViewModel _viewModel;
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcDriverService _driverService;

    public IncomingImportWindow(IncomingImportViewModel viewModel, GrpcWarehouseService warehouseService, GrpcDriverService driverService)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _warehouseService = warehouseService;
        _driverService = driverService;
        DataContext = viewModel;
    }

    private void DocumentPathTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        _viewModel.SelectDocumentPathCommand.Execute(null);
        e.Handled = true;
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase)
            {
                return true;
            }

            DependencyObject? parent = null;
            try
            {
                parent = VisualTreeHelper.GetParent(source);
            }
            catch (InvalidOperationException)
            {
                // Some template content is not part of the visual tree.
            }

            source = parent ?? LogicalTreeHelper.GetParent(source);
        }

        return false;
    }

    private async void WarehouseTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is ButtonBase)
        {
            return;
        }

        var picker = new WarehousePickerWindow(_warehouseService, _driverService) { Owner = this };
        picker.Initialize(_viewModel.SelectedWarehouse);

        if (picker.ShowDialog() == true && picker.SelectedWarehouse is not null)
        {
            _viewModel.SetSelectedWarehouse(picker.SelectedWarehouse);
        }

        e.Handled = true;
    }
}