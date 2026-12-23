using System;
using System.IO;
using System.Text.Json;

namespace RequestManagement.WpfClient.Services;

/// <summary>
/// Хранит адрес основного сервера в профиле текущего пользователя Windows.
/// </summary>
public sealed class ServerSettingsStore
{
    private const string DefaultAddress = "https://fuelcontrol.sytes.net:5443";
    private const string LegacyDefaultAddress = "http://192.168.1.176:5000";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string _settingsPath;

    public ServerSettingsStore()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new InvalidOperationException(
                "Не удалось определить папку пользовательских настроек Windows.");
        }

        _settingsPath = Path.Combine(
            localAppData,
            "RequestManagement",
            "WpfClient",
            "settings.json");
    }

    public string LoadAddress()
    {
        if (!File.Exists(_settingsPath))
        {
            return DefaultAddress;
        }

        try
        {
            using var stream = File.OpenRead(_settingsPath);
            var settings = JsonSerializer.Deserialize<SettingsDocument>(stream, JsonOptions);
            var address = settings?.Server?.Address;

            if (!TryNormalizeAddress(address, out var normalized, out _))
            {
                return DefaultAddress;
            }

            if (string.Equals(
                    normalized,
                    LegacyDefaultAddress,
                    StringComparison.OrdinalIgnoreCase))
            {
                SaveAddress(DefaultAddress);
                return DefaultAddress;
            }

            // Native Grpc.Net.Client requires HTTPS + HTTP/2 on the server's
            // gRPC endpoint. Older settings dialogs persisted HTTP on port 5443,
            // which causes TLS negotiation to fail before authentication.
            if (Uri.TryCreate(normalized, UriKind.Absolute, out var savedUri) &&
                savedUri.Scheme == Uri.UriSchemeHttp &&
                savedUri.Port == Vars.Port)
            {
                var secureAddress = new UriBuilder(savedUri)
                {
                    Scheme = Uri.UriSchemeHttps,
                    Port = Vars.Port
                }.Uri.GetLeftPart(UriPartial.Authority);

                SaveAddress(secureAddress);
                return secureAddress;
            }

            return normalized;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return DefaultAddress;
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
                "Укажите корректный адрес сервера. Например: https://fuelcontrol.sytes.net:5443.";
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
