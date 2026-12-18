using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel _viewModel;
    private readonly SavedCredentialsStore _savedCredentialsStore;

    public LoginWindow(LoginViewModel viewModel, SavedCredentialsStore savedCredentialsStore)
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
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var pinWindow = new PinCodeWindow(PinCodeMode.Enter) { Owner = this };
            if (pinWindow.ShowDialog() != true)
            {
                return;
            }

            try
            {
                var credentials = _savedCredentialsStore.Load(pinWindow.Pin);
                _viewModel.Login = credentials.Login;
                PasswordInput.Password = credentials.Password;
                LoginInput.Focus();
                LoginInput.SelectAll();
                return;
            }
            catch (CryptographicException)
            {
                MessageBox.Show(
                    attempt < 3
                        ? $"Неверный PIN-код. Осталось попыток: {3 - attempt}."
                        : "PIN-код введён неверно. Повторите быстрый ввод.",
                    "Быстрый ввод",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch (InvalidDataException exception)
            {
                MessageBox.Show(
                    $"Не удалось прочитать сохранённые данные входа. Удалите их и сохраните заново.\n\n{exception.Message}",
                    "Ошибка сохранённых данных",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    $"Не удалось получить сохранённые данные входа.\n{exception.Message}",
                    "Ошибка быстрого ввода",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }
        }
    }

    private void DeleteSavedCredentialsButton_OnClick(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "Удалить сохранённые логин и пароль с этого компьютера?",
            "Удаление сохранённых данных",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _savedCredentialsStore.Delete();
            RememberCredentialsCheckBox.IsChecked = false;
            RefreshSavedCredentialsControls();

            MessageBox.Show(
                "Сохранённые данные входа удалены.",
                "Готово",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось удалить сохранённые данные.\n{exception.Message}",
                "Ошибка удаления",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OpenSettingsWindow_Click(object sender, RoutedEventArgs e)
    {
        var settingsWindow = ((App)Application.Current).Services
            .GetRequiredService<SettingsWindow>();
        settingsWindow.Owner = this;

        if (settingsWindow.ShowDialog() != true)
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
            .Services.GetRequiredService<MainWindow>();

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

        if (_savedCredentialsStore.HasSavedCredentials)
        {
            var replace = MessageBox.Show(
                "На этом компьютере уже сохранены данные входа. Заменить их текущей парой логина и пароля?",
                "Обновление сохранённых данных",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (replace != MessageBoxResult.Yes)
            {
                return;
            }
        }

        var pinWindow = new PinCodeWindow(PinCodeMode.Create) { Owner = this };
        if (pinWindow.ShowDialog() != true)
        {
            return;
        }

        try
        {
            _savedCredentialsStore.Save(credentials.Login, credentials.Password, pinWindow.Pin);
            RefreshSavedCredentialsControls();

            MessageBox.Show(
                "Данные входа сохранены. Для быстрого заполнения логина и пароля на следующем запуске используйте кнопку «Быстрый ввод» и введите PIN-код.",
                "Данные сохранены",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось сохранить данные входа. Авторизация выполнена, но быстрый ввод недоступен.\n{exception.Message}",
                "Ошибка сохранения",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void RefreshSavedCredentialsControls()
    {
        var hasSavedCredentials = _savedCredentialsStore.HasSavedCredentials;
        QuickLoginButton.Visibility = hasSavedCredentials ? Visibility.Visible : Visibility.Collapsed;
        DeleteSavedCredentialsButton.Visibility = hasSavedCredentials ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.LoginSucceeded -= OnLoginSucceeded;
        base.OnClosed(e);
    }
}
