using WinForms = System.Windows.Forms;
using System.Windows;

namespace GitManager.App;

/// <summary>
/// The icon in the notification area (system tray), with its right-click menu.
/// WPF has no tray icon of its own, so this uses Windows Forms' NotifyIcon.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _statusItem;
    private bool _hintShown;

    /// <param name="open">Called when you click the icon or choose "Open Git Manager".</param>
    /// <param name="exit">Called when you choose "Exit".</param>
    public TrayIcon(Action open, Action exit)
    {
        var openItem = new WinForms.ToolStripMenuItem("Open Git Manager");
        openItem.Font = new System.Drawing.Font(openItem.Font, System.Drawing.FontStyle.Bold); // the default action
        openItem.Click += (_, _) => open();

        _statusItem = new WinForms.ToolStripMenuItem("Global hook: ...") { Enabled = false }; // just a label

        var exitItem = new WinForms.ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => exit();

        _menu = new WinForms.ContextMenuStrip();
        _menu.Items.Add(openItem);
        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _icon = new WinForms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Git Manager",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) open();
        };
    }

    /// <summary>Updates the menu label and the hover text, for example "Global hook: installed".</summary>
    public void SetStatus(string text)
    {
        _statusItem.Text = text;
        string tip = $"Git Manager - {text}";
        _icon.Text = tip.Length <= 63 ? tip : tip[..63]; // Windows allows at most 63 characters here
    }

    /// <summary>Tells you, once, that closing the window didn't quit the app.</summary>
    public void NotifyHidden()
    {
        if (_hintShown) return;
        _hintShown = true;
        _icon.ShowBalloonTip(4000, "Git Manager is still running",
            "Click the tray icon to open it again. Right-click it and choose Exit to quit.",
            WinForms.ToolTipIcon.Info);
    }

    // The same app.ico as the window, at the size the tray wants, so it stays sharp.
    private static System.Drawing.Icon LoadIcon()
    {
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));
        return new System.Drawing.Icon(resource.Stream, WinForms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _icon.Visible = false; // otherwise a ghost icon can stay until you hover over it
        _icon.Dispose();
        _menu.Dispose();
    }
}
