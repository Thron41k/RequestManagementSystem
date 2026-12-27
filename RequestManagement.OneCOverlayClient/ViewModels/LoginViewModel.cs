using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OneCOverlayClient.Services;

namespace OneCOverlayClient.ViewModels;

public partial class LoginViewModel(GrpcAuthService authService) : ObservableObject
{
    [ObservableProperty] private string _login = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public bool CanLogin => !IsBusy;

    public event EventHandler<LoginSucceededEventArgs>? LoginSucceeded;

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanLogin));

    partial void OnLoginChanged(string value) => ErrorMessage = string.Empty;

    partial void OnPasswordChanged(string value) => ErrorMessage = string.Empty;

    [RelayCommand]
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
            var authenticated = await authService.AuthenticateAsync(login, password);

            if (authenticated is null)
            {
                ErrorMessage = "Неверный логин или пароль.";
                return;
            }

            var credentials = new LoginSucceededEventArgs(login, password);
            Password = string.Empty;
            LoginSucceeded?.Invoke(this, credentials);
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}