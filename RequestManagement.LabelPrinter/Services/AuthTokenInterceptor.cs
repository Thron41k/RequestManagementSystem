using Grpc.Core;
using Grpc.Core.Interceptors;
using RequestManagement.Server.Controllers;

namespace RequestManagement.LabelPrinter.Services;

/// <summary>
/// Adds bearer authorization to protected requests. When the access token
/// expires, rotates the refresh token and retries the failed request once.
/// </summary>
public sealed class AuthTokenInterceptor(
    AuthTokenStore tokenStore,
    AuthService.AuthServiceClient authClient) : Interceptor
{
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var initialTokens = tokenStore.GetSnapshot();
        var activeCall = continuation(request, WithAccessToken(context, initialTokens.AccessToken));
        var responseTask = ExecuteAsync();

        return new AsyncUnaryCall<TResponse>(
            responseTask,
            GetResponseHeadersAsync(),
            () => activeCall.GetStatus(),
            () => activeCall.GetTrailers(),
            () => activeCall.Dispose());

        async Task<TResponse> ExecuteAsync()
        {
            try
            {
                return await activeCall.ResponseAsync.ConfigureAwait(false);
            }
            catch (RpcException exception)
                when (exception.StatusCode == StatusCode.Unauthenticated &&
                      !string.IsNullOrWhiteSpace(initialTokens.RefreshToken))
            {
                activeCall.Dispose();

                await RefreshIfNeededAsync(
                    initialTokens.AccessToken,
                    context.Options.CancellationToken).ConfigureAwait(false);

                var refreshedTokens = tokenStore.GetSnapshot();
                if (string.IsNullOrWhiteSpace(refreshedTokens.AccessToken))
                {
                    throw new RpcException(new Status(
                        StatusCode.Unauthenticated,
                        "The session has expired. Please sign in again."));
                }

                activeCall = continuation(
                    request,
                    WithAccessToken(context, refreshedTokens.AccessToken));

                return await activeCall.ResponseAsync.ConfigureAwait(false);
            }
        }

        async Task<Metadata> GetResponseHeadersAsync()
        {
            await responseTask.ConfigureAwait(false);
            return await activeCall.ResponseHeadersAsync.ConfigureAwait(false);
        }
    }

    private async Task RefreshIfNeededAsync(string failedAccessToken, CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var currentTokens = tokenStore.GetSnapshot();

            if (!string.IsNullOrWhiteSpace(currentTokens.AccessToken) &&
                !string.Equals(currentTokens.AccessToken, failedAccessToken, StringComparison.Ordinal))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(currentTokens.RefreshToken))
            {
                tokenStore.Clear();
                throw new RpcException(new Status(
                    StatusCode.Unauthenticated,
                    "The refresh token is missing. Please sign in again."));
            }

            try
            {
                var response = await authClient.RefreshTokenAsync(
                    new RefreshTokenRequest { Token = currentTokens.RefreshToken },
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                if (response.UserId <= 0 ||
                    string.IsNullOrWhiteSpace(response.Token) ||
                    string.IsNullOrWhiteSpace(response.RefreshToken))
                {
                    tokenStore.Clear();
                    throw new RpcException(new Status(
                        StatusCode.Unauthenticated,
                        "The refresh token was rejected. Please sign in again."));
                }

                tokenStore.SetTokens(
                    response.Token,
                    response.RefreshToken,
                    (RequestManagement.Common.Models.Enums.UserRole)response.Role);
            }
            catch (RpcException exception) when (
                exception.StatusCode is StatusCode.Unauthenticated or StatusCode.PermissionDenied)
            {
                tokenStore.Clear();
                throw;
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static ClientInterceptorContext<TRequest, TResponse> WithAccessToken<TRequest, TResponse>(
        ClientInterceptorContext<TRequest, TResponse> context,
        string accessToken)
        where TRequest : class
        where TResponse : class
    {
        var headers = new Metadata();
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            headers.Add("authorization", $"Bearer {accessToken}");
        }

        return new ClientInterceptorContext<TRequest, TResponse>(
            context.Method,
            context.Host,
            context.Options.WithHeaders(headers));
    }
}
