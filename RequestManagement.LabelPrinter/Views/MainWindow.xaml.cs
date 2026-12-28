using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private IncomingImportWindow? _importWindow;
    private InitialStockImportWindow? _initialStockImportWindow;
    private LabelPrintWindow? _printWindow;
    private ExpenseListWindow? _expenseWindow;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.LogoutRequested += OnLogoutRequested;
    }


    private void OpenInitialStockImportWindow_Click(object sender, RoutedEventArgs e)
    {
        if (_initialStockImportWindow is { IsVisible: true })
        {
            _initialStockImportWindow.Activate();
            return;
        }

        _initialStockImportWindow = ((App)Application.Current).Services
            .GetRequiredService<InitialStockImportWindow>();
        _initialStockImportWindow.Owner = this;
        _initialStockImportWindow.Closed += (_, _) => _initialStockImportWindow = null;
        _initialStockImportWindow.Show();
    }

    private void OpenImportWindow_Click(object sender, RoutedEventArgs e)
    {
        if (_importWindow is { IsVisible: true })
        {
            _importWindow.Activate();
            return;
        }

        _importWindow = ((App)Application.Current).Services
            .GetRequiredService<IncomingImportWindow>();
        _importWindow.Owner = this;
        _importWindow.Closed += (_, _) => _importWindow = null;
        _importWindow.Show();
    }

    private void OpenPrintWindow_Click(object sender, RoutedEventArgs e)
    {
        if (_printWindow is { IsVisible: true })
        {
            _printWindow.Activate();
            return;
        }

        _printWindow = ((App)Application.Current).Services
            .GetRequiredService<LabelPrintWindow>();
        _printWindow.Owner = this;
        _printWindow.Closed += (_, _) => _printWindow = null;
        _printWindow.Show();
    }

    private void OpenExpensesWindow_Click(object sender, RoutedEventArgs e)
    {
        if (_expenseWindow is { IsVisible: true })
        {
            _expenseWindow.Activate();
            return;
        }

        _expenseWindow = ((App)Application.Current).Services
            .GetRequiredService<ExpenseListWindow>();
        _expenseWindow.Owner = this;
        _expenseWindow.Closed += (_, _) => _expenseWindow = null;
        _expenseWindow.Show();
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

    private void OnLogoutRequested(object? sender, EventArgs e)
    {
        _importWindow?.Close();
        _initialStockImportWindow?.Close();
        _printWindow?.Close();
        _expenseWindow?.Close();

        var loginWindow = ((App)Application.Current)
            .Services.GetRequiredService<LoginWindow>();

        Application.Current.MainWindow = loginWindow;
        loginWindow.Show();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.LogoutRequested -= OnLogoutRequested;
        base.OnClosed(e);
    }
}
