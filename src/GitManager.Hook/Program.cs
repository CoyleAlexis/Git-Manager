using GitManager.Core;

namespace GitManager.Hook;

public static class Program
{
    // Exit code 0 = let the commit continue. Anything else = stop the commit.
    // The hook script passes the name of the Git hook that called us: "pre-commit" (the default)
    // or "pre-merge-commit". It only changes the wording of our messages.
    // WPF windows need an STA thread, hence the attribute.
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            return Run(isMerge: args.Length > 0 && args[0] == "pre-merge-commit");
        }
        catch (Exception ex)
        {
            // If Git Manager itself breaks, don't trap you: let the commit go through.
            Console.Error.WriteLine($"Git Manager: something went wrong, not blocking the commit. ({ex.Message})");
            return 0;
        }
    }

    private static int Run(bool isMerge)
    {
        string? repo = GitConfig.FindRepoRoot(Environment.CurrentDirectory);
        if (repo == null) return 0; // not in a repo, nothing to do

        // Already asked about this project in this sign-in session? Then stay out of the way.
        var memory = new SessionMemory();
        if (memory.IsRemembered(repo)) return 0;

        var store = new AccountStore();
        var settings = new AppSettings();

        if (store.Accounts.Count == 0)
        {
            Console.Error.WriteLine("Git Manager: no accounts yet. Open the Git Manager app and add some. Not blocking the commit.");
            return 0;
        }

        Account? chosen = Ask(repo, store, settings);

        if (chosen == null)
        {
            // Cancelled: fall back to the default account.
            chosen = settings.GetDefault(store);
            if (chosen == null)
            {
                Console.Error.WriteLine("Git Manager: picker cancelled and no default account is set, so nothing was changed. " +
                    (isMerge ? "Merge stopped." : "Commit stopped."));
                return 1;
            }
            Console.Error.WriteLine("Git Manager: picker cancelled, using the default account.");
        }

        GitConfig.SetLocalIdentity(repo, chosen.Name, chosen.Email);
        memory.Remember(repo);
        Console.Error.WriteLine($"Git Manager: this repo will now commit as {chosen.Name} <{chosen.Email}>.");
        if (isMerge)
        {
            // Git leaves the merge in progress when this hook fails, so it is finished with "git commit", not another "git merge".
            Console.Error.WriteLine("Git Manager: merge stopped on purpose, before the merge commit was made.");
            Console.Error.WriteLine("Git Manager: run \"git commit\" to finish the merge.");
        }
        else
        {
            Console.Error.WriteLine("Git Manager: commit stopped on purpose. Run your commit again.");
        }
        return 1;
    }

    // Kept in its own method on purpose: .NET loads WPF (slow) only when this method is first used,
    // so the common "already answered" path never pays for it.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static Account? Ask(string repo, AccountStore store, AppSettings settings)
    {
        var picker = new PickerWindow(repo, store.Accounts, settings.GetDefault(store));
        return picker.ShowDialog() == true ? picker.Chosen : null;
    }
}

