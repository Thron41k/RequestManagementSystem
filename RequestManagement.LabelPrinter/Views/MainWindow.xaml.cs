using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private IncomingImportWindow? _importWindow;
    private LabelPrintWindow? _printWindow;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.LogoutRequested += OnLogoutRequested;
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

    private void OnLogoutRequested(object? sender, EventArgs e)
    {
        _importWindow?.Close();
        _printWindow?.Close();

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
