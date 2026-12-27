using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Xml.Linq;
using Microsoft.Win32;

namespace OneCOverlayClient.Services;

/// <summary>
/// Manages interactive startup for the current Windows user.
/// </summary>
public sealed class WindowsStartupService
{
    private const string LegacyRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string LegacyValueName = "OneCOverlayClient";
    private const string TaskNamePrefix = "OneCOverlayClient-";
    private const string TaskSchedulerNamespace = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private const int ProcessTimeoutMilliseconds = 15_000;

    public bool IsEnabled =>
        IsStartupTaskRegistered() || IsLegacyStartupEnabled();

    /// <summary>
    /// Migrates an existing Run-key registration to Task Scheduler.
    /// This keeps auto-start enabled on computers that use a custom RDP shell.
    /// </summary>
    public void MigrateLegacyRegistration()
    {
        if (IsLegacyStartupEnabled())
        {
            SetEnabled(enabled: true);
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            DeleteStartupTask();
            RemoveLegacyStartupRegistration();
            return;
        }

        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathFullyQualified(executablePath))
        {
            throw new InvalidOperationException(
                "Не удалось определить полный путь к исполняемому файлу приложения.");
        }

        RegisterStartupTask(Path.GetFullPath(executablePath));
        RemoveLegacyStartupRegistration();
    }

    private static void RegisterStartupTask(string executablePath)
    {
        var userSid = GetCurrentUserSid();
        var taskName = GetTaskName(userSid);
        var taskXmlPath = Path.Combine(
            Path.GetTempPath(),
            $"OneCOverlayClient.Startup-{Guid.NewGuid():N}.xml");

        try
        {
            CreateTaskDefinition(executablePath, userSid).Save(taskXmlPath);

            RunSchtasks(
                throwOnFailure: true,
                "/Create",
                "/TN",
                taskName,
                "/XML",
                taskXmlPath,
                "/F");
        }
        finally
        {
            TryDeleteFile(taskXmlPath);
        }
    }

    private static void DeleteStartupTask()
    {
        var taskName = GetTaskName(GetCurrentUserSid());
        if (!IsStartupTaskRegistered(taskName))
        {
            return;
        }

        RunSchtasks(
            throwOnFailure: true,
            "/Delete",
            "/TN",
            taskName,
            "/F");
    }

    private static bool IsStartupTaskRegistered() =>
        IsStartupTaskRegistered(GetTaskName(GetCurrentUserSid()));

    private static bool IsStartupTaskRegistered(string taskName)
    {
        var result = RunSchtasks(
            throwOnFailure: false,
            "/Query",
            "/TN",
            taskName);

        return result.ExitCode == 0;
    }

    private static bool IsLegacyStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(LegacyRunKeyPath, writable: false);
        var command = key?.GetValue(LegacyValueName) as string;
        return !string.IsNullOrWhiteSpace(command);
    }

    private static void RemoveLegacyStartupRegistration()
    {
        using var key = Registry.CurrentUser.OpenSubKey(LegacyRunKeyPath, writable: true);
        key?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
    }

    private static XDocument CreateTaskDefinition(string executablePath, string userSid)
    {
        var taskNamespace = XNamespace.Get(TaskSchedulerNamespace);
        var workingDirectory = Path.GetDirectoryName(executablePath)
            ?? throw new InvalidOperationException("Не удалось определить папку приложения.");

        return new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(
                taskNamespace + "Task",
                new XAttribute("version", "1.2"),
                new XElement(
                    taskNamespace + "RegistrationInfo",
                    new XElement(
                        taskNamespace + "Description",
                        "Starts OneCOverlayClient when the current user signs in.")),
                new XElement(
                    taskNamespace + "Triggers",
                    new XElement(
                        taskNamespace + "LogonTrigger",
                        new XElement(taskNamespace + "Enabled", "true"),
                        new XElement(taskNamespace + "UserId", userSid),
                        new XElement(taskNamespace + "Delay", "PT3S"))),
                new XElement(
                    taskNamespace + "Principals",
                    new XElement(
                        taskNamespace + "Principal",
                        new XAttribute("id", "CurrentUser"),
                        new XElement(taskNamespace + "UserId", userSid),
                        new XElement(taskNamespace + "LogonType", "InteractiveToken"),
                        new XElement(taskNamespace + "RunLevel", "LeastPrivilege"))),
                new XElement(
                    taskNamespace + "Settings",
                    new XElement(taskNamespace + "MultipleInstancesPolicy", "IgnoreNew"),
                    new XElement(taskNamespace + "DisallowStartIfOnBatteries", "false"),
                    new XElement(taskNamespace + "StopIfGoingOnBatteries", "false"),
                    new XElement(taskNamespace + "AllowHardTerminate", "true"),
                    new XElement(taskNamespace + "StartWhenAvailable", "true"),
                    new XElement(taskNamespace + "ExecutionTimeLimit", "PT0S"),
                    new XElement(taskNamespace + "Enabled", "true")),
                new XElement(
                    taskNamespace + "Actions",
                    new XAttribute("Context", "CurrentUser"),
                    new XElement(
                        taskNamespace + "Exec",
                        new XElement(taskNamespace + "Command", executablePath),
                        new XElement(taskNamespace + "WorkingDirectory", workingDirectory)))));
    }

    private static string GetCurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value
            ?? throw new InvalidOperationException(
                "Не удалось определить SID текущего пользователя Windows.");
    }

    private static string GetTaskName(string userSid) =>
        $"{TaskNamePrefix}{userSid}";

    private static SchtasksResult RunSchtasks(bool throwOnFailure, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException(
                "Не удалось запустить средство управления Планировщиком заданий Windows.");

        var standardOutputTask = process.StandardOutput.ReadToEndAsync();
        var standardErrorTask = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(ProcessTimeoutMilliseconds))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Preserve the timeout as the primary error.
            }

            throw new InvalidOperationException(
                "Планировщик заданий Windows не ответил за отведённое время.");
        }

        Task.WaitAll(standardOutputTask, standardErrorTask);

        var result = new SchtasksResult(
            process.ExitCode,
            standardOutputTask.Result,
            standardErrorTask.Result);

        if (throwOnFailure && result.ExitCode != 0)
        {
            var details = string.Join(
                Environment.NewLine,
                new[] { result.StandardOutput, result.StandardError }
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value.Trim()));

            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(details)
                    ? $"Не удалось выполнить команду Планировщика заданий Windows (код {result.ExitCode})."
                    : $"Не удалось выполнить команду Планировщика заданий Windows: {details}");
        }

        return result;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Temporary task definition cleanup must not hide registration errors.
        }
    }

    private sealed record SchtasksResult(
        int ExitCode,
        string StandardOutput,
        string StandardError);
}
