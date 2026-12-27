using Grpc.Core;
using OneCOverlayClient.Services.Interfaces;
using RequestManagement.Common.Models.Enums;
using RequestManagement.Server.Controllers;

namespace OneCOverlayClient.Services;

public sealed class GrpcAuthService(
    IGrpcClientFactory clientFactory,
    AuthTokenStore tokenStore)
{
    public async Task<AuthenticateResponse?> AuthenticateAsync(
        string login,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        try
        {
            var response = await clientFactory.CreateAuthClient().AuthenticateAsync(
                new AuthenticateRequest
                {
                    Login = login.Trim(),
                    Password = password
                },
                cancellationToken: cancellationToken);

            if (response.UserId <= 0 || string.IsNullOrWhiteSpace(response.Token))
            {
                tokenStore.ClearToken();
                return null;
            }

            if (string.IsNullOrWhiteSpace(response.RefreshToken))
            {
                tokenStore.ClearToken();

                throw new InvalidOperationException(
                    "Сервер подтвердил вход, но не вернул refresh-токен. " +
                    "Обновите и перезапустите RequestManagement.Server. " +
                    "Проверьте адрес сервера в настройках приложения.");
            }

            tokenStore.SetToken(response.Token);
            tokenStore.SetRole((UserRole)response.Role);
            return response;
        }
        catch (RpcException exception)
        {
            tokenStore.ClearToken();
            throw new InvalidOperationException(
                $"Ошибка аутентификации: {exception.Status.Detail}",
                exception);
        }
    }
}