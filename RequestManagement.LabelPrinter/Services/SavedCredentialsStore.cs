using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RequestManagement.LabelPrinter.Services;

public sealed class SavedCredentialsStore
{
    public const int MinimumPinLength = 6;
    public const int MaximumPinLength = 12;

    private const int FormatVersion = 1;
    private const int Pbkdf2Iterations = 600_000;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int KeySize = 32;
    private const int TagSize = 16;
    private const int MaximumFileSize = 1024 * 1024;

    private static readonly byte[] AdditionalAuthenticatedData =
        Encoding.UTF8.GetBytes("RequestManagement.LabelPrinter.SavedCredentials.v1");

    private readonly string _filePath;

    public SavedCredentialsStore()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new InvalidOperationException("Не удалось определить папку локальных данных пользователя.");
        }

        _filePath = Path.Combine(
            localAppData,
            "RequestManagement",
            "LabelPrinter",
            "saved-credentials.dat");
    }

    public bool HasSavedCredentials => File.Exists(_filePath);

    public void Save(string login, string password, string pin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ValidatePin(pin);

        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("Не удалось определить папку хранения учётных данных.");

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(
            pin,
            salt,
            Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            KeySize);

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(new CredentialPayload(login, password));
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        var temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            using (var aes = new AesGcm(key, TagSize))
            {
                aes.Encrypt(nonce, plaintext, ciphertext, tag, AdditionalAuthenticatedData);
            }

            var envelope = new CredentialEnvelope(
                FormatVersion,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(tag),
                Convert.ToBase64String(ciphertext));

            var serializedEnvelope = JsonSerializer.SerializeToUtf8Bytes(envelope);

            Directory.CreateDirectory(directory);
            File.WriteAllBytes(temporaryPath, serializedEnvelope);
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(ciphertext);

            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public SavedCredentials Load(string pin)
    {
        ValidatePin(pin);

        if (!File.Exists(_filePath))
        {
            throw new FileNotFoundException("Сохранённые данные входа не найдены.", _filePath);
        }

        var fileInfo = new FileInfo(_filePath);
        if (fileInfo.Length is <= 0 or > MaximumFileSize)
        {
            throw new InvalidDataException("Файл сохранённых данных входа имеет недопустимый размер.");
        }

        CredentialEnvelope envelope;
        try
        {
            var serializedEnvelope = File.ReadAllBytes(_filePath);
            envelope = JsonSerializer.Deserialize<CredentialEnvelope>(serializedEnvelope)
                ?? throw new InvalidDataException("Файл сохранённых данных входа пуст.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Не удалось прочитать файл сохранённых данных входа.", exception);
        }

        if (envelope.Version != FormatVersion)
        {
            throw new InvalidDataException("Формат сохранённых данных входа не поддерживается.");
        }

        var salt = DecodeBase64(envelope.Salt, SaltSize, nameof(envelope.Salt));
        var nonce = DecodeBase64(envelope.Nonce, NonceSize, nameof(envelope.Nonce));
        var tag = DecodeBase64(envelope.Tag, TagSize, nameof(envelope.Tag));
        var ciphertext = DecodeBase64(envelope.Ciphertext, null, nameof(envelope.Ciphertext));

        if (ciphertext.Length == 0 || ciphertext.Length > MaximumFileSize)
        {
            throw new InvalidDataException("Зашифрованные данные входа имеют недопустимый размер.");
        }

        var key = Rfc2898DeriveBytes.Pbkdf2(
            pin,
            salt,
            Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            KeySize);

        var plaintext = new byte[ciphertext.Length];

        try
        {
            using (var aes = new AesGcm(key, TagSize))
            {
                aes.Decrypt(nonce, ciphertext, tag, plaintext, AdditionalAuthenticatedData);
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
        }
    }

    public void Delete()
    {
        if (File.Exists(_filePath))
        {
            File.Delete(_filePath);
        }
    }

    public static bool IsValidPin(string? pin) =>
        pin is { Length: >= MinimumPinLength and <= MaximumPinLength } &&
        pin.All(char.IsAsciiDigit);

    private static void ValidatePin(string pin)
    {
        if (!IsValidPin(pin))
        {
            throw new ArgumentException(
                $"PIN-код должен состоять из {MinimumPinLength}–{MaximumPinLength} цифр.",
                nameof(pin));
        }
    }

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

    private sealed record CredentialEnvelope(
        int Version,
        string Salt,
        string Nonce,
        string Tag,
        string Ciphertext);

    private sealed record CredentialPayload(string Login, string Password);
}

public sealed record SavedCredentials(string Login, string Password);
