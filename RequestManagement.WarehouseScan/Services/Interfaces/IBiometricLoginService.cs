namespace RequestManagement.WarehouseScan.Services.Interfaces;

public interface IBiometricLoginService
{
    bool IsAvailable { get; }

    IReadOnlyList<BiometricAccount> GetAccounts();

    Task SaveCredentialsAsync(string login, string password);

    Task<BiometricCredentials> AuthenticateAsync(Guid accountId);

    void RemoveAccount(Guid accountId);
}

public sealed record BiometricAccount(Guid Id, string Login);

public sealed record BiometricCredentials(string Login, string Password);
