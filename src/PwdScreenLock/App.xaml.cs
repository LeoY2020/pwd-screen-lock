using Microsoft.UI.Xaml;
using PwdScreenLock.Services;

namespace PwdScreenLock;

public partial class App : Application
{
    private const string MutexName = "PwdScreenLock.SingleInstance";

    private Mutex? _mutex;

    public static ShellHost? Shell { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, _) => Cleanup();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _mutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            ShellHost.NotifyExistingInstance();
            Exit();
            return;
        }

        SettingsStore.Load();

        Shell = new ShellHost();
        if (!Shell.Initialize())
        {
            Exit();
            return;
        }

        Shell.LockRequested += () => LockController.Instance.TryLock();
        Shell.SettingsRequested += () => SettingsWindow.ShowSingleton();
        Shell.ExitRequested += Quit;
        Shell.AddTrayIcon();
        Shell.SetTooltip("PwdScreenLock - 就绪");
        Shell.RegisterHotkey(SettingsStore.Current.HotkeyModifiers, SettingsStore.Current.HotkeyVirtualKey);

        LockController.StatusChanged += text => Shell?.SetTooltip(text);

        var commandLine = Environment.GetCommandLineArgs();

        // 始终保持一个常驻窗口，避免锁屏窗口关闭后应用退出
        SettingsWindow.EnsureCreated();
        if (!commandLine.Contains("--tray"))
        {
            SettingsWindow.ShowSingleton();
        }

        if (commandLine.Contains("--lock"))
        {
            LockController.Instance.TryLock();
        }
    }

    public static void Quit()
    {
        LockController.Instance.Unlock();
        Shell?.Dispose();
        Shell = null;

        try
        {
            (Current as App)?._mutex?.ReleaseMutex();
        }
        catch
        {
            // 未持有互斥锁时忽略
        }

        Current.Exit();
    }

    private static void Cleanup()
    {
        LockController.Instance.Unlock();
        Shell?.Dispose();
        Shell = null;
    }
}
