using System.Data;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using RequestManagement.Common.Interfaces;
using RequestManagement.Common.Models;
using RequestManagement.Common.Models.Enums;
using RequestManagement.Server.Data;

namespace RequestManagement.Server.Services;

/// <summary>Authentication and rotating refresh-token management.</summary>
public sealed class AuthService : IAuthService
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    private readonly IUserService _userService;
    private readonly ApplicationDbContext _dbContext;

    public AuthService(IUserService userService, ApplicationDbContext dbContext)
    {
        _userService = userService ?? throw new ArgumentNullException(nameof(userService));
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<AuthenticatedSession?> AuthenticateAsync(
        string login,
        string password,
        string ipAddress)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var user = await _userService.GetUserByLoginAsync(login);
        if (user is null || !BCrypt.Net.BCrypt.Verify(password, user.Password))
        {
            return null;
        }

        // Return the exact token created for this login, rather than reading it
        // back from a potentially unloaded EF navigation collection.
        var refreshToken = CreateRefreshToken(ipAddress);
        user.RefreshTokens.Add(refreshToken);

        await _dbContext.SaveChangesAsync();

        return new AuthenticatedSession(user, refreshToken.Token);
    }

    public Task<bool> AuthorizeAsync(int userId, UserRole requiredRole) =>
        _userService.HasRoleAsync(userId, requiredRole);

    public async Task<User> RefreshTokenAsync(string token, string ipAddress)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new SecurityTokenException("The refresh token is missing.");
        }

        // A serializable transaction prevents two concurrent calls from
        // successfully rotating the same one-time refresh token.
        await using var transaction = await _dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable);

        var user = await _dbContext.Users
            .Include(x => x.RefreshTokens)
            .SingleOrDefaultAsync(x => x.RefreshTokens.Any(refresh => refresh.Token == token));

        var refreshToken = user?.RefreshTokens.SingleOrDefault(x => x.Token == token);
        if (user is null || refreshToken is not { IsActive: true })
        {
            throw new SecurityTokenException("The refresh token is invalid, expired or already used.");
        }

        var now = DateTime.UtcNow;
        var replacement = CreateRefreshToken(ipAddress, now);

        refreshToken.Revoked = now;
        refreshToken.RevokedByIp = ipAddress ?? string.Empty;
        refreshToken.ReplacedByToken = replacement.Token;
        user.RefreshTokens.Add(replacement);

        await _dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        return user;
    }

    private static RefreshToken CreateRefreshToken(string ipAddress, DateTime? createdAt = null)
    {
        var now = createdAt ?? DateTime.UtcNow;
        return new RefreshToken
        {
            Token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
            Created = now,
            Expires = now.Add(RefreshTokenLifetime),
            CreatedByIp = ipAddress ?? string.Empty
        };
    }
}
