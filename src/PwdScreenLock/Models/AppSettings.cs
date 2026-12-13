namespace PwdScreenLock.Models;

public sealed class AppSettings
{
    public string? PasswordHash { get; set; }
    public string? PasswordSalt { get; set; }
    public int PasswordIterations { get; set; } = 120000;

    public bool EnableAntiShutdown { get; set; }

    public bool EnableAutoClick { get; set; }
    public int ClickX { get; set; } = -1;
    public int ClickY { get; set; } = -1;
    public int ClickIntervalMs { get; set; } = 1000;

    public uint HotkeyModifiers { get; set; } = 0x0002 | 0x0001;
    public uint HotkeyVirtualKey { get; set; } = 0x4C;

    public bool TrayLeftClickLocks { get; set; } = true;

    public bool HasPassword => !string.IsNullOrEmpty(PasswordHash) && !string.IsNullOrEmpty(PasswordSalt);
}
