using System.IO;
using System.Diagnostics;
using System.Text;

namespace RequestManagement.LabelPrinter.Services;

public sealed class UpdateInstaller
{
    public void StartAndExitAfterUpdate(string downloadedExecutablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadedExecutablePath);

        var targetPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Не удалось определить путь к исполняемому файлу.");

        if (!File.Exists(downloadedExecutablePath))
        {
            throw new FileNotFoundException("Загруженный файл обновления не найден.", downloadedExecutablePath);
        }

        var scriptPath = Path.Combine(
            Path.GetTempPath(),
            $"RequestManagement.LabelPrinter.Update-{Guid.NewGuid():N}.ps1");

        var script = $$"""
            $ErrorActionPreference = 'Stop'
            Add-Type -AssemblyName PresentationFramework

            $processIdToWait = {{Environment.ProcessId}}
            $targetPath = {{ToPowerShellLiteral(targetPath)}}
            $packagePath = {{ToPowerShellLiteral(Path.GetFullPath(downloadedExecutablePath))}}
            $workingDirectory = [System.IO.Path]::GetDirectoryName($targetPath)
            $stagedPath = "${targetPath}.update"
            $backupPath = "${targetPath}.previous"
            $updated = $false

            try {
                while (Get-Process -Id $processIdToWait -ErrorAction SilentlyContinue) {
                    Start-Sleep -Milliseconds 400
                }

                for ($attempt = 0; $attempt -lt 30; $attempt++) {
                    try {
                        if (Test-Path -LiteralPath $stagedPath) {
                            Remove-Item -LiteralPath $stagedPath -Force
                        }

                        Copy-Item -LiteralPath $packagePath -Destination $stagedPath -Force

                        if (Test-Path -LiteralPath $targetPath) {
                            if (Test-Path -LiteralPath $backupPath) {
                                Remove-Item -LiteralPath $backupPath -Force
                            }

                            [System.IO.File]::Replace($stagedPath, $targetPath, $backupPath, $true)
                        }
                        else {
                            Move-Item -LiteralPath $stagedPath -Destination $targetPath -Force
                        }

                        $updated = $true
                        break
                    }
                    catch {
                        Start-Sleep -Seconds 1
                    }
                }

                if (-not $updated) {
                    throw 'Не удалось заменить файл программы. Проверьте права на запись в папку приложения.'
                }

                try {
                    Start-Process -FilePath $targetPath -WorkingDirectory $workingDirectory
                }
                catch {
                    if (Test-Path -LiteralPath $backupPath) {
                        Copy-Item -LiteralPath $backupPath -Destination $targetPath -Force
                    }

                    throw
                }

                Remove-Item -LiteralPath $packagePath -Force -ErrorAction SilentlyContinue
                Remove-Item -LiteralPath $stagedPath -Force -ErrorAction SilentlyContinue
            }
            catch {
                $message = 'Не удалось установить обновление.' + [Environment]::NewLine +
                    [Environment]::NewLine + $_.Exception.Message
                [void][System.Windows.MessageBox]::Show(
                    $message,
                    'Обновление RequestManagement.LabelPrinter',
                    [System.Windows.MessageBoxButton]::OK,
                    [System.Windows.MessageBoxImage]::Error
                )

                if (Test-Path -LiteralPath $targetPath) {
                    Start-Process -FilePath $targetPath -WorkingDirectory $workingDirectory
                }
            }
            finally {
                Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
            }
            """;

        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-WindowStyle");
            startInfo.ArgumentList.Add("Hidden");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(scriptPath);

            _ = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Не удалось запустить установщик обновления.");
        }
        catch
        {
            File.Delete(scriptPath);
            throw;
        }
    }

    private static string ToPowerShellLiteral(string value) =>
        $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";
}
