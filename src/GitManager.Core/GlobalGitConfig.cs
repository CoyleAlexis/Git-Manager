namespace GitManager.Core;

/// <summary>
/// The ONLY place that reads or writes your GLOBAL Git config (the .gitconfig in your user folder).
/// GitConfig (the other class) only ever touches one repo. Keeping the two apart makes it easy to see
/// which code can affect every repo on the laptop.
/// Git honors the GIT_CONFIG_GLOBAL environment variable, so tests can point this at a fake file.
/// </summary>
public static class GlobalGitConfig
{
    // "--global" doesn't need a repo, so run from the user folder.
    private static string WorkDir => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The global value of a key, or null if it isn't set.</summary>
    public static string? Get(string key)
    {
        var result = GitConfig.RunGit(WorkDir, "config", "--global", "--get", key);
        if (result.ExitCode == 0) return result.Output;
        if (result.ExitCode == 1) return null; // not set
        throw new InvalidOperationException($"git config failed: {result.Error}");
    }

    public static void Set(string key, string value)
    {
        var result = GitConfig.RunGit(WorkDir, "config", "--global", key, value);
        if (result.ExitCode != 0) throw new InvalidOperationException($"Could not set {key}: {result.Error}");
    }

    /// <summary>Removes a key. Not an error if it wasn't set.</summary>
    public static void Unset(string key)
    {
        var result = GitConfig.RunGit(WorkDir, "config", "--global", "--unset", key);
        if (result.ExitCode != 0 && result.ExitCode != 5) // 5 = "key wasn't there"
            throw new InvalidOperationException($"Could not remove {key}: {result.Error}");
    }

    /// <summary>The file Git reads the global config from, or null if there is none yet.</summary>
    public static string? ConfigFilePath()
    {
        var result = GitConfig.RunGit(WorkDir, "config", "--global", "--list", "--show-origin");
        if (result.ExitCode != 0 || result.Output.Length == 0) return null;
        // First line looks like:  file:C:/Users/you/.gitconfig<TAB>user.name=Your Name
        string origin = result.Output.Split('\n')[0].Split('\t')[0].Trim();
        if (!origin.StartsWith("file:")) return null;
        string path = origin["file:".Length..].Trim('"');
        return File.Exists(path) ? path : null;
    }
}

