using System.Text.Json;

namespace GitManager.Core;

/// <summary>
/// Keeps the list of accounts in a JSON file. Every change is saved straight away.
/// </summary>
public class AccountStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly List<Account> _accounts;

    /// <summary>Default location: %LOCALAPPDATA%\GitManager\accounts.json</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GitManager", "accounts.json");

    public AccountStore(string? path = null)
    {
        _path = path ?? DefaultPath;
        _accounts = Load();
    }

    public IReadOnlyList<Account> Accounts => _accounts;

    public Account Add(string name, string email)
    {
        var account = new Account(Guid.NewGuid(), Validate(name, "Name"), ValidateEmail(email));
        _accounts.Add(account);
        Save();
        return account;
    }

    public void Update(Guid id, string name, string email)
    {
        int index = _accounts.FindIndex(a => a.Id == id);
        if (index < 0) throw new KeyNotFoundException("That account no longer exists.");
        _accounts[index] = new Account(id, Validate(name, "Name"), ValidateEmail(email));
        Save();
    }

    public void Remove(Guid id)
    {
        _accounts.RemoveAll(a => a.Id == id);
        Save();
    }

    private List<Account> Load()
    {
        if (!File.Exists(_path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<Account>>(File.ReadAllText(_path)) ?? [];
        }
        catch (JsonException ex)
        {
            // Don't silently start empty: the next Save would overwrite the broken file.
            throw new InvalidDataException($"Could not read {_path}. Fix or delete the file. ({ex.Message})");
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(_accounts, JsonOptions));
    }

    private static string Validate(string value, string field)
    {
        value = value.Trim();
        if (value.Length == 0) throw new ArgumentException($"{field} can't be empty.");
        return value;
    }

    private static string ValidateEmail(string email)
    {
        email = Validate(email, "Email");
        if (!email.Contains('@')) throw new ArgumentException("Email must contain an @.");
        return email;
    }
}
