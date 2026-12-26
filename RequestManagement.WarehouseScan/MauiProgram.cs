using CommunityToolkit.Maui;
using CommunityToolkit.Mvvm.DependencyInjection;
using Grpc.Net.ClientFactory;
using Grpc.Net.Client.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RequestManagement.Common.Interfaces;
using RequestManagement.Server.Controllers;
using RequestManagement.WarehouseScan.Platforms.Android.Services;
using RequestManagement.WarehouseScan.Services;
using RequestManagement.WarehouseScan.Services.Interfaces;
using RequestManagement.WarehouseScan.ViewModels;
using RequestManagement.WarehouseScan.Views;
using ZXing.Net.Maui.Controls;
using GrpcClientFactory = RequestManagement.WarehouseScan.Services.GrpcClientFactory;

namespace RequestManagement.WarehouseScan;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .UseBarcodeReader()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddSingleton<AuthTokenStore>();
        builder.Services.AddSingleton<IBiometricLoginService, AndroidBiometricLoginService>();
        builder.Services.AddSingleton<LocalDatabaseService>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainPage>();
        builder.Services.AddSingleton<LoginPage>();
        builder.Services.AddTransient<NomenclatureSearchViewModel>();
        builder.Services.AddTransient<NomenclatureSearchPage>();
        builder.Services.AddTransient<IssueEntryViewModel>();
        builder.Services.AddTransient<IssueEntryPage>();
        builder.Services.AddTransient<PendingIssuesPage>();
        builder.Services.AddSingleton<GrpcAuthService>();
        builder.Services.AddSingleton<WarehouseScanSyncClient>();

        builder.Services.AddGrpcClient<AuthService.AuthServiceClient>(options =>
            {
                options.Address = new Uri($"https://{Vars.Server}:5444");
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
                new GrpcWebHandler(GrpcWebMode.GrpcWeb, new HttpClientHandler()));

        builder.Services.AddGrpcClient<IncomingService.IncomingServiceClient>(options =>
            {
                options.Address = new Uri($"https://{Vars.Server}:5444");
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
                new GrpcWebHandler(GrpcWebMode.GrpcWeb, new HttpClientHandler()));

        builder.Services.AddGrpcClient<WarehouseScanSyncService.WarehouseScanSyncServiceClient>(options =>
            {
                options.Address = new Uri($"https://{Vars.Server}:5444");
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
                new GrpcWebHandler(GrpcWebMode.GrpcWeb, new HttpClientHandler()))
            .ConfigureChannel(options =>
            {
                options.MaxReceiveMessageSize = 64 * 1024 * 1024;
            });

        builder.Services.AddSingleton<IGrpcClientFactory, GrpcClientFactory>();
        builder.Services.AddSingleton<IIncomingService, GrpcIncomingService>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        var mauiApp = builder.Build();
        Ioc.Default.ConfigureServices(mauiApp.Services);

        return mauiApp;
    }
}
