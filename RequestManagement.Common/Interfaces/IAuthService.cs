using RequestManagement.Common.Models;
using RequestManagement.Common.Models.Enums;

namespace RequestManagement.Common.Interfaces;

/// <summary>Server-side authentication operations.</summary>
public interface IAuthService
{
    Task<User?> AuthenticateAsync(string login, string password, string ipAddress);
    Task<bool> AuthorizeAsync(int userId, UserRole requiredRole);
    Task<User> RefreshTokenAsync(string token, string ipAddress);
}
