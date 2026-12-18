using System.Diagnostics;
using System.IO;
using System.Text;

namespace RequestManagement.LabelPrinter.Services;

public sealed class UpdateInstaller
{
    private const int ParentProcessTimeoutSeconds = 180;
    private const int ReplacementAttempts = 20;
    private const int NewProcessStartupTimeoutSeconds = 10;

    public void StartAndExitAfterUpdate(string extractedExecutablePath, Version targetVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extractedExecutablePath);
        ArgumentNullException.ThrowIfNull(targetVersion);

        var targetPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Не удалось определить путь к исполняемому файлу.");

        var packagePath = Path.GetFullPath(extractedExecutablePath);
        var packageDirectory = GetTemporaryPackageDirectory(packagePath);
        if (!File.Exists(packagePath))
        {
            throw new FileNotFoundException("Загруженный файл обновления не найден.", packagePath);
        }

        var targetDirectory = Path.GetDirectoryName(targetPath)
            ?? throw new InvalidOperationException("Не удалось определить папку приложения.");

        var scriptPath = Path.Combine(
            Path.GetTempPath(),
            $"RequestManagement.LabelPrinter.Update-{Guid.NewGuid():N}.ps1");

        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $processIdToWait = {{Environment.ProcessId}}
            $targetPath = {{ToPowerShellLiteral(targetPath)}}
            $packagePath = {{ToPowerShellLiteral(packagePath)}}
            $packageDirectory = {{ToPowerShellLiteral(packageDirectory)}}
            $expectedVersion = {{ToPowerShellLiteral(targetVersion.ToString(3))}}
            $logRoot = $env:LOCALAPPDATA

            if ([string]::IsNullOrWhiteSpace($logRoot)) {
                $logRoot = $env:TEMP
            }

            if ([string]::IsNullOrWhiteSpace($logRoot)) {
                $logRoot = [System.IO.Path]::GetTempPath()
            }

            $logDirectory = Join-Path $logRoot 'RequestManagement\LabelPrinter'
            $logPath = Join-Path $logDirectory 'update.log'
            $workingDirectory = [System.IO.Path]::GetDirectoryName($targetPath)
            $stagedPath = Join-Path $workingDirectory ('.RequestManagement.LabelPrinter-' + [guid]::NewGuid().ToString('N') + '.update')
            $backupPath = "$targetPath.previous"
            $backupCreated = $false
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
                        'Обновление Request Management',
                        [System.Windows.MessageBoxButton]::OK,
                        [System.Windows.MessageBoxImage]::Error)
                    return
                }
                catch {
                    Write-UpdateLog "Не удалось показать WPF-диалог: $($_.Exception.Message)"
                }

                try {
                    $shell = New-Object -ComObject WScript.Shell
                    [void]$shell.Popup($Message, 0, 'Обновление Request Management', 16)
                }
                catch {
                    Write-UpdateLog "Не удалось показать системное сообщение: $($_.Exception.Message)"
                }
            }

            try {
                New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
                Write-UpdateLog "Установщик запущен. Версия: $expectedVersion."
                Write-UpdateLog "Приложение: $targetPath."
                Write-UpdateLog "Исполняемый файл из распакованного архива: $packagePath."
                Write-UpdateLog "Временная папка пакета: $packageDirectory."
                Write-UpdateLog "PID приложения, которое нужно закрыть: $processIdToWait."

                $parentDeadline = (Get-Date).AddSeconds({{ParentProcessTimeoutSeconds}})
                while (Get-Process -Id $processIdToWait -ErrorAction SilentlyContinue) {
                    if ((Get-Date) -ge $parentDeadline) {
                        throw "Приложение не завершилось за {{ParentProcessTimeoutSeconds}} секунд."
                    }
                    Start-Sleep -Milliseconds 300
                }

                Write-UpdateLog 'Исходный процесс приложения завершён.'

                if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) {
                    throw "Не найден загруженный файл обновления: $packagePath"
                }

                $packageLength = (Get-Item -LiteralPath $packagePath).Length
                if ($packageLength -lt 1000000) {
                    throw "Размер загруженного файла слишком мал: $packageLength байт."
                }

                Write-UpdateLog "Размер пакета: $packageLength байт. Копирование во временный файл."
                Copy-Item -LiteralPath $packagePath -Destination $stagedPath -ErrorAction Stop

                if ((Get-Item -LiteralPath $stagedPath).Length -ne $packageLength) {
                    throw 'Размер временного файла не совпадает с размером загруженного пакета.'
                }

                $installed = $false
                $lastInstallError = $null

                for ($attempt = 1; $attempt -le {{ReplacementAttempts}}; $attempt++) {
                    try {
                        if (Test-Path -LiteralPath $targetPath -PathType Leaf) {
                            if (Test-Path -LiteralPath $backupPath) {
                                Remove-Item -LiteralPath $backupPath -Force -ErrorAction Stop
                            }

                            [System.IO.File]::Replace($stagedPath, $targetPath, $backupPath, $true)
                            $backupCreated = Test-Path -LiteralPath $backupPath -PathType Leaf
                        }
                        else {
                            Move-Item -LiteralPath $stagedPath -Destination $targetPath -Force -ErrorAction Stop
                        }

                        $installed = $true
                        Write-UpdateLog "Файл приложения заменён (попытка $attempt)."
                        break
                    }
                    catch {
                        $lastInstallError = $_.Exception.Message
                        Write-UpdateLog "Попытка замены $attempt завершилась ошибкой: $lastInstallError"
                        Start-Sleep -Seconds 1
                    }
                }

                if (-not $installed) {
                    throw "Не удалось заменить файл приложения после {{ReplacementAttempts}} попыток: $lastInstallError"
                }

                $installedLength = (Get-Item -LiteralPath $targetPath).Length
                if ($installedLength -ne $packageLength) {
                    throw "Размер установленного файла ($installedLength) не совпадает с размером пакета ($packageLength)."
                }

                $installedFileVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($targetPath).FileVersion
                Write-UpdateLog "Проверка файла пройдена. Ожидаемая версия: $expectedVersion; FileVersion: $installedFileVersion."

                Write-UpdateLog 'Запуск обновлённого приложения.'
                $newProcess = Start-Process -FilePath $targetPath -WorkingDirectory $workingDirectory -PassThru -ErrorAction Stop
                Write-UpdateLog "Обновлённое приложение запущено. PID: $($newProcess.Id)."

                Start-Sleep -Seconds {{NewProcessStartupTimeoutSeconds}}
                $newProcess.Refresh()

                if ($newProcess.HasExited) {
                    throw "Обновлённое приложение завершилось сразу после запуска. Код выхода: $($newProcess.ExitCode)."
                }

                if ($backupCreated -and (Test-Path -LiteralPath $backupPath -PathType Leaf)) {
                    try {
                        Remove-Item -LiteralPath $backupPath -Force -ErrorAction Stop
                        Write-UpdateLog 'Резервная копия предыдущей версии удалена.'
                    }
                    catch {
                        Write-UpdateLog "Не удалось удалить резервную копию: $($_.Exception.Message)"
                    }
                }

                Write-UpdateLog "Установка версии $expectedVersion завершена успешно."
            }
            catch {
                $errorMessage = $_.Exception.Message
                $errorDetails = ($_ | Out-String).Trim()
                Write-UpdateLog "ОШИБКА установки версии $($expectedVersion): $errorMessage"
                Write-UpdateLog "Подробности ошибки: $errorDetails"

                if ($newProcess -and -not $newProcess.HasExited) {
                    try {
                        Stop-Process -Id $newProcess.Id -Force -ErrorAction Stop
                        Write-UpdateLog 'Процесс неудачного запуска остановлен перед восстановлением.'
                    }
                    catch {
                        Write-UpdateLog "Не удалось остановить новый процесс: $($_.Exception.Message)"
                    }
                }

                if ($backupCreated -and (Test-Path -LiteralPath $backupPath -PathType Leaf)) {
                    try {
                        Copy-Item -LiteralPath $backupPath -Destination $targetPath -Force -ErrorAction Stop
                        Write-UpdateLog 'Предыдущая версия приложения восстановлена.'
                    }
                    catch {
                        Write-UpdateLog "Не удалось восстановить резервную копию: $($_.Exception.Message)"
                    }
                }

                $message = 'Не удалось установить обновление.' + [Environment]::NewLine +
                    [Environment]::NewLine + $errorMessage + [Environment]::NewLine +
                    [Environment]::NewLine + 'Подробный журнал: ' + $logPath

                Show-UpdateError -Message $message

                if (Test-Path -LiteralPath $targetPath -PathType Leaf) {
                    try {
                        Start-Process -FilePath $targetPath -WorkingDirectory $workingDirectory -ErrorAction Stop
                        Write-UpdateLog 'Исходная версия приложения повторно запущена.'
                    }
                    catch {
                        Write-UpdateLog "Не удалось повторно запустить приложение: $($_.Exception.Message)"
                        Show-UpdateError -Message ("Не удалось запустить приложение после ошибки обновления. Обратитесь к журналу: " + $logPath)
                    }
                }
            }
            finally {
                if ($stagedPath -and (Test-Path -LiteralPath $stagedPath)) {
                    Remove-Item -LiteralPath $stagedPath -Force -ErrorAction SilentlyContinue
                }
                if ($packageDirectory -and (Test-Path -LiteralPath $packageDirectory -PathType Container)) {
                    try {
                        Remove-Item -LiteralPath $packageDirectory -Recurse -Force -ErrorAction Stop
                        Write-UpdateLog 'Временная папка распакованного обновления удалена.'
                    }
                    catch {
                        Write-UpdateLog "Не удалось удалить временную папку обновления: $($_.Exception.Message)"
                    }
                }
                if ($MyInvocation.MyCommand.Path -and (Test-Path -LiteralPath $MyInvocation.MyCommand.Path)) {
                    Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
                }
            }
            """;

        // Windows PowerShell 5.1 requires a UTF-8 BOM to reliably read non-ASCII paths and messages.
        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var logPath = GetUpdateLogPath();
        TryWriteUpdateLog(logPath, $"Подготовлен установщик версии {targetVersion}. PID приложения: {Environment.ProcessId}.");

        try
        {
            var requiresElevation = RequiresElevation(targetDirectory);
            TryWriteUpdateLog(logPath, requiresElevation
                ? "Для замены файла потребуются повышенные права."
                : "Папка приложения доступна для записи без повышения прав.");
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

            TryWriteUpdateLog(logPath, $"Процесс установщика запущен. PID: {installerProcess.Id}.");
        }
        catch (Exception exception)
        {
            TryWriteUpdateLog(logPath, $"Не удалось запустить установщик: {exception}");
            File.Delete(scriptPath);
            TryDeletePackageDirectory(packageDirectory);
            throw;
        }
    }

    private static string GetTemporaryPackageDirectory(string packagePath)
    {
        var directory = Path.GetDirectoryName(packagePath)
            ?? throw new InvalidOperationException("Не удалось определить папку распакованного обновления.");

        var temporaryRoot = Path.GetFullPath(Path.GetTempPath());
        if (!Path.EndsInDirectorySeparator(temporaryRoot))
        {
            temporaryRoot += Path.DirectorySeparatorChar;
        }

        var fullDirectory = Path.GetFullPath(directory);
        if (!fullDirectory.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(fullDirectory).StartsWith(
                "RequestManagement.LabelPrinter-",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Пакет обновления расположен вне ожидаемой временной папки.");
        }

        return fullDirectory;
    }

    private static void TryDeletePackageDirectory(string packageDirectory)
    {
        try
        {
            if (Directory.Exists(packageDirectory))
            {
                Directory.Delete(packageDirectory, recursive: true);
            }
        }
        catch
        {
            // Cleanup must not hide the original installer startup error.
        }
    }

    private static string GetUpdateLogPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = string.IsNullOrWhiteSpace(localAppData) ? Path.GetTempPath() : localAppData;

        return Path.Combine(root, "RequestManagement", "LabelPrinter", "update.log");
    }

    private static void TryWriteUpdateLog(string logPath, string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(
                logPath,
                $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch
        {
            // Diagnostics must never prevent an update from starting.
        }
    }

    private static bool RequiresElevation(string directory)
    {
        var probePath = Path.Combine(
            directory,
            $".labelprinter-update-check-{Guid.NewGuid():N}.tmp");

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

    private static string ToPowerShellLiteral(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
