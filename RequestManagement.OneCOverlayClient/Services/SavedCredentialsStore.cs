using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OneCOverlayClient.Services;

public sealed class SavedCredentialsStore
{
    public const int MinimumPinLength = 6;
    public const int MaximumPinLength = 12;
    public const int MaximumAccountNameLength = 50;

    private const int FormatVersion = 2;
    private const int LegacyFormatVersion = 1;
    private const int Pbkdf2Iterations = 600_000;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int KeySize = 32;
    private const int TagSize = 16;
    private const int MaximumAccounts = 50;
    private const int MaximumFileSize = 2 * 1024 * 1024;

    private static readonly Guid LegacyAccountId =
        Guid.Parse("00000000-0000-0000-0000-000000000001");

    // The format and storage path are shared with LabelPrinter so saved profiles
    // can be unlocked by either desktop application.
    private static readonly byte[] LegacyAdditionalAuthenticatedData =
        Encoding.UTF8.GetBytes("RequestManagement.LabelPrinter.SavedCredentials.v1");

    private readonly string _filePath;

    public SavedCredentialsStore()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new InvalidOperationException("Не удалось определить папку локальных данных пользователя.");
        }

        _filePath = Path.Combine(localAppData, "RequestManagement", "LabelPrinter", "saved-credentials.dat");
    }

    public bool HasSavedCredentials => File.Exists(_filePath);

    public IReadOnlyList<SavedAccountInfo> GetAccounts() =>
        ReadCollection()
            .OrderBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(account => new SavedAccountInfo(account.Id, account.Name))
            .ToArray();

    public SavedAccountInfo? FindByName(string name)
    {
        var normalizedName = NormalizeAccountName(name);
        return GetAccounts().FirstOrDefault(account =>
            string.Equals(account.Name, normalizedName, StringComparison.OrdinalIgnoreCase));
    }

    public void Save(string accountName, string login, string password, string pin, Guid? replaceAccountId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ValidatePin(pin);

        var normalizedName = NormalizeAccountName(accountName);
        var accounts = ReadCollection();
        var existingIndex = replaceAccountId.HasValue
            ? accounts.FindIndex(account => account.Id == replaceAccountId.Value)
            : -1;

        if (replaceAccountId.HasValue && existingIndex < 0)
        {
            throw new InvalidOperationException("Учётная запись, которую требуется заменить, не найдена.");
        }

        if (accounts.Any(account =>
                account.Id != replaceAccountId &&
                string.Equals(account.Name, normalizedName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Учётная запись с таким названием уже существует.");
        }

        if (!replaceAccountId.HasValue && accounts.Count >= MaximumAccounts)
        {
            throw new InvalidOperationException(
                $"Нельзя сохранить больше {MaximumAccounts} учётных записей на одном компьютере.");
        }

        var id = replaceAccountId ?? Guid.NewGuid();
        var encryptedAccount = EncryptAccount(id, normalizedName, login, password, pin);

        if (existingIndex >= 0)
        {
            accounts[existingIndex] = encryptedAccount;
        }
        else
        {
            accounts.Add(encryptedAccount);
        }

        WriteCollection(accounts);
    }

    public SavedCredentials Load(Guid accountId, string pin)
    {
        ValidatePin(pin);

        var account = ReadCollection().FirstOrDefault(item => item.Id == accountId)
            ?? throw new FileNotFoundException("Выбранная учётная запись не найдена.");

        var salt = DecodeBase64(account.Salt, SaltSize, nameof(account.Salt));
        var nonce = DecodeBase64(account.Nonce, NonceSize, nameof(account.Nonce));
        var tag = DecodeBase64(account.Tag, TagSize, nameof(account.Tag));
        var ciphertext = DecodeBase64(account.Ciphertext, null, nameof(account.Ciphertext));

        if (ciphertext.Length is <= 0 or > MaximumFileSize)
        {
            throw new InvalidDataException("Зашифрованные данные входа имеют недопустимый размер.");
        }

        var key = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, KeySize);
        var plaintext = new byte[ciphertext.Length];
        var associatedData = account.EncryptionVersion == LegacyFormatVersion
            ? LegacyAdditionalAuthenticatedData
            : CreateAdditionalAuthenticatedData(account.Id, account.Name);

        try
        {
            using (var aes = new AesGcm(key, TagSize))
            {
                aes.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
            }

            var payload = JsonSerializer.Deserialize<CredentialPayload>(plaintext);
            if (payload is null ||
                string.IsNullOrWhiteSpace(payload.Login) ||
                string.IsNullOrEmpty(payload.Password))
            {
                throw new InvalidDataException("Сохранённая пара логина и пароля повреждена.");
            }

            return new SavedCredentials(payload.Login, payload.Password);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Не удалось прочитать расшифрованные данные входа.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);

            if (account.EncryptionVersion != LegacyFormatVersion)
            {
                CryptographicOperations.ZeroMemory(associatedData);
            }
        }
    }

    public void Delete(Guid accountId)
    {
        var accounts = ReadCollection();
        var removedCount = accounts.RemoveAll(account => account.Id == accountId);

        if (removedCount == 0)
        {
            return;
        }

        if (accounts.Count == 0)
        {
            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }

            return;
        }

        WriteCollection(accounts);
    }

    public static bool IsValidPin(string? pin) =>
        pin is { Length: >= MinimumPinLength and <= MaximumPinLength } &&
        pin.All(char.IsAsciiDigit);

    public static bool IsValidAccountName(string? accountName) =>
        accountName is { Length: > 0 and <= MaximumAccountNameLength } &&
        !string.IsNullOrWhiteSpace(accountName) &&
        !accountName.Any(char.IsControl);

    private List<CredentialEntryEnvelope> ReadCollection()
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        var fileInfo = new FileInfo(_filePath);
        if (fileInfo.Length is <= 0 or > MaximumFileSize)
        {
            throw new InvalidDataException("Файл сохранённых данных входа имеет недопустимый размер.");
        }

        try
        {
            var serialized = File.ReadAllBytes(_filePath);
            using var document = JsonDocument.Parse(serialized);
            if (!document.RootElement.TryGetProperty("Version", out var versionElement) ||
                !versionElement.TryGetInt32(out var version))
            {
                throw new InvalidDataException("Не удалось определить версию файла сохранённых данных.");
            }

            if (version == LegacyFormatVersion)
            {
                var legacy = JsonSerializer.Deserialize<CredentialEnvelope>(serialized)
                    ?? throw new InvalidDataException("Файл сохранённых данных входа пуст.");

                ValidateLegacyEnvelope(legacy);

                // Оборачиваем старую запись в новую коллекцию без расшифровки.
                // Она продолжает использовать прежний PIN и исходный формат AES-GCM.
                return
                [
                    new CredentialEntryEnvelope(
                        LegacyAccountId,
                        "Старая учётная запись",
                        LegacyFormatVersion,
                        legacy.Salt,
                        legacy.Nonce,
                        legacy.Tag,
                        legacy.Ciphertext)
                ];
            }

            if (version != FormatVersion)
            {
                throw new InvalidDataException("Формат сохранённых данных входа не поддерживается.");
            }

            var collection = JsonSerializer.Deserialize<CredentialCollectionEnvelope>(serialized)
                ?? throw new InvalidDataException("Файл сохранённых учётных записей пуст.");

            if (collection.Accounts is null || collection.Accounts.Count > MaximumAccounts)
            {
                throw new InvalidDataException("Количество сохранённых учётных записей недопустимо.");
            }

            var ids = new HashSet<Guid>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var account in collection.Accounts)
            {
                ValidateAccountEnvelope(account);

                if (!ids.Add(account.Id) || !names.Add(account.Name))
                {
                    throw new InvalidDataException("В файле обнаружены повторяющиеся учётные записи.");
                }
            }

            return collection.Accounts;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Не удалось прочитать файл сохранённых учётных записей.", exception);
        }
    }

    private static void ValidateLegacyEnvelope(CredentialEnvelope envelope)
    {
        if (envelope.Version != LegacyFormatVersion ||
            string.IsNullOrWhiteSpace(envelope.Salt) ||
            string.IsNullOrWhiteSpace(envelope.Nonce) ||
            string.IsNullOrWhiteSpace(envelope.Tag) ||
            string.IsNullOrWhiteSpace(envelope.Ciphertext))
        {
            throw new InvalidDataException("Старая запись сохранённых данных имеет неверный формат.");
        }
    }

    private static void ValidateAccountEnvelope(CredentialEntryEnvelope? account)
    {
        if (account is null ||
            account.Id == Guid.Empty ||
            !IsValidAccountName(account.Name) ||
            account.EncryptionVersion is not (LegacyFormatVersion or FormatVersion) ||
            string.IsNullOrWhiteSpace(account.Salt) ||
            string.IsNullOrWhiteSpace(account.Nonce) ||
            string.IsNullOrWhiteSpace(account.Tag) ||
            string.IsNullOrWhiteSpace(account.Ciphertext))
        {
            throw new InvalidDataException("Одна из сохранённых учётных записей имеет неверный формат.");
        }
    }

    private static string NormalizeAccountName(string accountName)
    {
        ArgumentNullException.ThrowIfNull(accountName);

        var normalizedName = accountName.Trim();
        if (!IsValidAccountName(normalizedName))
        {
            throw new ArgumentException(
                $"Название учётной записи должно содержать от 1 до {MaximumAccountNameLength} символов.",
                nameof(accountName));
        }

        return normalizedName;
    }

    private static CredentialEntryEnvelope EncryptAccount(
        Guid id,
        string accountName,
        string login,
        string password,
        string pin)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, KeySize);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(new CredentialPayload(login, password));
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        var associatedData = CreateAdditionalAuthenticatedData(id, accountName);

        try
        {
            using (var aes = new AesGcm(key, TagSize))
            {
                aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
            }

            return new CredentialEntryEnvelope(
                id,
                accountName,
                FormatVersion,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(tag),
                Convert.ToBase64String(ciphertext));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(ciphertext);
            CryptographicOperations.ZeroMemory(associatedData);
        }
    }

    private void WriteCollection(List<CredentialEntryEnvelope> accounts)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("Не удалось определить папку хранения учётных данных.");

        var serialized = JsonSerializer.SerializeToUtf8Bytes(
            new CredentialCollectionEnvelope(FormatVersion, accounts));

        if (serialized.Length > MaximumFileSize)
        {
            throw new InvalidOperationException("Размер файла сохранённых учётных записей превышает допустимый предел.");
        }

        var temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(temporaryPath, serialized);
            File.Move(temporaryPath, _filePath, overwrite: true);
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

    private static byte[] CreateAdditionalAuthenticatedData(Guid id, string accountName) =>
        Encoding.UTF8.GetBytes($"RequestManagement.LabelPrinter.SavedCredentials.v2|{id:N}|{accountName}");

    private static byte[] DecodeBase64(string? value, int? expectedLength, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException($"Поле {fieldName} отсутствует.");
        }

        try
        {
            var bytes = Convert.FromBase64String(value);
            if (expectedLength.HasValue && bytes.Length != expectedLength.Value)
            {
                throw new InvalidDataException($"Поле {fieldName} имеет недопустимый размер.");
            }

            return bytes;
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException($"Поле {fieldName} имеет неверный формат.", exception);
        }
    }

    private static void ValidatePin(string pin)
    {
        if (!IsValidPin(pin))
        {
            throw new ArgumentException(
                $"PIN-код должен состоять из {MinimumPinLength}–{MaximumPinLength} цифр.",
                nameof(pin));
        }
    }

    private sealed record CredentialEnvelope(int Version, string Salt, string Nonce, string Tag, string Ciphertext);

    private sealed record CredentialCollectionEnvelope(
        int Version,
        List<CredentialEntryEnvelope> Accounts);

    private sealed record CredentialEntryEnvelope(
        Guid Id,
        string Name,
        int EncryptionVersion,
        string Salt,
        string Nonce,
        string Tag,
        string Ciphertext);

    private sealed record CredentialPayload(string Login, string Password);
}

public sealed record SavedAccountInfo(Guid Id, string Name);

public sealed record SavedCredentials(string Login, string Password);
