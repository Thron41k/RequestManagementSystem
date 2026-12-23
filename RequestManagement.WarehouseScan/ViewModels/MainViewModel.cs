using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using Microsoft.Maui.Storage;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.Services;

namespace RequestManagement.WarehouseScan.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private const string SelectedWarehousePreferenceKey = "warehouse-scan.selected-warehouse-id";

    private readonly LocalDatabaseService _localDatabase;
    private readonly WarehouseScanSyncClient _syncClient;
    private readonly AuthTokenStore _tokenStore;

    private bool _initialized;
    private int? _lastScannedIncomingId;

    public ObservableCollection<LocalWarehouse> Warehouses { get; } = [];

    [ObservableProperty]
    private LocalWarehouse? _selectedWarehouse;

    [ObservableProperty]
    private string _selectedWarehouseDisplay = "Выберите склад";

    [ObservableProperty]
    private bool _isDetecting;

    [ObservableProperty]
    private bool _isTorchOn;

    [ObservableProperty]
    private bool _isSyncing;

    [ObservableProperty]
    private string _syncStatus = "Подготовка локальной базы...";

    [ObservableProperty]
    private string _resultName = string.Empty;

    [ObservableProperty]
    private string _resultCode = string.Empty;

    [ObservableProperty]
    private string _resultArticle = string.Empty;

    [ObservableProperty]
    private string _resultUnit = string.Empty;

    [ObservableProperty]
    private string _resultWarehouse = string.Empty;

    [ObservableProperty]
    private string _resultBalance = string.Empty;

    [ObservableProperty]
    private string _resultStatus = "Выберите склад и отсканируйте QR-код.";

    public MainViewModel(
        LocalDatabaseService localDatabase,
        WarehouseScanSyncClient syncClient,
        AuthTokenStore tokenStore)
    {
        _localDatabase = localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));
        _syncClient = syncClient ?? throw new ArgumentNullException(nameof(syncClient));
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
    }

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        await _localDatabase.InitializeAsync();
        await LoadWarehousesAsync();
        _initialized = true;

        if (_tokenStore.HasToken)
        {
            SyncStatus = "Локальная база загружена. Проверка обновлений...";
        }
        else
        {
            await SetOfflineStatusAsync();
        }
    }

    partial void OnSelectedWarehouseChanged(LocalWarehouse? value)
    {
        SelectedWarehouseDisplay = value?.Name ?? "Выберите склад";
        Preferences.Default.Set(SelectedWarehousePreferenceKey, value?.Id ?? 0);

        if (_lastScannedIncomingId is int incomingId)
        {
            IsDetecting = false;
            _ = ResolveScannedCodeAsync(incomingId);
        }
        else
        {
            IsDetecting = value is not null;
            ResultStatus = value is null
                ? "Выберите склад, чтобы начать сканирование."
                : "Наведите камеру на QR-код этикетки.";
        }
    }

    [RelayCommand]
    private async Task SynchronizeAsync()
    {
        if (IsSyncing)
        {
            return;
        }

        if (!_tokenStore.HasToken)
        {
            await SetOfflineStatusAsync();
            return;
        }

        IsSyncing = true;
        SyncStatus = "Проверка данных на сервере...";

        try
        {
            var updated = await _syncClient.SynchronizeAsync();
            await LoadWarehousesAsync();

            var lastSync = await _localDatabase.GetLastSyncAtUtcAsync();
            var timeText = lastSync?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "неизвестно";

            SyncStatus = updated
                ? $"База обновлена. Синхронизация: {timeText}"
                : $"База актуальна. Проверено: {timeText}";
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Unauthenticated)
        {
            SyncStatus = "Сессия истекла. Войдите снова для обновления базы.";
        }
        catch (RpcException exception) when (
            exception.StatusCode is StatusCode.Unavailable or StatusCode.DeadlineExceeded)
        {
            await SetOfflineStatusAsync("Нет связи с сервером.");
        }
        catch (Exception exception)
        {
            await SetOfflineStatusAsync($"Синхронизация не выполнена: {exception.Message}");
        }
        finally
        {
            IsSyncing = false;
        }
    }

    internal async Task DetectionResult(string rawValue)
    {
        IsDetecting = false;

        if (!int.TryParse(rawValue.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var incomingId) ||
            incomingId <= 0)
        {
            _lastScannedIncomingId = null;
            ClearResult();
            ResultStatus = "QR-код не содержит корректный номер этикетки.";
            return;
        }

        _lastScannedIncomingId = incomingId;
        await ResolveScannedCodeAsync(incomingId);
    }

    [RelayCommand]
    private void Rescan()
    {
        _lastScannedIncomingId = null;
        ClearResult();

        if (SelectedWarehouse is null)
        {
            ResultStatus = "Сначала выберите склад.";
            IsDetecting = false;
            return;
        }

        ResultStatus = "Наведите камеру на QR-код этикетки.";
        IsDetecting = true;
    }

    private async Task ResolveScannedCodeAsync(int incomingId)
    {
        ClearResult();

        if (SelectedWarehouse is null)
        {
            ResultStatus = "QR-код считан. Выберите склад, чтобы увидеть остаток.";
            IsDetecting = false;
            return;
        }

        try
        {
            var qrLink = await _localDatabase.FindIncomingQrLinkAsync(incomingId);
            if (qrLink is null)
            {
                ResultStatus = $"Этикетка №{incomingId} отсутствует в локальной базе. Подключитесь к серверу и выполните синхронизацию.";
                return;
            }

            var nomenclature = await _localDatabase.FindNomenclatureAsync(qrLink.NomenclatureId);
            if (nomenclature is null)
            {
                ResultStatus = "Номенклатура для этой этикетки не найдена в локальной базе.";
                return;
            }

            ResultName = nomenclature.Name;
            ResultCode = nomenclature.Code;
            ResultArticle = nomenclature.Article;
            ResultUnit = nomenclature.UnitOfMeasure;
            ResultWarehouse = SelectedWarehouse.Name;

            var stockBalance = await _localDatabase.GetStockBalanceAsync(
                SelectedWarehouse.Id,
                nomenclature.Id);

            if (stockBalance is null)
            {
                ResultBalance = "Нет записи об остатке";
                ResultStatus = "Номенклатура найдена, но на выбранном складе нет записи об остатке.";
                return;
            }

            ResultBalance = stockBalance.Value.ToString("0.###", CultureInfo.CurrentCulture);
            ResultStatus = $"Найдено. QR этикетки: {incomingId}.";
        }
        catch (Exception exception)
        {
            ResultStatus = $"Ошибка чтения локальной базы: {exception.Message}";
        }
    }

    private async Task LoadWarehousesAsync()
    {
        var selectedWarehouseId = Preferences.Default.Get(SelectedWarehousePreferenceKey, 0);
        var warehouses = await _localDatabase.GetWarehousesAsync();

        Warehouses.Clear();
        foreach (var warehouse in warehouses)
        {
            Warehouses.Add(warehouse);
        }

        SelectedWarehouse = Warehouses.FirstOrDefault(item => item.Id == selectedWarehouseId);
        if (Warehouses.Count == 0)
        {
            SyncStatus = "В локальной базе нет складов. Выполните синхронизацию с сервером.";
            IsDetecting = false;
        }
    }

    private async Task SetOfflineStatusAsync(string? message = null)
    {
        var hasSnapshot = await _localDatabase.HasSnapshotAsync();
        var lastSync = await _localDatabase.GetLastSyncAtUtcAsync();
        var timeText = lastSync?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "ещё не выполнялась";

        SyncStatus = hasSnapshot
            ? $"{message ?? "Работа оффлайн."} Локальная база: {timeText}."
            : $"{message ?? "Нет подключения к серверу."} Локальная база ещё не загружена.";
    }

    private void ClearResult()
    {
        ResultName = string.Empty;
        ResultCode = string.Empty;
        ResultArticle = string.Empty;
        ResultUnit = string.Empty;
        ResultWarehouse = string.Empty;
        ResultBalance = string.Empty;
    }
}