using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class ServerSettingsViewModel : ObservableObject
{
    private const int ServerPort = 5000;

    private readonly ServerSettingsStore _settingsStore;

    [ObservableProperty]
    private string _serverHost = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    public event EventHandler? Saved;

    public ServerSettingsViewModel(ServerSettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
        _serverHost = ExtractHost(settingsStore.LoadAddress());
    }

    partial void OnServerHostChanged(string value)
    {
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private void Save()
    {
        var host = ServerHost.Trim();
        if (string.IsNullOrWhiteSpace(host))
        {
            ErrorMessage = "Введите IP-адрес или имя сервера.";
            return;
        }

        // Протокол и порт фиксированы для LabelPrinter и не требуют ручного ввода.
        var address = $"http://{host}:{ServerPort}";
        if (!ServerSettingsStore.TryNormalizeAddress(address, out var normalizedAddress, out _))
        {
            ErrorMessage = "Введите корректный IP-адрес или имя сервера без протокола и порта.";
            return;
        }

        try
        {
            _settingsStore.SaveAddress(normalizedAddress);
            ErrorMessage = string.Empty;
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ErrorMessage = $"Не удалось сохранить настройки: {exception.Message}";
        }
    }

    private static string ExtractHost(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            return string.Empty;
        }

        return uri.HostNameType == UriHostNameType.IPv6
            ? $"[{uri.Host}]"
            : uri.Host;
    }
}
