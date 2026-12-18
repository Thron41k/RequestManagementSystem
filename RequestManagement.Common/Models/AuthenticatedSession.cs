namespace RequestManagement.Common.Models;

/// <summary>
/// Authenticated user and the refresh token created for this login session.
/// </summary>
public sealed record AuthenticatedSession(User User, string RefreshToken);
