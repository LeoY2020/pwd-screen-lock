using System.Runtime.InteropServices;
using PwdScreenLock.Interop;

namespace PwdScreenLock.Services;

public sealed class BlurOverlay : IDisposable
{
    private const string ClassName = "PwdScreenLock.BlurOverlay";
    private const double DimFactor = 0.45;
    private const int Downscale = 8;

    private NativeMethods.WndProc? _wndProc;
    private IntPtr _hwnd;
    private IntPtr _memDc;
    private IntPtr _memBmp;
    private IntPtr _oldBmp;
    private int _width;
    private int _height;
    private readonly List<IntPtr> _hiddenTaskbars = new();

    public IntPtr Handle => _hwnd;

    public void Show()
    {
        if (_hwnd != IntPtr.Zero)
        {
            return;
        }

        CaptureAndBlur();
        if (_memDc == IntPtr.Zero)
        {
            return;
        }

        _wndProc = WindowProc;
        var wc = new NativeMethods.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = ClassName,
        };
        NativeMethods.RegisterClassExW(ref wc);

        var vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);

        _hwnd = NativeMethods.CreateWindowExW(
            NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TOOLWINDOW |
            NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE,
            ClassName,
            "PwdScreenLock.Blur",
            NativeMethods.WS_POPUP | NativeMethods.WS_VISIBLE,
            vx, vy, _width, _height,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);

        HideTaskbars();
        BringToFront();
    }

    public void BringToFront()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    public void Hide()
    {
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        ReleaseBitmaps();
        RestoreTaskbars();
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
                    NativeMethods.BitBlt(hdc, 0, 0, _width, _height, _memDc, 0, 0, NativeMethods.SRCCOPY);
                    NativeMethods.ReleaseDC(hwnd, hdc);
                }

                NativeMethods.ValidateRect(hwnd, IntPtr.Zero);
                return IntPtr.Zero;
            }

            case NativeMethods.WM_SETCURSOR:
                // 锁屏期间隐藏光标
                NativeMethods.SetCursor(IntPtr.Zero);
                return new IntPtr(1);
        }

        return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void CaptureAndBlur()
    {
        var vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        _width = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN));
        _height = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

        var screenDc = NativeMethods.GetDC(IntPtr.Zero);
        var srcDc = NativeMethods.CreateCompatibleDC(screenDc);
        var srcBmp = NativeMethods.CreateCompatibleBitmap(screenDc, _width, _height);
        var oldSrc = NativeMethods.SelectObject(srcDc, srcBmp);

        var captured = NativeMethods.BitBlt(srcDc, 0, 0, _width, _height, screenDc, vx, vy,
            NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT);

        var smallWidth = Math.Max(1, _width / Downscale);
        var smallHeight = Math.Max(1, _height / Downscale);

        var smallDc = NativeMethods.CreateCompatibleDC(srcDc);
        var smallBmi = new NativeMethods.BITMAPINFO
        {
            bmiHeader = new NativeMethods.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
                biWidth = smallWidth,
                biHeight = -smallHeight,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = NativeMethods.BI_RGB,
            },
        };

        var smallBmp = NativeMethods.CreateDIBSection(smallDc, ref smallBmi, NativeMethods.DIB_RGB_COLORS, out var smallBits, IntPtr.Zero, 0);
        var oldSmall = NativeMethods.SelectObject(smallDc, smallBmp);

        if (captured)
        {
            NativeMethods.SetStretchBltMode(smallDc, NativeMethods.HALFTONE);
            NativeMethods.StretchBlt(smallDc, 0, 0, smallWidth, smallHeight, srcDc, 0, 0, _width, _height, NativeMethods.SRCCOPY);
            BlurPixels(smallBits, smallWidth, smallHeight);
        }
        else
        {
            FillFallback(smallBits, smallWidth, smallHeight);
        }

        _memDc = NativeMethods.CreateCompatibleDC(screenDc);
        var finalBmi = new NativeMethods.BITMAPINFO
        {
            bmiHeader = new NativeMethods.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
                biWidth = _width,
                biHeight = -_height,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = NativeMethods.BI_RGB,
            },
        };

        _memBmp = NativeMethods.CreateDIBSection(_memDc, ref finalBmi, NativeMethods.DIB_RGB_COLORS, out _, IntPtr.Zero, 0);
        _oldBmp = NativeMethods.SelectObject(_memDc, _memBmp);
        NativeMethods.SetStretchBltMode(_memDc, NativeMethods.HALFTONE);
        NativeMethods.StretchBlt(_memDc, 0, 0, _width, _height, smallDc, 0, 0, smallWidth, smallHeight, NativeMethods.SRCCOPY);

        NativeMethods.SelectObject(smallDc, oldSmall);
        NativeMethods.DeleteObject(smallBmp);
        NativeMethods.DeleteDC(smallDc);

        NativeMethods.SelectObject(srcDc, oldSrc);
        NativeMethods.DeleteObject(srcBmp);
        NativeMethods.DeleteDC(srcDc);
        NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
    }

    private static unsafe void BlurPixels(IntPtr bits, int width, int height)
    {
        if (bits == IntPtr.Zero)
        {
            return;
        }

        var count = width * height;
        var buffer = new uint[count];
        var source = (uint*)bits.ToPointer();
        for (var i = 0; i < count; i++)
        {
            buffer[i] = source[i];
        }

        const int radius = 3;
        var temp = new uint[count];

        for (var pass = 0; pass < 2; pass++)
        {
            // 横向
            for (var y = 0; y < height; y++)
            {
                var row = y * width;
                for (var x = 0; x < width; x++)
                {
                    uint b = 0, g = 0, r = 0, n = 0;
                    for (var k = -radius; k <= radius; k++)
                    {
                        var sx = x + k;
                        if (sx < 0 || sx >= width)
                        {
                            continue;
                        }

                        var c = buffer[row + sx];
                        b += c & 0xFF;
                        g += (c >> 8) & 0xFF;
                        r += (c >> 16) & 0xFF;
                        n++;
                    }

                    temp[row + x] = (uint)((b / n) | ((g / n) << 8) | ((r / n) << 16));
                }
            }

            // 纵向
            for (var x = 0; x < width; x++)
            {
                for (var y = 0; y < height; y++)
                {
                    uint b = 0, g = 0, r = 0, n = 0;
                    for (var k = -radius; k <= radius; k++)
                    {
                        var sy = y + k;
                        if (sy < 0 || sy >= height)
                        {
                            continue;
                        }

                        var c = temp[sy * width + x];
                        b += c & 0xFF;
                        g += (c >> 8) & 0xFF;
                        r += (c >> 16) & 0xFF;
                        n++;
                    }

                    buffer[y * width + x] = (uint)((b / n) | ((g / n) << 8) | ((r / n) << 16));
                }
            }
        }

        for (var i = 0; i < count; i++)
        {
            var c = buffer[i];
            var b = (uint)((c & 0xFF) * DimFactor);
            var g = (uint)(((c >> 8) & 0xFF) * DimFactor);
            var r = (uint)(((c >> 16) & 0xFF) * DimFactor);
            source[i] = b | (g << 8) | (r << 16) | 0xFF000000u;
        }
    }

    private static unsafe void FillFallback(IntPtr bits, int width, int height)
    {
        if (bits == IntPtr.Zero)
        {
            return;
        }

        var source = (uint*)bits.ToPointer();
        var count = width * height;
        for (var i = 0; i < count; i++)
        {
            source[i] = 0xFF2A1E18u;
        }
    }

    private void HideTaskbars()
    {
        _hiddenTaskbars.Clear();
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            var buffer = new char[256];
            var length = NativeMethods.GetClassNameW(hwnd, buffer, buffer.Length);
            if (length <= 0)
            {
                return true;
            }

            var name = new string(buffer, 0, length);
            if (name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd" || name.StartsWith("Shell_SecondaryTrayWnd"))
            {
                if (NativeMethods.IsWindowVisible(hwnd))
                {
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_HIDE);
                    _hiddenTaskbars.Add(hwnd);
                }
            }

            return true;
        }, IntPtr.Zero);
    }

    private void RestoreTaskbars()
    {
        foreach (var hwnd in _hiddenTaskbars)
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
        }

        _hiddenTaskbars.Clear();
    }

    private void ReleaseBitmaps()
    {
        if (_memDc != IntPtr.Zero)
        {
            NativeMethods.SelectObject(_memDc, _oldBmp);
            NativeMethods.DeleteObject(_memBmp);
            NativeMethods.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
            _memBmp = IntPtr.Zero;
            _oldBmp = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        Hide();
        RestoreTaskbars();
    }
}
