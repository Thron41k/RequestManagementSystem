using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RequestManagement.LabelPrinter.Services;

public sealed class AppUpdateService(HttpClient httpClient)
{
    private const string ReleasesApiUrl =
        "https://api.github.com/repos/Thron41k/RequestManagementSystem/releases?per_page=100";
    private const string ReleaseTagPrefix = "labelprinter-v";
    private const string ManifestAssetName = "RequestManagement.LabelPrinter-update-manifest.json";
    private const string DeltaArchiveAssetName = "RequestManagement.LabelPrinter-win-x64-delta.zip";
    private const string FullArchiveAssetName = "RequestManagement.LabelPrinter-win-x64-full.zip";

    private const long MaximumArchiveSize = 1024L * 1024 * 1024;
    private const long MaximumUncompressedSize = 2L * 1024 * 1024 * 1024;
    private const int MaximumArchiveEntries = 2_000;
    private const int MaximumManifestFiles = 2_000;

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public Version CurrentVersion => ApplicationVersion.Current;

    private static string ReleaseCachePath
    {
        get
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Path.GetTempPath();
            }

            return Path.Combine(
                localAppData,
                "RequestManagement",
                "LabelPrinter",
                "release-metadata-cache.json");
        }
    }

    private async Task<string> GetReleaseMetadataAsync(CancellationToken cancellationToken)
    {
        ReleaseMetadataCache? cache = null;
        try
        {
            var cachePath = ReleaseCachePath;
            if (File.Exists(cachePath))
            {
                var cacheInfo = new FileInfo(cachePath);
                if (cacheInfo.Length is > 0 and <= 6 * 1024 * 1024)
                {
                    var cacheJson = await File.ReadAllTextAsync(cachePath, cancellationToken);
                    cache = JsonSerializer.Deserialize<ReleaseMetadataCache>(cacheJson);

                    if (string.IsNullOrWhiteSpace(cache?.ETag) ||
                        string.IsNullOrWhiteSpace(cache.ReleasesJson))
                    {
                        cache = null;
                    }
                    else
                    {
                        using var cachedDocument = JsonDocument.Parse(cache.ReleasesJson);
                        if (cachedDocument.RootElement.ValueKind != JsonValueKind.Array)
                        {
                            cache = null;
                        }
                    }
                }
            }
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            cache = null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, ReleasesApiUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        if (!string.IsNullOrWhiteSpace(cache?.ETag) &&
            EntityTagHeaderValue.TryParse(cache.ETag, out var entityTag))
        {
            request.Headers.IfNoneMatch.Add(entityTag);
        }

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            if (string.IsNullOrWhiteSpace(cache?.ReleasesJson))
            {
                throw new InvalidDataException(
                    "GitHub вернул 304 без локального кеша списка релизов.");
            }

            return cache.ReleasesJson;
        }

        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength is > 6 * 1024 * 1024)
        {
            throw new InvalidDataException("Ответ со списком релизов превышает 6 МБ.");
        }

        var releasesJson = await response.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(releasesJson))
        {
            throw new InvalidDataException("GitHub вернул пустой список релизов.");
        }

        using (var validationDocument = JsonDocument.Parse(releasesJson))
        {
            if (validationDocument.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("GitHub вернул список релизов в неизвестном формате.");
            }
        }

        try
        {
            var cacheDirectory = Path.GetDirectoryName(ReleaseCachePath)!;
            Directory.CreateDirectory(cacheDirectory);

            var updatedCache = new ReleaseMetadataCache(
                response.Headers.ETag?.ToString(),
                releasesJson);

            var serializedCache = JsonSerializer.Serialize(updatedCache);
            var temporaryPath = $"{ReleaseCachePath}.{Guid.NewGuid():N}.tmp";

            try
            {
                await File.WriteAllTextAsync(
                    temporaryPath,
                    serializedCache,
                    cancellationToken);

                File.Move(temporaryPath, ReleaseCachePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            // The updater must work even when its optional metadata cache cannot be written.
        }

        return releasesJson;
    }

    public async Task<AppUpdateInfo?> CheckForUpdateAsync(
        CancellationToken cancellationToken = default)
    {
        var releasesJson = await GetReleaseMetadataAsync(cancellationToken);
        using var document = JsonDocument.Parse(releasesJson);

        var releases = new List<AppUpdateRelease>();

        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (IsTrue(release, "draft") || IsTrue(release, "prerelease"))
            {
                continue;
            }

            var tagName = GetString(release, "tag_name");
            if (string.IsNullOrWhiteSpace(tagName) ||
                !tagName.StartsWith(ReleaseTagPrefix, StringComparison.OrdinalIgnoreCase) ||
                !Version.TryParse(tagName[ReleaseTagPrefix.Length..], out var version))
            {
                continue;
            }

            var assets = ReadAssets(release);
            if (!assets.ContainsKey(ManifestAssetName) ||
                !assets.ContainsKey(DeltaArchiveAssetName) ||
                !assets.ContainsKey(FullArchiveAssetName))
            {
                continue;
            }

            releases.Add(new AppUpdateRelease(
                version,
                tagName,
                GetString(release, "html_url")
                    ?? "https://github.com/Thron41k/RequestManagementSystem/releases",
                GetString(release, "body") ?? string.Empty,
                assets));
        }

        if (releases.Count == 0)
        {
            return null;
        }

        var orderedReleases = releases
            .OrderBy(release => release.Version)
            .ToArray();

        var latest = orderedReleases[^1];
        if (latest.Version <= CurrentVersion)
        {
            return null;
        }

        return new AppUpdateInfo(
            CurrentVersion,
            latest.Version,
            latest.ReleaseUrl,
            latest.ReleaseNotes,
            orderedReleases);
    }

    public Task<AppUpdatePackage> DownloadAndVerifyAsync(
        AppUpdateInfo update,
        CancellationToken cancellationToken = default) =>
        DownloadAndVerifyAsync(update, progress: null, cancellationToken);

    public async Task<AppUpdatePackage> DownloadAndVerifyAsync(
        AppUpdateInfo update,
        IProgress<AppUpdateProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        var packageDirectory = Path.Combine(
            Path.GetTempPath(),
            $"LabelPrinter-{update.LatestVersion}-{Guid.NewGuid():N}");
        var stagingDirectory = Path.Combine(packageDirectory, "staged");

        Directory.CreateDirectory(stagingDirectory);

        try
        {
            var releases = update.Releases
                .OrderBy(release => release.Version)
                .ToArray();

            var currentRelease = releases.FirstOrDefault(
                release => release.Version == update.CurrentVersion);

            UpdateManifest? currentManifest = null;
            var currentInstallationIsValid = false;
            if (currentRelease is not null)
            {
                try
                {
                    currentManifest = await ReadManifestAsync(
                        currentRelease,
                        cancellationToken);

                    currentInstallationIsValid = await IsInstalledVersionValidAsync(
                        currentManifest,
                        AppContext.BaseDirectory,
                        cancellationToken);
                }
                catch (Exception exception) when (
                    exception is HttpRequestException or JsonException or InvalidDataException or IOException)
                {
                    currentManifest = null;
                }
            }

            var latestRelease = releases[^1];
            var latestManifest = currentInstallationIsValid
                ? await TryDownloadDeltaChainAsync(
                    releases,
                    currentRelease!,
                    stagingDirectory,
                    packageDirectory,
                    progress,
                    cancellationToken)
                : null;

            if (latestManifest is null)
            {
                if (Directory.Exists(stagingDirectory))
                {
                    Directory.Delete(stagingDirectory, recursive: true);
                }

                Directory.CreateDirectory(stagingDirectory);
                latestManifest = await ReadManifestAsync(latestRelease, cancellationToken);

                var fullUrl = GetAssetUrl(latestRelease, latestManifest.FullArchive.Name);
                var fullArchivePath = await DownloadArchiveAsync(
                    fullUrl,
                    latestManifest.FullArchive,
                    packageDirectory,
                    "full",
                    progress,
                    bytesReceived: 0,
                    totalBytes: latestManifest.FullArchive.Size,
                    cancellationToken);

                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.Extracting,
                    latestManifest.FullArchive.Size,
                    latestManifest.FullArchive.Size));

                ExtractAndValidateArchive(
                    fullArchivePath,
                    stagingDirectory,
                    allowEmpty: false);

                PruneStagingDirectory(stagingDirectory, latestManifest);

                await ValidatePackageFilesAsync(
                    latestManifest,
                    stagingDirectory,
                    installationDirectory: null,
                    cancellationToken);
            }
            else
            {
                await ValidatePackageFilesAsync(
                    latestManifest,
                    stagingDirectory,
                    AppContext.BaseDirectory,
                    cancellationToken);
            }

            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Completed,
                1,
                1));

            var removedFiles = currentManifest is null
                ? Array.Empty<string>()
                : currentManifest.Files
                    .Select(file => file.Path)
                    .Except(
                        latestManifest.Files.Select(file => file.Path),
                        StringComparer.OrdinalIgnoreCase)
                    .ToArray();

            return new AppUpdatePackage(
                packageDirectory,
                stagingDirectory,
                removedFiles);
        }
        catch
        {
            TryDeleteDirectory(packageDirectory);
            throw;
        }
    }

    private async Task<UpdateManifest?> TryDownloadDeltaChainAsync(
        IReadOnlyList<AppUpdateRelease> releases,
        AppUpdateRelease currentRelease,
        string stagingDirectory,
        string packageDirectory,
        IProgress<AppUpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            var updates = releases
                .Where(release => release.Version > currentRelease.Version)
                .OrderBy(release => release.Version)
                .ToArray();

            if (updates.Length == 0)
            {
                return null;
            }

            var manifests = new List<(AppUpdateRelease Release, UpdateManifest Manifest)>();
            var expectedPreviousVersion = currentRelease.Version;

            foreach (var release in updates)
            {
                var manifest = await ReadManifestAsync(release, cancellationToken);
                if (!Version.TryParse(manifest.PreviousVersion, out var previousVersion) ||
                    previousVersion != expectedPreviousVersion)
                {
                    throw new InvalidDataException(
                        $"Нарушена цепочка обновлений перед версией {release.Version}.");
                }

                manifests.Add((release, manifest));
                expectedPreviousVersion = release.Version;
            }

            var totalBytes = manifests.Sum(item => item.Manifest.DeltaArchive.Size);
            if (totalBytes > MaximumArchiveSize)
            {
                throw new InvalidDataException(
                    "Суммарный размер пакетов обновления превышает допустимый предел 1 ГБ.");
            }

            long downloadedBytes = 0;
            long totalUncompressedBytes = 0;
            var archiveIndex = 0;

            foreach (var (release, manifest) in manifests)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var archiveUrl = GetAssetUrl(release, manifest.DeltaArchive.Name);
                var archivePath = await DownloadArchiveAsync(
                    archiveUrl,
                    manifest.DeltaArchive,
                    packageDirectory,
                    $"delta-{archiveIndex++}",
                    progress,
                    downloadedBytes,
                    totalBytes,
                    cancellationToken);

                downloadedBytes += manifest.DeltaArchive.Size;

                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.Extracting,
                    downloadedBytes,
                    totalBytes));

                totalUncompressedBytes = checked(
                    totalUncompressedBytes + ExtractAndValidateArchive(
                        archivePath,
                        stagingDirectory,
                        allowEmpty: true));

                if (totalUncompressedBytes > MaximumUncompressedSize)
                {
                    throw new InvalidDataException(
                        "Суммарный распакованный размер цепочки обновлений превышает 2 ГБ.");
                }
            }

            var latestManifest = manifests[^1].Manifest;
            PruneStagingDirectory(stagingDirectory, latestManifest);

            await ValidatePackageFilesAsync(
                latestManifest,
                stagingDirectory,
                AppContext.BaseDirectory,
                cancellationToken);

            return latestManifest;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException or InvalidDataException or IOException)
        {
            // If any intermediate delta is unavailable or invalid, use the verified full package.
            if (Directory.Exists(stagingDirectory))
            {
                Directory.Delete(stagingDirectory, recursive: true);
            }

            Directory.CreateDirectory(stagingDirectory);
            return null;
        }
    }

    private async Task<UpdateManifest> ReadManifestAsync(
        AppUpdateRelease release,
        CancellationToken cancellationToken)
    {
        var manifestUrl = GetAssetUrl(release, ManifestAssetName);
        using var response = await httpClient.GetAsync(
            manifestUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength is > 2 * 1024 * 1024)
        {
            throw new InvalidDataException("Манифест обновления превышает 2 МБ.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var manifest = await JsonSerializer.DeserializeAsync<UpdateManifest>(
            stream,
            ManifestJsonOptions,
            cancellationToken);

        if (manifest is null ||
            manifest.SchemaVersion != 1 ||
            !Version.TryParse(manifest.Version, out var manifestVersion) ||
            manifestVersion != release.Version ||
            manifest.Files is null ||
            manifest.Files.Count is 0 or > MaximumManifestFiles)
        {
            throw new InvalidDataException(
                $"Манифест обновления версии {release.Version} имеет неверный формат.");
        }

        ValidateArchiveInfo(manifest.DeltaArchive);
        ValidateArchiveInfo(manifest.FullArchive);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            ValidateRelativePath(file.Path);

            if (!paths.Add(file.Path) ||
                file.Size < 0 ||
                !IsSha256(file.Sha256))
            {
                throw new InvalidDataException(
                    $"Манифест содержит некорректное описание файла: {file.Path}.");
            }
        }

        if (manifest.RemovedFiles is not null)
        {
            foreach (var path in manifest.RemovedFiles)
            {
                ValidateRelativePath(path);
            }
        }

        return manifest;
    }

    private static void ValidateArchiveInfo(UpdateArchiveInfo archive)
    {
        if (archive is null ||
            string.IsNullOrWhiteSpace(archive.Name) ||
            Path.GetFileName(archive.Name) != archive.Name ||
            archive.Size < 0 ||
            archive.Size > MaximumArchiveSize ||
            !IsSha256(archive.Sha256))
        {
            throw new InvalidDataException("Манифест содержит некорректные данные архива.");
        }
    }

    private async Task<bool> IsInstalledVersionValidAsync(
        UpdateManifest manifest,
        string installationDirectory,
        CancellationToken cancellationToken)
    {
        foreach (var file in manifest.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var fullPath = GetSafePath(installationDirectory, file.Path);
            if (!File.Exists(fullPath))
            {
                return false;
            }

            var info = new FileInfo(fullPath);
            if (info.Length != file.Size)
            {
                return false;
            }

            var hash = await GetSha256Async(fullPath, cancellationToken);
            if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private async Task ValidatePackageFilesAsync(
        UpdateManifest manifest,
        string stagingDirectory,
        string? installationDirectory,
        CancellationToken cancellationToken)
    {
        foreach (var file in manifest.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var stagedPath = GetSafePath(stagingDirectory, file.Path);
            var filePath = File.Exists(stagedPath)
                ? stagedPath
                : installationDirectory is null
                    ? stagedPath
                    : GetSafePath(installationDirectory, file.Path);

            if (!File.Exists(filePath))
            {
                throw new InvalidDataException($"В пакете обновления отсутствует файл {file.Path}.");
            }

            var info = new FileInfo(filePath);
            if (info.Length != file.Size)
            {
                throw new InvalidDataException($"Размер файла {file.Path} не совпадает с манифестом.");
            }

            var hash = await GetSha256Async(filePath, cancellationToken);
            if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"Контрольная сумма файла {file.Path} не совпадает с манифестом.");
            }
        }
    }

    private async Task<string> DownloadArchiveAsync(
        string url,
        UpdateArchiveInfo archive,
        string packageDirectory,
        string filePrefix,
        IProgress<AppUpdateProgress>? progress,
        long bytesReceived,
        long totalBytes,
        CancellationToken cancellationToken)
    {
        var archivePath = Path.Combine(packageDirectory, $"{filePrefix}.zip");

        using var response = await httpClient.GetAsync(
            url,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength is > MaximumArchiveSize)
        {
            throw new InvalidDataException("Размер архива обновления превышает допустимый предел 1 ГБ.");
        }

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);

        var buffer = new byte[81920];
        long received = 0;

        progress?.Report(new AppUpdateProgress(
            AppUpdateStage.Downloading,
            bytesReceived,
            totalBytes));

        await using (var destination = new FileStream(
                         archivePath,
                         FileMode.CreateNew,
                         FileAccess.Write,
                         FileShare.None,
                         bufferSize: 81920,
                         useAsync: true))
        {
            while (true)
            {
                var read = await source.ReadAsync(buffer.AsMemory(), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                received += read;
                if (received > MaximumArchiveSize || received > archive.Size)
                {
                    throw new InvalidDataException("Загруженный архив превышает размер из манифеста.");
                }

                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);

                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.Downloading,
                    bytesReceived + received,
                    totalBytes));
            }

            await destination.FlushAsync(cancellationToken);
        }

        if (received != archive.Size)
        {
            throw new InvalidDataException(
                $"Размер загруженного архива не совпадает с манифестом: {received} вместо {archive.Size} байт.");
        }

        progress?.Report(new AppUpdateProgress(
            AppUpdateStage.Verifying,
            bytesReceived + received,
            totalBytes));

        var actualHash = await GetSha256Async(archivePath, cancellationToken);
        if (!string.Equals(actualHash, archive.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Контрольная сумма архива {archive.Name} не совпадает. Установка отменена.");
        }

        return archivePath;
    }

    private static long ExtractAndValidateArchive(
        string archivePath,
        string destinationDirectory,
        bool allowEmpty)
    {
        var destinationRoot = Path.GetFullPath(destinationDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(archivePath);

        if ((!allowEmpty && archive.Entries.Count == 0) ||
            archive.Entries.Count > MaximumArchiveEntries)
        {
            throw new InvalidDataException("ZIP-архив содержит недопустимое количество файлов.");
        }

        long totalUncompressedSize = 0;

        foreach (var entry in archive.Entries)
        {
            var normalizedPath = entry.FullName.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(normalizedPath))
            {
                throw new InvalidDataException("ZIP-архив содержит пустой путь.");
            }

            if (normalizedPath.EndsWith("/", StringComparison.Ordinal))
            {
                ValidateRelativePath(normalizedPath.TrimEnd('/'));
                continue;
            }

            ValidateRelativePath(normalizedPath);

            var unixFileType = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixFileType == 0xA000)
            {
                throw new InvalidDataException("ZIP-архив содержит символическую ссылку.");
            }

            totalUncompressedSize = checked(totalUncompressedSize + entry.Length);
            if (totalUncompressedSize > MaximumUncompressedSize)
            {
                throw new InvalidDataException(
                    "Распакованный размер ZIP-архива превышает допустимый предел.");
            }

            var targetPath = Path.GetFullPath(Path.Combine(
                destinationRoot,
                normalizedPath.Replace('/', Path.DirectorySeparatorChar)));

            if (!targetPath.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("ZIP-архив содержит путь за пределами папки приложения.");
            }

            var targetDirectory = Path.GetDirectoryName(targetPath)
                ?? throw new InvalidDataException("Не удалось определить папку файла в архиве.");

            Directory.CreateDirectory(targetDirectory);
            entry.ExtractToFile(targetPath, overwrite: true);
        }

        return totalUncompressedSize;
    }

    private static void PruneStagingDirectory(
        string stagingDirectory,
        UpdateManifest latestManifest)
    {
        var allowedPaths = latestManifest.Files
            .Select(file => file.Path.Replace('\\', '/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var filePath in Directory.EnumerateFiles(
                     stagingDirectory,
                     "*",
                     SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(stagingDirectory, filePath)
                .Replace('\\', '/');

            if (!allowedPaths.Contains(relativePath))
            {
                File.Delete(filePath);
            }
        }

        foreach (var directory in Directory
                     .EnumerateDirectories(stagingDirectory, "*", SearchOption.AllDirectories)
                     .OrderByDescending(path => path.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }

    private static void ValidateRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidDataException("Манифест содержит пустой путь.");
        }

        var normalized = path.Replace('\\', '/');
        var segments = normalized.Split('/');

        if (Path.IsPathRooted(path) ||
            normalized.StartsWith("/", StringComparison.Ordinal) ||
            normalized.Contains(':') ||
            segments.Any(segment => segment is "" or "." or ".."))
        {
            throw new InvalidDataException($"Обнаружен небезопасный путь: {path}.");
        }
    }

    private static string GetSafePath(string root, string relativePath)
    {
        ValidateRelativePath(relativePath);

        var rootPath = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        var fullPath = Path.GetFullPath(Path.Combine(
            rootPath,
            relativePath.Replace('/', Path.DirectorySeparatorChar)));

        if (!fullPath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Путь выходит за пределы папки приложения: {relativePath}.");
        }

        return fullPath;
    }

    private static Dictionary<string, string> ReadAssets(JsonElement release)
    {
        var assets = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!release.TryGetProperty("assets", out var assetArray) ||
            assetArray.ValueKind != JsonValueKind.Array)
        {
            return assets;
        }

        foreach (var asset in assetArray.EnumerateArray())
        {
            var name = GetString(asset, "name");
            var url = GetString(asset, "browser_download_url");

            if (string.IsNullOrWhiteSpace(name) ||
                !TryValidateDownloadUrl(url, out var downloadUrl))
            {
                continue;
            }

            assets[name] = downloadUrl;
        }

        return assets;
    }

    private static bool TryValidateDownloadUrl(string? value, out string downloadUrl)
    {
        downloadUrl = string.Empty;

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            uri.Host is not (
                "github.com" or
                "objects.githubusercontent.com" or
                "release-assets.githubusercontent.com"))
        {
            return false;
        }

        downloadUrl = uri.AbsoluteUri;
        return true;
    }

    private static string GetAssetUrl(AppUpdateRelease release, string assetName)
    {
        if (!release.Assets.TryGetValue(assetName, out var url))
        {
            throw new InvalidDataException(
                $"В релизе {release.Version} отсутствует файл {assetName}.");
        }

        return url;
    }

    private static bool IsTrue(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.True;

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool IsSha256(string? value)
    {
        if (value is not { Length: 64 })
        {
            return false;
        }

        try
        {
            _ = Convert.FromHexString(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static async Task<string> GetSha256Async(
        string path,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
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
            // Cleanup must not hide the original update error.
        }
    }

    private sealed record ReleaseMetadataCache(
        string? ETag,
        string ReleasesJson);

    private sealed class UpdateManifest
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; init; }

        [JsonPropertyName("version")]
        public string Version { get; init; } = string.Empty;

        [JsonPropertyName("previousVersion")]
        public string? PreviousVersion { get; init; }

        [JsonPropertyName("deltaArchive")]
        public UpdateArchiveInfo DeltaArchive { get; init; } = null!;

        [JsonPropertyName("fullArchive")]
        public UpdateArchiveInfo FullArchive { get; init; } = null!;

        [JsonPropertyName("files")]
        public List<UpdateFileInfo> Files { get; init; } = [];

        [JsonPropertyName("removedFiles")]
        public List<string> RemovedFiles { get; init; } = [];
    }

    private sealed class UpdateArchiveInfo
    {
        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;

        [JsonPropertyName("size")]
        public long Size { get; init; }

        [JsonPropertyName("sha256")]
        public string Sha256 { get; init; } = string.Empty;
    }

    private sealed class UpdateFileInfo
    {
        [JsonPropertyName("path")]
        public string Path { get; init; } = string.Empty;

        [JsonPropertyName("size")]
        public long Size { get; init; }

        [JsonPropertyName("sha256")]
        public string Sha256 { get; init; } = string.Empty;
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

public sealed record AppUpdateRelease(
    Version Version,
    string TagName,
    string ReleaseUrl,
    string ReleaseNotes,
    IReadOnlyDictionary<string, string> Assets);

public sealed record AppUpdateInfo(
    Version CurrentVersion,
    Version LatestVersion,
    string ReleaseUrl,
    string ReleaseNotes,
    IReadOnlyList<AppUpdateRelease> Releases);

public sealed record AppUpdatePackage(
    string PackageDirectory,
    string StagingDirectory,
    IReadOnlyList<string> RemovedFiles);
