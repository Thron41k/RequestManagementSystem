using System.Security.Cryptography;
using System.Text.Json;
using Android.OS;
using Android.Security.Keystore;
using AndroidX.Biometric;
using AndroidX.Core.Content;
using AndroidX.Fragment.App;
using Java.Interop;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using RequestManagement.WarehouseScan.Services.Interfaces;

namespace RequestManagement.WarehouseScan.Platforms.Android.Services;

/// <summary>
/// Stores login credentials encrypted by an Android Keystore key that requires
/// a strong biometric for every cryptographic operation.
/// </summary>
public sealed class AndroidBiometricLoginService : IBiometricLoginService
{
    private const int VaultVersion = 1;
    private const int MaximumVaultSize = 256 * 1024;
    private const int MaximumSavedAccounts = 20;
    private const int AuthenticationTagSizeBits = 128;
    private const int StrongBiometricAuthenticator = 0x000F;
    private const int ErrorCanceled = 5;
    private const int ErrorUserCanceled = 10;
    private const int ErrorNegativeButton = 13;

    private const string KeyAlias = "request-management.warehouse-scan.biometric-login.v1";
    private const string KeyStoreProvider = "AndroidKeyStore";
    private const string CipherTransformation = "AES/GCM/NoPadding";

    private readonly string _vaultPath =
        Path.Combine(FileSystem.AppDataDirectory, "biometric-login-vault.json");

    private BiometricPrompt? _activePrompt;

    public bool IsAvailable
    {
        get
        {
            try
            {
                return Platform.CurrentActivity is FragmentActivity activity &&
                       BiometricManager.From(activity).CanAuthenticate(StrongBiometricAuthenticator) == 0;
            }
            catch
            {
                return false;
            }
        }
    }

    public IReadOnlyList<BiometricAccount> GetAccounts()
    {
        return ReadVault().Accounts
            .OrderBy(account => account.Login, StringComparer.CurrentCultureIgnoreCase)
            .Select(account => new BiometricAccount(account.Id, account.Login))
            .ToArray();
    }

    public async Task SaveCredentialsAsync(string login, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        login = login.Trim();
        if (login.Length > 100 || login.Any(char.IsControl))
        {
            throw new ArgumentException("Логин имеет недопустимый формат.", nameof(login));
        }

        var vault = ReadVault();
        var existingAccount = vault.Accounts.FirstOrDefault(account =>
            string.Equals(account.Login, login, StringComparison.OrdinalIgnoreCase));
        if (existingAccount is null && vault.Accounts.Count >= MaximumSavedAccounts)
        {
            throw new InvalidOperationException(
                $"Нельзя сохранить больше {MaximumSavedAccounts} учётных записей на одном устройстве.");
        }

        var accountId = existingAccount?.Id ?? Guid.NewGuid();

        if (vault.Accounts.Count > 0 && !OpenKeyStore().ContainsAlias(KeyAlias))
        {
            // If app data was restored without its Android Keystore key, old entries
            // are unrecoverable and must not be presented as working accounts.
            ResetVaultAndKey();
            vault = new CredentialVault(VaultVersion, []);
        }

        ISecretKey key;
        try
        {
            key = GetOrCreateKey();
        }
        catch (Exception exception) when (IsPermanentlyInvalidatedKey(exception))
        {
            ResetVaultAndKey();
            vault = new CredentialVault(VaultVersion, []);
            key = GetOrCreateKey();
        }

        var cipher = CreateCipher();

        try
        {
            cipher.Init(Javax.Crypto.CipherMode.EncryptMode, key);
        }
        catch (Exception exception) when (IsPermanentlyInvalidatedKey(exception))
        {
            // A biometric enrollment change invalidates the old key by design.
            // Old entries cannot be recovered, so reset them before creating a new key.
            ResetVaultAndKey();
            vault = new CredentialVault(VaultVersion, []);
            key = GetOrCreateKey();
            cipher = CreateCipher();
            cipher.Init(Javax.Crypto.CipherMode.EncryptMode, key);
        }

        var initializationVector = cipher.GetIV()
            ?? throw new InvalidOperationException("Android Keystore не вернул вектор инициализации.");

        var payload = JsonSerializer.SerializeToUtf8Bytes(new CredentialPayload(login, password));

        try
        {
            var authorizedCipher = await AuthenticateCipherAsync(
                cipher,
                "Включить быстрый вход",
                $"Подтвердите сохранение входа для {login}");

            var encryptedPayload = authorizedCipher.DoFinal(payload);
            try
            {
                vault.Accounts.RemoveAll(account =>
                    string.Equals(account.Login, login, StringComparison.OrdinalIgnoreCase));

                vault.Accounts.Add(new CredentialEntry(
                    accountId,
                    login,
                    Convert.ToBase64String(initializationVector),
                    Convert.ToBase64String(encryptedPayload)));

                WriteVault(vault);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(encryptedPayload);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    public async Task<BiometricCredentials> AuthenticateAsync(Guid accountId)
    {
        var vault = ReadVault();
        var account = vault.Accounts.FirstOrDefault(item => item.Id == accountId)
            ?? throw new InvalidOperationException("Сохранённая учётная запись не найдена.");

        var initializationVector = Convert.FromBase64String(account.InitializationVector);
        var encryptedPayload = Convert.FromBase64String(account.EncryptedPayload);

        try
        {
            if (!OpenKeyStore().ContainsAlias(KeyAlias))
            {
                // Keep the account entry visible. Once the user signs in with a password
                // and re-enables biometric login, SaveCredentialsAsync replaces the
                // orphaned vault and creates a new Keystore key.
                throw new InvalidOperationException(
                    "Запись быстрого входа сохранена, но ключ шифрования отсутствует в Android Keystore. " +
                    "Сохранённые данные нельзя расшифровать. Войдите по логину и паролю и включите быстрый вход заново.");
            }

            ISecretKey key;
            try
            {
                key = GetExistingKey();
            }
            catch (Exception exception) when (IsPermanentlyInvalidatedKey(exception))
            {
                ResetVaultAndKey();
                throw new InvalidOperationException(
                    "Биометрия устройства изменилась. Войдите по логину и паролю, чтобы настроить быстрый вход заново.",
                    exception);
            }

            var cipher = CreateCipher();

            try
            {
                cipher.Init(
                    Javax.Crypto.CipherMode.DecryptMode,
                    key,
                    new GCMParameterSpec(AuthenticationTagSizeBits, initializationVector));
            }
            catch (Exception exception) when (IsPermanentlyInvalidatedKey(exception))
            {
                ResetVaultAndKey();
                throw new InvalidOperationException(
                    "Биометрия устройства изменилась. Войдите по логину и паролю, чтобы настроить быстрый вход заново.",
                    exception);
            }

            var authorizedCipher = await AuthenticateCipherAsync(
                cipher,
                "Вход в WarehouseScan",
                $"Подтвердите вход для {account.Login}");

            var payload = authorizedCipher.DoFinal(encryptedPayload);
            try
            {
                var credentials = JsonSerializer.Deserialize<CredentialPayload>(payload)
                    ?? throw new InvalidDataException("Сохранённые данные входа повреждены.");

                if (!string.Equals(credentials.Login, account.Login, StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrEmpty(credentials.Password))
                {
                    throw new InvalidDataException("Сохранённые данные входа не прошли проверку.");
                }

                return new BiometricCredentials(credentials.Login, credentials.Password);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(payload);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(initializationVector);
            CryptographicOperations.ZeroMemory(encryptedPayload);
        }
    }

    public void RemoveAccount(Guid accountId)
    {
        var vault = ReadVault();
        var removed = vault.Accounts.RemoveAll(account => account.Id == accountId);

        if (removed == 0)
        {
            return;
        }

        if (vault.Accounts.Count == 0)
        {
            ResetVaultAndKey();
            return;
        }

        WriteVault(vault);
    }

    private async Task<Cipher> AuthenticateCipherAsync(
        Cipher cipher,
        string title,
        string subtitle)
    {
        if (Platform.CurrentActivity is not FragmentActivity activity ||
            activity.IsFinishing ||
            activity.IsDestroyed)
        {
            throw new InvalidOperationException("Не удалось открыть системное окно биометрической авторизации.");
        }

        if (BiometricManager.From(activity).CanAuthenticate(StrongBiometricAuthenticator) != 0)
        {
            throw new InvalidOperationException(
                "На устройстве недоступна биометрия высокого уровня защиты. Используйте обычный вход.");
        }

        if (_activePrompt is not null)
        {
            throw new InvalidOperationException("Биометрическая проверка уже выполняется.");
        }

        var completion = new TaskCompletionSource<Cipher>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var callback = new PromptCallback(completion);
        var prompt = new BiometricPrompt(
            activity,
            ContextCompat.GetMainExecutor(activity),
            callback);

        var promptInfo = new BiometricPrompt.PromptInfo.Builder()
            .SetTitle(title)
            .SetSubtitle(subtitle)
            .SetAllowedAuthenticators(StrongBiometricAuthenticator)
            .SetNegativeButtonText("Отмена")
            .Build();

        _activePrompt = prompt;
        try
        {
            prompt.Authenticate(promptInfo, new BiometricPrompt.CryptoObject(cipher));
            return await completion.Task;
        }
        finally
        {
            _activePrompt = null;
        }
    }

    private static ISecretKey GetOrCreateKey()
    {
        var keyStore = OpenKeyStore();
        var existingKey = keyStore.GetKey(KeyAlias, null);
        if (existingKey is not null)
        {
            // KeyStore.GetKey is declared as Java.Security.IKey. A normal C# "as"
            // does not reliably materialize Java interface wrappers; JavaCast does.
            return existingKey.JavaCast<ISecretKey>()
                ?? throw new InvalidOperationException(
                    $"Ключ Android Keystore «{KeyAlias}» не является симметричным секретным ключом.");
        }

        if (keyStore.ContainsAlias(KeyAlias))
        {
            throw new InvalidOperationException(
                $"Запись «{KeyAlias}» существует в Android Keystore, но не содержит доступного ключа.");
        }

        var builder = new KeyGenParameterSpec.Builder(
                KeyAlias,
                KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes("GCM")
            .SetEncryptionPaddings("NoPadding")
            .SetRandomizedEncryptionRequired(true)
            .SetUserAuthenticationRequired(true)
            .SetInvalidatedByBiometricEnrollment(true);

        if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
        {
            builder.SetUserAuthenticationParameters(0, StrongBiometricAuthenticator);
        }
        else
        {
            builder.SetUserAuthenticationValidityDurationSeconds(-1);
        }

        var generator = KeyGenerator.GetInstance("AES", KeyStoreProvider)
            ?? throw new InvalidOperationException("Не удалось создать генератор ключей Android Keystore.");
        generator.Init(builder.Build());

        return generator.GenerateKey()
            ?? throw new InvalidOperationException("Android Keystore не создал ключ шифрования.");
    }

    private static ISecretKey GetExistingKey()
    {
        var keyStore = OpenKeyStore();
        var key = keyStore.GetKey(KeyAlias, null);

        if (key is null)
        {
            var reason = keyStore.ContainsAlias(KeyAlias)
                ? "Запись найдена, но Android Keystore не вернул ключ."
                : "Запись отсутствует.";

            throw new InvalidOperationException(
                $"Не удалось получить ключ быстрого входа. {reason} " +
                "Войдите по логину и паролю, чтобы включить биометрию заново.");
        }

        // GetKey returns IKey; use JNI-aware casting for the Java SecretKey interface.
        return key.JavaCast<ISecretKey>()
            ?? throw new InvalidOperationException(
                $"Ключ «{KeyAlias}» в Android Keystore имеет неподдерживаемый тип.");
    }

    private static Cipher CreateCipher() =>
        Cipher.GetInstance(CipherTransformation)
        ?? throw new InvalidOperationException("Не удалось создать AES/GCM шифратор.");

    private static KeyStore OpenKeyStore()
    {
        var keyStore = KeyStore.GetInstance(KeyStoreProvider)
            ?? throw new InvalidOperationException("Android Keystore недоступен.");
        keyStore.Load((System.IO.Stream?)null, null);
        return keyStore;
    }

    private CredentialVault ReadVault()
    {
        if (!File.Exists(_vaultPath))
        {
            return new CredentialVault(VaultVersion, []);
        }

        var fileInfo = new FileInfo(_vaultPath);
        if (fileInfo.Length is <= 0 or > MaximumVaultSize)
        {
            throw new InvalidDataException("Файл быстрого входа имеет недопустимый размер.");
        }

        var serialized = File.ReadAllBytes(_vaultPath);
        try
        {
            var vault = JsonSerializer.Deserialize<CredentialVault>(serialized)
                ?? throw new InvalidDataException("Файл быстрого входа пуст.");

            if (vault.Version != VaultVersion || vault.Accounts is null || vault.Accounts.Count > MaximumSavedAccounts)
            {
                throw new InvalidDataException("Формат файла быстрого входа не поддерживается.");
            }

            foreach (var account in vault.Accounts)
            {
                if (account.Id == Guid.Empty ||
                    string.IsNullOrWhiteSpace(account.Login) ||
                    string.IsNullOrWhiteSpace(account.InitializationVector) ||
                    string.IsNullOrWhiteSpace(account.EncryptedPayload))
                {
                    throw new InvalidDataException("Файл содержит некорректную учётную запись.");
                }
            }

            return vault;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Не удалось прочитать файл быстрого входа.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(serialized);
        }
    }

    private void WriteVault(CredentialVault vault)
    {
        var serialized = JsonSerializer.SerializeToUtf8Bytes(vault);
        if (serialized.Length > MaximumVaultSize)
        {
            CryptographicOperations.ZeroMemory(serialized);
            throw new InvalidOperationException("Размер файла быстрого входа превысил допустимый предел.");
        }

        var temporaryPath = _vaultPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_vaultPath)!);
            File.WriteAllBytes(temporaryPath, serialized);
            File.Move(temporaryPath, _vaultPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(serialized);

            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private void ResetVaultAndKey()
    {
        if (File.Exists(_vaultPath))
        {
            File.Delete(_vaultPath);
        }

        var keyStore = OpenKeyStore();
        if (keyStore.ContainsAlias(KeyAlias))
        {
            keyStore.DeleteEntry(KeyAlias);
        }
    }

    private static bool IsPermanentlyInvalidatedKey(Exception exception)
    {
        var message = exception.ToString();
        return message.Contains("KeyPermanentlyInvalidatedException", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("UnrecoverableKeyException", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record CredentialVault(int Version, List<CredentialEntry> Accounts);

    private sealed record CredentialEntry(
        Guid Id,
        string Login,
        string InitializationVector,
        string EncryptedPayload);

    private sealed record CredentialPayload(string Login, string Password);

    private sealed class PromptCallback(TaskCompletionSource<Cipher> completion)
        : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult result)
        {
            var authenticatedCipher = result.CryptoObject?.Cipher;
            if (authenticatedCipher is null)
            {
                completion.TrySetException(
                    new InvalidOperationException("Биометрия не вернула подтверждённую криптографическую операцию."));
                return;
            }

            completion.TrySetResult(authenticatedCipher);
        }

        public override void OnAuthenticationError(int errorCode, Java.Lang.ICharSequence errorString)
        {
            if (errorCode is ErrorCanceled or ErrorUserCanceled or ErrorNegativeButton)
            {
                completion.TrySetCanceled();
                return;
            }

            completion.TrySetException(
                new InvalidOperationException(errorString?.ToString() ?? "Биометрическая авторизация не выполнена."));
        }
    }
}
