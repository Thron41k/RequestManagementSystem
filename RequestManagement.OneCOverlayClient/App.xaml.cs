using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using OneCOverlayClient.Services;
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

        try
        {
            ServiceProvider.GetRequiredService<WindowsStartupService>()
                .MigrateLegacyRegistration();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось перенести автозапуск OneCOverlayClient в Планировщик заданий Windows.\\n{exception.Message}",
                "Настройка автозапуска",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        var loginWindow = ServiceProvider.GetRequiredService<LoginView>();
        MainWindow = loginWindow;
        loginWindow.Show();

        _ = CheckForUpdatesAsync();
    }

    private async Task CheckForUpdatesAsync()
    {
        var updateService = ServiceProvider.GetRequiredService<AppUpdateService>();

        AppUpdateInfo? update;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            update = await updateService.CheckForUpdateAsync(timeout.Token);
        }
        catch
        {
            // Update availability must not prevent the user from signing in.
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
            $"Доступна новая версия OneCOverlayClient: {update.LatestVersion}.\n" +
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
        AppUpdatePackage? package = null;

        try
        {
            progressWindow = new UpdateProgressWindow
            {
                Owner = MainWindow
            };
            progressWindow.Show();

            var progress = new Progress<AppUpdateProgress>(progressWindow.ReportProgress);
            package = await updateService.DownloadAndVerifyAsync(update, progress);

            await progressWindow.Dispatcher.InvokeAsync(progressWindow.ShowInstalling);
            await Task.Delay(500);

            progressWindow.Close();
            progressWindow = null;

            ServiceProvider.GetRequiredService<UpdateInstaller>()
                .StartAndExitAfterUpdate(package, update.LatestVersion);

            Shutdown();
        }
        catch (Exception exception)
        {
            if (progressWindow is { IsVisible: true })
            {
                progressWindow.Close();
            }

            if (package is not null && Directory.Exists(package.PackageDirectory))
            {
                try
                {
                    Directory.Delete(package.PackageDirectory, recursive: true);
                }
                catch
                {
                    // Cleanup must not hide the update error.
                }
            }

            MessageBox.Show(
                $"Не удалось загрузить или установить обновление.\n{exception.Message}",
                "Ошибка обновления",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}