using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel _viewModel;

    public LoginWindow(LoginViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.LoginSucceeded += OnLoginSucceeded;
    }

    private void PasswordInput_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        _viewModel.Password = PasswordInput.Password;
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

    private void OnLoginSucceeded(object? sender, EventArgs e)
    {
        var mainWindow = ((App)Application.Current)
            .Services.GetRequiredService<MainWindow>();

        Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.LoginSucceeded -= OnLoginSucceeded;
        base.OnClosed(e);
    }
}
