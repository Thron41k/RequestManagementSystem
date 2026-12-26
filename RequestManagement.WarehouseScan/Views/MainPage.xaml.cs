using Microsoft.Maui.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.Services;
using RequestManagement.WarehouseScan.ViewModels;
using ZXing.Net.Maui;

namespace RequestManagement.WarehouseScan.Views;

public partial class MainPage : ContentPage
{
    private readonly MainViewModel _viewModel;
    private readonly AuthTokenStore _tokenStore;
    private readonly IServiceProvider _serviceProvider;
    private int _isHandlingBarcode;
    private bool _isPreparingPage;
    private bool _hasInitialized;
    private bool _refreshOnNextAppearing;

    public MainPage(
        MainViewModel viewModel,
        AuthTokenStore tokenStore,
        IServiceProvider serviceProvider)
    {
        InitializeComponent();

        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

        BindingContext = _viewModel;

        barcodeView.Options = new BarcodeReaderOptions
        {
            Formats = BarcodeFormat.QrCode,
            AutoRotate = true,
            Multiple = false
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // Returning from a modal page must preserve the current scan result.
        if (_isPreparingPage || (_hasInitialized && !_refreshOnNextAppearing))
        {
            return;
        }

        _hasInitialized = true;
        _refreshOnNextAppearing = false;
        _isPreparingPage = true;
        try
        {
            var cameraPermission = await Permissions.CheckStatusAsync<Permissions.Camera>();
            if (cameraPermission != PermissionStatus.Granted)
            {
                cameraPermission = await Permissions.RequestAsync<Permissions.Camera>();
            }

            if (cameraPermission != PermissionStatus.Granted)
            {
                await DisplayAlertAsync(
                    "Требуется доступ к камере",
                    "Разрешите доступ к камере, чтобы сканировать QR-коды этикеток.",
                    "Понятно");
            }

            // Load local data before allowing offline scanning.
            await _viewModel.InitializeAsync();
            await _viewModel.RefreshPendingIssueCountAsync();

            if (cameraPermission == PermissionStatus.Granted)
            {
                _viewModel.RescanCommand.Execute(null);
            }
            else
            {
                _viewModel.IsDetecting = false;
            }

            // Online sessions refresh the catalog in the background.
            // Offline sessions never start a synchronization request.
            if (_viewModel.CanSynchronize)
            {
                _viewModel.SynchronizeCommand.Execute(null);
            }
        }
        finally
        {
            _isPreparingPage = false;
        }
    }

    public void RefreshForSession(bool offlineMode)
    {
        _viewModel.StartSession(offlineMode);
        _refreshOnNextAppearing = true;
    }

    private async void OnSelectWarehouseClicked(object? sender, EventArgs e)
    {
        if (_viewModel.Warehouses.Count == 0)
        {
            var message = _viewModel.IsOfflineMode
                ? "В локальной базе нет складов. Для загрузки данных войдите в систему и выполните синхронизацию."
                : "Локальный список складов пуст. Откройте настройки и выполните синхронизацию.";

            await DisplayAlertAsync(
                "Нет доступных складов",
                message,
                "Понятно");
            return;
        }

        var wasDetecting = PauseScannerForNavigation();

        var picker = new WarehousePickerPage(
            _viewModel.Warehouses,
            _viewModel.SelectedWarehouse);

        LocalWarehouse? selectedWarehouse;
        try
        {
            await Navigation.PushModalAsync(picker);
            selectedWarehouse = await picker.SelectionTask;
        }
        catch
        {
            _viewModel.IsDetecting = wasDetecting;
            throw;
        }

        if (selectedWarehouse is not null &&
            selectedWarehouse.Id != _viewModel.SelectedWarehouse?.Id)
        {
            _viewModel.SelectedWarehouse = selectedWarehouse;
        }
        else
        {
            _viewModel.IsDetecting = wasDetecting;
        }
    }

    private async void OnSettingsClicked(object? sender, EventArgs e)
    {
        var wasDetecting = PauseScannerForNavigation();

        var settingsPage = new SettingsPage(_viewModel);
        try
        {
            await Navigation.PushModalAsync(settingsPage);
            await settingsPage.ClosedTask;
        }
        finally
        {
            _viewModel.IsDetecting = wasDetecting && _viewModel.SelectedWarehouse is not null;
        }
    }

    private bool _wasDetectingBeforeActionsMenu;

    private void OnRescanButtonClicked(object? sender, EventArgs e)
    {
        CloseActionsMenu(restoreScanner: false);
        _viewModel.RescanCommand.Execute(null);
    }

    private bool PauseScannerForNavigation()
    {
        var wasDetecting = ActionsMenu.IsVisible
            ? _wasDetectingBeforeActionsMenu
            : _viewModel.IsDetecting;

        CloseActionsMenu(restoreScanner: false);
        _viewModel.IsDetecting = false;

        return wasDetecting;
    }

    private void OnActionsDropdownClicked(object? sender, EventArgs e)
    {
        if (ActionsMenu.IsVisible)
        {
            CloseActionsMenu(restoreScanner: true);
            return;
        }

        _wasDetectingBeforeActionsMenu = _viewModel.IsDetecting;
        _viewModel.IsDetecting = false;
        ActionsMenu.IsVisible = true;
        ActionsDropdownButton.Rotation = 180;
        SemanticProperties.SetHint(
            ActionsDropdownButton,
            "Закрывает меню дополнительных действий");
    }

    private async void OnSearchActionClicked(object? sender, EventArgs e)
    {
        var wasDetecting = _wasDetectingBeforeActionsMenu;
        CloseActionsMenu(restoreScanner: false);

        try
        {
            await OpenNomenclatureSearchAsync(wasDetecting);
        }
        catch
        {
            _viewModel.IsDetecting = wasDetecting;
            throw;
        }
    }

    private async void OnIssueActionClicked(object? sender, EventArgs e)
    {
        var nomenclatureId = _viewModel.CurrentNomenclatureId;
        var sourceWarehouse = _viewModel.SelectedWarehouse;
        var wasDetecting = _wasDetectingBeforeActionsMenu;

        CloseActionsMenu(restoreScanner: false);

        if (nomenclatureId is null || sourceWarehouse is null)
        {
            await DisplayAlertAsync(
                "Нельзя оформить выдачу",
                "Сначала отсканируйте номенклатуру и выберите склад списания.",
                "Понятно");
            return;
        }

        var page = _serviceProvider.GetRequiredService<IssueEntryPage>();
        await page.InitializeForCreateAsync(nomenclatureId.Value, sourceWarehouse);
        await Navigation.PushModalAsync(page);
        await page.ClosedTask;
        await _viewModel.RefreshPendingIssueCountAsync();

        _viewModel.IsDetecting = wasDetecting && _viewModel.SelectedWarehouse is not null;
    }

    private async void OnPendingIssuesClicked(object? sender, EventArgs e)
    {
        var wasDetecting = _wasDetectingBeforeActionsMenu;
        CloseActionsMenu(restoreScanner: false);

        var page = _serviceProvider.GetRequiredService<PendingIssuesPage>();
        await Navigation.PushModalAsync(page);
        await page.ClosedTask;
        await _viewModel.RefreshPendingIssueCountAsync();

        _viewModel.IsDetecting = wasDetecting && _viewModel.SelectedWarehouse is not null;
    }

    private void CloseActionsMenu(bool restoreScanner)
    {
        ActionsMenu.IsVisible = false;
        ActionsDropdownButton.Rotation = 0;
        SemanticProperties.SetHint(
            ActionsDropdownButton,
            "Открывает меню дополнительных действий");

        if (restoreScanner)
        {
            _viewModel.IsDetecting = _wasDetectingBeforeActionsMenu;
        }
    }

    private async Task OpenNomenclatureSearchAsync(bool wasDetecting)
    {
        var searchPage = _serviceProvider.GetRequiredService<NomenclatureSearchPage>();
        await Navigation.PushModalAsync(searchPage);

        var selected = await searchPage.SelectionTask;
        if (selected is null)
        {
            _viewModel.IsDetecting = wasDetecting;
            return;
        }

        await _viewModel.SelectNomenclatureFromSearchAsync(selected);
    }

    private async void OnDetected(object? sender, BarcodeDetectionEventArgs e)
    {
        var barcode = e.Results?.FirstOrDefault();
        if (barcode is null || Interlocked.Exchange(ref _isHandlingBarcode, 1) != 0)
        {
            return;
        }

        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                var requiresLegacySelection = await _viewModel.DetectionResult(barcode.Value);
                if (!requiresLegacySelection)
                {
                    return;
                }

                var candidates = _viewModel.LegacyQrCandidates.ToList();
                var choices = candidates
                    .Select(item => $"{item.Name} | Артикул: {item.Article} | Код: {item.Code} | ID: {item.Id}")
                    .ToArray();

                var selected = await DisplayActionSheetAsync(
                    "Старая этикетка неоднозначна. Выберите номенклатуру:",
                    "Отмена",
                    null,
                    choices);

                var selectedIndex = Array.IndexOf(choices, selected);
                if (selectedIndex < 0)
                {
                    _viewModel.CancelLegacyCandidateSelection();
                    return;
                }

                await _viewModel.SelectLegacyCandidateAsync(candidates[selectedIndex].Id);
            });
        }
        finally
        {
            Interlocked.Exchange(ref _isHandlingBarcode, 0);
        }
    }

    private void OnToggleTorchClicked(object? sender, EventArgs e)
    {
        if (ActionsMenu.IsVisible)
        {
            CloseActionsMenu(restoreScanner: true);
        }

        _viewModel.IsTorchOn = !_viewModel.IsTorchOn;
    }

    private async void OnSwitchAccountClicked(object? sender, EventArgs e)
    {
        CloseActionsMenu(restoreScanner: false);
        _viewModel.IsDetecting = false;
        _viewModel.IsTorchOn = false;

        await _viewModel.EndSessionAsync();
        await _tokenStore.ClearTokenAsync();

        var window = Application.Current?.Windows.FirstOrDefault();
        if (window is not null)
        {
            window.Page = _serviceProvider.GetRequiredService<LoginPage>();
        }
    }
}
