using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.ViewModels;

namespace RequestManagement.WarehouseScan.Views;

public partial class ReferencePickerPage : ContentPage
{
    private readonly TaskCompletionSource<ReferencePickerItem?> _selectionCompletion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly ReferencePickerViewModel _viewModel;
    private ReferencePickerItem? _result;

    public Task<ReferencePickerItem?> SelectionTask => _selectionCompletion.Task;

    public ReferencePickerPage(
        string pageTitle,
        string description,
        string searchPlaceholder,
        IEnumerable<ReferencePickerItem> items,
        int? selectedId = null)
    {
        ArgumentNullException.ThrowIfNull(items);

        InitializeComponent();

        _viewModel = new ReferencePickerViewModel(
            pageTitle,
            description,
            searchPlaceholder,
            items,
            selectedId);

        BindingContext = _viewModel;
    }

    private void OnPreviousPageClicked(object? sender, EventArgs e) =>
        _viewModel.MoveToPreviousPage();

    private void OnNextPageClicked(object? sender, EventArgs e) =>
        _viewModel.MoveToNextPage();

    private async void OnAcceptClicked(object? sender, EventArgs e)
    {
        if (_viewModel.SelectedItem is not { } selectedItem)
        {
            return;
        }

        _result = selectedItem;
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
