using System.Windows;
using RequestManagement.WpfClient.Services;
using RequestManagement.WpfClient.ViewModels;

namespace RequestManagement.WpfClient.Views;

public partial class MainWindow : Window
{
    private readonly LoginViewModel _viewModel;
    private readonly SavedCredentialsStore _savedCredentialsStore;

    public MainWindow(LoginViewModel viewModel, SavedCredentialsStore savedCredentialsStore)
    {
        InitializeComponent();

        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _savedCredentialsStore = savedCredentialsStore ?? throw new ArgumentNullException(nameof(savedCredentialsStore));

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
