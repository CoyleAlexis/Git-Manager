namespace GitManager.Core;

/// <summary>Where Git Manager keeps its files.</summary>
public static class AppPaths
{
    /// <summary>
    /// %LOCALAPPDATA%\GitManager, unless the GITMANAGER_DATA_DIR environment variable is set.
    /// The variable exists so tests can use a throwaway folder instead of your real data.
    /// </summary>
    public static string DataDir
    {
        get
        {
            string? overrideDir = Environment.GetEnvironmentVariable("GITMANAGER_DATA_DIR");
            return !string.IsNullOrWhiteSpace(overrideDir)
                ? overrideDir
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitManager");
        }
    }
}
