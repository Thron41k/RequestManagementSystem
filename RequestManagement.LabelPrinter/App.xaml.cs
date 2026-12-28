using System.Net.Http;
using System.Net.Http.Headers;
using System.Windows;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RequestManagement.LabelPrinter.Services;
using RequestManagement.LabelPrinter.ViewModels;
using RequestManagement.LabelPrinter.Views;
using RequestManagement.LabelPrinter.Services.Interfaces;
using RequestManagement.LabelPrinter.Services.ExcelTemplate;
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

        var serverSettingsStore = new ServerSettingsStore(configuration);
        var endpoint = serverSettingsStore.LoadAddress();

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var serverAddress))
        {
            throw new InvalidOperationException(
                "В настройках приложения указан некорректный адрес сервера.");
        }

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(serverSettingsStore);
        services.AddSingleton<SavedCredentialsStore>();
        services.AddLogging(logging => logging.AddDebug());

        var updateHttpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        updateHttpClient.DefaultRequestHeaders.UserAgent.ParseAdd("RequestManagement.LabelPrinter-Updater");
        updateHttpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        services.AddSingleton(updateHttpClient);
        services.AddSingleton<AppUpdateService>();
        services.AddSingleton<UpdateInstaller>();

        services.AddSingleton<AuthTokenStore>();
        services.AddSingleton<AuthTokenInterceptor>();
        services.AddSingleton<QrCodeService>();
        services.AddSingleton<IncomingExcelReader>();
        services.AddSingleton<InitialStockExcelReader>();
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

        services.AddGrpcClient<ExpenseService.ExpenseServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddGrpcClient<StockService.StockServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddGrpcClient<DriverService.DriverServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddGrpcClient<DefectService.DefectServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddGrpcClient<DefectGroupService.DefectGroupServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddGrpcClient<EquipmentGroupService.EquipmentGroupServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddGrpcClient<CommissionsService.CommissionsServiceClient>(options =>
            options.Address = serverAddress)
            .AddInterceptor<AuthTokenInterceptor>();

        services.AddTransient<GrpcAuthService>();
        services.AddTransient<GrpcIncomingService>();
        services.AddTransient<GrpcWarehouseService>();
        services.AddTransient<GrpcEquipmentService>();
        services.AddTransient<GrpcExpenseService>();
        services.AddTransient<GrpcStockService>();
        services.AddTransient<GrpcDriverService>();
        services.AddTransient<GrpcDefectService>();
        services.AddTransient<GrpcDefectGroupService>();
        services.AddTransient<GrpcEquipmentGroupService>();
        services.AddTransient<GrpcCommissionsService>();
        services.AddTransient<PrintReportViewModel>();
        services.AddTransient<PrintReportWindow>();
        services.AddSingleton<IPrinterService, PrinterService>();
        services.AddSingleton<IExcelPrintService, ExcelPrintService>();
        services.AddSingleton<IFileSaveDialogService, FileSaveDialogService>();
        services.AddSingleton<IExcelWriterService, ExcelWriterService>();
        services.AddSingleton<IExcelTemplateWriter, ActPartsTemplate>();
        services.AddSingleton<IExcelTemplateWriter, LimitPartsTemplate>();
        services.AddSingleton<IExcelTemplateWriter, DefectPartsTemplate>();
        services.AddSingleton<IExcelTemplateWriter, Mb7PartsTemplate>();
        services.AddSingleton<IExcelTemplateWriter, ConsumablesTemplate>();
        services.AddSingleton<IExcelTemplateWriter, OperationsTemplate>();
        services.AddSingleton<IExcelTemplateWriter, RequisitionInvoiceTemplate>();
        services.AddTransient<ExpenseListViewModel>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<MainViewModel>();
        services.AddTransient<ServerSettingsViewModel>();
        services.AddTransient<IncomingImportViewModel>();
        services.AddTransient<InitialStockImportViewModel>();
        services.AddTransient<IncomingPrintViewModel>();
        services.AddTransient<LoginWindow>();
        services.AddTransient<MainWindow>();
        services.AddTransient<SettingsWindow>();
        services.AddTransient<IncomingImportWindow>();
        services.AddTransient<InitialStockImportWindow>();
        services.AddTransient<LabelPrintWindow>();
        services.AddTransient<ExpenseListWindow>();

        Services = services.BuildServiceProvider();

        var loginWindow = Services.GetRequiredService<LoginWindow>();
        MainWindow = loginWindow;
        loginWindow.Show();

        _ = CheckForUpdatesAsync();
    }

    private async Task CheckForUpdatesAsync()
    {
        var updateService = Services.GetRequiredService<AppUpdateService>();
        var logger = Services.GetRequiredService<ILogger<App>>();

        AppUpdateInfo? update;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            update = await updateService.CheckForUpdateAsync(timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Не удалось проверить наличие обновлений LabelPrinter.");
            return;
        }

        if (update is null)
        {
            return;
        }

        var releaseNotes = string.IsNullOrWhiteSpace(update.ReleaseNotes)
            ? string.Empty
            : $"\n\nЧто нового:\n{update.ReleaseNotes.Trim()}";

        if (releaseNotes.Length > 900)
        {
            releaseNotes = releaseNotes[..900] + "…";
        }

        var answer = MessageBox.Show(
            $"Доступна новая версия RequestManagement.LabelPrinter: {update.LatestVersion}.\n" +
            $"Текущая версия: {update.CurrentVersion}.\n\n" +
            $"Загрузить обновление и перезапустить программу?{releaseNotes}",
            "Доступно обновление",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        UpdateProgressWindow? progressWindow = null;

        try
        {
            progressWindow = new UpdateProgressWindow
            {
                Owner = MainWindow
            };
            progressWindow.Show();

            var progress = new Progress<AppUpdateProgress>(progressWindow.ReportProgress);
            var package = await updateService.DownloadAndVerifyAsync(update, progress);

            await progressWindow.Dispatcher.InvokeAsync(progressWindow.ShowInstalling);
            await Task.Delay(500);

            progressWindow.Close();
            progressWindow = null;

            Services.GetRequiredService<UpdateInstaller>()
                .StartAndExitAfterUpdate(package, update.LatestVersion);

            Shutdown();
        }
        catch (Exception exception)
        {
            if (progressWindow is { IsVisible: true })
            {
                progressWindow.Close();
            }

            logger.LogError(exception, "Не удалось установить обновление LabelPrinter.");
            MessageBox.Show(
                $"Не удалось загрузить или установить обновление.\n{exception.Message}",
                "Ошибка обновления",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
