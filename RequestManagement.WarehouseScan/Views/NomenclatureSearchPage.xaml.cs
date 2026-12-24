using Microsoft.Maui.ApplicationModel;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.ViewModels;

namespace RequestManagement.WarehouseScan.Views;

public partial class NomenclatureSearchPage : ContentPage
{
    private readonly TaskCompletionSource<LocalNomenclature?> _selection =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly MainViewModel _mainViewModel;

    public Task<LocalNomenclature?> SelectionTask => _selection.Task;

    public NomenclatureSearchPage(
        NomenclatureSearchViewModel viewModel,
        MainViewModel mainViewModel)
    {
        InitializeComponent();

        BindingContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _mainViewModel = mainViewModel ?? throw new ArgumentNullException(nameof(mainViewModel));
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (BindingContext is NomenclatureSearchViewModel viewModel)
        {
            await viewModel.InitializeAsync(
                _mainViewModel.SelectedWarehouse?.Id,
                _mainViewModel.SelectedWarehouse?.Name ?? string.Empty);
        }
    }

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not LocalNomenclature selected)
        {
            return;
        }

        _selection.TrySetResult(selected);
        await Navigation.PopModalAsync();
    }

    private async void OnCancelClicked(object? sender, EventArgs e)
    {
        _selection.TrySetResult(null);
        await Navigation.PopModalAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        _selection.TrySetResult(null);
        MainThread.BeginInvokeOnMainThread(async () => await Navigation.PopModalAsync());
        return true;
    }
}
