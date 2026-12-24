using Microsoft.Maui.ApplicationModel;

namespace RequestManagement.WarehouseScan.Views;

public partial class SettingsPage : ContentPage
{
    private readonly TaskCompletionSource _closed =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task ClosedTask => _closed.Task;

    public SettingsPage(RequestManagement.WarehouseScan.ViewModels.MainViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        _closed.TrySetResult();
        await Navigation.PopModalAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        _closed.TrySetResult();
        MainThread.BeginInvokeOnMainThread(async () => await Navigation.PopModalAsync());
        return true;
    }
}
