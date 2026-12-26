using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Controls.Shapes;
using RequestManagement.Common.Models.Enums;
using RequestManagement.WarehouseScan.Services;
using RequestManagement.WarehouseScan.Services.Interfaces;

namespace RequestManagement.WarehouseScan.Views;

public partial class LoginPage : ContentPage
{
    private readonly GrpcAuthService _authService;
    private readonly AuthTokenStore _tokenStore;
    private readonly LocalDatabaseService _localDatabase;
    private readonly IBiometricLoginService _biometricLoginService;
    private readonly MainPage _mainPage;
    private readonly List<Button> _biometricLoginButtons = [];

    private bool _isBusy;
    private bool _hasLocalSnapshot;

    public LoginPage(
        GrpcAuthService authService,
        AuthTokenStore tokenStore,
        LocalDatabaseService localDatabase,
        IBiometricLoginService biometricLoginService,
        MainPage mainPage)
    {
        InitializeComponent();

        _authService = authService ?? throw new ArgumentNullException(nameof(authService));
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
        _localDatabase = localDatabase ?? throw new ArgumentNullException(nameof(localDatabase));
        _biometricLoginService = biometricLoginService
            ?? throw new ArgumentNullException(nameof(biometricLoginService));
        _mainPage = mainPage ?? throw new ArgumentNullException(nameof(mainPage));
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        await _localDatabase.InitializeAsync();
        await _tokenStore.RestoreAsync();

        // A stored token never bypasses this screen. The user explicitly chooses
        // biometric sign-in, password sign-in, or offline mode on every launch.
        ErrorLabel.IsVisible = false;
        PasswordEntry.Text = string.Empty;

        _hasLocalSnapshot = await _localDatabase.HasSnapshotAsync();
        OfflineButton.IsEnabled = _hasLocalSnapshot;
        OfflineHint.Text = _hasLocalSnapshot
            ? "На устройстве есть локальная база. Можно продолжить без подключения."
            : "Оффлайн-режим станет доступен после первой успешной синхронизации.";

        RefreshBiometricAccounts();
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
            ShowError("Введите логин и пароль.");
            return;
        }

        SetBusy(true, "Проверка учётной записи...");

        try
        {
            var response = await _authService.AuthenticateAsync(login, password);
            if (response is null)
            {
                ShowError("Сервер не подтвердил авторизацию. Проверьте логин и пароль.");
                return;
            }

            _tokenStore.SetRole((UserRole)response.Role);
            await OfferBiometricSignInAsync(login, password);
            PasswordEntry.Text = string.Empty;
            OpenScanner(offlineMode: false);
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task OfferBiometricSignInAsync(string login, string password)
    {
        if (!_biometricLoginService.IsAvailable)
        {
            return;
        }

        try
        {
            var alreadySaved = _biometricLoginService.GetAccounts().Any(account =>
                string.Equals(account.Login, login, StringComparison.OrdinalIgnoreCase));

            var message = alreadySaved
                ? $"Обновить сохранённые данные входа для «{login}»? Для быстрого входа будет использоваться системная биометрия устройства."
                : $"Сохранить логин и пароль для быстрого входа по биометрии? Пароль будет зашифрован ключом Android Keystore и не будет доступен без успешной биометрической проверки.";

            var shouldSave = await DisplayAlertAsync(
                "Быстрый вход",
                message,
                alreadySaved ? "Обновить" : "Включить",
                "Не сейчас");

            if (!shouldSave)
            {
                return;
            }

            await _biometricLoginService.SaveCredentialsAsync(login, password);
            RefreshBiometricAccounts();

            await Toast.Make(
                "Быстрый вход по биометрии включён.",
                ToastDuration.Short).Show();
        }
        catch (OperationCanceledException)
        {
            // Canceling the system biometric prompt does not cancel the successful server login.
        }
        catch (Exception exception)
        {
            await DisplayAlertAsync(
                "Не удалось включить быстрый вход",
                exception.Message,
                "Понятно");
        }
    }

    private async Task OnBiometricLoginClickedAsync(Guid accountId)
    {
        if (_isBusy)
        {
            return;
        }

        ErrorLabel.IsVisible = false;
        SetBusy(true, "Подтвердите биометрию...");

        try
        {
            var credentials = await _biometricLoginService.AuthenticateAsync(accountId);
            LoginEntry.Text = credentials.Login;
            var response = await _authService.AuthenticateAsync(credentials.Login, credentials.Password);

            if (response is null)
            {
                ShowError("Сервер не подтвердил авторизацию. Войдите по логину и паролю.");
                return;
            }

            _tokenStore.SetRole((UserRole)response.Role);
            OpenScanner(offlineMode: false);
        }
        catch (OperationCanceledException)
        {
            // A dismissed biometric prompt leaves the user on the login screen.
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
            RefreshBiometricAccounts();
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RemoveBiometricAccountAsync(Guid accountId, string login)
    {
        if (_isBusy)
        {
            return;
        }

        var confirmed = await DisplayAlertAsync(
            "Удалить быстрый вход",
            $"Удалить сохранённые данные для «{login}»? Обычный вход по паролю останется доступен.",
            "Удалить",
            "Отмена");

        if (!confirmed)
        {
            return;
        }

        try
        {
            _biometricLoginService.RemoveAccount(accountId);
            RefreshBiometricAccounts();
        }
        catch (Exception exception)
        {
            await DisplayAlertAsync("Не удалось удалить учётную запись", exception.Message, "Понятно");
        }
    }

    private void RefreshBiometricAccounts()
    {
        SavedAccountsList.Children.Clear();
        _biometricLoginButtons.Clear();

        try
        {
            var accounts = _biometricLoginService.GetAccounts();
            if (accounts.Count == 0)
            {
                SavedAccountsPanel.IsVisible = false;
                BiometricUnavailableHint.IsVisible = false;
                return;
            }

            var biometricAvailable = _biometricLoginService.IsAvailable;
            BiometricUnavailableHint.IsVisible = !biometricAvailable;

            foreach (var account in accounts)
            {
                var row = new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto),
                        new ColumnDefinition(GridLength.Auto)
                    },
                    ColumnSpacing = 6,
                    VerticalOptions = LayoutOptions.Center
                };

                var loginLabel = new Label
                {
                    Text = account.Login,
                    FontSize = 15,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#0F172A"),
                    VerticalOptions = LayoutOptions.Center,
                    LineBreakMode = LineBreakMode.TailTruncation
                };

                var signInButton = new Button
                {
                    Text = "Войти",
                    FontSize = 13,
                    HeightRequest = 40,
                    Padding = new Thickness(12, 4),
                    CornerRadius = 8,
                    BackgroundColor = Color.FromArgb("#1D4ED8"),
                    TextColor = Colors.White
                };
                signInButton.IsEnabled = biometricAvailable;
                signInButton.Clicked += async (_, _) => await OnBiometricLoginClickedAsync(account.Id);

                var removeButton = new Button
                {
                    Text = "×",
                    FontSize = 18,
                    WidthRequest = 40,
                    HeightRequest = 40,
                    Padding = 0,
                    CornerRadius = 8,
                    BackgroundColor = Color.FromArgb("#F1F5F9"),
                    TextColor = Color.FromArgb("#475569")
                };
                removeButton.Clicked += async (_, _) =>
                    await RemoveBiometricAccountAsync(account.Id, account.Login);

                row.Children.Add(loginLabel);
                Grid.SetColumn(signInButton, 1);
                row.Children.Add(signInButton);
                Grid.SetColumn(removeButton, 2);
                row.Children.Add(removeButton);

                var accountCard = new Border
                {
                    Padding = new Thickness(10, 8),
                    BackgroundColor = Colors.White,
                    Stroke = Color.FromArgb("#E2E8F0"),
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(10) },
                    Content = row
                };

                SavedAccountsList.Children.Add(accountCard);
                _biometricLoginButtons.Add(signInButton);
                _biometricLoginButtons.Add(removeButton);
            }

            SavedAccountsPanel.IsVisible = true;
        }
        catch (Exception exception)
        {
            SavedAccountsPanel.IsVisible = false;
            BiometricUnavailableHint.IsVisible = false;
            ShowError($"Не удалось прочитать сохранённые данные быстрого входа. {exception.Message}");
        }
    }

    private void SetBusy(bool isBusy, string busyText = "Войти и синхронизировать")
    {
        _isBusy = isBusy;
        LoginButton.IsEnabled = !isBusy;
        LoginButton.Text = isBusy ? busyText : "Войти и синхронизировать";
        OfflineButton.IsEnabled = !isBusy && _hasLocalSnapshot;

        foreach (var button in _biometricLoginButtons)
        {
            button.IsEnabled = !isBusy;
        }
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private void OnOfflineClicked(object? sender, EventArgs e)
    {
        if (!_isBusy && OfflineButton.IsEnabled)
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
