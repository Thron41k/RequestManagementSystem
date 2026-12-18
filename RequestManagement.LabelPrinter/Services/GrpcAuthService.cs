using RequestManagement.Common.Models.Enums;
using RequestManagement.Server.Controllers;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcAuthService(
    AuthService.AuthServiceClient client,
    AuthTokenStore tokenStore)
{
    public async Task<bool> AuthenticateAsync(
        string login,
        string password,
        CancellationToken cancellationToken = default)
    {
        var response = await client.AuthenticateAsync(
            new AuthenticateRequest
            {
                Login = login.Trim(),
                Password = password
            },
            cancellationToken: cancellationToken);

        if (response.UserId <= 0 || string.IsNullOrWhiteSpace(response.Token))
        {
            tokenStore.Clear();
            return false;
        }

        if (string.IsNullOrWhiteSpace(response.RefreshToken))
        {
            tokenStore.Clear();

            throw new InvalidOperationException(
                "Сервер подтвердил вход, но не вернул refresh-токен. " +
                "Обновите и перезапустите RequestManagement.Server. " +
                "Также проверьте адрес сервера в appsettings.json приложения.");
        }

        tokenStore.SetTokens(response.Token, response.RefreshToken, (UserRole)response.Role);
        return true;
    }
}
