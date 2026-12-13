using System.Diagnostics;
using PwdScreenLock.Interop;

namespace PwdScreenLock.Services;

public static class InputGuard
{
    private static NativeMethods.HookProc? _keyboardProc;
    private static NativeMethods.HookProc? _mouseProc;
    private static IntPtr _keyboardHook;
    private static IntPtr _mouseHook;
    private static uint _processId;
    private static bool _cursorHidden;

    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int VkBack = 0x08;
    private const int VkReturn = 0x0D;
    private const int GaRoot = 2;

    /// <summary>前台不是本程序时，把真实按键转成文本交给锁屏卡片。</summary>
    public static event Action<string>? TextEntered;

    public static event Action? BackspacePressed;

    public static event Action? EnterPressed;

    public static bool IsActive { get; private set; }

    public static bool Install()
    {
        if (IsActive)
        {
            return true;
        }

        _processId = (uint)Environment.ProcessId;
        _keyboardProc ??= KeyboardProc;
        _mouseProc ??= MouseProc;

        var module = NativeMethods.GetModuleHandleW(null);
        _keyboardHook = NativeMethods.SetWindowsHookExW(NativeMethods.WH_KEYBOARD_LL, _keyboardProc, module, 0);
        _mouseHook = NativeMethods.SetWindowsHookExW(NativeMethods.WH_MOUSE_LL, _mouseProc, module, 0);

        IsActive = _keyboardHook != IntPtr.Zero && _mouseHook != IntPtr.Zero;
        HideCursor();
        return IsActive;
    }

    public static void Uninstall()
    {
        if (_keyboardHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }

        if (_mouseHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }

        IsActive = false;
        ShowCursor();
    }

    private static void HideCursor()
    {
        if (_cursorHidden)
        {
            return;
        }

        while (NativeMethods.ShowCursor(false) >= 0)
        {
        }

        _cursorHidden = true;
    }

    private static void ShowCursor()
    {
        if (!_cursorHidden)
        {
            return;
        }

        while (NativeMethods.ShowCursor(true) < 0)
        {
        }

        _cursorHidden = false;
    }

    private static bool IsOwnWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return pid == _processId;
    }

    private static IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= NativeMethods.HC_ACTION && IsActive)
        {
            var info = System.Runtime.InteropServices.Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);

            // 锁屏期间拦截全部键盘输入，并转发给锁屏卡片自行处理
            var message = (int)wParam;
            if (message is WM_KEYDOWN or WM_SYSKEYDOWN)
            {
                ForwardKey(info);
            }

            return new IntPtr(1);
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static void ForwardKey(NativeMethods.KBDLLHOOKSTRUCT info)
    {
        var vk = (int)info.vkCode;

        if (vk == VkBack)
        {
            BackspacePressed?.Invoke();
            return;
        }

        if (vk == VkReturn)
        {
            EnterPressed?.Invoke();
            return;
        }

        var text = ToText(info.vkCode, info.scanCode);
        if (!string.IsNullOrEmpty(text))
        {
            TextEntered?.Invoke(text);
        }
    }

    private static string ToText(uint vkCode, uint scanCode)
    {
        var state = new byte[256];
        if (!NativeMethods.GetKeyboardState(state))
        {
            return string.Empty;
        }

        var layout = NativeMethods.GetKeyboardLayout(0);
        var buffer = new char[8];
        var count = NativeMethods.ToUnicodeEx(vkCode, scanCode, state, buffer, buffer.Length, 0, layout);
        return count > 0 ? new string(buffer, 0, count) : string.Empty;
    }

    private static IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= NativeMethods.HC_ACTION && IsActive)
        {
            var message = (int)wParam;
            if (message == NativeMethods.WM_MOUSEMOVE)
            {
                return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            }

            var info = System.Runtime.InteropServices.Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);

            // 本程序注入的点击（连续点击功能）直接放行，使其穿透到下层窗口
            if ((info.flags & NativeMethods.LLMHF_INJECTED) != 0 || (info.flags & NativeMethods.LLMHF_LOWER_IL_INJECTED) != 0)
            {
                return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            }

            var target = NativeMethods.WindowFromPoint(info.pt);
            if (IsOwnWindow(target))
            {
                // 点击落在本程序窗口时，借输入处理时机把窗口拉到前台
                var root = NativeMethods.GetAncestor(target, GaRoot);
                if (root != IntPtr.Zero && root != NativeMethods.GetForegroundWindow())
                {
                    NativeMethods.SetForegroundWindow(root);
                }

                return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            }

            return new IntPtr(1);
        }

        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }
}
