# Windows桌面时钟

Windows Forms 北京／纽约双时区桌面时钟，支持拖动、托盘隐藏／显示、置顶及位置保存。

在 Windows PowerShell 中运行 `& .\Install-DesktopClock.ps1`，会使用系统 .NET Framework 编译器重新编译、安装到 `%LOCALAPPDATA%\DesktopClock`、建立当前用户启动项并启动程序；安装时会停止同名进程。macOS 无法原生运行。

源码为 `DesktopClock.cs`，迁入的历史程序为 `DesktopClock.exe`。未在 Windows 重新编译或验收，尚未确认此 EXE 与当前源码的对应关系。位置配置在本机生成，不纳入仓库。
