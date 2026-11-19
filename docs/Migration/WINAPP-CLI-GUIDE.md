# WinApp CLI 实战说明（本项目视角）

> 版本：WinApp CLI 0.7.1（`winapp --version`）。微软官方、专为终端 / AI agent 设计的 Windows 应用开发工具。
> 目的：记录本项目实际会用到的命令、已踩的坑和与既有工具（`uwp-bridge` / `WinAppDeployCmd` / `run-*.ps1`）的分工。
> 官网：https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli

## 1. 它解决什么问题

以前要跑 UWP/WinUI 应用取证，需要手工做「生成清单 → makepri → 松散注册 → 启动 → 截图」全流程，
或用隔壁项目的 `uwp-bridge` 调 VS Framework MSBuild。WinApp CLI 把这些合并成几条命令：

| 能力 | 命令 | 本项目用途 |
|---|---|---|
| 构建并运行（打包身份） | `winapp run` | 替代手工 `Add-AppxPackage -Register` + 启动 |
| 抓异常 / OutputDebugString | `winapp run --debug-output` | 启动崩溃、首次异常取证 |
| UI 自动化 | `winapp ui <cmd>` | 截图、读 UI 树、点击、输入、等待——验证「页面有没有渲染」 |
| 打包 + 签名 | `winapp pack` / `winapp cert generate` | 正式 MSIX 发布（替代手工 signtool） |
| 卸载开发包 | `winapp unregister` | 清理 `run` 注册的松散包 |

## 2. 关键命令用法（本机实测）

### 2.1 `winapp run`——构建并运行

支持四种输入：目录里的 `.csproj`/`.sln`、单个 `.cs`（file-based app）、**构建输出目录**（folder mode）、含上述之一的目录。
本项目 XAML 必须经 VS Framework MSBuild 编译，所以**不让它自己 build**（`dotnet build` 编不出 XBF），
而是先 `uwp-bridge` 构建，再用 folder mode 跑输出目录：

```bash
LAYOUT="C:/Users/gold/source/repos/ReactorForUWP/samples/UWPTemplate.Reactor/bin/x64/Debug/net11.0-windows10.0.26100.0/win-x64"

# folder mode：创建 debug 签名布局、注册、启动
winapp run "$LAYOUT" --detach            # 启动后立即返回，打印 PID，适合后续 ui 取证
winapp run "$LAYOUT" --debug-output      # 抓 OutputDebugString + 首次异常；不能与 --detach 同用
winapp run "$LAYOUT" --no-launch         # 只注册不启动
winapp run "$LAYOUT" --clean             # 重新部署前清掉 LocalState
winapp run "$LAYOUT" --unregister-on-exit# 退出后自动注销开发包
```

常用选项：
- `-c/--configuration`、`--arch`、`-r/--runtime`、`-f/--framework`：项目模式才生效，folder mode 忽略。
- `--manifest`：指定 `Package.appxmanifest`（默认从输入目录自动找）。
- `--output-appx-directory`：松散布局输出目录（默认输入目录下的 `AppX/`）。
- `--with-alias`：用执行别名在当前终端启动（继承 stdio）；窗口程序默认用 AUMID 激活。
- `--detach` 与 `--debug-output` **互斥**。

### 2.2 `winapp ui`——UI 自动化取证

```bash
winapp ui list-windows                       # 列出所有窗口：HWND、标题、进程、尺寸
winapp ui list-windows -a UwpTemplateReactor # 按进程名过滤（注意 UWP 窗口归属，见坑 3）
winapp ui status -a <app>                    # 连接状态：进程、PID、当前窗口
winapp ui inspect -w <HWND> --depth 6        # 读 UI 元素树（语义 slug、类型、名字、坐标）
winapp ui screenshot -w <HWND> -o out.png    # 截图（窗口或某元素）
winapp ui screenshot -w <HWND> --json        # 返回路径与尺寸
winapp ui search <text> -w <HWND>            # 按文本找元素
winapp ui get-value <selector> -w <HWND>     # 读控件值
winapp ui invoke|click <selector> -w <HWND>  # 点击 / 调用
winapp ui record -w <HWND> --frames -o out   # 时间戳帧序列（验证渲染时序）
winapp ui wait-for <selector> -w <HWND>      # 等元素出现/消失/属性达标
```

`--app` 可用进程名、窗口标题或 PID；`-w/--window` 用 HWND，优先级更高。
UI 树里的 slug（如 `btn-github-45dd`、`itm-45d5`）可直接当 selector 传给 `invoke`/`click`。

### 2.3 打包与证书

```bash
winapp cert generate --manifest ./Package.appxmanifest
winapp pack ./App.csproj -c Release --cert ./devcert.pfx
winapp az-sign                            # Azure Trusted Signing（云证书，无需本地 PFX）
```

## 3. 本项目已踩的坑

### 坑 1：folder mode 撞 recipe 路径编码 bug（已复现）

`winapp run <folder>` 会读 `*.build.appxrecipe` 决定要拷哪些依赖。SDK 生成的 recipe 把路径里的
`(x86)` 写成 URL 编码 `%28x86%29`，winapp 未解码就当字面路径，导致：

```
❌ Failed to launch application: The build did not produce 1 file(s) the recipe
'...\UWPTemplate.Reactor.build.appxrecipe' lists: ucrtbased.dll (from
'C:\Program Files %28x86%29\Microsoft SDKs\...\ucrtbased.dll').
```

**一次性取证的处理**：把 recipe 里的 `%28x86%29` 替换回 `(x86)` 再跑（先备份 `.bak`）。
这是中间产物的编码不一致，不改源码。正式修复应等 WinApp CLI 新版本，或在构建侧避免该编码。

### 坑 2：`--detach` 与 `--debug-output` 不能同时用

同时给会直接报 `❌ --detach and --debug-output cannot be used together.`。
需要「启动后继续操作」用 `--detach`；需要异常日志用 `--debug-output`（会阻塞，可放后台任务）。
debug 日志落盘位置：`%LOCALAPPDATA%\Temp\winapp-dumps\debug-<PID>-<时间戳>.log`。

### 坑 3：UWP 窗口归属导致 `-a <进程名>` 查不到窗口

UWP 的顶层窗口是 `ApplicationFrameWindow`，进程归属 `explorer`/`ApplicationFrameHost`，
不是应用进程本身。实测：

```
winapp ui status -a UwpTemplateReactor  → Process/PID 有，Window: (none)
winapp ui list-windows -a UwpTemplateReactor → Found 0 windows
winapp ui list-windows                  → 能看到 HWND / "UWP 模板" / ApplicationFrameWindow
```

**正确做法**：用 `list-windows` 找标题对应的 HWND，之后一律 `-w <HWND>`。

### 坑 4：`WinAppDeployCmd` 不是本机部署工具

`C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\WinAppDeployCmd.exe`
是**远程设备**部署工具，必须带 `-ip` 指向另一台设备，`devices` 扫不到本机，本机直接跑 EXIT 87。
本机运行取证用 `winapp run`（folder mode），不要用 `WinAppDeployCmd`。

## 4. 与既有工具的分工

| 场景 | 用哪个 |
|---|---|
| 编 XAML（需 Framework MSBuild） | `ClashUWP/Tools/UwpBridge` 的 `uwp-bridge.exe`（本项目唯一能编出 XBF 的路） |
| 跑起来 + UI 截图/读树/点击 | `winapp run` + `winapp ui`（本文件） |
| 启动崩溃 / 首次异常 | `winapp run --debug-output` |
| 正式签名 MSIX | `winapp cert generate` + `winapp pack`（或继续用 signtool，待定） |
| 启动耗时 A/B 对照 | `tools/measure-app-startup.ps1`（既有工具） |

## 5. 参考

- 官方 CLI 文档：https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli
- 仓库：https://github.com/microsoft/WinAppCli
- `--cli-schema`：输出完整命令结构 JSON，便于脚本 / LLM 集成。
