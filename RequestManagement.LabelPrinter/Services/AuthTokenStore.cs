using RequestManagement.Common.Models.Enums;

namespace RequestManagement.LabelPrinter.Services;

public readonly record struct TokenSnapshot(
    string AccessToken,
    string RefreshToken,
    UserRole Role);

/// <summary>Thread-safe in-memory storage shared by all gRPC clients.</summary>
public sealed class AuthTokenStore
{
    private readonly Lock _sync = new();
    private TokenSnapshot _tokens;

    public TokenSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return _tokens;
        }
    }

    public void SetTokens(string accessToken, string refreshToken, UserRole role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);

        lock (_sync)
        {
            _tokens = new TokenSnapshot(accessToken, refreshToken, role);
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _tokens = default;
        }
    }
}
