using RequestManagement.Common.Models.Enums;

namespace RequestManagement.WpfClient.Services;

public sealed class AuthTokenStore
{
    private string? _token;
    private UserRole _role = UserRole.Observer;
    private int _userId;

    public void SetToken(string token) => _token = token;

    public string GetToken() => _token ?? string.Empty;

    public void SetUser(int userId, UserRole role)
    {
        _userId = userId;
        _role = role;
    }

    public int GetUserId() => _userId;

    public void SetRole(UserRole role) => _role = role;

    public UserRole GetRole() => _role;

    public void ClearToken()
    {
        _token = null;
        _userId = 0;
        _role = UserRole.Observer;
    }
}
