using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.ViewModels;

namespace RequestManagement.WarehouseScan.Views;

public partial class WarehousePickerPage : ContentPage
{
    private readonly WarehousePickerViewModel _viewModel;
    private readonly TaskCompletionSource<LocalWarehouse?> _selectionCompletion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private LocalWarehouse? _result;

    public Task<LocalWarehouse?> SelectionTask => _selectionCompletion.Task;

    public WarehousePickerPage(
        IEnumerable<LocalWarehouse> warehouses,
        LocalWarehouse? selectedWarehouse)
    {
        ArgumentNullException.ThrowIfNull(warehouses);

        InitializeComponent();

        _viewModel = new WarehousePickerViewModel(warehouses, selectedWarehouse);
        BindingContext = _viewModel;
    }

    private void OnPreviousPageClicked(object? sender, EventArgs e) =>
        _viewModel.MoveToPreviousPage();

    private void OnNextPageClicked(object? sender, EventArgs e) =>
        _viewModel.MoveToNextPage();

    private async void OnAcceptClicked(object? sender, EventArgs e)
    {
        if (_viewModel.SelectedWarehouse is not { } selectedWarehouse)
        {
            return;
        }

        _result = selectedWarehouse;
        await Navigation.PopModalAsync();
    }

    private async void OnCancelClicked(object? sender, EventArgs e)
    {
        _result = null;
        await Navigation.PopModalAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _selectionCompletion.TrySetResult(_result);
    }
}