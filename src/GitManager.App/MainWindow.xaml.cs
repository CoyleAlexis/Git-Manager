using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitManager.Core;

namespace GitManager.App;

public partial class MainWindow : Window
{
    private readonly AccountStore _store;
    private readonly AppSettings _settings = new();
    private readonly SessionMemory _memory = new();
    private readonly TrayIcon _tray;
    private bool _exiting; // false = closing the window only hides it; true = really quit

    // The hook program is copied next to the app (in a "hook" folder) when the app is built.
    private readonly HookInstaller _installer = new(Path.Combine(AppContext.BaseDirectory, "hook"));

    /// <summary>One line of the list: the account, plus whether it is the default one.</summary>
    private record AccountRow(Account Account, bool IsDefault);

    public MainWindow()
    {
        InitializeComponent();
        _tray = new TrayIcon(ShowFromTray, ExitApp);
        // If Windows is shutting down or you are signing out, never block it by refusing to close.
        Application.Current.SessionEnding += (_, _) => _exiting = true;
        try
        {
            _store = new AccountStore();
        }
        catch (InvalidDataException ex)
        {
            MessageBox.Show(ex.Message, "Git Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            Application.Current.Shutdown();
            throw;
        }
        RefreshList();
        RefreshInstallStatus();
        RefreshMemoryStatus();
        // Commits happen while this window is open, so look again whenever it comes to the front.
        Activated += (_, _) => RefreshMemoryStatus();
    }

    /// <summary>Brings the window back from the tray (or to the front if it is already showing).</summary>
    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        // Windows won't always let a background app take focus. Flipping Topmost makes it come to the front.
        Topmost = true;
        Topmost = false;
    }

    private void ExitApp()
    {
        _exiting = true;
        Application.Current.Shutdown();
    }

    // The X button hides the window to the tray. Only "Exit" in the tray menu really quits.
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_exiting)
        {
            _tray.Dispose();
        }
        else
        {
            e.Cancel = true;
            Hide();
            _tray.NotifyHidden();
        }
        base.OnClosing(e);
    }

    private Account? Selected => (AccountList.SelectedItem as AccountRow)?.Account;

    /// <summary>Reloads the list from the store and updates which buttons are usable.</summary>
    private void RefreshList()
    {
        AccountList.ItemsSource = null;
        AccountList.ItemsSource = _store.Accounts
            .Select(a => new AccountRow(a, a.Id == _settings.DefaultAccountId))
            .ToList();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        UpdateButton.IsEnabled = Selected != null;
        RemoveButton.IsEnabled = Selected != null;
        DefaultButton.IsEnabled = Selected != null;
    }

    // Picking an account in the list fills the form so you can edit it.
    private void AccountList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Selected != null)
        {
            NameBox.Text = Selected.Name;
            EmailBox.Text = Selected.Email;
        }
        UpdateButtons();
    }

    private void AddButton_Click(object sender, RoutedEventArgs e) =>
        Run(() => { _store.Add(NameBox.Text, EmailBox.Text); ClearForm(); });

    private void UpdateButton_Click(object sender, RoutedEventArgs e) =>
        Run(() => { _store.Update(Selected!.Id, NameBox.Text, EmailBox.Text); ClearForm(); });

    private void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        var account = Selected!;
        var answer = MessageBox.Show($"Remove \"{account.Name}\" ({account.Email})?", "Git Manager",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes)
            Run(() => { _store.Remove(account.Id); ClearForm(); });
    }

    private void DefaultButton_Click(object sender, RoutedEventArgs e) =>
        Run(() => _settings.SetDefault(Selected!.Id));

    /// <summary>Shows whether the global hook is installed, and what the button will do.</summary>
    private void RefreshInstallStatus()
    {
        try
        {
            var status = _installer.GetStatus();
            switch (status.State)
            {
                case InstallState.Installed:
                    InstallStatusText.Text = "Installed. Git asks which account to use when you commit.";
                    _tray.SetStatus("Global hook: installed");
                    InstallButton.Content = "Uninstall";
                    InstallButton.IsEnabled = true;
                    break;
                case InstallState.OtherHooksPath:
                    _tray.SetStatus("Global hook: not installed");
                    InstallStatusText.Text = $"Not installed. Your global core.hooksPath is already set to \"{status.CurrentHooksPath}\", so I left it alone.";
                    InstallButton.Content = "Install";
                    InstallButton.IsEnabled = false;
                    break;
                default:
                    InstallStatusText.Text = "Not installed. Git won't ask which account to use.";
                    _tray.SetStatus("Global hook: not installed");
                    InstallButton.Content = "Install";
                    InstallButton.IsEnabled = true;
                    break;
            }
        }
        catch (InvalidOperationException ex)
        {
            InstallStatusText.Text = ex.Message;
            _tray.SetStatus("Global hook: unknown");
            InstallButton.IsEnabled = false;
        }
    }

    /// <summary>Shows which project the hook is staying quiet about, if any.</summary>
    private void RefreshMemoryStatus()
    {
        string? repo = _memory.GetRemembered();
        if (repo != null)
        {
            MemoryStatusText.Text = $"{repo}\nGit won't ask about it again until you restart or commit in another project.";
            MemoryStatusText.ToolTip = repo;
        }
        else
        {
            MemoryStatusText.Text = "Nothing. The next commit in any project will ask which account to use.";
            MemoryStatusText.ToolTip = null;
        }
        ForgetButton.IsEnabled = repo != null;
    }

    // Not destructive (the worst case is being asked once more), so no confirmation.
    private void ForgetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _memory.Forget();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Git Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RefreshMemoryStatus();
    }

    private void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        bool installing = _installer.GetStatus().State != InstallState.Installed;
        string question = installing
            ? "This changes your GLOBAL Git config (the .gitconfig in your user folder):\n\n" +
              $"    core.hooksPath = {_installer.HooksDir.Replace('\\', '/')}\n\n" +
              "It affects every repo on this laptop. A backup of your config is saved first, " +
              "and Uninstall undoes it.\n\nInstall?"
            : "This removes core.hooksPath from your global Git config and deletes Git Manager's hook files. " +
              "Your accounts are kept. A backup of your config is saved first.\n\nUninstall?";

        if (MessageBox.Show(question, "Git Manager", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        try
        {
            string? backup = installing ? _installer.Install() : _installer.Uninstall();
            string done = installing ? "Installed." : "Uninstalled.";
            if (backup != null) done += $"\n\nYour previous config was backed up to:\n{backup}";
            MessageBox.Show(done, "Git Manager", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Git Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RefreshInstallStatus();
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e) => ClearForm();

    private void ClearForm()
    {
        AccountList.SelectedItem = null;
        NameBox.Clear();
        EmailBox.Clear();
    }

    /// <summary>Runs a change, shows any validation error in a message box, then refreshes the list.</summary>
    private void Run(Action change)
    {
        try
        {
            change();
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or IOException)
        {
            MessageBox.Show(ex.Message, "Git Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RefreshList();
    }
}





