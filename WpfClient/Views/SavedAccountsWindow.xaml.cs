using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RequestManagement.WpfClient.Services;

namespace RequestManagement.WpfClient.Views;

public partial class SavedAccountsWindow : Window
{
    private readonly SavedCredentialsStore _savedCredentialsStore;

    public SavedAccountsWindow(SavedCredentialsStore savedCredentialsStore)
    {
        InitializeComponent();
        _savedCredentialsStore = savedCredentialsStore;

        RefreshAccounts();
    }

    public SavedCredentials? SelectedCredentials { get; private set; }

    private SavedAccountInfo? SelectedAccount => AccountList.SelectedItem as SavedAccountInfo;

    private void RefreshAccounts()
    {
        try
        {
            var accounts = _savedCredentialsStore.GetAccounts();
            AccountList.ItemsSource = accounts;
            EmptyText.Visibility = accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (accounts.Count > 0)
            {
                AccountList.SelectedIndex = 0;
            }

            UpdateButtons();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось прочитать список сохранённых учётных записей.\n{exception.Message}",
                "Ошибка сохранённых данных",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            AccountList.ItemsSource = Array.Empty<SavedAccountInfo>();
            EmptyText.Visibility = Visibility.Visible;
            UpdateButtons();
        }
    }

    private void AccountList_OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateButtons();

    private void AccountList_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left ||
            e.ClickCount != 2 ||
            SelectedAccount is null ||
            ItemsControl.ContainerFromElement(AccountList, e.OriginalSource as DependencyObject)
                is not ListBoxItem)
        {
            return;
        }

        // Повторно используем тот же сценарий, что и кнопка «Использовать»:
        // подтверждение PIN и расшифровка выбранного профиля.
        UseButton_OnClick(sender, e);
    }

    private void UpdateButtons()
    {
        var hasSelection = SelectedAccount is not null;
        UseButton.IsEnabled = hasSelection;
        DeleteButton.IsEnabled = hasSelection;
    }

    private void UseButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (!TryUnlockSelectedAccount(out var credentials))
        {
            return;
        }

        SelectedCredentials = credentials;
        DialogResult = true;
    }

    private void DeleteButton_OnClick(object sender, RoutedEventArgs e)
    {
        var account = SelectedAccount;
        if (account is null)
        {
            return;
        }

        var answer = MessageBox.Show(
            $"Удалить сохранённую учётную запись «{account.Name}»?",
            "Удаление учётной записи",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes || !TryUnlockSelectedAccount(out _))
        {
            return;
        }

        try
        {
            _savedCredentialsStore.Delete(account.Id);
            RefreshAccounts();

            MessageBox.Show(
                "Учётная запись удалена.",
                "Готово",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось удалить учётную запись.\n{exception.Message}",
                "Ошибка удаления",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private bool TryUnlockSelectedAccount(out SavedCredentials? credentials)
    {
        credentials = null;
        var account = SelectedAccount;
        if (account is null)
        {
            return false;
        }

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var pinWindow = new PinCodeWindow(PinCodeMode.Enter) { Owner = this };
            if (pinWindow.ShowDialog() != true)
            {
                return false;
            }

            try
            {
                credentials = _savedCredentialsStore.Load(account.Id, pinWindow.Pin);
                return true;
            }
            catch (CryptographicException)
            {
                MessageBox.Show(
                    attempt < 3
                        ? $"Неверный PIN-код. Осталось попыток: {3 - attempt}."
                        : "PIN-код введён неверно. Повторите операцию, выбрав учётную запись снова.",
                    "Проверка PIN-кода",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    $"Не удалось получить сохранённые данные входа.\n{exception.Message}",
                    "Ошибка быстрого ввода",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return false;
            }
        }

        return false;
    }
}
