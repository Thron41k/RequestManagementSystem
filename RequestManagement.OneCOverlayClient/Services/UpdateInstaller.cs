using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace OneCOverlayClient.Services;

public sealed class UpdateInstaller
{
    private const int ParentProcessTimeoutSeconds = 180;
    private const int NewProcessStartupTimeoutSeconds = 8;

    public void StartAndExitAfterUpdate(AppUpdatePackage package, Version targetVersion)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(targetVersion);

        var targetPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Не удалось определить путь к исполняемому файлу.");

        var targetDirectory = Path.GetDirectoryName(targetPath)
            ?? throw new InvalidOperationException("Не удалось определить папку приложения.");

        if (!Directory.Exists(package.StagingDirectory))
        {
            throw new DirectoryNotFoundException(
                $"Не найдена папка подготовленного обновления: {package.StagingDirectory}");
        }

        var scriptPath = Path.Combine(
            Path.GetTempPath(),
            $"OneCOverlayClient.Update-{Guid.NewGuid():N}.ps1");

        var removedFilesJson = JsonSerializer.Serialize(package.RemovedFiles);
        var requiresElevation = RequiresElevation(targetDirectory);
        var applicationProcessName = Path.GetFileNameWithoutExtension(targetPath);

        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $processIdToWait = {{Environment.ProcessId}}
            $targetPath = {{ToPowerShellLiteral(targetPath)}}
            $targetDirectory = {{ToPowerShellLiteral(targetDirectory)}}
            $applicationProcessName = {{ToPowerShellLiteral(applicationProcessName)}}
            $requiresElevation = {{requiresElevation.ToString().ToLowerInvariant()}}
            $stagingDirectory = {{ToPowerShellLiteral(Path.GetFullPath(package.StagingDirectory))}}
            $packageDirectory = {{ToPowerShellLiteral(Path.GetFullPath(package.PackageDirectory))}}
            $expectedVersion = {{ToPowerShellLiteral(targetVersion.ToString(3))}}
            $removedFiles = ConvertFrom-Json -InputObject {{ToPowerShellLiteral(removedFilesJson)}}

            $backupRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('OneCOverlayClient-Backup-' + [guid]::NewGuid().ToString('N'))
            $localData = $env:LOCALAPPDATA
            if ([string]::IsNullOrWhiteSpace($localData)) {
                $localData = [System.IO.Path]::GetTempPath()
            }
            $logDirectory = Join-Path $localData 'RequestManagement\OneCOverlayClient'
            $logPath = Join-Path $logDirectory 'update.log'
            $changes = New-Object 'System.Collections.Generic.List[object]'
            $newProcess = $null

            function Write-UpdateLog {
                param([string]$Message)
                try {
                    $timestamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff'
                    Add-Content -LiteralPath $logPath -Value "[$timestamp] $Message" -Encoding UTF8
                }
                catch {
                }
            }

            function Show-UpdateError {
                param([string]$Message)
                try {
                    Add-Type -AssemblyName PresentationFramework -ErrorAction Stop
                    [void][System.Windows.MessageBox]::Show(
                        $Message,
                        'Обновление OneCOverlayClient',
                        [System.Windows.MessageBoxButton]::OK,
                        [System.Windows.MessageBoxImage]::Error)
                }
                catch {
                    Write-UpdateLog "Не удалось показать сообщение: $($_.Exception.Message)"
                }
            }

            function Start-UpdatedApplication {
                param(
                    [string]$TargetPath,
                    [string]$WorkingDirectory,
                    [string]$ProcessName,
                    [bool]$RequiresElevation
                )

                if (-not $RequiresElevation) {
                    $process = Start-Process -FilePath $TargetPath -WorkingDirectory $WorkingDirectory -PassThru -ErrorAction Stop
                    return $process
                }

                # The updater may run elevated to write into Program Files.
                # Launch through the existing desktop shell so the app returns
                # with the interactive user's normal (non-elevated) token.
                $startedAt = Get-Date
                $explorerPath = Join-Path $env:WINDIR 'explorer.exe'
                $quotedTargetPath = '"' + $TargetPath + '"'

                Start-Process -FilePath $explorerPath -ArgumentList $quotedTargetPath -WorkingDirectory $WorkingDirectory -ErrorAction Stop | Out-Null

                $deadline = (Get-Date).AddSeconds(20)
                while ((Get-Date) -lt $deadline) {
                    $candidate = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue |
                        Where-Object {
                            try {
                                $_.StartTime -ge $startedAt
                            }
                            catch {
                                $false
                            }
                        } |
                        Sort-Object StartTime -Descending |
                        Select-Object -First 1

                    if ($candidate) {
                        return $candidate
                    }

                    Start-Sleep -Milliseconds 250
                }

                throw "Не удалось запустить $ProcessName от имени текущего пользователя."
            }

            function Get-SafeDestination {
                param([string]$RelativePath)

                if ([string]::IsNullOrWhiteSpace($RelativePath)) {
                    throw 'В списке файлов обновления обнаружен пустой путь.'
                }

                $normalized = $RelativePath.Replace('/', '\')
                $segments = $normalized.Split('\')
                if ([System.IO.Path]::IsPathRooted($normalized) -or
                    $normalized.Contains(':') -or
                    $segments.Where({ $_ -eq '..' -or $_ -eq '.' -or $_ -eq '' }).Count -gt 0) {
                    throw "Обнаружен небезопасный путь обновления: $RelativePath"
                }

                $fullPath = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($targetDirectory, $normalized))
                $prefix = $targetDirectory.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
                if (-not $fullPath.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
                    throw "Путь выходит за пределы папки приложения: $RelativePath"
                }

                return $fullPath
            }

            try {
                New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
                Write-UpdateLog "Установщик запущен. Версия: $expectedVersion."
                Write-UpdateLog "Путь приложения: $targetPath."
                Write-UpdateLog "PID исходного процесса: $processIdToWait."
                Write-UpdateLog "Папка подготовленных файлов: $stagingDirectory."

                $deadline = (Get-Date).AddSeconds({{ParentProcessTimeoutSeconds}})
                while ($true) {
                    $runningProcesses = @(Get-Process -Name $applicationProcessName -ErrorAction SilentlyContinue)
                    if ($runningProcesses.Count -eq 0) {
                        break
                    }

                    if ((Get-Date) -ge $deadline) {
                        throw "Все экземпляры приложения не завершились за {{ParentProcessTimeoutSeconds}} секунд."
                    }

                    Start-Sleep -Milliseconds 300
                }

                Write-UpdateLog 'Все экземпляры приложения завершены.'
                New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null

                $stagedFiles = @(Get-ChildItem -LiteralPath $stagingDirectory -File -Recurse)
                if ($stagedFiles.Count -eq 0) {
                    throw 'Пакет обновления не содержит файлов для установки.'
                }

                foreach ($file in $stagedFiles) {
                    $relativePath = $file.FullName.Substring($stagingDirectory.TrimEnd('\', '/').Length).TrimStart([char[]]@('\', '/'))
                    $destination = Get-SafeDestination -RelativePath $relativePath
                    $backupPath = Join-Path $backupRoot $relativePath
                    $destinationFolder = [System.IO.Path]::GetDirectoryName($destination)
                    New-Item -ItemType Directory -Path $destinationFolder -Force | Out-Null

                    if (Test-Path -LiteralPath $destination -PathType Leaf) {
                        $backupFolder = [System.IO.Path]::GetDirectoryName($backupPath)
                        New-Item -ItemType Directory -Path $backupFolder -Force | Out-Null
                        Move-Item -LiteralPath $destination -Destination $backupPath -Force
                        [void]$changes.Add([pscustomobject]@{
                            Destination = $destination
                            Backup = $backupPath
                            Created = $false
                        })
                    }
                    else {
                        [void]$changes.Add([pscustomobject]@{
                            Destination = $destination
                            Backup = $null
                            Created = $true
                        })
                    }

                    Copy-Item -LiteralPath $file.FullName -Destination $destination -Force
                    if ((Get-Item -LiteralPath $destination).Length -ne $file.Length) {
                        throw "Размер установленного файла не совпадает с пакетом: $relativePath"
                    }
                }

                foreach ($relativePath in $removedFiles) {
                    $destination = Get-SafeDestination -RelativePath ([string]$relativePath)
                    if (-not (Test-Path -LiteralPath $destination -PathType Leaf)) {
                        continue
                    }

                    $backupPath = Join-Path $backupRoot ([string]$relativePath)
                    $backupFolder = [System.IO.Path]::GetDirectoryName($backupPath)
                    New-Item -ItemType Directory -Path $backupFolder -Force | Out-Null
                    Move-Item -LiteralPath $destination -Destination $backupPath -Force
                    [void]$changes.Add([pscustomobject]@{
                        Destination = $destination
                        Backup = $backupPath
                        Created = $false
                    })
                }

                if (-not (Test-Path -LiteralPath $targetPath -PathType Leaf)) {
                    throw "После обновления не найден исполняемый файл: $targetPath"
                }

                Write-UpdateLog 'Файлы обновлены. Запуск приложения от имени текущего пользователя.'
                $newProcess = Start-UpdatedApplication -TargetPath $targetPath -WorkingDirectory $targetDirectory -ProcessName $applicationProcessName -RequiresElevation $requiresElevation
                Start-Sleep -Seconds {{NewProcessStartupTimeoutSeconds}}
                $newProcess.Refresh()

                if ($newProcess.HasExited) {
                    throw "Обновлённое приложение завершилось сразу после запуска. Код выхода: $($newProcess.ExitCode)."
                }

                Write-UpdateLog "Обновление до версии $expectedVersion завершено успешно."

                try {
                    Remove-Item -LiteralPath $backupRoot -Recurse -Force -ErrorAction Stop
                }
                catch {
                    Write-UpdateLog "Не удалось удалить резервные копии: $($_.Exception.Message)"
                }
            }
            catch {
                $errorMessage = $_.Exception.Message
                Write-UpdateLog "ОШИБКА обновления: $errorMessage"
                Write-UpdateLog "Подробности: $(($_ | Out-String).Trim())"

                if ($newProcess -and -not $newProcess.HasExited) {
                    try {
                        Stop-Process -Id $newProcess.Id -Force -ErrorAction Stop
                    }
                    catch {
                        Write-UpdateLog "Не удалось остановить новый процесс: $($_.Exception.Message)"
                    }
                }

                for ($index = $changes.Count - 1; $index -ge 0; $index--) {
                    $change = $changes[$index]
                    try {
                        if ($change.Created) {
                            if (Test-Path -LiteralPath $change.Destination -PathType Leaf) {
                                Remove-Item -LiteralPath $change.Destination -Force
                            }
                        }
                        elseif ($change.Backup -and (Test-Path -LiteralPath $change.Backup -PathType Leaf)) {
                            if (Test-Path -LiteralPath $change.Destination -PathType Leaf) {
                                Remove-Item -LiteralPath $change.Destination -Force
                            }
                            $restoreFolder = [System.IO.Path]::GetDirectoryName($change.Destination)
                            New-Item -ItemType Directory -Path $restoreFolder -Force | Out-Null
                            Move-Item -LiteralPath $change.Backup -Destination $change.Destination -Force
                        }
                    }
                    catch {
                        Write-UpdateLog "Не удалось восстановить $($change.Destination): $($_.Exception.Message)"
                    }
                }

                Show-UpdateError -Message (
                    'Не удалось установить обновление.' + [Environment]::NewLine +
                    [Environment]::NewLine + $errorMessage + [Environment]::NewLine +
                    [Environment]::NewLine + 'Подробный журнал: ' + $logPath)

                if (Test-Path -LiteralPath $targetPath -PathType Leaf) {
                    try {
                        $null = Start-UpdatedApplication -TargetPath $targetPath -WorkingDirectory $targetDirectory -ProcessName $applicationProcessName -RequiresElevation $requiresElevation
                        Write-UpdateLog 'Предыдущая версия приложения запущена повторно от имени текущего пользователя.'
                    }
                    catch {
                        Write-UpdateLog "Не удалось повторно запустить приложение: $($_.Exception.Message)"
                    }
                }
            }
            finally {
                if (Test-Path -LiteralPath $packageDirectory -PathType Container) {
                    try {
                        Remove-Item -LiteralPath $packageDirectory -Recurse -Force -ErrorAction Stop
                    }
                    catch {
                        Write-UpdateLog "Не удалось удалить временный пакет: $($_.Exception.Message)"
                    }
                }

                if ($MyInvocation.MyCommand.Path -and (Test-Path -LiteralPath $MyInvocation.MyCommand.Path)) {
                    Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
                }
            }
            """;

        File.WriteAllText(
            scriptPath,
            script,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var logPath = GetUpdateLogPath();
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                WorkingDirectory = targetDirectory,
                UseShellExecute = requiresElevation,
                CreateNoWindow = !requiresElevation,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-STA");
            startInfo.ArgumentList.Add("-WindowStyle");
            startInfo.ArgumentList.Add("Hidden");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(scriptPath);

            if (requiresElevation)
            {
                startInfo.Verb = "runas";
            }

            using var installerProcess = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Не удалось запустить установщик обновления.");
        }
        catch (Exception exception)
        {
            TryWriteUpdateLog(logPath, $"Не удалось запустить установщик: {exception}");
            TryDeleteDirectory(package.PackageDirectory);

            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }

            throw;
        }
    }

    private static bool RequiresElevation(string directory)
    {
        var probePath = Path.Combine(
            directory,
            $".overlay-update-check-{Guid.NewGuid():N}.tmp");

        try
        {
            using var probe = new FileStream(
                probePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 1,
                options: FileOptions.DeleteOnClose);

            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string GetUpdateLogPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            root = Path.GetTempPath();
        }

        return Path.Combine(root, "RequestManagement", "OneCOverlayClient", "update.log");
    }

    private static void TryWriteUpdateLog(string path, string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(
                path,
                $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch
        {
            // Diagnostics must never prevent an update from starting.
        }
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
            // Cleanup must not hide the original error.
        }
    }

    private static string ToPowerShellLiteral(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
