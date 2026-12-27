using System.Windows;
using RequestManagement.Common.Models;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class WarehousePickerWindow : Window
{
    private readonly WarehousePickerViewModel _viewModel;

    public WarehousePickerWindow(
        GrpcWarehouseService warehouseService,
        GrpcDriverService driverService)
    {
        InitializeComponent();
        _viewModel = new WarehousePickerViewModel(warehouseService, driverService);
        _viewModel.CloseWindowRequested += OnCloseRequested;
        DataContext = _viewModel;
        Loaded += OnLoaded;
    }

    public Warehouse? SelectedWarehouse => _viewModel.SelectedWarehouse;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await _viewModel.InitializeAsync(_initialWarehouse, this);
    }

    private Warehouse? _initialWarehouse;

    public void Initialize(Warehouse? selectedWarehouse) => _initialWarehouse = selectedWarehouse;

    private void OnCloseRequested(object? sender, EventArgs e)
    {
        DialogResult = _viewModel.DialogResult;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CloseWindowRequested -= OnCloseRequested;
        base.OnClosed(e);
    }
}