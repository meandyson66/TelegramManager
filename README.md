# TelegramManager

Windows 10/11 x64 中文 Telegram Desktop 多实例管理器。每个分组共用已验证签名的官方客户端程序，使用独立工作目录。支持批量启动、定位窗口、正常关闭和重启后识别实例。

## 安装

从 [GitHub Releases](https://github.com/meandyson66/TelegramManager/releases/latest) 下载 Windows x64 安装包。双击安装，打开管理器，选择你电脑上的官方 Telegram.exe，再新增分组。安装包包含 .NET 运行时，尚未签名。

## 本地数据

配置和分组目录位于当前用户的 %LOCALAPPDATA%\TelegramManager。登录在官方客户端内完成。移除分组保留原始目录。理论容量按免费账号基线估算。

![管理器运行截图](docs/P1-window.png)

## 构建

在 Windows 上安装 .NET 8 SDK，从仓库根目录运行：

```powershell
dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/icon-update
ISCC.exe installer/TelegramManager.iss
```

第二条命令使用 Inno Setup，将安装包输出到 dist/installer。测试项目使用实际 Telegram 客户端和临时分组目录。
