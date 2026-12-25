using RequestManagement.Common.Models.Enums;
using Microsoft.Maui.Storage;

namespace RequestManagement.WarehouseScan.Services;

public sealed class AuthTokenStore
{
    private const string SecureTokenKey = "warehouse-scan.auth-token";

    private string? _token;
    private UserRole? _role;

    public bool HasToken => !string.IsNullOrWhiteSpace(_token);

    public async Task RestoreAsync()
    {
        try
        {
            _token = await SecureStorage.Default.GetAsync(SecureTokenKey);
        }
        catch (Exception)
        {
            // Secure storage can be unavailable after a device backup/restore.
            // Keep offline scanning available; the user can sign in again.
            _token = null;
        }
    }

    public async Task SetTokenAsync(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        await SecureStorage.Default.SetAsync(SecureTokenKey, token);
        _token = token;
    }

    public string? GetToken() => _token;

    public void SetToken(string token) => _token = token;

    public void ClearToken()
    {
        _token = null;
        _role = null;
    }

    public Task ClearTokenAsync()
    {
        ClearToken();
        SecureStorage.Default.Remove(SecureTokenKey);
        return Task.CompletedTask;
    }

    public void SetRole(UserRole role) => _role = role;

    public UserRole? GetRole() => _role;
}
