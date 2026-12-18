using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models.Enums;
using RequestManagement.WpfClient.Services;
using RequestManagement.WpfClient.Services.Grpc;
using RequestManagement.WpfClient.Views;

namespace RequestManagement.WpfClient.ViewModels;

public class LoginViewModel
{
    private readonly GrpcAuthService _authService;
    private readonly MainMenuViewModel _mainMenuViewModel;
    private readonly AuthTokenStore _authTokenStore;

    public string Login { get; set; } = "admin";
    public string Password { get; set; } = string.Empty;
    public ICommand LoginCommand { get; }

    public LoginViewModel(
        GrpcAuthService authService,
        MainMenuViewModel mainMenuViewModel,
        AuthTokenStore authTokenStore)
    {
        _authService = authService;
        _mainMenuViewModel = mainMenuViewModel;
        _authTokenStore = authTokenStore;
        LoginCommand = new RelayCommand(async () => await LoginAsync());
    }

    private async Task LoginAsync()
    {
        if (string.IsNullOrWhiteSpace(Login) || string.IsNullOrWhiteSpace(Password))
        {
            MessageBox.Show("Введите логин и пароль.");
            return;
        }

        try
        {
            var session = await _authService.AuthenticateAsync(Login.Trim(), Password);
            if (session is null || string.IsNullOrWhiteSpace(session.Token))
            {
                MessageBox.Show("Ошибка входа. Проверьте логин и пароль.");
                return;
            }

            _authTokenStore.SetToken(session.Token);
            _authTokenStore.SetUser(session.UserId, (UserRole)session.Role);

            var mainMenu = new MainMenu(_mainMenuViewModel);
            mainMenu.Show();

            Application.Current.MainWindow = mainMenu;
            (Application.Current.Windows.OfType<MainWindow>().FirstOrDefault())?.Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось выполнить вход.\n{exception.Message}",
                "Ошибка авторизации",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
