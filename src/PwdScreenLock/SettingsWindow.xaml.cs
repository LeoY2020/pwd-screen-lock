using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using PwdScreenLock.Interop;
using PwdScreenLock.Models;
using PwdScreenLock.Services;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;

namespace PwdScreenLock;

public sealed partial class SettingsWindow : Window
{
    private const int WindowWidth = 620;
    private const int WindowHeight = 860;

    private static SettingsWindow? _instance;

    private readonly AppWindow _appWindow;
    private readonly IntPtr _hwnd;
    private bool _loading;
    private bool _recording;

    public SettingsWindow()
    {
        InitializeComponent();

        _appWindow = AppWindow;
        _appWindow.Title = "PwdScreenLock 设置";

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        _hwnd = hwnd;
        ApplyGeometry();

        _appWindow.Closing += (_, args) =>
        {
            args.Cancel = true;
            _appWindow.Hide();
        };

        RootGrid.PreviewKeyDown += OnRootPreviewKeyDown;

        LoadSettingsIntoUi();
        WireEvents();

        RootGrid.Loaded += (_, _) => ApplyGeometry();
    }

    private void ApplyGeometry()
    {
        var work = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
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

    public static void EnsureCreated()
    {
        _instance ??= new SettingsWindow();
    }

    public static void ShowSingleton(string? message = null)
    {
        if (_instance is null)
        {
            _instance = new SettingsWindow();
        }

        _instance._appWindow.Show();
        _instance.Activate();
        NativeMethods.SetForegroundWindow(_instance._hwnd);

        if (!string.IsNullOrEmpty(message))
        {
            _instance.PasswordStatusText.Text = message;
        }

        _instance.LoadSettingsIntoUi();
    }

    private void LoadSettingsIntoUi()
    {
        _loading = true;
        var settings = SettingsStore.Current;

        PasswordStatusText.Text = settings.HasPassword ? "已设置锁屏密码" : "尚未设置锁屏密码";
        HotkeyText.Text = "当前快捷键：" + FormatHotkey(settings.HotkeyModifiers, settings.HotkeyVirtualKey);
        AntiShutdownToggle.IsOn = settings.EnableAntiShutdown;
        AutoClickToggle.IsOn = settings.EnableAutoClick;
        IntervalBox.Value = Math.Clamp(settings.ClickIntervalMs, 50, 60000);
        UpdatePointText();

        _loading = false;
    }

    private void UpdatePointText()
    {
        var settings = SettingsStore.Current;
        PointText.Text = settings.ClickX >= 0 && settings.ClickY >= 0
            ? $"位置：{settings.ClickX}, {settings.ClickY}"
            : "位置：屏幕中心";
    }

    private void WireEvents()
    {
        SavePasswordButton.Click += OnSavePassword;
        ClearPasswordButton.Click += OnClearPassword;
        RecordHotkeyButton.Click += OnRecordHotkey;
        ResetHotkeyButton.Click += OnResetHotkey;
        AntiShutdownToggle.Toggled += (_, _) =>
        {
            if (_loading)
            {
                return;
            }

            SettingsStore.Current.EnableAntiShutdown = AntiShutdownToggle.IsOn;
            SettingsStore.Save();
        };

        AutoClickToggle.Toggled += (_, _) =>
        {
            if (_loading)
            {
                return;
            }

            SettingsStore.Current.EnableAutoClick = AutoClickToggle.IsOn;
            SettingsStore.Save();
        };

        IntervalBox.ValueChanged += (_, _) =>
        {
            if (_loading || double.IsNaN(IntervalBox.Value))
            {
                return;
            }

            SettingsStore.Current.ClickIntervalMs = (int)Math.Clamp(IntervalBox.Value, 50, 60000);
            SettingsStore.Save();
        };

        PickPointButton.Click += OnPickPoint;
        LockNowButton.Click += (_, _) => LockController.Instance.TryLock();
        ExitButton.Click += (_, _) => App.Quit();
    }

    private async void OnSavePassword(object sender, RoutedEventArgs e)
    {
        var password = NewPasswordBox.Password;
        if (string.IsNullOrEmpty(password))
        {
            await ShowDialogAsync("密码不能为空");
            return;
        }

        if (password != ConfirmPasswordBox.Password)
        {
            await ShowDialogAsync("两次输入的密码不一致");
            return;
        }

        PasswordHasher.SetPassword(SettingsStore.Current, password);
        SettingsStore.Save();
        NewPasswordBox.Password = string.Empty;
        ConfirmPasswordBox.Password = string.Empty;
        PasswordStatusText.Text = "已设置锁屏密码";
    }

    private async void OnClearPassword(object sender, RoutedEventArgs e)
    {
        if (!SettingsStore.Current.HasPassword)
        {
            PasswordStatusText.Text = "尚未设置锁屏密码";
            return;
        }

        var dialog = new ContentDialog
        {
            Title = "清除密码",
            Content = "清除后无法进入锁屏，确定继续吗？",
            PrimaryButtonText = "清除",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        PasswordHasher.ClearPassword(SettingsStore.Current);
        SettingsStore.Save();
        PasswordStatusText.Text = "已清除锁屏密码";
    }

    private void OnRecordHotkey(object sender, RoutedEventArgs e)
    {
        _recording = !_recording;
        RecordHotkeyButton.Content = _recording ? "请按下组合键…" : "录制快捷键";
        HotkeyText.Text = _recording ? "录制中：按下带 Ctrl/Alt/Shift 的组合键（⌫ 取消）" : HotkeyText.Text;
    }

    private void OnResetHotkey(object sender, RoutedEventArgs e)
    {
        ApplyHotkey(NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x4C);
    }

    private void OnRootPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!_recording)
        {
            return;
        }

        e.Handled = true;

        if (e.Key is VirtualKey.Control or VirtualKey.Menu or VirtualKey.Shift or VirtualKey.LeftWindows or VirtualKey.RightWindows)
        {
            return;
        }

        if (e.Key == VirtualKey.Back)
        {
            StopRecording();
            HotkeyText.Text = "当前快捷键：" + FormatHotkey(SettingsStore.Current.HotkeyModifiers, SettingsStore.Current.HotkeyVirtualKey);
            return;
        }

        var modifiers = 0u;
        if (IsDown(VirtualKey.Control))
        {
            modifiers |= NativeMethods.MOD_CONTROL;
        }

        if (IsDown(VirtualKey.Menu))
        {
            modifiers |= NativeMethods.MOD_ALT;
        }

        if (IsDown(VirtualKey.Shift))
        {
            modifiers |= NativeMethods.MOD_SHIFT;
        }

        if (IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows))
        {
            modifiers |= NativeMethods.MOD_WIN;
        }

        if (modifiers == 0)
        {
            HotkeyText.Text = "请至少按住 Ctrl / Alt / Shift 之一";
            return;
        }

        ApplyHotkey(modifiers, (uint)e.Key);
    }

    private void ApplyHotkey(uint modifiers, uint virtualKey)
    {
        var settings = SettingsStore.Current;
        settings.HotkeyModifiers = modifiers;
        settings.HotkeyVirtualKey = virtualKey;
        SettingsStore.Save();

        var shell = App.Shell;
        if (shell is null || !shell.RegisterHotkey(modifiers, virtualKey))
        {
            HotkeyText.Text = "快捷键注册失败（可能已被占用）：" + FormatHotkey(modifiers, virtualKey);
            StopRecording();
            return;
        }

        StopRecording();
        HotkeyText.Text = "当前快捷键：" + FormatHotkey(modifiers, virtualKey);
    }

    private void StopRecording()
    {
        _recording = false;
        RecordHotkeyButton.Content = "录制快捷键";
    }

    private void OnPickPoint(object sender, RoutedEventArgs e)
    {
        _appWindow.Hide();

        var picker = new PointPicker();
        picker.Pick((x, y) =>
        {
            var settings = SettingsStore.Current;
            settings.ClickX = x;
            settings.ClickY = y;
            SettingsStore.Save();
            UpdatePointText();
            _appWindow.Show();
            Activate();
        }, () =>
        {
            _appWindow.Show();
            Activate();
        });
    }

    private static bool IsDown(VirtualKey key)
    {
        return (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) == CoreVirtualKeyStates.Down;
    }

    private static string FormatHotkey(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & NativeMethods.MOD_CONTROL) != 0)
        {
            parts.Add("Ctrl");
        }

        if ((modifiers & NativeMethods.MOD_ALT) != 0)
        {
            parts.Add("Alt");
        }

        if ((modifiers & NativeMethods.MOD_SHIFT) != 0)
        {
            parts.Add("Shift");
        }

        if ((modifiers & NativeMethods.MOD_WIN) != 0)
        {
            parts.Add("Win");
        }

        string keyName;
        if ((virtualKey >= 0x41 && virtualKey <= 0x5A) || (virtualKey >= 0x30 && virtualKey <= 0x39))
        {
            keyName = ((char)virtualKey).ToString();
        }
        else
        {
            keyName = ((VirtualKey)virtualKey).ToString();
        }

        parts.Add(keyName);
        return string.Join(" + ", parts);
    }

    private async Task ShowDialogAsync(string message)
    {
        var dialog = new ContentDialog
        {
            Title = "提示",
            Content = message,
            CloseButtonText = "好",
            XamlRoot = Content.XamlRoot,
        };

        await dialog.ShowAsync();
    }
}
