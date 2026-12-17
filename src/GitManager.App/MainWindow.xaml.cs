using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using GitManager.Core;

namespace GitManager.App;

public partial class MainWindow : Window
{
    private readonly AccountStore _store;
    private readonly AppSettings _settings = new();
    private readonly SessionMemory _memory = new();
    // null when started in a way where a startup entry would point at the wrong program (see CurrentExePath).
    // GITMANAGER_STARTUP_TEST_ROOT lets tests use a throwaway registry key instead of your real startup list.
    private readonly StartupRegistration? _startup = StartupRegistration.CurrentExePath() is { } exe
        ? new StartupRegistration(exe, Environment.GetEnvironmentVariable("GITMANAGER_STARTUP_TEST_ROOT"))
        : null;
    private readonly TrayIcon _tray;
    private bool _exiting; // false = closing the window only hides it; true = really quit

    // The hook program is copied next to the app (in a "hook" folder) when the app is built.
    private readonly HookInstaller _installer = new(Path.Combine(AppContext.BaseDirectory, "hook"));

    // What the right-hand card is showing.
    private enum Mode
    {
        None,  // nothing selected
        View,  // looking at an account (fields are read-only)
        Edit,  // changing the selected account
        New,   // filling in a new account
    }
    private Mode _mode = Mode.None;

    private List<AccountRow> _rows = new();
    private ICollectionView? _view; // the list as the search box filters it

    /// <summary>One line of the list: the account, plus whether it is the default one.</summary>
    private record AccountRow(Account Account, bool IsDefault)
    {
        // The round picture: the account's initials on a color. The color comes from the email, so it never changes.
        public string Initials => InitialsOf(Account.Name);
        public Brush AvatarBrush => ColorFor(Account.Email);
    }

    private static readonly string[] AvatarColors = { "#6C5CE7", "#0E9AA7", "#E17055", "#2D9CDB", "#D63384", "#3FA34D" };

    private static Brush ColorFor(string email)
    {
        int sum = 0;
        foreach (char c in email.ToLowerInvariant()) sum += c;
        return (Brush)new BrushConverter().ConvertFrom(AvatarColors[sum % AvatarColors.Length])!;
    }

    private static string InitialsOf(string name)
    {
        // Only words that start with a letter or digit count, so "Alex (School)" gives AS, not A(.
        string[] words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetterOrDigit(w[0])).ToArray();
        if (words.Length == 0) return "?";
        string initials = words.Length == 1 ? words[0][..1] : $"{words[0][0]}{words[^1][0]}";
        return initials.ToUpperInvariant();
    }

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
        RefreshStartupStatus();
        FillAboutPage();
        NavAccounts.IsChecked = true; // shows the Accounts page
        // Commits happen while this window is open, so look again whenever it comes to the front.
        Activated += (_, _) => RefreshMemoryStatus();
    }

    // ---------------------------------------------------------------- window frame

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // Goes through OnClosing below, so it hides to the tray like the old X button did.
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "" : "";
        MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
        // A window without a standard frame spills a few pixels past the screen edge when maximized.
        // Left and Top tell us how far (they are negative then), so pull the content back in by that much.
        RootBorder.Margin = new Thickness(0);
        if (maximized)
            Dispatcher.BeginInvoke(() =>
                RootBorder.Margin = new Thickness(Math.Max(0, -Left), Math.Max(0, -Top), Math.Max(0, -Left), Math.Max(0, -Top)),
                System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // ---------------------------------------------------------------- sidebar pages

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (AboutPage == null) return; // fires once while the window is still being built
        AccountsPage.Visibility = NavAccounts.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = NavAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (NavSettings.IsChecked == true) RefreshMemoryStatus();
    }

    private void FillAboutPage()
    {
        string? version = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        AboutVersionText.Text = $"Version {version?.Split('+')[0] ?? "unknown"}";
        AboutFolderText.Text = AppPaths.DataDir;
    }

    // ---------------------------------------------------------------- tray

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

    // ---------------------------------------------------------------- accounts

    private Account? Selected => (AccountList.SelectedItem as AccountRow)?.Account;
    private bool SelectedIsDefault => (AccountList.SelectedItem as AccountRow)?.IsDefault == true;

    /// <summary>Reloads the list from the store. Pass an id to select that account afterwards.</summary>
    private void RefreshList(Guid? select = null)
    {
        _rows = _store.Accounts.Select(a => new AccountRow(a, a.Id == _settings.DefaultAccountId)).ToList();
        AccountList.ItemsSource = _rows;
        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = o => MatchesSearch((AccountRow)o);

        if (select != null)
            AccountList.SelectedItem = _rows.FirstOrDefault(r => r.Account.Id == select);
        UpdateListEmptyText();
        ShowDetail();
    }

    private bool MatchesSearch(AccountRow row)
    {
        string text = SearchBox.Text.Trim();
        return text.Length == 0
            || row.Account.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || row.Account.Email.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _view?.Refresh();
        UpdateListEmptyText();
    }

    private void UpdateListEmptyText()
    {
        if (_rows.Count == 0)
            ListEmptyText.Text = "No accounts yet.\nClick \"Add Account\" to create your first one.";
        else if (_view != null && _view.IsEmpty)
            ListEmptyText.Text = "No account matches your search.";
        else
            ListEmptyText.Text = "";
        ListEmptyText.Visibility = ListEmptyText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Picking an account in the list shows it in the card on the right.
    private void AccountList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Selected != null) _mode = Mode.View;
        else if (_mode != Mode.New) _mode = Mode.None; // (clicking "Add Account" clears the selection on purpose)
        ShowDetail();
    }

    /// <summary>Makes the card on the right match the current mode.</summary>
    private void ShowDetail()
    {
        bool showing = _mode != Mode.None;
        DetailPanel.Visibility = showing ? Visibility.Visible : Visibility.Collapsed;
        DetailEmptyText.Visibility = showing ? Visibility.Collapsed : Visibility.Visible;
        if (!showing)
        {
            NameBox.Clear();
            EmailBox.Clear();
            return;
        }

        bool editing = _mode is Mode.Edit or Mode.New;
        NameBox.IsReadOnly = EmailBox.IsReadOnly = !editing;
        ViewButtons.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        EditButtons.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;

        if (_mode == Mode.New)
        {
            DetailTitle.Text = "New account";
            DetailSubtitle.Text = "Add a name and email.";
            DetailAvatarText.Text = "+";
            DetailAvatar.Background = (Brush)FindResource("AccentSoft");
            DetailDefaultBadge.Visibility = Visibility.Collapsed;
            NameBox.Clear();
            EmailBox.Clear();
            NameBox.Focus();
            return;
        }

        var account = Selected!;
        DetailTitle.Text = account.Name;
        DetailSubtitle.Text = account.Email;
        DetailAvatarText.Text = InitialsOf(account.Name);
        DetailAvatar.Background = ColorFor(account.Email);
        DetailDefaultBadge.Visibility = SelectedIsDefault ? Visibility.Visible : Visibility.Collapsed;
        DefaultButton.Visibility = SelectedIsDefault ? Visibility.Collapsed : Visibility.Visible;
        if (_mode == Mode.View)
        {
            NameBox.Text = account.Name;
            EmailBox.Text = account.Email;
        }
        else
        {
            NameBox.Focus();
            NameBox.CaretIndex = NameBox.Text.Length;
        }
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        _mode = Mode.New;
        AccountList.SelectedItem = null;
        ShowDetail();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        _mode = Mode.Edit;
        ShowDetail();
    }

    // Throws away what you typed: back to the saved account, or to nothing for a new one.
    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        _mode = Selected != null ? Mode.View : Mode.None;
        ShowDetail();
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        Guid id = Guid.Empty;
        bool saved = Run(() =>
        {
            if (_mode == Mode.New)
            {
                id = _store.Add(NameBox.Text, EmailBox.Text).Id;
            }
            else
            {
                id = Selected!.Id;
                _store.Update(id, NameBox.Text, EmailBox.Text);
            }
        });
        if (!saved) return; // the message box said why; you stay in the form to fix it

        SearchBox.Clear(); // so the saved account is not hidden by an old search
        _mode = Mode.None; // rebuilding the list selects the account again, which shows it
        RefreshList(id);
    }

    private void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        var account = Selected!;
        var answer = MessageBox.Show($"Remove \"{account.Name}\" ({account.Email})?", "Git Manager",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        if (Run(() => _store.Remove(account.Id)))
        {
            _mode = Mode.None;
            RefreshList();
        }
    }

    private void DefaultButton_Click(object sender, RoutedEventArgs e)
    {
        var account = Selected!;
        if (Run(() => _settings.SetDefault(account.Id)))
            RefreshList(account.Id);
    }

    /// <summary>Runs a change. If it is refused (bad name or email, file problem), shows why and returns false.</summary>
    private static bool Run(Action change)
    {
        try
        {
            change();
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or IOException)
        {
            MessageBox.Show(ex.Message, "Git Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    // ---------------------------------------------------------------- settings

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

    /// <summary>Shows whether Git Manager starts with Windows, and if so whether it is this copy that does.</summary>
    private void RefreshStartupStatus()
    {
        if (_startup == null)
        {
            StartupCheck.IsChecked = false;
            StartupCheck.IsEnabled = false;
            StartupStatusText.Text = "Not available: the app was not started from GitManager.App.exe.";
            return;
        }

        StartupCheck.IsEnabled = true;
        try
        {
            switch (_startup.GetState())
            {
                case StartupState.OnForThisCopy:
                    StartupCheck.IsChecked = true;
                    StartupStatusText.Text = "On. It starts hidden in the tray when you sign in.";
                    break;
                case StartupState.OnForOtherCopy:
                    StartupCheck.IsChecked = false;
                    StartupStatusText.Text = $"It is set up for another copy of the app ({_startup.OtherPath}). Switch this on to start this copy instead.";
                    break;
                case StartupState.DisabledByWindows:
                    StartupCheck.IsChecked = false;
                    StartupStatusText.Text = "Switched off in Windows (Settings > Apps > Startup). Switch this on to turn it back on.";
                    break;
                default:
                    StartupCheck.IsChecked = false;
                    StartupStatusText.Text = "Off. The tray icon only appears while you have the app open.";
                    break;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            StartupCheck.IsEnabled = false;
            StartupStatusText.Text = $"Could not read the startup list: {ex.Message}";
        }
    }

    private void StartupCheck_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (StartupCheck.IsChecked == true) _startup!.Enable(); else _startup!.Disable();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            MessageBox.Show(ex.Message, "Git Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RefreshStartupStatus(); // shows what really happened, whatever the switch says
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
}
