using System.IO;
using Microsoft.Win32;

namespace GitManager.App;

public enum StartupState
{
    Off,
    /// <summary>On, and the entry points at this very copy of the program.</summary>
    OnForThisCopy,
    /// <summary>On, but the entry points at a different GitManager.App.exe (another folder, or a Debug build).</summary>
    OnForOtherCopy,
    /// <summary>The entry exists, but you switched it off in Windows (Settings > Apps > Startup, or Task Manager).</summary>
    DisabledByWindows,
}

/// <summary>
/// "Start with Windows": one entry in your user's startup list (HKEY_CURRENT_USER, so no admin rights,
/// and nothing system-wide). Windows then runs  "path\GitManager.App.exe" --tray  when you sign in.
/// Only the value named "GitManager" is ever touched.
/// </summary>
public sealed class StartupRegistration
{
    private const string ValueName = "GitManager";
    private const string RealRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Windows keeps your on/off choice for each startup entry here, separate from the entry itself.
    private const string RealApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private readonly string _exePath;
    private readonly string _runKey;
    private readonly string _approvedKey;

    /// <param name="exePath">The GitManager.App.exe to start at sign-in.</param>
    /// <param name="testRoot">For tests only: a registry path to use instead of the real startup list.</param>
    public StartupRegistration(string exePath, string? testRoot = null)
    {
        _exePath = exePath;
        _runKey = testRoot == null ? RealRunKey : $@"{testRoot}\Run";
        _approvedKey = testRoot == null ? RealApprovedKey : $@"{testRoot}\StartupApproved\Run";
    }

    /// <summary>
    /// The path of the running GitManager.App.exe, or null if we were started some other way
    /// (for example "dotnet GitManager.App.dll"), where a startup entry would start the wrong program.
    /// </summary>
    public static string? CurrentExePath()
    {
        string? path = Environment.ProcessPath;
        return path != null && string.Equals(Path.GetFileName(path), "GitManager.App.exe", StringComparison.OrdinalIgnoreCase)
            ? path
            : null;
    }

    /// <summary>What Windows will run: the path in quotes (it may contain spaces), plus --tray so no window pops up.</summary>
    public string Command => $"\"{_exePath}\" --tray";

    /// <summary>Where the current entry points, if it points somewhere other than here.</summary>
    public string? OtherPath { get; private set; }

    public StartupState GetState()
    {
        OtherPath = null;
        using var run = Registry.CurrentUser.OpenSubKey(_runKey);
        if (run?.GetValue(ValueName) is not string command) return StartupState.Off;

        string target = ExePathOf(command);
        if (!string.Equals(target, _exePath, StringComparison.OrdinalIgnoreCase))
        {
            OtherPath = target;
            return StartupState.OnForOtherCopy;
        }
        return IsDisabledByWindows() ? StartupState.DisabledByWindows : StartupState.OnForThisCopy;
    }

    /// <summary>Turns it on for this copy. If you had switched it off in Windows, that is undone too: you just asked for it.</summary>
    public void Enable()
    {
        using var run = Registry.CurrentUser.CreateSubKey(_runKey);
        run.SetValue(ValueName, Command, RegistryValueKind.String);
        RemoveApprovedValue();
    }

    /// <summary>Turns it off by removing our entry. Other programs' entries are never touched.</summary>
    public void Disable()
    {
        using var run = Registry.CurrentUser.OpenSubKey(_runKey, writable: true);
        run?.DeleteValue(ValueName, throwOnMissingValue: false);
        RemoveApprovedValue();
    }

    // The first byte of Windows' value is 2 (or 6) when the entry is enabled and 3 (or 7) when you switched it off.
    private bool IsDisabledByWindows()
    {
        using var approved = Registry.CurrentUser.OpenSubKey(_approvedKey);
        return approved?.GetValue(ValueName) is byte[] { Length: > 0 } bytes && (bytes[0] & 1) == 1;
    }

    private void RemoveApprovedValue()
    {
        using var approved = Registry.CurrentUser.OpenSubKey(_approvedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    // "C:\path with spaces\app.exe" --tray   ->   C:\path with spaces\app.exe
    private static string ExePathOf(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            int close = command.IndexOf('"', 1);
            return close > 0 ? command[1..close] : command[1..];
        }
        int space = command.IndexOf(' ');
        return space > 0 ? command[..space] : command;
    }
}
