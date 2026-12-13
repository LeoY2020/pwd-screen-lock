# PwdScreenLock

基于 WinUI 3（C#）的 Windows 密码锁屏工具。

## 功能

- 托盘图标左键点击立即锁屏；右键菜单：立即锁屏 / 设置 / 退出
- 全局快捷键锁屏（默认 `Ctrl+Alt+L`，可在设置中录制修改）
- 锁屏后全屏置顶、桌面截图模糊，任务栏隐藏
- 模糊层上方显示密码输入框与屏幕键盘（QWERTY + 符号页），可用鼠标点击或物理键盘输入
- 锁屏期间拦截一切真实鼠标/键盘输入（其余窗口收不到任何操作）
- 设置项：锁屏密码、防关机（阻止关机/重启/注销）、锁屏后自动连续点击（位置与间隔可调，点击会穿透锁屏层）
- 未设置密码时不允许进入锁屏

## 构建

需要 .NET SDK 10。GitHub Actions 会自动构建免安装便携版（`PwdScreenLock-win-x64.zip`）。

```powershell
dotnet publish src/PwdScreenLock/PwdScreenLock.csproj -c Release -r win-x64 --self-contained true -o publish
```

## 使用

1. 解压后运行 `PwdScreenLock.exe`，在设置中设置锁屏密码。
2. 点击托盘图标或按 `Ctrl+Alt+L` 锁屏。
3. 输入密码后回车（或点击“确认”）解锁。

配置保存在 `%LOCALAPPDATA%\PwdScreenLock\settings.json`，密码以 PBKDF2-SHA256 加盐哈希存储。

## 已知限制

- `Ctrl+Alt+Del`、任务管理器强制结束进程、`shutdown /f` 属于系统级操作，普通用户态程序无法拦截。
- 桌面截图依赖 GDI，部分受保护内容（如受保护视频）可能显示为纯色背景，不影响锁屏功能。
