using System.IO;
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
    private const string ChecksumAssetName = $"{ExecutableAssetName}.sha256";

    public Version CurrentVersion =>
        typeof(App).Assembly.GetName().Version is { } version
            ? new Version(version.Major, version.Minor, Math.Max(version.Build, 0))
            : new Version(1, 0, 0);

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
            var executableUrl = FindAssetUrl(assets, ExecutableAssetName);
            var checksumUrl = FindAssetUrl(assets, ChecksumAssetName);

            if (executableUrl is null || checksumUrl is null)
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
                executableUrl,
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

        var downloadPath = Path.Combine(
            Path.GetTempPath(),
            $"RequestManagement.LabelPrinter-{update.LatestVersion}-{Guid.NewGuid():N}.exe");

        try
        {
            using (var response = await httpClient.GetAsync(
                       update.DownloadUrl,
                       HttpCompletionOption.ResponseHeadersRead,
                       cancellationToken))
            {
                response.EnsureSuccessStatusCode();

                long? totalBytes = response.Content.Headers.ContentLength is > 0
                    ? response.Content.Headers.ContentLength
                    : null;

                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var destination = new FileStream(
                    downloadPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    useAsync: true);

                var buffer = new byte[81920];
                long bytesReceived = 0;

                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.Downloading,
                    bytesReceived,
                    totalBytes));

                while (true)
                {
                    var bytesRead = await source.ReadAsync(buffer.AsMemory(), cancellationToken);
                    if (bytesRead == 0)
                    {
                        break;
                    }

                    await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                    bytesReceived += bytesRead;

                    progress?.Report(new AppUpdateProgress(
                        AppUpdateStage.Downloading,
                        bytesReceived,
                        totalBytes));
                }

                await destination.FlushAsync(cancellationToken);

                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.Verifying,
                    bytesReceived,
                    totalBytes));
            }

            var checksumText = await httpClient.GetStringAsync(
                update.ChecksumUrl,
                cancellationToken);

            var expectedHashText = checksumText
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();

            if (expectedHashText is null || expectedHashText.Length != 64)
            {
                throw new InvalidDataException("Файл контрольной суммы имеет неверный формат.");
            }

            byte[] expectedHash;
            try
            {
                expectedHash = Convert.FromHexString(expectedHashText);
            }
            catch (FormatException exception)
            {
                throw new InvalidDataException("Файл контрольной суммы содержит неверный SHA-256.", exception);
            }

            await using var downloadedFile = File.OpenRead(downloadPath);
            var actualHash = await SHA256.HashDataAsync(downloadedFile, cancellationToken);

            if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
            {
                throw new InvalidDataException(
                    "Контрольная сумма обновления не совпадает. Установка отменена.");
            }

            var downloadedLength = new FileInfo(downloadPath).Length;
            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Completed,
                downloadedLength,
                downloadedLength));

            return downloadPath;
        }
        catch
        {
            if (File.Exists(downloadPath))
            {
                File.Delete(downloadPath);
            }

            throw;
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
}

public enum AppUpdateStage
{
    Downloading,
    Verifying,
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
