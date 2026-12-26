using RequestManagement.Common.Models.Enums;
using RequestManagement.WarehouseScan.Services;

namespace RequestManagement.WarehouseScan.Views;

public partial class LoginPage : ContentPage
{
    private readonly GrpcAuthService _authService;
    private readonly AuthTokenStore _tokenStore;
    private readonly LocalDatabaseService _localDatabase;
    private readonly MainPage _mainPage;
    private bool _isBusy;

    public LoginPage(
        GrpcAuthService authService,
        AuthTokenStore tokenStore,
        LocalDatabaseService localDatabase,
        MainPage mainPage)
    {
        InitializeComponent();

        _authService = authService ?? throw new ArgumentNullException(nameof(authService));
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
        _localDatabase = localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));
        _mainPage = mainPage ?? throw new ArgumentNullException(nameof(mainPage));
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        await _localDatabase.InitializeAsync();
        await _tokenStore.RestoreAsync();

        // A previously stored token must not bypass the login screen.
        // The user explicitly chooses to sign in or continue offline on every launch.

        ErrorLabel.IsVisible = false;
        PasswordEntry.Text = string.Empty;

        var hasLocalSnapshot = await _localDatabase.HasSnapshotAsync();
        OfflineButton.IsEnabled = hasLocalSnapshot;
        OfflineHint.Text = hasLocalSnapshot
            ? "На устройстве есть локальная база. Можно продолжить без подключения."
            : "Оффлайн-режим станет доступен после первой успешной синхронизации.";
    }

    private async void OnLoginClicked(object? sender, EventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        ErrorLabel.IsVisible = false;
        var login = LoginEntry.Text?.Trim() ?? string.Empty;
        var password = PasswordEntry.Text ?? string.Empty;

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
        {
            ErrorLabel.Text = "Введите логин и пароль.";
            ErrorLabel.IsVisible = true;
            return;
        }

        _isBusy = true;
        LoginButton.IsEnabled = false;
        LoginButton.Text = "Проверка учётной записи...";

        try
        {
            var response = await _authService.AuthenticateAsync(login, password);
            if (response is null)
            {
                ErrorLabel.Text = "Сервер не подтвердил авторизацию. Проверьте логин и пароль.";
                ErrorLabel.IsVisible = true;
                return;
            }

            _tokenStore.SetRole((UserRole)response.Role);
            OpenScanner(offlineMode: false);
        }
        catch (Exception exception)
        {
            ErrorLabel.Text = exception.Message;
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            _isBusy = false;
            LoginButton.IsEnabled = true;
            LoginButton.Text = "Войти и синхронизировать";
        }
    }

    private void OnOfflineClicked(object? sender, EventArgs e)
    {
        if (OfflineButton.IsEnabled)
        {
            OpenScanner(offlineMode: true);
        }
    }

    private void OpenScanner(bool offlineMode)
    {
        var window = Application.Current?.Windows.FirstOrDefault();
        if (window is not null)
        {
            _mainPage.RefreshForSession(offlineMode);
            window.Page = _mainPage;
        }
    }
}
