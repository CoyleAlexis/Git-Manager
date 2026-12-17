using System.Text.Json;

namespace GitManager.Core;

/// <summary>
/// Small user preferences, saved in settings.json. For now: which account is the default.
/// The default is used when you close the picker without choosing.
/// It is stored here (not in the code) so your email never ends up in the source.
/// </summary>
public class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;

    public AppSettings(string? path = null)
    {
        _path = path ?? Path.Combine(AppPaths.DataDir, "settings.json");
        try
        {
            if (File.Exists(_path))
                DefaultAccountId = JsonSerializer.Deserialize<Data>(File.ReadAllText(_path))?.DefaultAccountId;
        }
        catch (JsonException)
        {
            // A broken settings file only loses one preference, so just start without a default.
        }
    }

    /// <summary>The Id of the default account, or null if none was chosen.</summary>
    public Guid? DefaultAccountId { get; private set; }

    /// <summary>The default account itself, or null if none is set (or it was removed).</summary>
    public Account? GetDefault(AccountStore store) =>
        store.Accounts.FirstOrDefault(a => a.Id == DefaultAccountId);

    public void SetDefault(Guid? accountId)
    {
        DefaultAccountId = accountId;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(new Data(accountId), JsonOptions));
    }

    // The shape of the JSON file.
    private record Data(Guid? DefaultAccountId);
}
