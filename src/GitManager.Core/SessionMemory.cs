using System.Text.Json;

namespace GitManager.Core;

/// <summary>
/// Remembers the last project you answered the picker for, and during which sign-in session.
/// The hook skips asking while BOTH are still true:
///   - you are still in the same project as last time, and
///   - you have not restarted/shut down since (same sign-in session).
/// It only holds ONE project: working in project B and going back to A asks again.
/// Forget() (the "Forget" button in the app) makes it ask again right away.
/// </summary>
public class SessionMemory
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;

    public SessionMemory(string? path = null)
    {
        _path = path ?? Path.Combine(AppPaths.DataDir, "session.json");
    }

    /// <summary>True if we already asked about this repo in this sign-in session.</summary>
    public bool IsRemembered(string repoRoot)
    {
        string? remembered = GetRemembered();
        return remembered != null && SameRepo(remembered, repoRoot);
    }

    /// <summary>
    /// The project we are currently staying quiet about, or null if there is none.
    /// A project saved in an earlier sign-in session (before your last restart) counts as none.
    /// </summary>
    public string? GetRemembered()
    {
        long? now = CurrentSession();
        if (now == null || !File.Exists(_path)) return null; // unknown session: safer to ask
        try
        {
            var saved = JsonSerializer.Deserialize<Data>(File.ReadAllText(_path));
            return saved != null && saved.SessionStart == now ? saved.Repo : null;
        }
        catch (JsonException)
        {
            return null; // broken file: just ask again
        }
    }

    /// <summary>
    /// Makes the hook ask again, even in the project you just answered for.
    /// It only forgets the "stay quiet" memory. The identity already saved in the repo is left as it is.
    /// </summary>
    public void Forget() => File.Delete(_path); // does nothing if the file isn't there
    /// <summary>Records that we just asked about this repo, in the current sign-in session.</summary>
    public void Remember(string repoRoot)
    {
        long? now = CurrentSession();
        if (now == null) return; // can't tell sessions apart, so don't remember anything
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(new Data(NormalizeRepo(repoRoot), now.Value), JsonOptions));
    }

    private static long? CurrentSession() => LogonSession.GetStartTimeUtc()?.ToFileTimeUtc();

    // Windows paths aren't case sensitive, and a trailing slash shouldn't make two paths "different".
    private static string NormalizeRepo(string repo) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo));

    private static bool SameRepo(string a, string b) =>
        string.Equals(a, NormalizeRepo(b), StringComparison.OrdinalIgnoreCase);

    // The shape of the JSON file. SessionStart is a Windows FILETIME number.
    private record Data(string Repo, long SessionStart);
}


