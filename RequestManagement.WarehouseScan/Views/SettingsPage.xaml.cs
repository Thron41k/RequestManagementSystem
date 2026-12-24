namespace RequestManagement.WarehouseScan.Views;

public partial class SettingsPage : ContentPage
{
    public SettingsPage(RequestManagement.WarehouseScan.ViewModels.MainViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        await Navigation.PopModalAsync();
    }
}
