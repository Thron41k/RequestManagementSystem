using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class LoginViewModel(GrpcAuthService authService) : ObservableObject
{
    [ObservableProperty] private string _login = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public event EventHandler<LoginSucceededEventArgs>? LoginSucceeded;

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
            var login = Login;
            var password = Password;
            var authenticated = await authService.AuthenticateAsync(login, password);
            if (!authenticated)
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
