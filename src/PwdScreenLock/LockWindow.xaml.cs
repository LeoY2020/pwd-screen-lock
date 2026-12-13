using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using PwdScreenLock.Interop;
using PwdScreenLock.Services;
using Windows.Graphics;
using Windows.System;

namespace PwdScreenLock;

public sealed partial class LockWindow : Window
{
    private const int WindowWidth = 580;
    private const int WindowHeight = 520;

    private readonly AppWindow _appWindow;
    private readonly IntPtr _hwnd;
    private bool _shift;
    private bool _symbols;
    private bool _blocked;
    private int _failed;

    public LockWindow()
    {
        InitializeComponent();

        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);

        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.SetBorderAndTitleBar(false, false);
        }

        var corner = 2;
        NativeMethods.DwmSetWindowAttribute(_hwnd, 33, ref corner, sizeof(int));

        ApplyGeometry();

        RootGrid.Loaded += (_, _) => ApplyGeometry();
        PwdBox.PasswordChar = "●";
        PwdBox.KeyDown += OnPasswordBoxKeyDown;

        BuildKeyboard();

        InputGuard.TextEntered += OnTextEntered;
        InputGuard.BackspacePressed += OnBackspacePressed;
        InputGuard.EnterPressed += OnEnterPressed;

        RootGrid.Loaded += (_, _) =>
        {
            ApplyGeometry();
            PwdBox.Focus(FocusState.Programmatic);
        };

        Activated += (_, _) =>
        {
            PwdBox.Focus(FocusState.Programmatic);
            ForceForeground();
        };
    }

    private void ApplyGeometry()
    {
        var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        var work = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary).WorkArea;
        var scale = Math.Max(NativeMethods.GetDpiForWindow(_hwnd) / 96.0, Content?.XamlRoot?.RasterizationScale ?? 1.0);
        if (scale <= 0)
        {
            scale = 1.0;
        }

        var pixelWidth = Math.Min((int)(WindowWidth * scale), work.Width - 40);
        var pixelHeight = Math.Min((int)(WindowHeight * scale), work.Height - 40);

        NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero,
            work.X + (work.Width - pixelWidth) / 2,
            work.Y + (work.Height - pixelHeight) / 2,
            pixelWidth, pixelHeight,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    public void EnsureFocus()
    {
        if (Content?.XamlRoot is null)
        {
            return;
        }

        if (FocusManager.GetFocusedElement(Content.XamlRoot) is null)
        {
            PwdBox.Focus(FocusState.Programmatic);
        }
    }

    public void BringToFront()
    {
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    public void ForceForeground()
    {
        if (NativeMethods.GetForegroundWindow() == _hwnd)
        {
            return;
        }

        // 先合成一次 Alt 抬起，使本进程获得“最近输入”权利，从而允许抢占前台
        SendAltTap();

        var foreground = NativeMethods.GetForegroundWindow();
        var foregroundThread = foreground == IntPtr.Zero
            ? 0
            : NativeMethods.GetWindowThreadProcessId(foreground, out _);
        var currentThread = NativeMethods.GetCurrentThreadId();

        if (foregroundThread != 0 && foregroundThread != currentThread)
        {
            NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);
        }

        NativeMethods.SetForegroundWindow(_hwnd);
        NativeMethods.SetFocus(_hwnd);
        NativeMethods.BringWindowToTop(_hwnd);

        if (foregroundThread != 0 && foregroundThread != currentThread)
        {
            NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
        }
    }

    private static void SendAltTap()
    {
        var inputs = new NativeMethods.INPUT[2];

        for (var i = 0; i < 2; i++)
        {
            inputs[i] = new NativeMethods.INPUT
            {
                type = NativeMethods.INPUT_KEYBOARD,
                u = new NativeMethods.INPUTUNION
                {
                    ki = new NativeMethods.KEYBDINPUT
                    {
                        wVk = NativeMethods.VK_MENU,
                        dwFlags = i == 1 ? NativeMethods.KEYEVENTF_KEYUP : 0,
                    },
                },
            };
        }

        NativeMethods.SendInput(2, inputs, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.INPUT>());
    }

    public void CloseWindow()
    {
        InputGuard.TextEntered -= OnTextEntered;
        InputGuard.BackspacePressed -= OnBackspacePressed;
        InputGuard.EnterPressed -= OnEnterPressed;

        try
        {
            Close();
        }
        catch
        {
            // 窗口已关闭
        }
    }

    private void OnTextEntered(string text)
    {
        if (_blocked || string.IsNullOrEmpty(text))
        {
            return;
        }

        PwdBox.Password += text;
    }

    private void OnBackspacePressed()
    {
        if (_blocked || PwdBox.Password.Length == 0)
        {
            return;
        }

        PwdBox.Password = PwdBox.Password[..^1];
    }

    private void OnEnterPressed()
    {
        if (!_blocked)
        {
            Submit();
        }
    }

    private void OnPasswordBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            Submit();
        }
    }

    private void BuildKeyboard()
    {
        KeyPanel.Children.Clear();

        if (!_symbols)
        {
            AddRow(Chars("1234567890"));
            AddRow(Chars(_shift ? "QWERTYUIOP" : "qwertyuiop"));
            AddRow(Chars(_shift ? "ASDFGHJKL" : "asdfghjkl"));

            var row = NewRow();
            row.Children.Add(CreateKey(_shift ? "⇧" : "⇧", "shift", 52, isAccent: _shift));
            foreach (var c in (_shift ? "ZXCVBNM" : "zxcvbnm"))
            {
                row.Children.Add(CreateKey(c.ToString(), c.ToString(), 44));
            }

            row.Children.Add(CreateKey("⌫", "bksp", 56));
            KeyPanel.Children.Add(row);

            var bottom = NewRow();
            bottom.Children.Add(CreateKey("?123", "layer", 66));
            bottom.Children.Add(CreateKey(",", ",", 44));
            bottom.Children.Add(CreateKey("空格", "space", 150));
            bottom.Children.Add(CreateKey(".", ".", 44));
            bottom.Children.Add(CreateKey("确认", "ok", 74, isAccent: true));
            KeyPanel.Children.Add(bottom);
        }
        else
        {
            AddRow(Chars("1234567890"));
            AddRow(Chars("!@#$%^&*()"));
            AddRow(Chars("-_=+[]{}\\|"));

            var row = NewRow();
            foreach (var c in "'\";:,<>.?/~"[..10])
            {
                row.Children.Add(CreateKey(c.ToString(), c.ToString(), 44));
            }

            KeyPanel.Children.Add(row);

            var bottom = NewRow();
            bottom.Children.Add(CreateKey("ABC", "layer", 66));
            bottom.Children.Add(CreateKey(",", ",", 44));
            bottom.Children.Add(CreateKey("空格", "space", 150));
            bottom.Children.Add(CreateKey(".", ".", 44));
            bottom.Children.Add(CreateKey("确认", "ok", 74, isAccent: true));
            KeyPanel.Children.Add(bottom);
        }
    }

    private static IEnumerable<(string Label, string Tag)> Chars(string source)
    {
        foreach (var c in source)
        {
            yield return (c.ToString(), c.ToString());
        }
    }

    private void AddRow(IEnumerable<(string Label, string Tag)> keys)
    {
        var row = NewRow();
        foreach (var key in keys)
        {
            row.Children.Add(CreateKey(key.Label, key.Tag, 44));
        }

        KeyPanel.Children.Add(row);
    }

    private static StackPanel NewRow()
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 6,
        };
    }

    private Button CreateKey(string label, string tag, double width, bool isAccent = false)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = label, FontSize = 16 },
            Tag = tag,
            Width = width,
            Height = 46,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(9),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };

        if (isAccent)
        {
            button.Background = new SolidColorBrush(ColorHelper.FromArgb(255, 43, 88, 158));
            button.Foreground = new SolidColorBrush(Colors.White);
        }

        button.Click += OnKeyClick;
        return button;
    }

    private void OnKeyClick(object sender, RoutedEventArgs e)
    {
        if (_blocked || sender is not Button button || button.Tag is not string tag)
        {
            return;
        }

        switch (tag)
        {
            case "shift":
                _shift = !_shift;
                BuildKeyboard();
                return;
            case "bksp":
                if (PwdBox.Password.Length > 0)
                {
                    PwdBox.Password = PwdBox.Password[..^1];
                }
                return;
            case "layer":
                _symbols = !_symbols;
                BuildKeyboard();
                return;
            case "space":
                PwdBox.Password += " ";
                return;
            case "ok":
                Submit();
                return;
            default:
                PwdBox.Password += tag;
                return;
        }
    }

    private async void Submit()
    {
        if (_blocked)
        {
            return;
        }

        var password = PwdBox.Password;
        if (password.Length == 0)
        {
            return;
        }

        if (PasswordHasher.Verify(SettingsStore.Current, password))
        {
            LockController.Instance.Unlock();
            return;
        }

        _failed++;
        PwdBox.Password = string.Empty;
        ErrorText.Text = "密码错误，请重试";
        ErrorText.Visibility = Visibility.Visible;
        Shake();

        if (_failed >= 3)
        {
            _blocked = true;
            ErrorText.Text = "尝试次数过多，请等待 2 秒";
            await Task.Delay(2000);
            _failed = 0;
            _blocked = false;
            ErrorText.Text = "密码错误，请重试";
        }
    }

    private void Shake()
    {
        var storyboard = new Storyboard();
        var animation = new DoubleAnimationUsingKeyFrames();
        var times = new[] { 0.0, 0.08, 0.16, 0.24, 0.32, 0.4 };
        var values = new double[] { 0, -14, 14, -10, 8, 0 };

        for (var i = 0; i < times.Length; i++)
        {
            animation.KeyFrames.Add(new EasingDoubleKeyFrame
            {
                KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(times[i])),
                Value = values[i],
            });
        }

        Storyboard.SetTarget(animation, ShakeTransform);
        Storyboard.SetTargetProperty(animation, "X");
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }
}
