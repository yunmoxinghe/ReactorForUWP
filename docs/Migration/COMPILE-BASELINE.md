# COMPILE-BASELINE — 阶段 2 首次整体编译结果

> 日期：2026-11-02。环境：dotnet SDK 10.0.403（`C:\Program Files\dotnet\sdk`），global.json 要求 10.0.100 + latestFeature，满足。
> 全量日志：`docs/Migration/compile/restore-*.log`、`build-*.log`（每项目一份）。

## 结论（如实读数）

**在上游原始 TFM（`net10.0-windows10.0.22621.0` / WinUI 3 / WinAppSDK）下，9 个项目 restore 全部成功、编译全部 0 错误。**

这意味着：在上游自己的目标框架上，代码本来就是能编译的——真正的错误清单只有在 **TFM 切换到 UWP 目标（WinUI 2 世界）之后** 才会出现。本轮"错误清单"实质为空，唯一的修复是 restore 前置问题 NU1301（见下）。

## restore

| 轮次 | 结果 |
|---|---|
| 第 1 轮 | 全部失败：`NU1301 本地源 src\local-nupkgs 不存在`（D-001 落点位移的连带后果，阶段 1 漏复制该目录） |
| 修复 | 按 D-003 从上游逐字节补复制 `local-nupkgs/.gitignore`（见 ADAPTATION-LOG） |
| 第 2 轮 | 9/9 项目 restore 成功 |

## build（`dotnet build --no-restore`，Debug）

| 项目 | TFM | 错误 | 警告 |
|---|---|---|---|
| Reactor | net10.0-windows10.0.22621.0 | 0 | 0 |
| Reactor.Advanced | net10.0-windows10.0.22621.0 | 0 | 1（WIN2D0001：Win2D 1.4.0 要求指定平台/RID，AnyCPU 下引用告警） |
| Reactor.Wrappers.Abstractions | net10.0 | 0 | 0 |
| Reactor.Wrappers.Generator | netstandard2.0 | 0 | 0 |
| Reactor.SourceMap.Generator | netstandard2.0 | 0 | 0 |
| Reactor.Localization.Generator | netstandard2.0 | 0 | 0 |
| Reactor.Analyzers | netstandard2.0 | 0 | 0 |
| Reactor.Analyzers.Internal | netstandard2.0 | 0 | 0 |
| Reactor.Compile.Analyzer | netstandard2.0 | 0 | 0 |

依赖包（restore 实际拉取）含 Microsoft.WindowsAppSDK、Microsoft.Graphics.Win2D 1.4.0 等，均从 nuget.org 正常解析。

## 下一步的分岔点（待用户决策）

UWP 类库无法使用 `net10.0-windows10.0.22621.0` + WinAppSDK。要得到真正的"UWP 错误清单"，必须先决定 UWP 侧的目标形态，例如：

- `netstandard2.0` 类库 + WinUI 2（Microsoft.UI.Xaml 2.x）引用；
- 或 UWP 原工程（`uap10.0.x` / .NET Native 工具链，非 SDK-style 支持有限）；
- Win2D 在 UWP 用 `Microsoft.Graphics.Win2D` 的 uap 版本（1.x 系），与上游 1.4.0（net6+）不兼容。

TFM 一切换，WinUI 3→2 的 API 差异错误会大量出现——那才是 AGENTS.md 阶段 2 第 ④⑤⑥ 步要处理的清单。**在得到用户确认目标形态前，不改动任何 csproj。**
