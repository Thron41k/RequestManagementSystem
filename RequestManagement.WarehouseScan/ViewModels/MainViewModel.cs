using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using Microsoft.Maui.Storage;
using RequestManagement.Common.Utilities;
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
    private CancellationTokenSource? _syncCancellation;
    private int? _lastResolvedNomenclatureId;
    private string _lastResolutionSource = "QR-коду";

    public ObservableCollection<LocalWarehouse> Warehouses { get; } = [];

    public ObservableCollection<LocalNomenclature> LegacyQrCandidates { get; } = [];

    public bool CanSynchronize => _tokenStore.HasToken && !IsOfflineMode;

    partial void OnIsOfflineModeChanged(bool value) =>
        OnPropertyChanged(nameof(CanSynchronize));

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
    private bool _isOfflineMode = true;

    [ObservableProperty]
    private int _pendingIssueCount;

    [ObservableProperty]
    private string _syncStatus = "Подготовка локальной базы...";

    public bool HasPendingIssues => PendingIssueCount > 0;

    public string PendingIssueCountDisplay =>
        PendingIssueCount.ToString(CultureInfo.CurrentCulture);

    public double PendingIssueBadgeWidth =>
        Math.Max(28, PendingIssueCountDisplay.Length * 9 + 10);

    partial void OnPendingIssueCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasPendingIssues));
        OnPropertyChanged(nameof(PendingIssueCountDisplay));
        OnPropertyChanged(nameof(PendingIssueBadgeWidth));
    }

    public async Task RefreshPendingIssueCountAsync()
    {
        PendingIssueCount = await _localDatabase.GetPendingIssueCountAsync();
    }

    [ObservableProperty]
    private bool _hasNomenclatureResult;

    public int? CurrentNomenclatureId =>
        HasNomenclatureResult ? _lastResolvedNomenclatureId : null;

    partial void OnHasNomenclatureResultChanged(bool value) =>
        OnPropertyChanged(nameof(CurrentNomenclatureId));

    [ObservableProperty]
    private string _resultName = string.Empty;

    [ObservableProperty]
    private string _resultCode = string.Empty;

    [ObservableProperty]
    private string _resultArticle = string.Empty;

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

    public void StartSession(bool offlineMode)
    {
        _lastResolvedNomenclatureId = null;
        LegacyQrCandidates.Clear();
        ClearResult();

        IsDetecting = false;
        IsTorchOn = false;
        IsOfflineMode = offlineMode || !_tokenStore.HasToken;
        ResultStatus = "Выберите склад и отсканируйте QR-код.";
        SyncStatus = IsOfflineMode
            ? "Оффлайн-режим. Используется локальная база."
            : "Локальная база загружена. Проверка обновлений...";
    }

    public async Task EndSessionAsync()
    {
        _syncCancellation?.Cancel();

        var activeSync = SynchronizeCommand.ExecutionTask;
        if (activeSync is not null)
        {
            await activeSync;
        }

        StartSession(offlineMode: true);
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

        if (_tokenStore.HasToken && !IsOfflineMode)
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

        if (_lastResolvedNomenclatureId is int nomenclatureId)
        {
            IsDetecting = false;
            _ = DisplayNomenclatureAsync(nomenclatureId, _lastResolutionSource);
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

        if (!CanSynchronize)
        {
            await SetOfflineStatusAsync();
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _syncCancellation = cancellation;
        IsSyncing = true;
        SyncStatus = "Проверка данных на сервере...";

        try
        {
            var updated = await _syncClient.SynchronizeAsync(cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();

            await LoadWarehousesAsync();
            cancellation.Token.ThrowIfCancellationRequested();
            IsOfflineMode = false;

            var lastSync = await _localDatabase.GetLastSyncAtUtcAsync();
            var timeText = lastSync?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "неизвестно";

            SyncStatus = updated
                ? $"База обновлена. Синхронизация: {timeText}"
                : $"База актуальна. Проверено: {timeText}";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // The session was closed while the sync request was running.
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Unauthenticated)
        {
            await SetOfflineStatusAsync("Сессия истекла. Выполните выход и войдите снова.");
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
            if (ReferenceEquals(_syncCancellation, cancellation))
            {
                _syncCancellation = null;
            }

            IsSyncing = false;
        }
    }

    /// <summary>
    /// Returns true when a legacy numeric QR can refer to two different nomenclatures.
    /// </summary>
    internal async Task<bool> DetectionResult(string rawValue)
    {
        IsDetecting = false;
        _lastResolvedNomenclatureId = null;
        LegacyQrCandidates.Clear();
        ClearResult();

        var payload = rawValue.Trim();

        try
        {
            if (NomenclatureQrCode.TryParsePayload(payload, out var nomenclatureId))
            {
                _lastResolvedNomenclatureId = nomenclatureId;
                _lastResolutionSource = "новому QR-коду";
                await DisplayNomenclatureAsync(nomenclatureId, _lastResolutionSource);
                return false;
            }

            // Before the versioned N1 format, WPF labels contained Nomenclature.Id
            // while LabelPrinter labels contained Incoming.Id. Numeric payloads are
            // resolved against both sources and never guessed when they conflict.
            if (!int.TryParse(
                    payload,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var legacyId) ||
                legacyId <= 0)
            {
                ResultStatus = "QR-код имеет неизвестный формат. Ожидается N1:<номер номенклатуры>.";
                return false;
            }

            var candidates = await _localDatabase.FindLegacyQrCandidatesAsync(legacyId);
            if (candidates.Count == 0)
            {
                ResultStatus = $"Старая этикетка №{legacyId} не найдена в локальной базе. Выполните синхронизацию.";
                return false;
            }

            if (candidates.Count == 1)
            {
                _lastResolvedNomenclatureId = candidates[0].Id;
                _lastResolutionSource = "старой этикетке";
                await DisplayNomenclatureAsync(candidates[0].Id, _lastResolutionSource);
                return false;
            }

            foreach (var candidate in candidates)
            {
                LegacyQrCandidates.Add(candidate);
            }

            ResultStatus = "Старый QR-код может указывать на разные товары. Выберите номенклатуру.";
            return true;
        }
        catch (Exception exception)
        {
            ResultStatus = $"Ошибка чтения локальной базы: {exception.Message}";
            return false;
        }
    }

    public async Task SelectLegacyCandidateAsync(int nomenclatureId)
    {
        if (!LegacyQrCandidates.Any(item => item.Id == nomenclatureId))
        {
            return;
        }

        LegacyQrCandidates.Clear();
        _lastResolvedNomenclatureId = nomenclatureId;
        _lastResolutionSource = "старой этикетке";
        await DisplayNomenclatureAsync(nomenclatureId, _lastResolutionSource);
    }

    public void CancelLegacyCandidateSelection()
    {
        LegacyQrCandidates.Clear();
        _lastResolvedNomenclatureId = null;
        ClearResult();
        ResultStatus = "Номенклатура не выбрана. Отсканируйте этикетку повторно.";
    }

    public async Task SelectNomenclatureFromSearchAsync(LocalNomenclature nomenclature)
    {
        ArgumentNullException.ThrowIfNull(nomenclature);

        LegacyQrCandidates.Clear();
        _lastResolvedNomenclatureId = nomenclature.Id;
        _lastResolutionSource = "ручному поиску";
        IsDetecting = false;

        await DisplayNomenclatureAsync(nomenclature.Id, _lastResolutionSource);
    }

    [RelayCommand]
    private void Rescan()
    {
        _lastResolvedNomenclatureId = null;
        LegacyQrCandidates.Clear();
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

    private async Task DisplayNomenclatureAsync(int nomenclatureId, string source)
    {
        ClearResult();

        try
        {
            var nomenclature = await _localDatabase.FindNomenclatureAsync(nomenclatureId);
            if (nomenclature is null)
            {
                ResultStatus = "Номенклатура отсутствует в локальной базе. Выполните синхронизацию.";
                return;
            }

            ResultName = nomenclature.Name;
            ResultCode = nomenclature.Code;
            ResultArticle = nomenclature.Article;
            HasNomenclatureResult = true;

            if (SelectedWarehouse is null)
            {
                ResultStatus = $"Номенклатура найдена по {source}. Выберите склад, чтобы увидеть остаток.";
                IsDetecting = false;
                return;
            }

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
            ResultStatus = $"Найдено по {source}. Номенклатура №{nomenclature.Id}.";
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
        IsOfflineMode = true;

        var hasSnapshot = await _localDatabase.HasSnapshotAsync();
        var lastSync = await _localDatabase.GetLastSyncAtUtcAsync();
        var timeText = lastSync?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "ещё не выполнялась";

        SyncStatus = hasSnapshot
            ? $"{message ?? "Работа оффлайн."} Локальная база: {timeText}."
            : $"{message ?? "Нет подключения к серверу."} Локальная база ещё не загружена.";
    }

    private void ClearResult()
    {
        HasNomenclatureResult = false;
        ResultName = string.Empty;
        ResultCode = string.Empty;
        ResultArticle = string.Empty;
        ResultBalance = string.Empty;
    }
}
