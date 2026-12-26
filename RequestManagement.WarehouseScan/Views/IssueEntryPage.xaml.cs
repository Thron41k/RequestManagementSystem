using Microsoft.Maui.ApplicationModel;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.ViewModels;

namespace RequestManagement.WarehouseScan.Views;

public partial class IssueEntryPage : ContentPage
{
    private readonly TaskCompletionSource _closed =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly IssueEntryViewModel _viewModel;

    public Task ClosedTask => _closed.Task;

    public IssueEntryPage(IssueEntryViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        BindingContext = _viewModel;
    }

    public Task InitializeForCreateAsync(int nomenclatureId, LocalWarehouse sourceWarehouse) =>
        _viewModel.InitializeForCreateAsync(nomenclatureId, sourceWarehouse);

    public Task InitializeForEditAsync(int issueId) =>
        _viewModel.InitializeForEditAsync(issueId);

    private void OnClearEquipmentClicked(object? sender, EventArgs e) =>
        _viewModel.SelectedEquipment = null;

    private void OnClearDriverClicked(object? sender, EventArgs e) =>
        _viewModel.SelectedDriver = null;

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (await _viewModel.SaveAsync())
        {
            try
            {
                await Navigation.PopModalAsync();
            }
            finally
            {
                _closed.TrySetResult();
            }
        }
    }

    private async void OnCancelClicked(object? sender, EventArgs e)
    {
        try
        {
            await Navigation.PopModalAsync();
        }
        finally
        {
            _closed.TrySetResult();
        }
    }

    protected override bool OnBackButtonPressed()
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await Navigation.PopModalAsync();
            }
            finally
            {
                _closed.TrySetResult();
            }
        });
        return true;
    }
}
