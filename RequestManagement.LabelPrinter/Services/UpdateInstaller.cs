using System.Diagnostics;
using System.IO;
using System.Text;

namespace RequestManagement.LabelPrinter.Services;

public sealed class UpdateInstaller
{
    public void StartAndExitAfterUpdate(string downloadedExecutablePath, Version targetVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadedExecutablePath);
        ArgumentNullException.ThrowIfNull(targetVersion);

        var targetPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Не удалось определить путь к исполняемому файлу.");

        if (!File.Exists(downloadedExecutablePath))
        {
            throw new FileNotFoundException("Загруженный файл обновления не найден.", downloadedExecutablePath);
        }

        var targetDirectory = Path.GetDirectoryName(targetPath)
            ?? throw new InvalidOperationException("Не удалось определить папку приложения.");

        var scriptPath = Path.Combine(
            Path.GetTempPath(),
            "RequestManagement.LabelPrinter.Update-" + Guid.NewGuid().ToString("N") + ".ps1");

        var script = $$"""
            $ErrorActionPreference = 'Stop'
            Add-Type -AssemblyName PresentationFramework

            $processIdToWait = {{Environment.ProcessId}}
            $targetPath = {{ToPowerShellLiteral(targetPath)}}
            $packagePath = {{ToPowerShellLiteral(Path.GetFullPath(downloadedExecutablePath))}}
            $expectedVersion = {{ToPowerShellLiteral(targetVersion.ToString(3))}}
            $workingDirectory = [System.IO.Path]::GetDirectoryName($targetPath)
            $stagedPath = Join-Path $workingDirectory ('.RequestManagement.LabelPrinter-' + [guid]::NewGuid().ToString('N') + '.update')
            $backupPath = "$targetPath.previous"
            $logDirectory = Join-Path $env:LOCALAPPDATA 'RequestManagement\LabelPrinter'
            $logPath = Join-Path $logDirectory 'update.log'
            $backupCreated = $false

            function Write-UpdateLog {
                param([string]$Message)
                try {
                    Add-Content -LiteralPath $logPath -Value "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $Message" -Encoding UTF8
                }
                catch {
                }
            }

            try {
                New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
                Write-UpdateLog "Начата установка версии $expectedVersion."

                while (Get-Process -Id $processIdToWait -ErrorAction SilentlyContinue) {
                    Start-Sleep -Milliseconds 400
                }

                if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) {
                    throw 'Загруженный файл обновления не найден.'
                }

                $packageLength = (Get-Item -LiteralPath $packagePath).Length
                if ($packageLength -lt 1000000) {
                    throw 'Размер загруженного файла слишком мал. Файл обновления повреждён.'
                }

                $installed = $false
                $lastInstallError = $null

                for ($attempt = 0; $attempt -lt 15; $attempt++) {
                    try {
                        if (Test-Path -LiteralPath $stagedPath) {
                            Remove-Item -LiteralPath $stagedPath -Force
                        }

                        Copy-Item -LiteralPath $packagePath -Destination $stagedPath -ErrorAction Stop

                        if ((Get-Item -LiteralPath $stagedPath).Length -ne $packageLength) {
                            throw 'Не удалось полностью скопировать файл обновления.'
                        }

                        if (Test-Path -LiteralPath $targetPath -PathType Leaf) {
                            if (Test-Path -LiteralPath $backupPath) {
                                Remove-Item -LiteralPath $backupPath -Force
                            }

                            [System.IO.File]::Replace($stagedPath, $targetPath, $backupPath, $true)
                            $backupCreated = $true
                        }
                        else {
                            Move-Item -LiteralPath $stagedPath -Destination $targetPath -Force
                        }

                        $installed = $true
                        break
                    }
                    catch {
                        $lastInstallError = $_.Exception.Message
                        Remove-Item -LiteralPath $stagedPath -Force -ErrorAction SilentlyContinue
                        Start-Sleep -Seconds 1
                    }
                }

                if (-not $installed) {
                    throw "Не удалось заменить файл приложения после нескольких попыток: $lastInstallError"
                }

                $installedLength = (Get-Item -LiteralPath $targetPath).Length
                if ($installedLength -ne $packageLength) {
                    throw 'Размер установленного файла не совпадает с размером загруженного обновления.'
                }

                $installedFileVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($targetPath).FileVersion
                Write-UpdateLog "Файл версии $expectedVersion установлен. FileVersion=$installedFileVersion."

                $newProcess = Start-Process -FilePath $targetPath -WorkingDirectory $workingDirectory -PassThru
                Start-Sleep -Seconds 5
                $newProcess.Refresh()

                if ($newProcess.HasExited) {
                    throw "Новая версия завершилась сразу после запуска (код $($newProcess.ExitCode))."
                }

                if ($backupCreated -and (Test-Path -LiteralPath $backupPath)) {
                    Remove-Item -LiteralPath $backupPath -Force
                }

                Remove-Item -LiteralPath $packagePath -Force -ErrorAction SilentlyContinue
                Write-UpdateLog "Установка версии $expectedVersion завершена успешно."
            }
            catch {
                $errorMessage = $_.Exception.Message
                Write-UpdateLog "Ошибка установки версии $($expectedVersion): $errorMessage"

                if ($backupCreated -and (Test-Path -LiteralPath $backupPath)) {
                    try {
                        Copy-Item -LiteralPath $backupPath -Destination $targetPath -Force
                        Write-UpdateLog 'Предыдущая версия восстановлена.'
                    }
                    catch {
                        Write-UpdateLog "Не удалось восстановить резервную копию: $($_.Exception.Message)"
                    }
                }

                $message = 'Не удалось установить обновление.' + [Environment]::NewLine +
                    [Environment]::NewLine + $errorMessage + [Environment]::NewLine +
                    [Environment]::NewLine + 'Подробности: ' + $logPath

                [void][System.Windows.MessageBox]::Show(
                    $message,
                    'Обновление Request Management',
                    [System.Windows.MessageBoxButton]::OK,
                    [System.Windows.MessageBoxImage]::Error
                )

                if (Test-Path -LiteralPath $targetPath -PathType Leaf) {
                    try {
                        Start-Process -FilePath $targetPath -WorkingDirectory $workingDirectory
                    }
                    catch {
                        Write-UpdateLog "Не удалось повторно запустить приложение: $($_.Exception.Message)"
                    }
                }
            }
            finally {
                Remove-Item -LiteralPath $stagedPath -Force -ErrorAction SilentlyContinue
                Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
            }
            """;

        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        try
        {
            var requiresElevation = RequiresElevation(targetDirectory);
            var arguments = string.Join(" ", new[]
            {
                "-NoProfile",
                "-ExecutionPolicy",
                "Bypass",
                "-WindowStyle",
                "Hidden",
                "-File",
                QuoteArgument(scriptPath)
            });

            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = arguments,
                WorkingDirectory = targetDirectory,
                UseShellExecute = requiresElevation,
                CreateNoWindow = !requiresElevation,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            if (requiresElevation)
            {
                startInfo.Verb = "runas";
            }

            _ = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Не удалось запустить установщик обновления.");
        }
        catch
        {
            File.Delete(scriptPath);
            throw;
        }
    }

    private static bool RequiresElevation(string directory)
    {
        var probePath = Path.Combine(
            directory,
            ".labelprinter-update-check-" + Guid.NewGuid().ToString("N") + ".tmp");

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

    private static string QuoteArgument(string value) =>
        "\"" + value.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string ToPowerShellLiteral(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
