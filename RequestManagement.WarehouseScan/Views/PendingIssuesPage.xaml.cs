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

    private readonly TaskCompletionSource _closed =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task ClosedTask => _closed.Task;

    public ObservableCollection<LocalIssue> Issues { get; } = [];

    public string CountDisplay => $"Неотправленных выдач: {Issues.Count}";

    public bool HasIssues => Issues.Count > 0;

    public PendingIssuesPage(
        LocalDatabaseService localDatabase,
        IServiceProvider serviceProvider)
    {
        InitializeComponent();

        _localDatabase = localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));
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
    }

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.CommandParameter is not LocalIssue issue)
        {
            return;
        }

        var page = _serviceProvider.GetRequiredService<IssueEntryPage>();
        await page.InitializeForEditAsync(issue.Id);
        await Navigation.PushModalAsync(page);
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.CommandParameter is not LocalIssue issue)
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
        await DisplayAlertAsync(
            "Отправка на сервер",
            "Передача выдач на сервер будет реализована следующим этапом. Все записи сохранены на устройстве и не удалены.",
            "Понятно");
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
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
