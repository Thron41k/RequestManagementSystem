using Grpc.Core;
using RequestManagement.Common.Models.Enums;
using RequestManagement.Server.Controllers;
using RequestManagement.WpfClient.Models;
using RequestManagement.WpfClient.Services.Interfaces;

namespace RequestManagement.WpfClient.Services.Grpc;

public sealed class GrpcUserManagementService(
    IGrpcClientFactory clientFactory,
    AuthTokenStore tokenStore) : IUserManagementService
{
    private readonly IGrpcClientFactory _clientFactory =
        clientFactory ?? throw new ArgumentNullException(nameof(clientFactory));

    private readonly AuthTokenStore _tokenStore =
        tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));

    public async Task<IReadOnlyList<UserAccountInfo>> GetUsersAsync()
    {
        try
        {
            var response = await _clientFactory.CreateUserManagementClient()
                .GetUsersAsync(new GetUsersRequest(), CreateHeaders());

            return response.Users
                .Select(user => new UserAccountInfo(
                    user.Id,
                    user.Login,
                    (UserRole)user.Role))
                .ToArray();
        }
        catch (RpcException exception)
        {
            throw ToUserFacingException(exception);
        }
    }

    public async Task<int> CreateUserAsync(string login, string password, UserRole role)
    {
        try
        {
            var response = await _clientFactory.CreateUserManagementClient()
                .CreateUserAsync(new CreateUserRequest
                {
                    Login = login,
                    Password = password,
                    Role = (int)role
                }, CreateHeaders());

            return response.UserId;
        }
        catch (RpcException exception)
        {
            throw ToUserFacingException(exception);
        }
    }

    public async Task UpdateUserAsync(int id, string login, string password, UserRole role)
    {
        try
        {
            await _clientFactory.CreateUserManagementClient()
                .UpdateUserAsync(new UpdateUserRequest
                {
                    Id = id,
                    Login = login,
                    Password = password,
                    Role = (int)role
                }, CreateHeaders());
        }
        catch (RpcException exception)
        {
            throw ToUserFacingException(exception);
        }
    }

    public async Task DeleteUserAsync(int id)
    {
        try
        {
            await _clientFactory.CreateUserManagementClient()
                .DeleteUserAsync(new DeleteUserRequest { Id = id }, CreateHeaders());
        }
        catch (RpcException exception)
        {
            throw ToUserFacingException(exception);
        }
    }

    private Metadata CreateHeaders()
    {
        var headers = new Metadata();
        var token = _tokenStore.GetToken();

        if (!string.IsNullOrWhiteSpace(token))
        {
            headers.Add("Authorization", $"Bearer {token}");
        }

        return headers;
    }

    private static Exception ToUserFacingException(RpcException exception)
    {
        var message = exception.StatusCode switch
        {
            StatusCode.Unauthenticated =>
                "Сессия истекла. Войдите в приложение повторно.",
            StatusCode.PermissionDenied =>
                "Недостаточно прав для управления учетными записями.",
            StatusCode.AlreadyExists =>
                exception.Status.Detail,
            StatusCode.InvalidArgument =>
                exception.Status.Detail,
            StatusCode.FailedPrecondition =>
                exception.Status.Detail,
            StatusCode.NotFound =>
                exception.Status.Detail,
            StatusCode.Unavailable =>
                "Сервер недоступен. Проверьте подключение.",
            _ => $"Ошибка сервера: {exception.Status.Detail}"
        };

        return new InvalidOperationException(message, exception);
    }
}
