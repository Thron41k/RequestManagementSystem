using Microsoft.Maui.ApplicationModel;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.ViewModels;

namespace RequestManagement.WarehouseScan.Views;

public partial class IssueEntryPage : ContentPage
{
    private readonly IssueEntryViewModel _viewModel;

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

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (await _viewModel.SaveAsync())
        {
            await Navigation.PopModalAsync();
        }
    }

    private async void OnCancelClicked(object? sender, EventArgs e) =>
        await Navigation.PopModalAsync();

    protected override bool OnBackButtonPressed()
    {
        MainThread.BeginInvokeOnMainThread(async () => await Navigation.PopModalAsync());
        return true;
    }
}
