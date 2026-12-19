using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models.Enums;
using RequestManagement.WpfClient.Services;
using RequestManagement.WpfClient.Services.Grpc;
using RequestManagement.WpfClient.Views;

namespace RequestManagement.WpfClient.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    private readonly GrpcAuthService _authService;
    private readonly MainMenuViewModel _mainMenuViewModel;
    private readonly AuthTokenStore _authTokenStore;

    [ObservableProperty]
    private string _login = "admin";

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    public event EventHandler<LoginSucceededEventArgs>? LoginSucceeded;

    public LoginViewModel(
        GrpcAuthService authService,
        MainMenuViewModel mainMenuViewModel,
        AuthTokenStore authTokenStore)
    {
        _authService = authService ?? throw new ArgumentNullException(nameof(authService));
        _mainMenuViewModel = mainMenuViewModel ?? throw new ArgumentNullException(nameof(mainMenuViewModel));
        _authTokenStore = authTokenStore ?? throw new ArgumentNullException(nameof(authTokenStore));
    }

    partial void OnLoginChanged(string value)
    {
        ErrorMessage = string.Empty;
    }

    partial void OnPasswordChanged(string value)
    {
        ErrorMessage = string.Empty;
    }

    partial void OnIsBusyChanged(bool value)
    {
        LoginCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Login) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Введите логин и пароль.";
            return;
        }

        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            var login = Login.Trim();
            var password = Password;
            var session = await _authService.AuthenticateAsync(login, password);

            if (session is null || string.IsNullOrWhiteSpace(session.Token))
            {
                ErrorMessage = "Ошибка входа. Проверьте логин и пароль.";
                return;
            }

            _authTokenStore.SetToken(session.Token);
            _authTokenStore.SetUser(session.UserId, (UserRole)session.Role);

            LoginSucceeded?.Invoke(this, new LoginSucceededEventArgs(login, password));
            Password = string.Empty;

            var mainMenu = new MainMenu(_mainMenuViewModel);
            mainMenu.Show();

            Application.Current.MainWindow = mainMenu;
            (Application.Current.Windows.OfType<MainWindow>().FirstOrDefault())?.Close();
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Не удалось выполнить вход. {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanLogin() => !IsBusy;
}
