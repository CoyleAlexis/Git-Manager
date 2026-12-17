using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using GitManager.Core;

namespace GitManager.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private EventWaitHandle? _showSignal;

    protected override void OnStartup(StartupEventArgs e)
    {
        // The app lives in the tray, so starting it a second time must not create a second tray icon.
        // The second copy tells the first one "show your window", then quits.
        // The names include the data folder, so a test run with its own data folder never meets your real one.
        string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppPaths.DataDir.ToLowerInvariant())))[..12];
        string signalName = $"GitManager.App.Show.{id}";

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, signalName);
        _singleInstance = new Mutex(true, $"GitManager.App.{id}", out bool isFirst);
        if (!isFirst)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }

        // A background thread waits for that signal and asks the window to come back.
        new Thread(() =>
        {
            while (_showSignal.WaitOne())
            {
                try { Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.ShowFromTray()); }
                catch (Exception) { return; } // the app is shutting down
            }
        }) { IsBackground = true }.Start();

        base.OnStartup(e);

        // Started by Windows at sign-in ("--tray"): go straight to the tray icon, without a window popping up.
        // Started any other way: show the window as usual.
        bool trayOnly = e.Args.Contains("--tray");
        var window = new GitManager.App.MainWindow();
        MainWindow = window;
        if (!trayOnly) window.Show();
    }
}

