using System.Runtime.InteropServices;
using PwdScreenLock.Interop;

namespace PwdScreenLock.Services;

public sealed class PointPicker : IDisposable
{
    private const string ClassName = "PwdScreenLock.PointPicker";
    private const int VkEscape = 0x1B;

    private NativeMethods.WndProc? _wndProc;
    private IntPtr _hwnd;
    private IntPtr _font;
    private int _width;
    private int _height;
    private Action<int, int>? _onPicked;
    private Action? _onCancelled;

    public void Pick(Action<int, int> onPicked, Action? onCancelled = null)
    {
        _onPicked = onPicked;
        _onCancelled = onCancelled;

        _width = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN));
        _height = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));
        var vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);

        _wndProc = WindowProc;
        var wc = new NativeMethods.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = ClassName,
        };
        NativeMethods.RegisterClassExW(ref wc);

        _hwnd = NativeMethods.CreateWindowExW(
            NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_LAYERED,
            ClassName,
            "选择点击位置",
            NativeMethods.WS_POPUP | NativeMethods.WS_VISIBLE,
            vx, vy, _width, _height,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);

        NativeMethods.SetLayeredWindowAttributes(_hwnd, 0, 150, NativeMethods.LWA_ALPHA);
        NativeMethods.SetForegroundWindow(_hwnd);
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, vx, vy, _width, _height,
            NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_NOACTIVATE);
    }

    private IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_ERASEBKGND:
                return new IntPtr(1);

            case NativeMethods.WM_PAINT:
            {
                var hdc = NativeMethods.GetDC(hwnd);
                if (hdc != IntPtr.Zero)
                {
                    var rect = new NativeMethods.RECT { Left = 0, Top = 0, Right = _width, Bottom = _height };
                    var brush = NativeMethods.CreateSolidBrush(0x00000000);
                    NativeMethods.FillRect(hdc, ref rect, brush);
                    NativeMethods.DeleteObject(brush);

                    _font = NativeMethods.CreateFontW(-28, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 0, 0, "Microsoft YaHei UI");
                    var oldFont = NativeMethods.SelectObject(hdc, _font);
                    NativeMethods.SetTextColor(hdc, 0x00FFFFFF);
                    NativeMethods.SetBkMode(hdc, 1);

                    var textRect = new NativeMethods.RECT
                    {
                        Left = 0,
                        Top = _height / 2 - 40,
                        Right = _width,
                        Bottom = _height / 2 + 40,
                    };
                    NativeMethods.DrawTextW(hdc, "点击屏幕任意位置作为连续点击的位置（按 Esc 取消）", -1, ref textRect, 0x00000001 | 0x00000020);

                    NativeMethods.SelectObject(hdc, oldFont);
                    NativeMethods.DeleteObject(_font);
                    _font = IntPtr.Zero;
                    NativeMethods.ReleaseDC(hwnd, hdc);
                }

                NativeMethods.ValidateRect(hwnd, IntPtr.Zero);
                return IntPtr.Zero;
            }

            case NativeMethods.WM_KEYDOWN:
                if ((int)wParam == VkEscape)
                {
                    Finish(false);
                }
                return IntPtr.Zero;

            case NativeMethods.WM_LBUTTONDOWN:
                NativeMethods.GetCursorPos(out var pt);
                Finish(true, pt.X, pt.Y);
                return IntPtr.Zero;
        }

        return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void Finish(bool picked, int x = 0, int y = 0)
    {
        var hwnd = _hwnd;
        _hwnd = IntPtr.Zero;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.DestroyWindow(hwnd);
        }

        if (picked)
        {
            _onPicked?.Invoke(x, y);
        }
        else
        {
            _onCancelled?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }
}
