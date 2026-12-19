using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace RequestManagement.LabelPrinter.Services;

/// <summary>
/// Stores the selected gRPC server endpoint in the current Windows user's profile.
/// The application installation directory remains read-only and can be safely updated.
/// </summary>
public sealed class ServerSettingsStore
{
    private const string BuiltInDefaultAddress = "https://fuelcontrol.sytes.net:5443";
    private const string LegacyDefaultAddress = "http://192.168.1.176:5000";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string _settingsPath;
    private readonly string _defaultAddress;

    public ServerSettingsStore(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var configuredAddress = configuration["Server:Address"];
        var addressToUse = string.IsNullOrWhiteSpace(configuredAddress)
            ? BuiltInDefaultAddress
            : configuredAddress;

        if (!TryNormalizeAddress(addressToUse, out var defaultAddress, out var error))
        {
            throw new InvalidOperationException(
                $"В настройках приложения указан некорректный адрес сервера. {error}");
        }

        _defaultAddress = defaultAddress;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new InvalidOperationException(
                "Не удалось определить папку пользовательских настроек Windows.");
        }

        _settingsPath = Path.Combine(
            localAppData,
            "RequestManagement",
            "LabelPrinter",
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

            if (!TryNormalizeAddress(configuredAddress, out var normalized, out _))
            {
                return _defaultAddress;
            }

            // Migrate the previous built-in endpoint automatically.
            if (string.Equals(
                    normalized,
                    LegacyDefaultAddress,
                    StringComparison.OrdinalIgnoreCase))
            {
                SaveAddress(_defaultAddress);
                return _defaultAddress;
            }

            return normalized;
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
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            uri.AbsolutePath != "/")
        {
            error =
                "Укажите адрес в формате http://сервер:порт или https://сервер:порт. " +
                "Например: https://fuelcontrol.sytes.net:5443.";
            return false;
        }

        normalizedAddress = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        error = string.Empty;
        return true;
    }

    private sealed class SettingsDocument
    {
        public ServerSettingsSection Server { get; init; } = new();
    }

    private sealed class ServerSettingsSection
    {
        public string Address { get; init; } = string.Empty;
    }
}
