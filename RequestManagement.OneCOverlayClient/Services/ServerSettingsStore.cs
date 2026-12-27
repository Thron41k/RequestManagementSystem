using System.IO;
using System.Text.Json;

namespace OneCOverlayClient.Services;

/// <summary>
/// Stores the selected HTTPS gRPC-Web endpoint in the current Windows user's profile.
/// The application installation directory remains read-only.
/// </summary>
public sealed class ServerSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string _settingsPath;
    private readonly string _defaultAddress = $"https://{Vars.Server}:5444";

    public ServerSettingsStore()
    {
        if (!TryNormalizeAddress(_defaultAddress, out var normalizedDefault, out var error))
        {
            throw new InvalidOperationException($"Некорректный адрес сервера по умолчанию. {error}");
        }

        _defaultAddress = normalizedDefault;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new InvalidOperationException(
                "Не удалось определить папку пользовательских настроек Windows.");
        }

        _settingsPath = Path.Combine(
            localAppData,
            "RequestManagement",
            "OneCOverlayClient",
            "settings.json");
    }

    public string LoadAddress()
    {
        if (!File.Exists(_settingsPath))
        {
            return _defaultAddress;
        }

        try
        {
            using var stream = File.OpenRead(_settingsPath);
            var settings = JsonSerializer.Deserialize<SettingsDocument>(stream, JsonOptions);
            var configuredAddress = settings?.Server?.Address;

            return TryNormalizeAddress(configuredAddress, out var normalized, out _)
                ? normalized
                : _defaultAddress;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return _defaultAddress;
        }
    }

    public void SaveAddress(string address)
    {
        if (!TryNormalizeAddress(address, out var normalized, out var error))
        {
            throw new ArgumentException(error, nameof(address));
        }

        var directory = Path.GetDirectoryName(_settingsPath)
            ?? throw new InvalidOperationException("Не удалось определить папку настроек.");

        Directory.CreateDirectory(directory);

        var document = new SettingsDocument
        {
            Server = new ServerSettingsSection { Address = normalized }
        };

        var temporaryPath = $"{_settingsPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None))
            {
                JsonSerializer.Serialize(stream, document, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, _settingsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public static bool TryNormalizeAddress(
        string? address,
        out string normalizedAddress,
        out string error)
    {
        normalizedAddress = string.Empty;

        var value = address?.Trim();
        if (string.IsNullOrWhiteSpace(value) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            uri.AbsolutePath != "/")
        {
            error =
                "Укажите HTTPS-адрес в формате https://сервер:порт. " +
                "Например: https://fuelcontrol.sytes.net:5444.";
            return false;
        }

        normalizedAddress = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        error = string.Empty;
        return true;
    }

    private sealed class SettingsDocument
    {
        public ServerSettingsSection? Server { get; init; }
    }

    private sealed class ServerSettingsSection
    {
        public string Address { get; init; } = string.Empty;
    }
}