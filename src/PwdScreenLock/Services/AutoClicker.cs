using Microsoft.UI.Xaml;
using PwdScreenLock.Interop;
using PwdScreenLock.Models;

namespace PwdScreenLock.Services;

public sealed class AutoClicker : IDisposable
{
    private DispatcherTimer? _timer;
    private AppSettings? _settings;

    public bool IsRunning => _timer is not null;

    public void Start(AppSettings settings)
    {
        Stop();
        if (!settings.EnableAutoClick || settings.ClickIntervalMs < 50)
        {
            return;
        }

        _settings = settings;
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(settings.ClickIntervalMs),
        };
        _timer.Tick += (_, _) => Click();
        _timer.Start();
        Click();
    }

    public void Stop()
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer = null;
        }

        _settings = null;
    }

    private void Click()
    {
        if (_settings is null)
        {
            return;
        }

        var vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        var vw = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN));
        var vh = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

        var x = _settings.ClickX >= 0 ? _settings.ClickX : vx + vw / 2;
        var y = _settings.ClickY >= 0 ? _settings.ClickY : vy + vh / 2;

        NativeMethods.SetCursorPos(x, y);

        var inputs = new NativeMethods.INPUT[2];
        inputs[0] = new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_MOUSE,
            u = new NativeMethods.INPUTUNION
            {
                mi = new NativeMethods.MOUSEINPUT { dwFlags = NativeMethods.MOUSEEVENTF_LEFTDOWN },
            },
        };
        inputs[1] = new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_MOUSE,
            u = new NativeMethods.INPUTUNION
            {
                mi = new NativeMethods.MOUSEINPUT { dwFlags = NativeMethods.MOUSEEVENTF_LEFTUP },
            },
        };

        NativeMethods.SendInput(2, inputs, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.INPUT>());
    }

    public void Dispose() => Stop();
}
