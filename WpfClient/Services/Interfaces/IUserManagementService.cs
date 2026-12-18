using RequestManagement.Common.Models.Enums;
using RequestManagement.WpfClient.Models;

namespace RequestManagement.WpfClient.Services.Interfaces;

public interface IUserManagementService
{
    Task<IReadOnlyList<UserAccountInfo>> GetUsersAsync();
    Task<int> CreateUserAsync(string login, string password, UserRole role);
    Task UpdateUserAsync(int id, string login, string password, UserRole role);
    Task DeleteUserAsync(int id);
}
