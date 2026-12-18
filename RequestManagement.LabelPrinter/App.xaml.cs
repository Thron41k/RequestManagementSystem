using System.Windows;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;
using RequestManagement.LabelPrinter.Views;
using RequestManagement.Server.Controllers;

namespace RequestManagement.LabelPrinter;

public partial class App : Application
{
    public IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnLastWindowClose;

        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
            .Build();

        var endpoint = configuration["Server:Address"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var serverAddress))
        {
            throw new InvalidOperationException(
                "В appsettings.json необходимо указать корректный Server:Address.");
        }

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging(logging => logging.AddDebug());

        services.AddSingleton<AuthTokenStore>();
        services.AddSingleton<AuthTokenInterceptor>();
        services.AddSingleton<QrCodeService>();
        services.AddSingleton<IncomingExcelReader>();
        services.AddSingleton<ILabelPrintService, LabelPrintService>();

        // Auth client deliberately has no interceptor to avoid recursive refresh calls.
        services.AddGrpcClient<AuthService.AuthServiceClient>(options =>
            options.Address = serverAddress);

        services.AddGrpcClient<IncomingService.IncomingServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddGrpcClient<WarehouseService.WarehouseServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddGrpcClient<EquipmentService.EquipmentServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddTransient<GrpcAuthService>();
        services.AddTransient<GrpcIncomingService>();
        services.AddTransient<GrpcWarehouseService>();
        services.AddTransient<GrpcEquipmentService>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<MainViewModel>();
        services.AddTransient<IncomingImportViewModel>();
        services.AddTransient<IncomingPrintViewModel>();
        services.AddTransient<LoginWindow>();
        services.AddTransient<MainWindow>();
        services.AddTransient<IncomingImportWindow>();
        services.AddTransient<LabelPrintWindow>();

        Services = services.BuildServiceProvider();

        var loginWindow = Services.GetRequiredService<LoginWindow>();
        MainWindow = loginWindow;
        loginWindow.Show();
    }
}
