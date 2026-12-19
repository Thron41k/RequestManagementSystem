using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace RequestManagement.LabelPrinter.Services;

public sealed class AppUpdateService(HttpClient httpClient)
{
    private const string ReleasesApiUrl =
        "https://api.github.com/repos/Thron41k/RequestManagementSystem/releases?per_page=50";
    private const string ReleaseTagPrefix = "labelprinter-v";
    private const string ExecutableAssetName = "RequestManagement.LabelPrinter.exe";
    private const string ArchiveAssetName = "RequestManagement.LabelPrinter-win-x64.zip";
    private const string ChecksumAssetName = $"{ArchiveAssetName}.sha256";
    private const long MaximumArchiveDownloadSize = 512L * 1024 * 1024;
    private const int MaximumArchiveEntries = 1_000;
    private const long MaximumUncompressedArchiveSize = 1024L * 1024 * 1024;

    public Version CurrentVersion => ApplicationVersion.Current;

    public async Task<AppUpdateInfo?> CheckForUpdateAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.GetAsync(
            ReleasesApiUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        AppUpdateInfo? newestUpdate = null;

        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.GetBoolean() ||
                release.TryGetProperty("prerelease", out var prerelease) && prerelease.GetBoolean())
            {
                continue;
            }

            var tagName = release.TryGetProperty("tag_name", out var tag)
                ? tag.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(tagName) ||
                !tagName.StartsWith(ReleaseTagPrefix, StringComparison.OrdinalIgnoreCase) ||
                !Version.TryParse(tagName[ReleaseTagPrefix.Length..], out var releaseVersion) ||
                releaseVersion <= CurrentVersion ||
                newestUpdate is not null && releaseVersion <= newestUpdate.LatestVersion)
            {
                continue;
            }

            var assets = release.GetProperty("assets");
            var archiveUrl = FindAssetUrl(assets, ArchiveAssetName);
            var checksumUrl = FindAssetUrl(assets, ChecksumAssetName);

            if (archiveUrl is null || checksumUrl is null)
            {
                continue;
            }

            var releaseUrl = release.TryGetProperty("html_url", out var htmlUrl)
                ? htmlUrl.GetString()
                : null;

            var releaseNotes = release.TryGetProperty("body", out var body)
                ? body.GetString() ?? string.Empty
                : string.Empty;

            newestUpdate = new AppUpdateInfo(
                CurrentVersion,
                releaseVersion,
                releaseUrl ?? "https://github.com/Thron41k/RequestManagementSystem/releases",
                archiveUrl,
                checksumUrl,
                releaseNotes);
        }

        return newestUpdate;
    }

    public Task<string> DownloadAndVerifyAsync(
        AppUpdateInfo update,
        CancellationToken cancellationToken = default) =>
        DownloadAndVerifyAsync(update, progress: null, cancellationToken);

    public async Task<string> DownloadAndVerifyAsync(
        AppUpdateInfo update,
        IProgress<AppUpdateProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        var packageDirectory = Path.Combine(
            Path.GetTempPath(),
            $"RequestManagement.LabelPrinter-{update.LatestVersion}-{Guid.NewGuid():N}");
        var archivePath = Path.Combine(packageDirectory, ArchiveAssetName);
        var executablePath = Path.Combine(packageDirectory, ExecutableAssetName);

        Directory.CreateDirectory(packageDirectory);

        try
        {
            long downloadedBytes;

            using (var response = await httpClient.GetAsync(
                       update.DownloadUrl,
                       HttpCompletionOption.ResponseHeadersRead,
                       cancellationToken))
            {
                response.EnsureSuccessStatusCode();

                long? totalBytes = response.Content.Headers.ContentLength is > 0
                    ? response.Content.Headers.ContentLength
                    : null;

                if (totalBytes is > MaximumArchiveDownloadSize)
                {
                    throw new InvalidDataException("Размер ZIP-архива превышает допустимый предел 512 МБ.");
                }

                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var destination = new FileStream(
                    archivePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    useAsync: true);

                var buffer = new byte[81920];
                downloadedBytes = 0;

                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.Downloading,
                    downloadedBytes,
                    totalBytes));

                while (true)
                {
                    var bytesRead = await source.ReadAsync(buffer.AsMemory(), cancellationToken);
                    if (bytesRead == 0)
                    {
                        break;
                    }

                    downloadedBytes += bytesRead;
                    if (downloadedBytes > MaximumArchiveDownloadSize)
                    {
                        throw new InvalidDataException("Размер ZIP-архива превышает допустимый предел 512 МБ.");
                    }

                    await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);

                    progress?.Report(new AppUpdateProgress(
                        AppUpdateStage.Downloading,
                        downloadedBytes,
                        totalBytes));
                }

                await destination.FlushAsync(cancellationToken);
            }

            if (downloadedBytes == 0)
            {
                throw new InvalidDataException("Скачанный ZIP-архив обновления пуст.");
            }

            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Verifying,
                downloadedBytes,
                downloadedBytes));

            var checksumText = await httpClient.GetStringAsync(
                update.ChecksumUrl,
                cancellationToken);

            var expectedHashText = checksumText
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();

            if (expectedHashText is null || expectedHashText.Length != 64)
            {
                throw new InvalidDataException("Файл контрольной суммы ZIP-архива имеет неверный формат.");
            }

            byte[] expectedHash;
            try
            {
                expectedHash = Convert.FromHexString(expectedHashText);
            }
            catch (FormatException exception)
            {
                throw new InvalidDataException(
                    "Файл контрольной суммы ZIP-архива содержит неверный SHA-256.",
                    exception);
            }

            await using (var downloadedArchive = File.OpenRead(archivePath))
            {
                var actualHash = await SHA256.HashDataAsync(downloadedArchive, cancellationToken);

                if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
                {
                    throw new InvalidDataException(
                        "Контрольная сумма ZIP-архива не совпадает. Установка отменена.");
                }
            }

            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Extracting,
                downloadedBytes,
                downloadedBytes));

            ExtractAndValidateArchive(archivePath, packageDirectory, executablePath);

            var extractedLength = new FileInfo(executablePath).Length;
            if (extractedLength < 1_000_000)
            {
                throw new InvalidDataException(
                    $"Размер исполняемого файла в архиве слишком мал: {extractedLength} байт.");
            }

            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Completed,
                downloadedBytes,
                downloadedBytes));

            return executablePath;
        }
        catch
        {
            TryDeleteDirectory(packageDirectory);
            throw;
        }
    }

    private static void ExtractAndValidateArchive(
        string archivePath,
        string destinationDirectory,
        string executablePath)
    {
        using (var archive = ZipFile.OpenRead(archivePath))
        {
            if (archive.Entries.Count is 0 or > MaximumArchiveEntries)
            {
                throw new InvalidDataException("ZIP-архив содержит недопустимое количество файлов.");
            }

            long totalUncompressedSize = 0;
            var executableCount = 0;

            foreach (var entry in archive.Entries)
            {
                var normalizedPath = entry.FullName.Replace('\\', '/');
                var pathSegments = normalizedPath.Split('/');

                if (string.IsNullOrWhiteSpace(normalizedPath) ||
                    Path.IsPathRooted(entry.FullName) ||
                    normalizedPath.StartsWith("/", StringComparison.Ordinal) ||
                    normalizedPath.Contains(':') ||
                    pathSegments.Any(segment => segment is "." or ".."))
                {
                    throw new InvalidDataException("ZIP-архив содержит небезопасный путь к файлу.");
                }

                var unixFileType = (entry.ExternalAttributes >> 16) & 0xF000;
                if (unixFileType == 0xA000)
                {
                    throw new InvalidDataException("ZIP-архив содержит символическую ссылку.");
                }

                totalUncompressedSize = checked(totalUncompressedSize + entry.Length);
                if (totalUncompressedSize > MaximumUncompressedArchiveSize)
                {
                    throw new InvalidDataException("Распакованный размер ZIP-архива превышает допустимый предел.");
                }

                if (string.Equals(entry.FullName, Path.GetFileName(executablePath), StringComparison.OrdinalIgnoreCase))
                {
                    executableCount++;
                }
            }

            if (executableCount != 1)
            {
                throw new InvalidDataException(
                    $"В ZIP-архиве должен находиться ровно один файл {Path.GetFileName(executablePath)} в корне архива.");
            }
        }

        ZipFile.ExtractToDirectory(archivePath, destinationDirectory, overwriteFiles: false);

        if (!File.Exists(executablePath))
        {
            throw new InvalidDataException(
                $"После распаковки не найден файл {Path.GetFileName(executablePath)}.");
        }
    }

    private static string? FindAssetUrl(JsonElement assets, string assetName)
    {
        foreach (var asset in assets.EnumerateArray())
        {
            if (!asset.TryGetProperty("name", out var name) ||
                !string.Equals(name.GetString(), assetName, StringComparison.Ordinal))
            {
                continue;
            }

            if (!asset.TryGetProperty("browser_download_url", out var url) ||
                !Uri.TryCreate(url.GetString(), UriKind.Absolute, out var assetUri) ||
                assetUri.Scheme != Uri.UriSchemeHttps ||
                assetUri.Host is not ("github.com" or "objects.githubusercontent.com" or "release-assets.githubusercontent.com"))
            {
                return null;
            }

            return assetUri.AbsoluteUri;
        }

        return null;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Cleanup must not hide the original download or extraction error.
        }
    }
}

public enum AppUpdateStage
{
    Downloading,
    Verifying,
    Extracting,
    Completed
}

public sealed record AppUpdateProgress(
    AppUpdateStage Stage,
    long BytesReceived,
    long? TotalBytes);

public sealed record AppUpdateInfo(
    Version CurrentVersion,
    Version LatestVersion,
    string ReleaseUrl,
    string DownloadUrl,
    string ChecksumUrl,
    string ReleaseNotes);
