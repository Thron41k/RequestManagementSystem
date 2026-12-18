using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class ServerSettingsViewModel : ObservableObject
{
    private readonly ServerSettingsStore _settingsStore;

    [ObservableProperty]
    private string _serverAddress = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    public event EventHandler? Saved;

    public ServerSettingsViewModel(ServerSettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
        _serverAddress = settingsStore.LoadAddress();
    }

    partial void OnServerAddressChanged(string value)
    {
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private void Save()
    {
        if (!ServerSettingsStore.TryNormalizeAddress(
                ServerAddress,
                out var normalizedAddress,
                out var error))
        {
            ErrorMessage = error;
            return;
        }

        try
        {
            _settingsStore.SaveAddress(normalizedAddress);
            ServerAddress = normalizedAddress;
            ErrorMessage = string.Empty;
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ErrorMessage = $"Не удалось сохранить настройки: {exception.Message}";
        }
    }
}
