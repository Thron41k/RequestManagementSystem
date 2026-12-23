using Grpc.Core;
using RequestManagement.Server.Controllers;
using RequestManagement.WarehouseScan.Services.Interfaces;

namespace RequestManagement.WarehouseScan.Services;

public sealed class GrpcAuthService(
    IGrpcClientFactory clientFactory,
    AuthTokenStore tokenStore)
{
    private readonly AuthTokenStore _tokenStore =
        tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));

    private static readonly TimeSpan AuthenticationTimeout = TimeSpan.FromSeconds(15);

    public async Task<AuthenticateResponse?> AuthenticateAsync(string login, string password)
    {
        if (string.IsNullOrWhiteSpace(login))
        {
            throw new ArgumentException("Укажите логин.", nameof(login));
        }

        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("Укажите пароль.", nameof(password));
        }

        try
        {
            var request = new AuthenticateRequest
            {
                Login = login.Trim(),
                Password = password
            };

            var response = await clientFactory.CreateAuthClient().AuthenticateAsync(
                request,
                deadline: DateTime.UtcNow.Add(AuthenticationTimeout));

            if (response.UserId == 0 || string.IsNullOrWhiteSpace(response.Token))
            {
                return null;
            }

            await _tokenStore.SetTokenAsync(response.Token);
            return response;
        }
        catch (RpcException exception)
        {
            throw new InvalidOperationException(
                $"Ошибка аутентификации: {exception.Status.Detail}",
                exception);
        }
    }
}
