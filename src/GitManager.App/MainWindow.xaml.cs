using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitManager.Core;

namespace GitManager.App;

public partial class MainWindow : Window
{
    private readonly AccountStore _store;
    private readonly AppSettings _settings = new();

    /// <summary>One line of the list: the account, plus whether it is the default one.</summary>
    private record AccountRow(Account Account, bool IsDefault);

    public MainWindow()
    {
        InitializeComponent();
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


