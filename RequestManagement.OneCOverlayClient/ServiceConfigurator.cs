using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using Grpc.Net.Client;
using Grpc.Net.Client.Web;
using Microsoft.Extensions.DependencyInjection;
using OneCOverlayClient.Services;
using OneCOverlayClient.Services.Interfaces;
using OneCOverlayClient.ViewModels;
using OneCOverlayClient.Views;
using RequestManagement.Common.Interfaces;
using RequestManagement.Server.Controllers;

namespace OneCOverlayClient;

public static class ServiceConfigurator
{
    public static IServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();
        services.AddMessageHandlers();

        services.AddSingleton(_ =>
        {
            var httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(10)
            };
            httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
                "RequestManagement.OneCOverlayClient-Updater");
            httpClient.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            return httpClient;
        });
        services.AddSingleton<AppUpdateService>();
        services.AddSingleton<UpdateInstaller>();

        services.AddSingleton<ServerSettingsStore>();
        services.AddSingleton<SavedCredentialsStore>();
        services.AddSingleton<AuthTokenStore>();

        services.AddSingleton(serviceProvider =>
        {
            var endpoint = serviceProvider
                .GetRequiredService<ServerSettingsStore>()
                .LoadAddress();

            var httpClientHandler = new HttpClientHandler();
            var grpcWebHandler = new GrpcWebHandler(GrpcWebMode.GrpcWeb, httpClientHandler);

            return GrpcChannel.ForAddress(endpoint, new GrpcChannelOptions
            {
                HttpHandler = grpcWebHandler,
                HttpVersion = HttpVersion.Version11,
                HttpVersionPolicy = HttpVersionPolicy.RequestVersionOrLower
            });
        });

        services.AddSingleton(serviceProvider =>
            new AuthService.AuthServiceClient(serviceProvider.GetRequiredService<GrpcChannel>()));

        services.AddSingleton(serviceProvider =>
            new MaterialsInUseService.MaterialsInUseServiceClient(
                serviceProvider.GetRequiredService<GrpcChannel>()));

        services.AddSingleton(serviceProvider =>
            new DriverService.DriverServiceClient(serviceProvider.GetRequiredService<GrpcChannel>()));

        services.AddSingleton(serviceProvider =>
            new WarehouseService.WarehouseServiceClient(serviceProvider.GetRequiredService<GrpcChannel>()));

        services.AddSingleton(serviceProvider =>
            new ExpenseService.ExpenseServiceClient(serviceProvider.GetRequiredService<GrpcChannel>()));

        services.AddSingleton<IWindowService, WindowService>();
        services.AddSingleton<IGrpcClientFactory, GrpcClientFactory>();

        services.AddTransient<GrpcAuthService>();
        services.AddScoped<IMaterialsInUseService, GrpcMaterialsInUseService>();
        services.AddScoped<IDriverService, GrpcDriverService>();
        services.AddTransient<IWarehouseLookupService, GrpcWarehouseLookupService>();
        services.AddScoped<IWarehouseTransferService, GrpcWarehouseTransferService>();

        services.AddScoped<LoginViewModel>();
        services.AddScoped<MainWindowViewModel>();
        services.AddScoped<MaterialsInUseViewModel>();
        services.AddScoped<WarehouseTransferViewModel>();
        services.AddScoped<DriverViewModel>();
        services.AddTransient<ServerSettingsViewModel>();

        services.AddTransient<LoginView>();
        services.AddTransient<MainWindowView>();
        services.AddTransient<MaterialsInUseView>();
        services.AddTransient<WarehouseTransferView>();
        services.AddTransient<DriverView>();
        services.AddTransient<SettingsWindow>();
        services.AddTransient<SavedAccountsWindow>();

        return services.BuildServiceProvider();
    }
}