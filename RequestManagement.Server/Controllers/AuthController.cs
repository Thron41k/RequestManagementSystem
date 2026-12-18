using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Grpc.Core;
using Microsoft.IdentityModel.Tokens;
using RequestManagement.Common.Interfaces;
using RequestManagement.Common.Models.Enums;

namespace RequestManagement.Server.Controllers;

/// <summary>gRPC authentication endpoints.</summary>
public sealed class AuthController : AuthService.AuthServiceBase
{
    private readonly IAuthService _authService;
    private readonly ILogger<AuthController> _logger;
    private readonly IConfiguration _configuration;

    public AuthController(
        IAuthService authService,
        ILogger<AuthController> logger,
        IConfiguration configuration)
    {
        _authService = authService ?? throw new ArgumentNullException(nameof(authService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    public override async Task<AuthenticateResponse> Authenticate(
        AuthenticateRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation("Authenticating user {Login}", request.Login);

        var session = await _authService.AuthenticateAsync(
            request.Login,
            request.Password,
            GetClientIp(context));

        if (session is null)
        {
            return new AuthenticateResponse
            {
                UserId = 0,
                Login = string.Empty,
                Role = 0,
                Token = string.Empty,
                RefreshToken = string.Empty
            };
        }

        if (string.IsNullOrWhiteSpace(session.RefreshToken))
        {
            _logger.LogError(
                "Authentication succeeded for user {UserId}, but AuthService returned an empty refresh token.",
                session.User.Id);

            throw new RpcException(new Status(
                StatusCode.Internal,
                "Authentication session could not be created."));
        }

        return new AuthenticateResponse
        {
            UserId = session.User.Id,
            Login = session.User.Login,
            Role = (int)session.User.Role,
            Token = GenerateJwtToken(session.User),
            RefreshToken = session.RefreshToken
        };
    }

    public override async Task<AuthorizeResponse> Authorize(
        AuthorizeRequest request,
        ServerCallContext context)
    {
        var isAuthorized = await _authService.AuthorizeAsync(
            request.UserId,
            (UserRole)request.RequiredRole);

        return new AuthorizeResponse { IsAuthorized = isAuthorized };
    }

    public override async Task<RefreshTokenResponse> RefreshToken(
        RefreshTokenRequest request,
        ServerCallContext context)
    {
        try
        {
            // Ignore request.IpAddress: the server determines the remote address.
            var user = await _authService.RefreshTokenAsync(request.Token, GetClientIp(context));
            var usedToken = user.RefreshTokens.Single(x => x.Token == request.Token);

            return new RefreshTokenResponse
            {
                UserId = user.Id,
                Login = user.Login,
                Role = (int)user.Role,
                Token = GenerateJwtToken(user),
                RefreshToken = usedToken.ReplacedByToken
            };
        }
        catch (SecurityTokenException exception)
        {
            _logger.LogWarning("Refresh token rejected: {Reason}", exception.Message);
            throw new RpcException(new Status(
                StatusCode.Unauthenticated,
                "The refresh token is invalid or expired."));
        }
    }

    private string GenerateJwtToken(RequestManagement.Common.Models.User user)
    {
        var secret = _configuration["Jwt:Key"]
            ?? throw new InvalidOperationException("Jwt:Key is not configured.");

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.Login),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string GetClientIp(ServerCallContext context) =>
        context.GetHttpContext().Connection.RemoteIpAddress?.ToString() ?? string.Empty;
}
