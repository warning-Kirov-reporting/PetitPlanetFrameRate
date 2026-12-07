# 星布谷地帧率解锁

一个面向《星布谷地》Windows 版的帧率工具。拖动圆环设定目标帧率，或一键切换到 75、90、120 帧和无上限。

<img src="docs/interface.png" width="380" alt="星布谷地帧率解锁界面，含目标帧率圆环、启用开关、四个快捷档位和游戏选择按钮">

## 下载

在 [GitHub Releases](../../releases/latest) 中选择适合你的 Windows x64 版本。两版功能相同。

| 版本 | 文件 | 运行环境 |
| --- | --- | --- |
| 轻量版 · 约 536 KB | `PetitPlanetFPS-Lite.exe` | 需安装 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0)。缺少时，启动会显示安装提示。 |
| 独立版 · 约 50 MB | `PetitPlanetFPS.exe` | 已包含 .NET 桌面运行时，下载后可直接运行。 |

## 使用

1. 启动游戏，等主界面加载完成。打开工具并确认 Windows 的管理员权限提示。工具需要该权限访问游戏进程。
2. 工具会自动检测游戏。如果没有检测到，点击「选择游戏…」，找到 `PetitPlanet.exe`。点击「自动检测」可切回自动模式。
3. 拖动圆环可在 60 到 360 帧间逐帧调节，也可选无上限。设好后打开「启用解帧」。关闭开关或正常退出工具时，会尝试恢复游戏原来的帧率设置。

游戏加载时可能重新设置帧率。如果先开工具再启动游戏，建议等主界面出现后重新关闭并开启「启用解帧」。圆环显示的是目标值，实际渲染帧率取决于垂直同步、硬件和游戏场景。游戏更新后可能需要适配。

## 从源码构建

使用 Windows x64 和 .NET 10 SDK，在仓库根目录执行 `dotnet build -c Release`。发布命令如下，两版各自产出 `PetitPlanetFPS.exe`，发布轻量版时可将其重命名为 `PetitPlanetFPS-Lite.exe`。

```powershell
# 轻量版
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true -p:SelfContained=false -p:PublishSelfContained=false -o dist/lite

# 独立版
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true -p:SelfContained=true -p:PublishSelfContained=true -p:EnableCompressionInSingleFile=true -o dist/standalone
```

本项目为第三方工具。游戏名称、字标和图标归各自权利人所有。
