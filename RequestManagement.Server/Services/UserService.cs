using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RequestManagement.Common.Interfaces;
using RequestManagement.Common.Models;
using RequestManagement.Common.Models.Enums;
using RequestManagement.Server.Data;

namespace RequestManagement.Server.Services;

/// <summary>
/// Server-side account management. Passwords are always stored as BCrypt hashes.
/// </summary>
public sealed class UserService(ApplicationDbContext dbContext) : IUserService
{
    private readonly ApplicationDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    public async Task<List<User>> GetAllUsersAsync() =>
        await _dbContext.Users
            .AsNoTracking()
            .OrderBy(user => user.Login)
            .ToListAsync();

    public async Task<int> CreateUserAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var login = NormalizeLogin(user.Login);
        ValidateRole(user.Role);
        ValidatePassword(user.Password);

        if (await _dbContext.Users.AnyAsync(existing =>
                existing.Login.ToLower() == login.ToLower()))
        {
            throw new UserAlreadyExistsException(login);
        }

        user.Login = login;
        user.Password = BCrypt.Net.BCrypt.HashPassword(user.Password);

        _dbContext.Users.Add(user);
        await _dbContext.SaveChangesAsync();

        return user.Id;
    }

    public async Task<bool> UpdateUserAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var login = NormalizeLogin(user.Login);
        ValidateRole(user.Role);

        if (!string.IsNullOrWhiteSpace(user.Password))
        {
            ValidatePassword(user.Password);
        }

        await using var transaction = await _dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        var existingUser = await _dbContext.Users
            .Include(existing => existing.RefreshTokens)
            .FirstOrDefaultAsync(existing => existing.Id == user.Id);

        if (existingUser is null)
        {
            return false;
        }

        if (await _dbContext.Users.AnyAsync(existing =>
                existing.Id != user.Id &&
                existing.Login.ToLower() == login.ToLower()))
        {
            throw new UserAlreadyExistsException(login);
        }

        if (existingUser.Role == UserRole.Administrator &&
            user.Role != UserRole.Administrator)
        {
            await EnsureAnotherAdministratorExistsAsync();
        }

        var credentialsChanged =
            !string.Equals(existingUser.Login, login, StringComparison.Ordinal) ||
            existingUser.Role != user.Role ||
            !string.IsNullOrWhiteSpace(user.Password);

        existingUser.Login = login;
        existingUser.Role = user.Role;

        // An empty password means "leave the current password unchanged".
        if (!string.IsNullOrWhiteSpace(user.Password))
        {
            existingUser.Password = BCrypt.Net.BCrypt.HashPassword(user.Password);
        }

        if (credentialsChanged)
        {
            RevokeActiveRefreshTokens(existingUser, "Account credentials changed.");
        }

        await _dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        return true;
    }

    public async Task<bool> DeleteUserAsync(int userId)
    {
        await using var transaction = await _dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        var user = await _dbContext.Users
            .Include(existing => existing.RefreshTokens)
            .FirstOrDefaultAsync(existing => existing.Id == userId);

        if (user is null)
        {
            return false;
        }

        if (user.Role == UserRole.Administrator)
        {
            await EnsureAnotherAdministratorExistsAsync();
        }

        // RefreshToken.UserId is a restrictive FK in the existing database schema.
        // Remove the dependent token rows explicitly before deleting the user.
        _dbContext.Set<RefreshToken>().RemoveRange(user.RefreshTokens);
        _dbContext.Users.Remove(user);
        await _dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        return true;
    }

    public async Task<User> GetUserByIdAsync(int userId) =>
        await _dbContext.Users
            .FirstOrDefaultAsync(user => user.Id == userId);

    public async Task<User> GetUserByLoginAsync(string login)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);

        var normalizedLogin = login.Trim();
        return await _dbContext.Users
            .FirstOrDefaultAsync(user =>
                user.Login.ToLower() == normalizedLogin.ToLower());
    }

    public async Task<bool> HasRoleAsync(int userId, UserRole role) =>
        await _dbContext.Users.AnyAsync(user =>
            user.Id == userId && user.Role == role);

    private async Task EnsureAnotherAdministratorExistsAsync()
    {
        var administratorCount = await _dbContext.Users
            .CountAsync(user => user.Role == UserRole.Administrator);

        if (administratorCount <= 1)
        {
            throw new LastAdministratorException();
        }
    }

    private static void RevokeActiveRefreshTokens(User user, string reason)
    {
        var now = DateTime.UtcNow;

        foreach (var token in user.RefreshTokens.Where(token => token.IsActive))
        {
            token.Revoked = now;
            token.RevokedByIp = reason;
        }
    }

    private static string NormalizeLogin(string? login)
    {
        var normalizedLogin = login?.Trim();

        if (string.IsNullOrWhiteSpace(normalizedLogin))
        {
            throw new ArgumentException("Укажите логин учетной записи.", nameof(login));
        }

        if (normalizedLogin.Length > 50)
        {
            throw new ArgumentException(
                "Логин не должен превышать 50 символов.",
                nameof(login));
        }

        return normalizedLogin;
    }

    private static void ValidatePassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        {
            throw new ArgumentException(
                "Пароль должен содержать не менее 8 символов.",
                nameof(password));
        }

        if (Encoding.UTF8.GetByteCount(password) > 72)
        {
            throw new ArgumentException(
                "Пароль слишком длинный. Максимальная длина — 72 байта в UTF-8.",
                nameof(password));
        }
    }

    private static void ValidateRole(UserRole role)
    {
        if (!Enum.IsDefined(typeof(UserRole), role))
        {
            throw new ArgumentOutOfRangeException(
                nameof(role),
                "Выбрана неизвестная роль учетной записи.");
        }
    }
}

public sealed class UserAlreadyExistsException(string login)
    : InvalidOperationException($"Учетная запись с логином «{login}» уже существует.");

public sealed class LastAdministratorException()
    : InvalidOperationException("Нельзя удалить или понизить роль последнего администратора.");
