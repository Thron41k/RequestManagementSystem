using Microsoft.Maui.ApplicationModel;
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

    private readonly TaskCompletionSource _closed =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task ClosedTask => _closed.Task;

    public ObservableCollection<LocalIssue> Issues { get; } = [];

    public string CountDisplay => $"Неотправленных выдач: {Issues.Count}";

    public bool HasIssues => Issues.Count > 0;

    public bool IsSendEnabled => HasIssues && !_isUploading;

    public string SendButtonText => _isUploading ? "Отправка..." : "Отправить на сервер";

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
        await LoadIssuesAsync();
    }

    private async Task LoadIssuesAsync()
    {
        var issues = await _localDatabase.GetPendingIssuesAsync();

        Issues.Clear();
        foreach (var issue in issues)
        {
            Issues.Add(issue);
        }

        OnPropertyChanged(nameof(CountDisplay));
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(IsSendEnabled));
    }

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

    private async void OnSendToServerClicked(object? sender, EventArgs e)
    {
        if (_isUploading || !HasIssues)
        {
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

            await DisplayAlertAsync("Результат отправки", message, "Понятно");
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
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        if (_isUploading)
        {
            return;
        }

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
