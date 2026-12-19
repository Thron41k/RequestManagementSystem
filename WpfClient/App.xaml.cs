// App.xaml.cs

using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using RequestManagement.WpfClient.Services;
using RequestManagement.WpfClient.ViewModels;
using RequestManagement.WpfClient.Views;

namespace RequestManagement.WpfClient;

public partial class App : Application
{
    public IServiceProvider ServiceProvider { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        var serverSettingsStore = new ServerSettingsStore();
        ServiceProvider = ServiceConfigurator.ConfigureServices(serverSettingsStore);
        ServiceProvider.ConfigureMessageHandlers();
        var viewModel = ServiceProvider.GetRequiredService<LoginViewModel>();
        var savedCredentialsStore = ServiceProvider.GetRequiredService<SavedCredentialsStore>();
        var mainWindow = new MainWindow(viewModel, savedCredentialsStore, serverSettingsStore);
        mainWindow.Show();
    }
}