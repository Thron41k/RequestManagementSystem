using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using OneCOverlayClient.Services;
using OneCOverlayClient.ViewModels;

namespace OneCOverlayClient.Views;

public partial class LoginView : Window
{
    private readonly LoginViewModel _viewModel;
    private readonly SavedCredentialsStore _savedCredentialsStore;

    public LoginView(LoginViewModel viewModel, SavedCredentialsStore savedCredentialsStore)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _savedCredentialsStore = savedCredentialsStore;

        DataContext = viewModel;
        _viewModel.LoginSucceeded += OnLoginSucceeded;

        RefreshSavedCredentialsControls();
    }

    private void PasswordInput_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        _viewModel.Password = PasswordInput.Password;
    }

    private void QuickLoginButton_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var accountsWindow = new SavedAccountsWindow(_savedCredentialsStore)
            {
                Owner = this
            };

            if (accountsWindow.ShowDialog() != true ||
                accountsWindow.SelectedCredentials is not { } credentials)
            {
                return;
            }

            _viewModel.Login = credentials.Login;
            PasswordInput.Password = credentials.Password;
            LoginInput.Focus();
            LoginInput.SelectAll();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось открыть список сохранённых учётных записей.\n{exception.Message}",
                "Ошибка быстрого ввода",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OpenSettingsWindow_Click(object sender, RoutedEventArgs e)
    {
        var settingsWindow = ((App)Application.Current).ServiceProvider
            .GetRequiredService<SettingsWindow>();
        settingsWindow.Owner = this;

        if (settingsWindow.ShowDialog() != true || !settingsWindow.ServerAddressChanged)
        {
            return;
        }

        var restart = MessageBox.Show(
            "Адрес сервера сохранён. Для подключения к новому серверу необходимо перезапустить приложение.\n\nПерезапустить сейчас?",
            "Настройки сохранены",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);

        if (restart != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            var executablePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("Не удалось определить путь к приложению.");

            _ = Process.Start(new ProcessStartInfo
            {
                FileName = executablePath,
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true
            }) ?? throw new InvalidOperationException("Не удалось запустить приложение повторно.");

            Application.Current.Shutdown();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Настройки сохранены, но не удалось перезапустить приложение.\n{exception.Message}\n\nЗакройте и запустите программу вручную, чтобы применить новый адрес сервера.",
                "Ошибка перезапуска",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnLoginSucceeded(object? sender, LoginSucceededEventArgs e)
    {
        SaveCredentialsIfRequested(e);

        var mainWindow = ((App)Application.Current)
            .ServiceProvider.GetRequiredService<MainWindowView>();

        Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }

    private void SaveCredentialsIfRequested(LoginSucceededEventArgs credentials)
    {
        if (RememberCredentialsCheckBox.IsChecked != true)
        {
            return;
        }

        var pinWindow = new PinCodeWindow(PinCodeMode.Create) { Owner = this };
        if (pinWindow.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var existingAccount = _savedCredentialsStore.FindByName(pinWindow.AccountName);
            if (existingAccount is not null)
            {
                var replace = MessageBox.Show(
                    $"Профиль «{existingAccount.Name}» уже существует. Заменить сохранённые для него логин, пароль и PIN-код?",
                    "Обновление учётной записи",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (replace != MessageBoxResult.Yes)
                {
                    return;
                }
            }

            _savedCredentialsStore.Save(
                pinWindow.AccountName,
                credentials.Login,
                credentials.Password,
                pinWindow.Pin,
                existingAccount?.Id);

            RefreshSavedCredentialsControls();

            MessageBox.Show(
                "Учётная запись сохранена. Для быстрого заполнения логина и пароля выберите её в списке и введите назначенный ей PIN-код.",
                "Данные сохранены",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось сохранить данные входа. Авторизация выполнена, но быстрый ввод для этой учётной записи недоступен.\n{exception.Message}",
                "Ошибка сохранения",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void RefreshSavedCredentialsControls()
    {
        QuickLoginButton.Visibility = _savedCredentialsStore.HasSavedCredentials
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.LoginSucceeded -= OnLoginSucceeded;
        base.OnClosed(e);
    }
}