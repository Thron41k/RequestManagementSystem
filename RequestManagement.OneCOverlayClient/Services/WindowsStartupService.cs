using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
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

    private const int TaskActionExec = 0;
    private const int TaskTriggerLogon = 9;
    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonInteractiveToken = 3;
    private const int TaskRunLevelLeastPrivilege = 0;
    private const int TaskInstancesIgnoreNew = 2;

    private const int ErrorFileNotFound = unchecked((int)0x80070002);
    private const int SchedulerTaskNotFound = unchecked((int)0x8004130F);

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
        var workingDirectory = Path.GetDirectoryName(executablePath)
            ?? throw new InvalidOperationException("Не удалось определить папку приложения.");

        object? taskService = null;
        object? taskFolder = null;
        object? taskDefinition = null;
        object? registrationInfo = null;
        object? settings = null;
        object? principal = null;
        object? triggers = null;
        object? logonTrigger = null;
        object? actions = null;
        object? execAction = null;
        object? registeredTask = null;

        try
        {
            taskService = CreateTaskSchedulerService();
            ((dynamic)taskService).Connect();

            taskFolder = ((dynamic)taskService).GetFolder("\\");
            taskDefinition = ((dynamic)taskService).NewTask(0);

            registrationInfo = ((dynamic)taskDefinition).RegistrationInfo;
            ((dynamic)registrationInfo).Description =
                "Starts OneCOverlayClient when the current user signs in.";

            settings = ((dynamic)taskDefinition).Settings;
            ((dynamic)settings).Enabled = true;
            ((dynamic)settings).StartWhenAvailable = true;
            ((dynamic)settings).DisallowStartIfOnBatteries = false;
            ((dynamic)settings).StopIfGoingOnBatteries = false;
            ((dynamic)settings).ExecutionTimeLimit = "PT0S";
            ((dynamic)settings).MultipleInstances = TaskInstancesIgnoreNew;

            principal = ((dynamic)taskDefinition).Principal;
            ((dynamic)principal).UserId = userSid;
            ((dynamic)principal).LogonType = TaskLogonInteractiveToken;
            ((dynamic)principal).RunLevel = TaskRunLevelLeastPrivilege;

            triggers = ((dynamic)taskDefinition).Triggers;
            logonTrigger = ((dynamic)triggers).Create(TaskTriggerLogon);
            ((dynamic)logonTrigger).Enabled = true;
            ((dynamic)logonTrigger).UserId = userSid;
            ((dynamic)logonTrigger).Delay = "PT3S";

            actions = ((dynamic)taskDefinition).Actions;
            execAction = ((dynamic)actions).Create(TaskActionExec);
            ((dynamic)execAction).Path = executablePath;
            ((dynamic)execAction).WorkingDirectory = workingDirectory;

            registeredTask = ((dynamic)taskFolder).RegisterTaskDefinition(
                taskName,
                taskDefinition,
                TaskCreateOrUpdate,
                userSid,
                null,
                TaskLogonInteractiveToken,
                null);
        }
        catch (COMException exception)
        {
            throw CreateTaskSchedulerException(
                "Не удалось зарегистрировать задачу автозапуска",
                exception);
        }
        finally
        {
            ReleaseComObject(registeredTask);
            ReleaseComObject(execAction);
            ReleaseComObject(actions);
            ReleaseComObject(logonTrigger);
            ReleaseComObject(triggers);
            ReleaseComObject(principal);
            ReleaseComObject(settings);
            ReleaseComObject(registrationInfo);
            ReleaseComObject(taskDefinition);
            ReleaseComObject(taskFolder);
            ReleaseComObject(taskService);
        }
    }

    private static void DeleteStartupTask()
    {
        var taskName = GetTaskName(GetCurrentUserSid());

        object? taskService = null;
        object? taskFolder = null;

        try
        {
            taskService = CreateTaskSchedulerService();
            ((dynamic)taskService).Connect();
            taskFolder = ((dynamic)taskService).GetFolder("\\");

            ((dynamic)taskFolder).DeleteTask(taskName, 0);
        }
        catch (Exception exception) when (IsTaskNotFound(exception))
        {
            // The task is already absent.
        }
        catch (COMException exception)
        {
            throw CreateTaskSchedulerException(
                "Не удалось удалить задачу автозапуска",
                exception);
        }
        finally
        {
            ReleaseComObject(taskFolder);
            ReleaseComObject(taskService);
        }
    }

    private static bool IsStartupTaskRegistered()
    {
        var taskName = GetTaskName(GetCurrentUserSid());

        object? taskService = null;
        object? taskFolder = null;
        object? registeredTask = null;

        try
        {
            taskService = CreateTaskSchedulerService();
            ((dynamic)taskService).Connect();
            taskFolder = ((dynamic)taskService).GetFolder("\\");
            registeredTask = ((dynamic)taskFolder).GetTask(taskName);

            return registeredTask is not null;
        }
        catch (Exception exception) when (IsTaskNotFound(exception))
        {
            // A missing task is the normal state before auto-start is enabled.
            return false;
        }
        catch (COMException exception)
        {
            throw CreateTaskSchedulerException(
                "Не удалось проверить регистрацию автозапуска",
                exception);
        }
        finally
        {
            ReleaseComObject(registeredTask);
            ReleaseComObject(taskFolder);
            ReleaseComObject(taskService);
        }
    }

    private static object CreateTaskSchedulerService()
    {
        var schedulerType = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)
            ?? throw new InvalidOperationException(
                "Компонент Планировщика заданий Windows не зарегистрирован.");

        return Activator.CreateInstance(schedulerType)
            ?? throw new InvalidOperationException(
                "Не удалось создать экземпляр Планировщика заданий Windows.");
    }

    private static InvalidOperationException CreateTaskSchedulerException(
        string message,
        COMException exception) =>
        new(
            $"{message}. HRESULT: 0x{exception.HResult:X8}. {exception.Message}",
            exception);

    private static bool IsTaskNotFound(Exception exception) =>
        exception is FileNotFoundException ||
        exception.HResult is ErrorFileNotFound or SchedulerTaskNotFound;

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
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

    private static string GetCurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value
            ?? throw new InvalidOperationException(
                "Не удалось определить SID текущего пользователя Windows.");
    }

    private static string GetTaskName(string userSid) =>
        $"{TaskNamePrefix}{userSid}";
}
