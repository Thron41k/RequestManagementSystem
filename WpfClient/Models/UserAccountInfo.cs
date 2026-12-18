using RequestManagement.Common.Models.Enums;

namespace RequestManagement.WpfClient.Models;

public sealed record UserAccountInfo(int Id, string Login, UserRole Role)
{
    public string RoleDisplay => Role switch
    {
        UserRole.Administrator => "Администратор",
        UserRole.User => "Пользователь",
        UserRole.Observer => "Наблюдатель",
        _ => "Неизвестная роль"
    };
}

public sealed record UserRoleOption(UserRole Value, string DisplayName);
