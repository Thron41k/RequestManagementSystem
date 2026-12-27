using System.Windows;
using OneCOverlayClient.Services;

namespace OneCOverlayClient.Views;

public partial class UpdateProgressWindow : Window
{
    public UpdateProgressWindow()
    {
        InitializeComponent();
    }

    public void ReportProgress(AppUpdateProgress progress)
    {
        switch (progress.Stage)
        {
            case AppUpdateStage.Downloading:
                StatusText.Text = "Загрузка обновления...";
                if (progress.TotalBytes is > 0)
                {
                    UpdateProgressBar.IsIndeterminate = false;
                    UpdateProgressBar.Value = Math.Clamp(
                        progress.BytesReceived * 100d / progress.TotalBytes.Value,
                        0,
                        100);

                    DetailText.Text =
                        $"{FormatBytes(progress.BytesReceived)} из {FormatBytes(progress.TotalBytes.Value)} " +
                        $"({UpdateProgressBar.Value:F0}%)";
                }
                else
                {
                    UpdateProgressBar.IsIndeterminate = true;
                    DetailText.Text = $"Загружено {FormatBytes(progress.BytesReceived)}";
                }
                break;

            case AppUpdateStage.Verifying:
                StatusText.Text = "Проверка обновления...";
                UpdateProgressBar.IsIndeterminate = true;
                DetailText.Text = "Проверяем контрольные суммы SHA-256";
                break;

            case AppUpdateStage.Extracting:
                StatusText.Text = "Подготовка файлов...";
                UpdateProgressBar.IsIndeterminate = true;
                DetailText.Text = "Распаковываем только изменившиеся файлы";
                break;

            case AppUpdateStage.Completed:
                UpdateProgressBar.IsIndeterminate = false;
                UpdateProgressBar.Value = 100;
                StatusText.Text = "Обновление загружено";
                DetailText.Text = "Проверка завершена. Подготовка к установке...";
                break;
        }
    }

    public void ShowInstalling()
    {
        UpdateProgressBar.IsIndeterminate = true;
        StatusText.Text = "Установка обновления...";
        DetailText.Text = "Приложение перезапустится автоматически";
    }

    private static string FormatBytes(long bytes)
    {
        const double bytesPerMegabyte = 1024d * 1024d;

        return bytes >= bytesPerMegabyte
            ? $"{bytes / bytesPerMegabyte:F1} МБ"
            : $"{bytes / 1024d:F0} КБ";
    }
}
