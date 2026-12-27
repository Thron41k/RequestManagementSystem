using Microsoft.Extensions.DependencyInjection;
using System.Windows;
using OneCOverlayClient.Views;

namespace OneCOverlayClient;

public partial class App : Application
{
    public IServiceProvider ServiceProvider { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnLastWindowClose;

        ServiceProvider = ServiceConfigurator.ConfigureServices();
        ServiceProvider.ConfigureMessageHandlers();

        var loginWindow = ServiceProvider.GetRequiredService<LoginView>();
        MainWindow = loginWindow;
        loginWindow.Show();
    }
}