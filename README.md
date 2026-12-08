# <img src="docs/fps-icon.png" width="36" height="36" alt=""> 星布谷地帧率解锁

一个面向《星布谷地》Windows 版的帧率工具。拖动圆环设定目标帧率，或一键切换到 75、90、120 帧和无上限。

<img src="docs/interface.png" width="380" alt="星布谷地帧率解锁界面，含目标帧率圆环、启用开关、四个快捷档位和游戏选择按钮">

## 下载

在 [GitHub Releases](../../releases/latest) 中选择适合你的 Windows x64 版本。两版功能相同。

| 版本 | 文件 | 运行环境 |
| --- | --- | --- |
| 轻量版 · 约 537 KiB | `PetitPlanetFPS-Lite.exe` | 需安装 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0)。缺少时，启动会显示安装提示。 |
| 独立版 · 约 49.6 MiB | `PetitPlanetFPS.exe` | 已包含 .NET 桌面运行时，下载后可直接运行。 |

## 使用

1. 启动游戏，等主界面加载完成。打开工具并确认 Windows 的管理员权限提示。工具需要该权限访问游戏进程。
2. 工具会自动检测游戏。如果没有检测到，点击「选择游戏…」，找到 `PetitPlanet.exe`。点击「自动检测」可切回自动模式。
3. 拖动圆环可在 60 到 360 帧间逐帧调节，也可选无上限。设好后打开「启用解帧」。关闭开关或正常退出工具时，会尝试恢复游戏原来的帧率设置。

保持「启用解帧」开启即可。游戏启动或场景加载重置了帧率上限时，工具会自动重新应用所选档位。圆环显示的是目标值，实际渲染帧率取决于垂直同步、硬件和游戏场景。游戏更新后可能需要适配。

最小化后，工具会收起到任务栏右下角的系统托盘，解帧继续运行。双击托盘图标，或右键选择「打开窗口」即可恢复。点击窗口右上角的关闭按钮，或在托盘菜单选择「退出」，会退出工具并尝试恢复原设置。

## 从源码构建

使用 Windows x64 和 .NET 10 SDK，在仓库根目录执行 `dotnet build -c Release`。发布命令如下，两版各自产出 `PetitPlanetFPS.exe`，发布轻量版时可将其重命名为 `PetitPlanetFPS-Lite.exe`。

```powershell
# 轻量版
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true -p:SelfContained=false -p:PublishSelfContained=false -o dist/lite

# 独立版
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true -p:SelfContained=true -p:PublishSelfContained=true -p:EnableCompressionInSingleFile=true -o dist/standalone
```

## 许可证

本项目以 [MIT License](LICENSE) 开源。

本项目为第三方工具，与米哈游 / HoYoverse 无关。图标以[《星布谷地》官方头像](https://space.bilibili.com/3546622923377024/)为底图加上 FPS 角标。游戏名称、字标和头像归各自权利人所有，不在本许可证授权范围内。
