using System.IO;
using System.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OneCOverlayClient.Services;

namespace OneCOverlayClient.ViewModels;

public partial class ServerSettingsViewModel : ObservableObject
{
    private const int ServerPort = 5444;

    private readonly ServerSettingsStore _settingsStore;
    private readonly WindowsStartupService _windowsStartupService;
    private readonly string _initialServerAddress;

    [ObservableProperty]
    private string _serverHost = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _autoStartEnabled;

    public bool ServerAddressChanged { get; private set; }

    public event EventHandler? Saved;

    public ServerSettingsViewModel(
        ServerSettingsStore settingsStore,
        WindowsStartupService windowsStartupService)
    {
        _settingsStore = settingsStore;
        _windowsStartupService = windowsStartupService;

        _initialServerAddress = settingsStore.LoadAddress();
        _serverHost = ExtractHost(_initialServerAddress);
        _autoStartEnabled = windowsStartupService.IsEnabled;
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

        // OneCOverlayClient uses HTTPS gRPC-Web on port 5444.
        var address = $"https://{host}:{ServerPort}";
        if (!ServerSettingsStore.TryNormalizeAddress(address, out var normalizedAddress, out _))
        {
            ErrorMessage = "Введите корректный IP-адрес или имя сервера без протокола и порта.";
            return;
        }

        try
        {
            _settingsStore.SaveAddress(normalizedAddress);
            _windowsStartupService.SetEnabled(AutoStartEnabled);

            ServerAddressChanged = !string.Equals(
                _initialServerAddress,
                normalizedAddress,
                StringComparison.OrdinalIgnoreCase);

            ErrorMessage = string.Empty;
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (
            exception is IOException or
            UnauthorizedAccessException or
            ArgumentException or
            InvalidOperationException or
            SecurityException)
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