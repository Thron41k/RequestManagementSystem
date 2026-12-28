using System.Windows;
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

    private async void UploadButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanUpload || _viewModel.SelectedWarehouse is null)
        {
            return;
        }

        var answer = MessageBox.Show(
            $"Перед загрузкой все остатки склада «{_viewModel.SelectedWarehouse.Name}» будут очищены и заменены данными из Excel.\n\n" +
            $"Позиций к загрузке: {_viewModel.MaterialCount:N0}.\n" +
            $"Дата остатков: {_viewModel.StockDate:dd.MM.yyyy}.\n\nПродолжить?",
            "Замена начальных остатков",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await _viewModel.UploadMaterialsCommand.ExecuteAsync(null);
    }

    private async void ClearWarehouseButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanClearWarehouse || _viewModel.SelectedWarehouse is null)
        {
            return;
        }

        var answer = MessageBox.Show(
            $"Все остатки склада «{_viewModel.SelectedWarehouse.Name}» будут обнулены.\n\n" +
            "Документы приходов и расходов не удаляются. Продолжить?",
            "Очистка склада",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await _viewModel.ClearWarehouseCommand.ExecuteAsync(null);
    }

    private void SelectWarehouseButton_OnClick(object sender, RoutedEventArgs e)
    {
        OpenWarehousePicker();
    }

    private void WarehouseTextBox_OnPreviewMouseLeftButtonDown(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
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
}
