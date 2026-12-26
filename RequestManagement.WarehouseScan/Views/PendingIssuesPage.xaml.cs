using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Networking;
using System.Collections.ObjectModel;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.WarehouseScan.Models;
using RequestManagement.WarehouseScan.Services;

namespace RequestManagement.WarehouseScan.Views;

public partial class PendingIssuesPage : ContentPage
{
    private readonly LocalDatabaseService _localDatabase;
    private readonly IServiceProvider _serviceProvider;
    private readonly WarehouseScanSyncClient _syncClient;
    private bool _isUploading;
    private bool _hasInternetAccess = Connectivity.Current.NetworkAccess == NetworkAccess.Internet;

    private readonly TaskCompletionSource _closed =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task ClosedTask => _closed.Task;

    public ObservableCollection<LocalIssue> Issues { get; } = [];

    public string CountDisplay => $"Неотправленных выдач: {Issues.Count}";

    public bool HasIssues => Issues.Count > 0;

    public int SelectedIssueCount => Issues.Count(issue => issue.IsSelected);

    public bool HasSelectedIssues => SelectedIssueCount > 0;

    public bool CanEditSelectedIssues => HasSelectedIssues && !_isUploading;

    public string SelectedCountDisplay => $"Выбрано: {SelectedIssueCount}";

    public string SelectionToggleText =>
        HasIssues && SelectedIssueCount == Issues.Count ? "Снять выбор" : "Выбрать все";

    public bool IsSendEnabled => HasIssues && !_isUploading && _hasInternetAccess;

    public string SendButtonText => _isUploading
        ? "Отправка..."
        : _hasInternetAccess ? "Отправить на сервер" : "Нет подключения";

    public PendingIssuesPage(
        LocalDatabaseService localDatabase,
        WarehouseScanSyncClient syncClient,
        IServiceProvider serviceProvider)
    {
        InitializeComponent();

        _localDatabase = localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));
        _syncClient = syncClient ?? throw new ArgumentNullException(nameof(syncClient));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

        BindingContext = this;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        Connectivity.Current.ConnectivityChanged -= OnConnectivityChanged;
        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
        UpdateConnectivityState();
        await LoadIssuesAsync();
    }

    protected override void OnDisappearing()
    {
        Connectivity.Current.ConnectivityChanged -= OnConnectivityChanged;
        base.OnDisappearing();
    }

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(UpdateConnectivityState);

    private void UpdateConnectivityState()
    {
        _hasInternetAccess = Connectivity.Current.NetworkAccess == NetworkAccess.Internet;
        OnPropertyChanged(nameof(IsSendEnabled));
        OnPropertyChanged(nameof(SendButtonText));
    }

    private async Task LoadIssuesAsync()
    {
        var selectedIds = Issues
            .Where(issue => issue.IsSelected)
            .Select(issue => issue.Id)
            .ToHashSet();

        var issues = await _localDatabase.GetPendingIssuesAsync();

        Issues.Clear();
        foreach (var issue in issues)
        {
            issue.IsSelected = selectedIds.Contains(issue.Id);
            Issues.Add(issue);
        }

        OnPropertyChanged(nameof(CountDisplay));
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(IsSendEnabled));
        UpdateSelectionProperties();
    }

    private void OnIssueSelectionChanged(object? sender, CheckedChangedEventArgs e) =>
        UpdateSelectionProperties();

    private void OnToggleSelectAllClicked(object? sender, EventArgs e)
    {
        var selectAll = SelectedIssueCount != Issues.Count;
        foreach (var issue in Issues)
        {
            issue.IsSelected = selectAll;
        }

        UpdateSelectionProperties();
    }

    private void UpdateSelectionProperties()
    {
        OnPropertyChanged(nameof(SelectedIssueCount));
        OnPropertyChanged(nameof(HasSelectedIssues));
        OnPropertyChanged(nameof(CanEditSelectedIssues));
        OnPropertyChanged(nameof(SelectedCountDisplay));
        OnPropertyChanged(nameof(SelectionToggleText));
    }

    private List<int> GetSelectedIssueIds() =>
        Issues.Where(issue => issue.IsSelected).Select(issue => issue.Id).ToList();

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (_isUploading ||
            (sender as Button)?.CommandParameter is not LocalIssue issue)
        {
            return;
        }

        var page = _serviceProvider.GetRequiredService<IssueEntryPage>();
        await page.InitializeForEditAsync(issue.Id);
        await Navigation.PushModalAsync(page);
        await page.ClosedTask;
        await LoadIssuesAsync();
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (_isUploading ||
            (sender as Button)?.CommandParameter is not LocalIssue issue)
        {
            return;
        }

        var confirmed = await DisplayAlertAsync(
            "Удаление выдачи",
            $"Удалить выдачу «{issue.NomenclatureName}» в количестве {issue.QuantityDisplay}?",
            "Удалить",
            "Отмена");

        if (!confirmed)
        {
            return;
        }

        await _localDatabase.DeletePendingIssueAsync(issue.Id);
        await LoadIssuesAsync();
    }

    private async void OnDeleteSelectedClicked(object? sender, EventArgs e)
    {
        CloseActionsMenu();

        if (!CanEditSelectedIssues)
        {
            return;
        }

        var issueIds = GetSelectedIssueIds();
        if (issueIds.Count == 0)
        {
            return;
        }

        var confirmed = await DisplayAlertAsync(
            "Пакетное удаление",
            $"Удалить выбранные выдачи: {issueIds.Count}?\n" +
            "Они будут удалены из локальной очереди и не отправятся на сервер. " +
            "Зарезервированное количество будет освобождено.",
            "Удалить",
            "Отмена");

        if (!confirmed)
        {
            return;
        }

        try
        {
            await _localDatabase.DeletePendingIssuesAsync(issueIds);
            await LoadIssuesAsync();

            await Toast.Make(
                $"Удалено выдач: {issueIds.Count}.",
                ToastDuration.Short).Show();
        }
        catch (Exception exception)
        {
            await DisplayAlertAsync(
                "Не удалось удалить выдачи",
                $"Удаление не выполнено. Список остался без изменений.\n{exception.Message}",
                "Понятно");

            await LoadIssuesAsync();
        }
    }

    private void OnActionsDropdownClicked(object? sender, EventArgs e)
    {
        ActionsMenu.IsVisible = !ActionsMenu.IsVisible;
        ActionsDropdownButton.Rotation = ActionsMenu.IsVisible ? 180 : 0;
    }

    private void CloseActionsMenu()
    {
        ActionsMenu.IsVisible = false;
        ActionsDropdownButton.Rotation = 0;
    }

    private async void OnChangeDestinationClicked(object? sender, EventArgs e)
    {
        CloseActionsMenu();
        if (!CanEditSelectedIssues)
        {
            return;
        }

        var selectedIssues = Issues.Where(issue => issue.IsSelected).ToList();
        var warehouses = (await _localDatabase.GetWarehousesAsync())
            .Where(warehouse => selectedIssues.All(issue => issue.SourceWarehouseId != warehouse.Id))
            .ToList();

        if (warehouses.Count == 0)
        {
            await DisplayAlertAsync(
                "Нет доступных складов",
                "Нет склада, который можно назначить получателем для всех отмеченных выдач.",
                "Понятно");
            return;
        }

        var picker = new WarehousePickerPage(warehouses, null);
        await Navigation.PushModalAsync(picker);
        var selectedWarehouse = await picker.SelectionTask;
        if (selectedWarehouse is null)
        {
            return;
        }

        var issueIds = selectedIssues.Select(issue => issue.Id).ToArray();
        await ApplyBulkChangeAsync(
            issueIds,
            () => _localDatabase.UpdatePendingIssuesDestinationAsync(issueIds, selectedWarehouse),
            "Склад назначения обновлён.");
    }

    private async void OnChangeEquipmentClicked(object? sender, EventArgs e)
    {
        CloseActionsMenu();
        if (!CanEditSelectedIssues)
        {
            return;
        }

        var selectedIssues = Issues.Where(issue => issue.IsSelected).ToList();
        var equipment = await _localDatabase.GetEquipmentAsync();
        var pickerItems = new List<ReferencePickerItem>
        {
            new(0, "Не выбрана", "Очистить технику у отмеченных выдач", "не выбрана очистить")
        };
        pickerItems.AddRange(equipment.Select(item => new ReferencePickerItem(
            item.Id,
            item.DisplayName,
            BuildDetails(item.ShortName, item.Code),
            BuildSearchText(item.Name, item.LicensePlate, item.ShortName, item.Code))));

        var picker = new ReferencePickerPage(
            "Выбор техники",
            "Выберите технику для всех отмеченных выдач.",
            "Поиск техники...",
            pickerItems);

        await Navigation.PushModalAsync(picker);
        var selected = await picker.SelectionTask;
        if (selected is null)
        {
            return;
        }

        var selectedEquipment = selected.Id == 0
            ? null
            : equipment.FirstOrDefault(item => item.Id == selected.Id);

        var issueIds = selectedIssues.Select(issue => issue.Id).ToArray();
        await ApplyBulkChangeAsync(
            issueIds,
            () => _localDatabase.UpdatePendingIssuesEquipmentAsync(issueIds, selectedEquipment),
            selectedEquipment is null ? "Техника очищена." : "Техника обновлена.");
    }

    private async void OnChangeDriverClicked(object? sender, EventArgs e)
    {
        CloseActionsMenu();
        if (!CanEditSelectedIssues)
        {
            return;
        }

        var selectedIssues = Issues.Where(issue => issue.IsSelected).ToList();
        var drivers = await _localDatabase.GetDriversAsync();
        var pickerItems = new List<ReferencePickerItem>
        {
            new(0, "Не выбран", "Очистить водителя у отмеченных выдач", "не выбран очистить")
        };
        pickerItems.AddRange(drivers.Select(item => new ReferencePickerItem(
            item.Id,
            item.FullName,
            BuildDetails(item.Position, item.Code),
            BuildSearchText(item.FullName, item.ShortName, item.Position, item.Code))));

        var picker = new ReferencePickerPage(
            "Выбор водителя",
            "Выберите водителя для всех отмеченных выдач.",
            "Поиск водителя...",
            pickerItems);

        await Navigation.PushModalAsync(picker);
        var selected = await picker.SelectionTask;
        if (selected is null)
        {
            return;
        }

        var selectedDriver = selected.Id == 0
            ? null
            : drivers.FirstOrDefault(item => item.Id == selected.Id);

        var issueIds = selectedIssues.Select(issue => issue.Id).ToArray();
        await ApplyBulkChangeAsync(
            issueIds,
            () => _localDatabase.UpdatePendingIssuesDriverAsync(issueIds, selectedDriver),
            selectedDriver is null ? "Водитель очищен." : "Водитель обновлён.");
    }

    private async Task ApplyBulkChangeAsync(
        IReadOnlyCollection<int> issueIds,
        Func<Task> change,
        string successMessage)
    {
        try
        {
            await change();
            await LoadIssuesAsync();
            await Toast.Make(
                $"{successMessage} Обработано выдач: {issueIds.Count}.",
                ToastDuration.Short).Show();
        }
        catch (Exception exception)
        {
            await DisplayAlertAsync(
                "Не удалось изменить выдачи",
                $"Изменения не сохранены.\n{exception.Message}",
                "Понятно");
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

    private async void OnSendToServerClicked(object? sender, EventArgs e)
    {
        CloseActionsMenu();

        if (_isUploading || !HasIssues)
        {
            return;
        }

        UpdateConnectivityState();
        if (!_hasInternetAccess)
        {
            await DisplayAlertAsync(
                "Нет подключения",
                "Отправка выдач доступна только при подключении к интернету. Локальные записи сохранены.",
                "Понятно");
            return;
        }

        SetUploading(true);
        try
        {
            var summary = await _syncClient.UploadPendingIssuesAsync();
            string snapshotWarning = string.Empty;

            if (summary.UploadedCount > 0)
            {
                try
                {
                    await _syncClient.SynchronizeAsync();
                }
                catch (Exception exception)
                {
                    snapshotWarning = $"\nНе удалось обновить локальные остатки: {exception.Message}";
                }
            }

            await LoadIssuesAsync();

            var message =
                $"Передано на сервер: {summary.UploadedCount} из {summary.TotalCount}.\n" +
                $"Осталось в очереди: {summary.FailedCount}.";

            if (summary.FailedCount > 0)
            {
                message += "\nОшибки указаны в карточках. Неуспешные записи не удалены.";
            }

            if (!string.IsNullOrWhiteSpace(summary.TransportError))
            {
                message += "\nСвязь с сервером прервалась до получения подтверждения. Повторная отправка не создаст дубликаты.";
            }

            message += snapshotWarning;

            if (summary.FailedCount == 0 &&
                string.IsNullOrWhiteSpace(summary.TransportError) &&
                string.IsNullOrWhiteSpace(snapshotWarning))
            {
                await Toast.Make(
                    $"Передано на сервер: {summary.UploadedCount} из {summary.TotalCount}.",
                    ToastDuration.Short).Show();
            }
            else
            {
                await DisplayAlertAsync("Результат отправки", message, "Понятно");
            }
        }
        catch (Exception exception)
        {
            await DisplayAlertAsync(
                "Ошибка отправки",
                $"Не удалось выполнить отправку. Локальные выдачи сохранены. Повторная отправка безопасна.\n{exception.Message}",
                "Понятно");
            await LoadIssuesAsync();
        }
        finally
        {
            SetUploading(false);
        }
    }

    private void SetUploading(bool value)
    {
        _isUploading = value;
        OnPropertyChanged(nameof(IsSendEnabled));
        OnPropertyChanged(nameof(SendButtonText));
        OnPropertyChanged(nameof(CanEditSelectedIssues));
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        if (_isUploading)
        {
            return;
        }

        CloseActionsMenu();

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
        if (_isUploading)
        {
            return true;
        }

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
