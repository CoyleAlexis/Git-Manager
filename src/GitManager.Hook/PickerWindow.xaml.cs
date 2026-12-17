using System.Windows;
using System.Windows.Input;
using GitManager.Core;

namespace GitManager.Hook;

/// <summary>The window that asks which account to use. Chosen stays null if you cancel.</summary>
public partial class PickerWindow : Window
{
    public Account? Chosen { get; private set; }

    public PickerWindow(string repoRoot, IReadOnlyList<Account> accounts, Account? preselect)
    {
        InitializeComponent();
        RepoText.Text = repoRoot;
        AccountList.ItemsSource = accounts;
        AccountList.SelectedItem = preselect ?? accounts.FirstOrDefault();
        Loaded += (_, _) => { Activate(); AccountList.Focus(); };
    }

    private void OkButton_Click(object sender, RoutedEventArgs e) => Accept();

    private void AccountList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AccountList.SelectedItem != null) Accept();
    }

    private void Accept()
    {
        if (AccountList.SelectedItem is not Account account) return;
        Chosen = account;
        DialogResult = true; // closes the window
    }
}
