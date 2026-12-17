using System.Reflection;
using System.Text;

namespace GitManager.Core;

public enum InstallState
{
    NotInstalled,
    Installed,
    /// <summary>Your global core.hooksPath already points somewhere else. We don't override that.</summary>
    OtherHooksPath,
}

public record InstallStatus(InstallState State, string? CurrentHooksPath);

/// <summary>
/// Installs and removes Git Manager's global hook. This is the one place that changes your global Git config.
///
/// Install does this, in this order:
///   1. copies the hook program to  &lt;data folder&gt;\bin  (so it keeps working if you move or rebuild the project)
///   2. writes the hook scripts to  &lt;data folder&gt;\hooks
///   3. backs up your global .gitconfig
///   4. sets the global core.hooksPath to that hooks folder   (last, so a failure never leaves it pointing nowhere)
/// Uninstall backs up the config, removes core.hooksPath, and deletes the two folders.
/// Your accounts, settings and session memory are never deleted.
/// </summary>
public class HookInstaller
{
    // Keep in sync with scripts/make-hooks.ps1. Left out on purpose: reference-transaction,
    // post-index-change and fsmonitor-watchman (they run on almost every Git command).
    private static readonly string[] HookNames =
    [
        "applypatch-msg", "pre-applypatch", "post-applypatch",
        "pre-commit", "pre-merge-commit", "prepare-commit-msg", "commit-msg", "post-commit",
        "pre-rebase", "post-checkout", "post-merge", "post-rewrite",
        "pre-push", "pre-auto-gc", "push-to-checkout", "sendemail-validate",
        "pre-receive", "update", "proc-receive", "post-receive", "post-update",
    ];

    private const string HooksPathKey = "core.hooksPath";
    private const string ExeName = "GitManager.Hook.exe";

    private readonly string _hookSourceDir;
    private readonly string _dataDir;

    /// <param name="hookSourceDir">The folder that holds the built hook program (GitManager.Hook.exe and its files).</param>
    public HookInstaller(string hookSourceDir, string? dataDir = null)
    {
        _hookSourceDir = hookSourceDir;
        _dataDir = dataDir ?? AppPaths.DataDir;
    }

    public string BinDir => Path.Combine(_dataDir, "bin");
    public string HooksDir => Path.Combine(_dataDir, "hooks");
    public string BackupDir => Path.Combine(_dataDir, "backups");

    // Git wants forward slashes in config values.
    private string HooksDirForGit => HooksDir.Replace('\\', '/');

    public InstallStatus GetStatus()
    {
        string? current = GlobalGitConfig.Get(HooksPathKey);
        if (current == null) return new InstallStatus(InstallState.NotInstalled, null);
        return Normalize(current) == Normalize(HooksDirForGit)
            ? new InstallStatus(InstallState.Installed, current)
            : new InstallStatus(InstallState.OtherHooksPath, current);
    }

    /// <summary>Installs (or updates) the global hook. Returns the path of the config backup, or null if there was no config file yet.</summary>
    public string? Install()
    {
        var status = GetStatus();
        if (status.State == InstallState.OtherHooksPath)
            throw new InvalidOperationException(
                $"Your global core.hooksPath is already set to \"{status.CurrentHooksPath}\". " +
                "Git Manager won't replace it. Remove it yourself first if you want to install.");

        if (!File.Exists(Path.Combine(_hookSourceDir, ExeName)))
            throw new FileNotFoundException($"Can't find the hook program in {_hookSourceDir}. Build the whole solution first.");

        CopyFolder(_hookSourceDir, BinDir);
        WriteHookScripts();

        string? backup = BackupGlobalConfig();
        GlobalGitConfig.Set(HooksPathKey, HooksDirForGit);
        return backup;
    }

    /// <summary>Removes the global hook. Returns the path of the config backup, or null if there was nothing to back up.</summary>
    public string? Uninstall()
    {
        var status = GetStatus();
        if (status.State == InstallState.OtherHooksPath)
            throw new InvalidOperationException(
                $"Your global core.hooksPath is \"{status.CurrentHooksPath}\", which isn't Git Manager's, so I left it alone.");

        string? backup = null;
        if (status.State == InstallState.Installed)
        {
            backup = BackupGlobalConfig();
            GlobalGitConfig.Unset(HooksPathKey);
        }
        DeleteFolder(HooksDir);
        DeleteFolder(BinDir);
        return backup;
    }

    private void WriteHookScripts()
    {
        string exePath = Path.Combine(BinDir, ExeName).Replace('\\', '/'); // forward slashes are safe inside sh
        string script = ReadTemplate().Replace("__GIT_MANAGER_EXE__", exePath).Replace("\r\n", "\n");

        Directory.CreateDirectory(HooksDir);
        // No BOM and LF line endings: Git's sh can't run a script that has either.
        foreach (string name in HookNames)
            File.WriteAllText(Path.Combine(HooksDir, name), script, new UTF8Encoding(false));
    }

    // hooks/hook.sh is built into the program, so there is only one copy of the script in the project.
    private static string ReadTemplate()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("hook.sh")
            ?? throw new InvalidOperationException("The hook script template is missing from the program.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private string? BackupGlobalConfig()
    {
        string? configFile = GlobalGitConfig.ConfigFilePath();
        if (configFile == null) return null;
        Directory.CreateDirectory(BackupDir);
        string backup = Path.Combine(BackupDir, $"gitconfig-{DateTime.Now:yyyyMMdd-HHmmss-fff}.bak");
        File.Copy(configFile, backup);
        return backup;
    }

    private static void CopyFolder(string from, string to)
    {
        foreach (string dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: true);
    }

    private static void DeleteFolder(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { } // a file in use (for example a picker still open): not worth failing over
        catch (UnauthorizedAccessException) { }
    }

    private static string Normalize(string path) =>
        path.Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
}
