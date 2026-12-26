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

    private async void OnSelectDestinationWarehouseClicked(object? sender, EventArgs e)
    {
        if (_viewModel.DestinationWarehouses.Count == 0)
        {
            await DisplayAlertAsync(
                "Нет доступных складов",
                "В локальной базе нет складов назначения. Выполните синхронизацию при подключении к серверу.",
                "Понятно");
            return;
        }

        var picker = new WarehousePickerPage(
            _viewModel.DestinationWarehouses,
            _viewModel.SelectedDestinationWarehouse);

        await Navigation.PushModalAsync(picker);
        var selectedWarehouse = await picker.SelectionTask;

        if (selectedWarehouse is not null)
        {
            _viewModel.SelectedDestinationWarehouse = selectedWarehouse;
        }
    }

    private async void OnSelectEquipmentClicked(object? sender, EventArgs e)
    {
        if (_viewModel.EquipmentOptions.Count == 0)
        {
            await DisplayAlertAsync(
                "Нет доступной техники",
                "В локальной базе нет техники. Выполните синхронизацию при подключении к серверу.",
                "Понятно");
            return;
        }

        var options = _viewModel.EquipmentOptions
            .Select(item => new ReferencePickerItem(
                item.Id,
                item.DisplayName,
                BuildDetails(item.ShortName, item.Code),
                BuildSearchText(item.Name, item.LicensePlate, item.ShortName, item.Code)))
            .ToArray();

        var picker = new ReferencePickerPage(
            "Выбор техники",
            "Введите название, госномер или код техники.",
            "Поиск техники...",
            options,
            _viewModel.SelectedEquipment?.Id);

        await Navigation.PushModalAsync(picker);
        var selectedItem = await picker.SelectionTask;

        if (selectedItem is not null)
        {
            _viewModel.SelectedEquipment =
                _viewModel.EquipmentOptions.FirstOrDefault(item => item.Id == selectedItem.Id);
        }
    }

    private async void OnSelectDriverClicked(object? sender, EventArgs e)
    {
        if (_viewModel.DriverOptions.Count == 0)
        {
            await DisplayAlertAsync(
                "Нет доступных водителей",
                "В локальной базе нет водителей. Выполните синхронизацию при подключении к серверу.",
                "Понятно");
            return;
        }

        var options = _viewModel.DriverOptions
            .Select(item => new ReferencePickerItem(
                item.Id,
                item.FullName,
                BuildDetails(item.Position, item.Code),
                BuildSearchText(item.FullName, item.ShortName, item.Position, item.Code)))
            .ToArray();

        var picker = new ReferencePickerPage(
            "Выбор водителя",
            "Введите ФИО, должность или код водителя.",
            "Поиск водителя...",
            options,
            _viewModel.SelectedDriver?.Id);

        await Navigation.PushModalAsync(picker);
        var selectedItem = await picker.SelectionTask;

        if (selectedItem is not null)
        {
            _viewModel.SelectedDriver =
                _viewModel.DriverOptions.FirstOrDefault(item => item.Id == selectedItem.Id);
        }
    }

    private static string BuildDetails(params string?[] values)
    {
        var details = values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .ToArray();

        return details.Length == 0 ? "Дополнительные данные не указаны" : string.Join(" · ", details);
    }

    private static string BuildSearchText(params string?[] values) =>
        string.Join(" ", values.Where(value => !string.IsNullOrWhiteSpace(value)));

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
