using System.Runtime.InteropServices;
using PwdScreenLock.Interop;

namespace PwdScreenLock.Services;

public sealed class ShellHost : IDisposable
{
    private const string ClassName = "PwdScreenLock.ShellHost";
    private const string ShowMessageName = "PwdScreenLock.ShowSettings";
    private const int TrayCallbackMessage = NativeMethods.WM_APP + 1;
    private const int HotkeyId = 0x5EC1;
    private const int IdLock = 1;
    private const int IdSettings = 2;
    private const int IdExit = 3;

    private NativeMethods.WndProc? _wndProc;
    private IntPtr _hwnd;
    private IntPtr _icon;
    private uint _showMessage;
    private bool _trayAdded;
    private bool _hotkeyRegistered;
    private string _tooltip = "PwdScreenLock";

    public event Action? LockRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;

    public IntPtr Handle => _hwnd;

    public bool Initialize()
    {
        _wndProc = WindowProc;
        var wc = new NativeMethods.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = ClassName,
        };

        if (NativeMethods.RegisterClassExW(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410)
        {
            return false;
        }

        _hwnd = NativeMethods.CreateWindowExW(
            NativeMethods.WS_EX_TOOLWINDOW,
            ClassName,
            "PwdScreenLock",
            NativeMethods.WS_POPUP,
            0, 0, 0, 0,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
        {
            return false;
        }

        _showMessage = NativeMethods.RegisterWindowMessageW(ShowMessageName);
        LoadTrayIcon();
        return true;
    }

    private void LoadTrayIcon()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        if (File.Exists(path))
        {
            _icon = NativeMethods.LoadImageW(IntPtr.Zero, path, NativeMethods.IMAGE_ICON, 0, 0,
                NativeMethods.LR_LOADFROMFILE | NativeMethods.LR_DEFAULTSIZE);
        }

        if (_icon == IntPtr.Zero)
        {
            _icon = NativeMethods.LoadImageW(IntPtr.Zero, "#32512", NativeMethods.IMAGE_ICON, 0, 0, 0);
        }
    }

    public void AddTrayIcon()
    {
        if (_hwnd == IntPtr.Zero || _trayAdded)
        {
            return;
        }

        var data = CreateTrayData();
        _trayAdded = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data);
    }

    public void RemoveTrayIcon()
    {
        if (!_trayAdded)
        {
            return;
        }

        var data = CreateTrayData();
        NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
        _trayAdded = false;
    }

    public void SetTooltip(string text)
    {
        _tooltip = text;
        if (!_trayAdded)
        {
            return;
        }

        var data = CreateTrayData();
        data.uFlags = NativeMethods.NIF_TIP;
        NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
    }

    private NativeMethods.NOTIFYICONDATA CreateTrayData()
    {
        return new NativeMethods.NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
            uCallbackMessage = TrayCallbackMessage,
            hIcon = _icon,
            szTip = _tooltip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty,
        };
    }

    public bool RegisterHotkey(uint modifiers, uint virtualKey)
    {
        if (_hwnd == IntPtr.Zero)
        {
            return false;
        }

        if (_hotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            _hotkeyRegistered = false;
        }

        if (virtualKey == 0)
        {
            return false;
        }

        _hotkeyRegistered = NativeMethods.RegisterHotKey(_hwnd, HotkeyId, modifiers | NativeMethods.MOD_NOREPEAT, virtualKey);
        return _hotkeyRegistered;
    }

    private IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == TrayCallbackMessage)
        {
            switch ((int)lParam)
            {
                case NativeMethods.WM_LBUTTONUP:
                case NativeMethods.WM_LBUTTONDBLCLK:
                    if (SettingsStore.Current.TrayLeftClickLocks)
                    {
                        LockRequested?.Invoke();
                    }
                    else
                    {
                        SettingsRequested?.Invoke();
                    }
                    return IntPtr.Zero;

                case NativeMethods.WM_RBUTTONUP:
                    ShowContextMenu();
                    return IntPtr.Zero;
            }
        }
        else if (msg == NativeMethods.WM_HOTKEY)
        {
            LockRequested?.Invoke();
            return IntPtr.Zero;
        }
        else if (msg == NativeMethods.WM_QUERYENDSESSION)
        {
            if (SettingsStore.Current.EnableAntiShutdown)
            {
                NativeMethods.ShutdownBlockReasonCreate(_hwnd, "PwdScreenLock 已启用防关机，正在阻止关机。");
                return IntPtr.Zero;
            }

            return new IntPtr(1);
        }
        else if (msg == NativeMethods.WM_ENDSESSION)
        {
            NativeMethods.ShutdownBlockReasonDestroy(_hwnd);
        }
        else if (_showMessage != 0 && msg == _showMessage)
        {
            SettingsRequested?.Invoke();
            return IntPtr.Zero;
        }

        return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        var menu = NativeMethods.CreatePopupMenu();
        NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, new IntPtr(IdLock), "立即锁屏");
        NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, new IntPtr(IdSettings), "设置…");
        NativeMethods.AppendMenuW(menu, NativeMethods.MF_SEPARATOR, IntPtr.Zero, null);
        NativeMethods.AppendMenuW(menu, NativeMethods.MF_STRING, new IntPtr(IdExit), "退出");

        NativeMethods.GetCursorPos(out var pt);
        NativeMethods.SetForegroundWindow(_hwnd);

        var command = NativeMethods.TrackPopupMenu(menu,
            NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_NONOTIFY,
            pt.X, pt.Y, 0, _hwnd, IntPtr.Zero);

        NativeMethods.DestroyMenu(menu);
        NativeMethods.PostMessageW(_hwnd, 0, IntPtr.Zero, IntPtr.Zero);

        switch (command)
        {
            case IdLock:
                LockRequested?.Invoke();
                break;
            case IdSettings:
                SettingsRequested?.Invoke();
                break;
            case IdExit:
                ExitRequested?.Invoke();
                break;
        }
    }

    public static bool NotifyExistingInstance()
    {
        var hwnd = NativeMethods.FindWindowW(ClassName, null);
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var message = NativeMethods.RegisterWindowMessageW(ShowMessageName);
        NativeMethods.PostMessageW(hwnd, message, IntPtr.Zero, IntPtr.Zero);
        return true;
    }

    public void Dispose()
    {
        RemoveTrayIcon();

        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.ShutdownBlockReasonDestroy(_hwnd);
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        if (_icon != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
    }
}

