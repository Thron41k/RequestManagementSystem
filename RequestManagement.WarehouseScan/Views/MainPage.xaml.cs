using Microsoft.Maui.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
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
    private bool _hasInitialized;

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

        // A modal warehouse picker returns to this page. Do not reset the scan result
        // or start another synchronization when that happens.
        if (_hasInitialized)
        {
            return;
        }

        _hasInitialized = true;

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

        // Load the local catalog first so the scanner can be used immediately.
        // Network synchronization runs independently and cannot delay offline scanning.
        await _viewModel.InitializeAsync();

        if (cameraPermission == PermissionStatus.Granted)
        {
            _viewModel.RescanCommand.Execute(null);
        }
        else
        {
            _viewModel.IsDetecting = false;
            _viewModel.ResultStatus = "Для сканирования разрешите приложению доступ к камере в настройках Android.";
        }

        _viewModel.SynchronizeCommand.Execute(null);
    }

    private async void OnSelectWarehouseClicked(object? sender, EventArgs e)
    {
        if (_viewModel.Warehouses.Count == 0)
        {
            await DisplayAlertAsync(
                "Нет доступных складов",
                "Локальный список складов пуст. Подключитесь к серверу и выполните синхронизацию.",
                "Понятно");
            return;
        }

        var wasDetecting = _viewModel.IsDetecting;
        _viewModel.IsDetecting = false;

        var picker = new WarehousePickerPage(
            _viewModel.Warehouses,
            _viewModel.SelectedWarehouse);

        try
        {
            await Navigation.PushModalAsync(picker);
        }
        catch
        {
            _viewModel.IsDetecting = wasDetecting;
            throw;
        }

        var selectedWarehouse = await picker.SelectionTask;
        if (selectedWarehouse is not null &&
            selectedWarehouse.Id != _viewModel.SelectedWarehouse?.Id)
        {
            _viewModel.SelectedWarehouse = selectedWarehouse;
        }
        else
        {
            // Selection was cancelled or the already-selected warehouse was kept.
            _viewModel.IsDetecting = wasDetecting;
        }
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
            await MainThread.InvokeOnMainThreadAsync(
                () => _viewModel.DetectionResult(barcode.Value));
        }
        finally
        {
            Interlocked.Exchange(ref _isHandlingBarcode, 0);
        }
    }

    private void OnToggleTorchClicked(object? sender, EventArgs e)
    {
        _viewModel.IsTorchOn = !_viewModel.IsTorchOn;
    }

    private async void OnSwitchAccountClicked(object? sender, EventArgs e)
    {
        await _tokenStore.ClearTokenAsync();

        var window = Application.Current?.Windows.FirstOrDefault();
        if (window is not null)
        {
            window.Page = _serviceProvider.GetRequiredService<LoginPage>();
        }
    }
}