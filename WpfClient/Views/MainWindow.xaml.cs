using System.Diagnostics;
using System.Windows;
using RequestManagement.WpfClient.Services;
using RequestManagement.WpfClient.ViewModels;

namespace RequestManagement.WpfClient.Views;

public partial class MainWindow : Window
{
    private readonly LoginViewModel _viewModel;
    private readonly SavedCredentialsStore _savedCredentialsStore;
    private readonly ServerSettingsStore _serverSettingsStore;

    public MainWindow(
        LoginViewModel viewModel,
        SavedCredentialsStore savedCredentialsStore,
        ServerSettingsStore serverSettingsStore)
    {
        InitializeComponent();

        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _savedCredentialsStore = savedCredentialsStore ?? throw new ArgumentNullException(nameof(savedCredentialsStore));
        _serverSettingsStore = serverSettingsStore ?? throw new ArgumentNullException(nameof(serverSettingsStore));

        DataContext = _viewModel;
        _viewModel.LoginSucceeded += OnLoginSucceeded;

        PasswordInput.PasswordChanged += PasswordInput_OnPasswordChanged;
        RefreshSavedCredentialsControls();

        Loaded += (_, _) => LoginInput.Focus();
    }

    private void PasswordInput_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        _viewModel.Password = PasswordInput.Password;
    }

    private void OpenSettingsWindow_OnClick(object sender, RoutedEventArgs e)
    {
        var settingsViewModel = new ServerSettingsViewModel(_serverSettingsStore);
        var settingsWindow = new SettingsWindow(settingsViewModel)
        {
            Owner = this
        };

        if (settingsWindow.ShowDialog() != true)
        {
            return;
        }

        var restart = MessageBox.Show(
            "Адрес сервера сохранён. Чтобы подключиться к новому серверу, необходимо перезапустить приложение.\\n\\nПерезапустить сейчас?",
            "Настройки сохранены",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);

        if (restart != MessageBoxResult.Yes)
        {
            MessageBox.Show(
                "Новый адрес будет применён после перезапуска. До этого приложение продолжит использовать прежний адрес сервера.",
                "Требуется перезапуск",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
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
                $"Настройки сохранены, но не удалось перезапустить приложение.\\n{exception.Message}\\n\\nЗакройте и запустите программу вручную, чтобы применить новый адрес сервера.",
                "Ошибка перезапуска",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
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

    private void OnLoginSucceeded(object? sender, LoginSucceededEventArgs e)
    {
        try
        {
            SaveCredentialsIfRequested(e);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось сохранить данные быстрого входа. Авторизация продолжится без сохранения профиля.\\n{exception.Message}",
                "Ошибка сохранения",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            PasswordInput.Clear();
        }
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
                "Учётная запись сохранена. Для быстрого входа выберите её в списке и введите назначенный ей PIN-код.",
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
        PasswordInput.PasswordChanged -= PasswordInput_OnPasswordChanged;
        base.OnClosed(e);
    }
}
