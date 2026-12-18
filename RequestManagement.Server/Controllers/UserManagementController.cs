using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using RequestManagement.Common.Interfaces;
using RequestManagement.Common.Models;
using RequestManagement.Common.Models.Enums;
using RequestManagement.Server.Services;

namespace RequestManagement.Server.Controllers;

/// <summary>
/// Administrator-only account management API.
/// Password hashes are never included in the gRPC contract.
/// </summary>
[Authorize(Roles = nameof(UserRole.Administrator))]
public sealed class UserManagementController(IUserService userService)
    : UserManagementService.UserManagementServiceBase
{
    private readonly IUserService _userService =
        userService ?? throw new ArgumentNullException(nameof(userService));

    public override async Task<GetUsersResponse> GetUsers(
        GetUsersRequest request,
        ServerCallContext context)
    {
        _ = await EnsureCurrentAdministratorAsync(context);

        var users = await _userService.GetAllUsersAsync();
        var response = new GetUsersResponse();
        response.Users.AddRange(users.Select(MapUser));

        return response;
    }

    public override async Task<UserMutationResponse> CreateUser(
        CreateUserRequest request,
        ServerCallContext context)
    {
        _ = await EnsureCurrentAdministratorAsync(context);

        try
        {
            var id = await _userService.CreateUserAsync(new User
            {
                Login = request.Login,
                Password = request.Password,
                Role = ParseRole(request.Role)
            });

            return new UserMutationResponse { Success = true, UserId = id };
        }
        catch (UserAlreadyExistsException exception)
        {
            throw new RpcException(new Status(StatusCode.AlreadyExists, exception.Message));
        }
        catch (ArgumentException exception)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, exception.Message));
        }
    }

    public override async Task<UserMutationResponse> UpdateUser(
        UpdateUserRequest request,
        ServerCallContext context)
    {
        var actorId = await EnsureCurrentAdministratorAsync(context);
        var role = ParseRole(request.Role);

        if (request.Id == actorId && role != UserRole.Administrator)
        {
            throw new RpcException(new Status(
                StatusCode.PermissionDenied,
                "Нельзя изменить собственную роль администратора. Попросите другого администратора."));
        }

        try
        {
            var updated = await _userService.UpdateUserAsync(new User
            {
                Id = request.Id,
                Login = request.Login,
                Password = request.Password,
                Role = role
            });

            if (!updated)
            {
                throw new RpcException(new Status(
                    StatusCode.NotFound,
                    "Учетная запись не найдена."));
            }

            return new UserMutationResponse { Success = true, UserId = request.Id };
        }
        catch (UserAlreadyExistsException exception)
        {
            throw new RpcException(new Status(StatusCode.AlreadyExists, exception.Message));
        }
        catch (LastAdministratorException exception)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, exception.Message));
        }
        catch (ArgumentException exception)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, exception.Message));
        }
    }

    public override async Task<UserMutationResponse> DeleteUser(
        DeleteUserRequest request,
        ServerCallContext context)
    {
        var actorId = await EnsureCurrentAdministratorAsync(context);

        if (request.Id == actorId)
        {
            throw new RpcException(new Status(
                StatusCode.PermissionDenied,
                "Нельзя удалить собственную учетную запись."));
        }

        try
        {
            var deleted = await _userService.DeleteUserAsync(request.Id);

            if (!deleted)
            {
                throw new RpcException(new Status(
                    StatusCode.NotFound,
                    "Учетная запись не найдена."));
            }

            return new UserMutationResponse { Success = true, UserId = request.Id };
        }
        catch (LastAdministratorException exception)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, exception.Message));
        }
    }

    private async Task<int> EnsureCurrentAdministratorAsync(ServerCallContext context)
    {
        var principal = context.GetHttpContext().User;
        var idValue = principal.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub)
                      ?? principal.FindFirstValue("sub");

        if (!int.TryParse(idValue, out var userId))
        {
            throw new RpcException(new Status(
                StatusCode.Unauthenticated,
                "Не удалось определить пользователя текущей сессии."));
        }

        // Re-check the database role. A previously issued JWT must not retain
        // administrator privileges after the account has been demoted or deleted.
        var user = await _userService.GetUserByIdAsync(userId);
        if (user is null || user.Role != UserRole.Administrator)
        {
            throw new RpcException(new Status(
                StatusCode.PermissionDenied,
                "Для управления учетными записями необходима роль администратора."));
        }

        return userId;
    }

    private static UserRole ParseRole(int role)
    {
        if (!Enum.IsDefined(typeof(UserRole), role))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Выбрана неизвестная роль учетной записи."));
        }

        return (UserRole)role;
    }

    private static ManagedUser MapUser(User user) => new()
    {
        Id = user.Id,
        Login = user.Login,
        Role = (int)user.Role
    };
}
