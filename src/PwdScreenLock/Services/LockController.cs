namespace PwdScreenLock.Services;

public sealed class LockController
{
    public static LockController Instance { get; } = new();

    private readonly BlurOverlay _overlay = new();
    private readonly AutoClicker _autoClicker = new();
    private LockWindow? _lockWindow;
    private Microsoft.UI.Xaml.DispatcherTimer? _guardTimer;

    public static event Action<string>? StatusChanged;

    public bool IsLocked { get; private set; }

    public void TryLock()
    {
        if (IsLocked)
        {
            return;
        }

        if (!SettingsStore.Current.HasPassword)
        {
            SettingsWindow.ShowSingleton("尚未设置锁屏密码，请先在设置中设置密码。");
            return;
        }

        Lock();
    }

    private void Lock()
    {
        IsLocked = true;
        _overlay.Show();

        _lockWindow = new LockWindow();
        _lockWindow.Activate();
        _lockWindow.ForceForeground();

        InputGuard.Install();
        _autoClicker.Start(SettingsStore.Current);

        _guardTimer = new Microsoft.UI.Xaml.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500),
        };
        _guardTimer.Tick += (_, _) =>
        {
            _overlay.BringToFront();
            _lockWindow?.BringToFront();
            _lockWindow?.ForceForeground();
            _lockWindow?.EnsureFocus();
        };
        _guardTimer.Start();

        StatusChanged?.Invoke("PwdScreenLock - 已锁定");
    }

    public void Unlock()
    {
        if (!IsLocked)
        {
            return;
        }

        IsLocked = false;

        if (_guardTimer is not null)
        {
            _guardTimer.Stop();
            _guardTimer = null;
        }

        _autoClicker.Stop();
        InputGuard.Uninstall();

        if (_lockWindow is not null)
        {
            _lockWindow.CloseWindow();
            _lockWindow = null;
        }

        _overlay.Hide();
        StatusChanged?.Invoke("PwdScreenLock - 就绪");
    }
}

