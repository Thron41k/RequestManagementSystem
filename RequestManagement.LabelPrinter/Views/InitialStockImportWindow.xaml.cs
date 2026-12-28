using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class InitialStockImportWindow : Window
{
    private readonly InitialStockImportViewModel _viewModel;
    private readonly GrpcWarehouseService _warehouseService;
    private readonly GrpcDriverService _driverService;

    public InitialStockImportWindow(
        InitialStockImportViewModel viewModel,
        GrpcWarehouseService warehouseService,
        GrpcDriverService driverService)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _warehouseService = warehouseService;
        _driverService = driverService;
        DataContext = viewModel;
    }

    private void WarehouseTextBox_OnPreviewMouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            FindAncestor<Button>(source) is { Name: "PART_ClearButton" or "ClearButton" })
        {
            return;
        }

        OpenWarehousePicker();
        e.Handled = true;
    }

    private void OpenWarehousePicker()
    {
        var picker = new WarehousePickerWindow(_warehouseService, _driverService)
        {
            Owner = this
        };

        picker.Initialize(_viewModel.SelectedWarehouse);
        if (picker.ShowDialog() == true && picker.SelectedWarehouse is not null)
        {
            _viewModel.SetSelectedWarehouse(picker.SelectedWarehouse);
        }
    }

    private static T? FindAncestor<T>(DependencyObject child)
        where T : DependencyObject
    {
        if (child is T current)
        {
            return current;
        }

        var parent = VisualTreeHelper.GetParent(child);
        while (parent is not null)
        {
            if (parent is T typed)
            {
                return typed;
            }

            parent = VisualTreeHelper.GetParent(parent);
        }

        return null;
    }
}
