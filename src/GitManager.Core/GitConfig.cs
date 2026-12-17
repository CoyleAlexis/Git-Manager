using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace GitManager.Core;

/// <summary>A name and email as Git sees them. Either can be null if it isn't set.</summary>
public record GitIdentity(string? Name, string? Email);

/// <summary>
/// Talks to Git by running the real "git" program, the same way you would in a terminal.
/// Only ever reads, or writes to ONE repo's local config. Never touches global settings.
/// </summary>
public static class GitConfig
{
    /// <summary>
    /// Finds the top folder of the repo that contains <paramref name="directory"/>.
    /// Returns null if the folder isn't inside a repo.
    /// </summary>
    public static string? FindRepoRoot(string directory)
    {
        // Fast path: a folder that holds ".git" (a folder, or a file for worktrees) IS a repo root.
        // Git always starts hooks there, so this saves starting a git process on every commit.
        string dotGit = Path.Combine(directory, ".git");
        if (Directory.Exists(dotGit) || File.Exists(dotGit)) return Path.GetFullPath(directory);

        var result = RunGit(directory, "rev-parse", "--show-toplevel");
        return result.ExitCode == 0 ? Path.GetFullPath(result.Output) : null;
    }

    /// <summary>The identity stored in this repo's own config (.git/config). Null parts mean "not set here".</summary>
    public static GitIdentity GetLocalIdentity(string repoRoot) => Read(repoRoot, "--local");

    /// <summary>The identity a commit here would really use: local first, then global, and so on.</summary>
    public static GitIdentity GetEffectiveIdentity(string repoRoot) => Read(repoRoot);

    /// <summary>Sets user.name and user.email in this repo's own config only.</summary>
    public static void SetLocalIdentity(string repoRoot, string name, string email)
    {
        Write(repoRoot, "user.name", name);
        Write(repoRoot, "user.email", email);
    }

    private static GitIdentity Read(string repoRoot, params string[] scope) =>
        new(ReadKey(repoRoot, "user.name", scope), ReadKey(repoRoot, "user.email", scope));

    private static string? ReadKey(string repoRoot, string key, string[] scope)
    {
        var result = RunGit(repoRoot, ["config", .. scope, "--get", key]);
        if (result.ExitCode == 0) return result.Output;
        if (result.ExitCode == 1) return null; // git's way of saying "this key isn't set"
        throw new InvalidOperationException($"git config failed: {result.Error}");
    }

    private static void Write(string repoRoot, string key, string value)
    {
        var result = RunGit(repoRoot, "config", "--local", key, value);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"Could not set {key}: {result.Error}");
    }

    internal record GitResult(int ExitCode, string Output, string Error);

    /// <summary>Runs "git" with the given arguments, starting in <paramref name="workingDirectory"/>.</summary>
    internal static GitResult RunGit(string workingDirectory, params string[] args)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // ArgumentList lets .NET handle quotes and spaces for us, so names like "José O'Neil" are safe.
        foreach (var arg in args) info.ArgumentList.Add(arg);

        try
        {
            using var process = Process.Start(info)!;
            // Read both streams before waiting, otherwise a full buffer could freeze git.
            var errorTask = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return new GitResult(process.ExitCode, output.Trim(), errorTask.Result.Trim());
        }
        catch (Win32Exception)
        {
            throw new InvalidOperationException("Could not run git. Is Git installed and on the PATH?");
        }
    }
}


