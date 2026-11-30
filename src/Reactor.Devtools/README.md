# Microsoft.UI.Reactor.Devtools（UWP 移植）

官方 `microsoft-ui-reactor@68892293` 的 `src/Reactor.Devtools` 的 UWP 版本。
开发期可选组件：应用内检查器菜单 + loopback MCP server（`reactor.*` 工具：树、截图、
点击、状态、fire）。**不是生产端点**，安全模型见 `INTERNALS.md`。

## 移植状态

| 项 | 状态 | 证据 |
|---|---|---|
| 26 个官方源文件编译 | 通过 | `dotnet build src/Reactor.Devtools` → 0 错误 |
| 产出程序集 | 通过 | `Microsoft.UI.Reactor.Devtools.dll`，909,824 B |
| 被框架懒加载并接管启动 | 通过 | 直接跑 exe `--devtools list` 输出 5 个组件名（AppShell / HandbuiltRoot / HomeComponent / SettingsComponent / TextOnlyRoot） |
| 经 UWP 激活带参进入分发 | 通过 | `ActivateApplication(aumid, "--devtools list <out>")` → `hr=0`、进程自行退出、`<out>` 得 5 个组件名；`--devtools tree` 同样退出；`--devtools app` 存活 |
| 版本一致性门（`TryReportPackageMismatch`） | 通过 | 版本不一致时拒绝启动并打出两边版本号；一致后正常放行 |
| 构建期开关 `Reactor.DevtoolsSupport` | 通过 | 模板 / 画廊的 `runtimeconfig.json` 中为 `true`（Debug 默认） |
| `--devtools run` / `screenshot` | 结构性不可达 | 两者都要自己再 `Application.Start` 一次，见下方说明；现改为显式拒绝（`ExitCode=2`，不崩） |
| `System.Drawing.Common`（GDI+）运行时可用性 | 未验证 | `ScreenshotCapture` / `PreviewCaptureServer` 用它；卡在上一行，截图路径压根走不到 |
| MCP HTTP server 实际收发 | 未验证 | 依赖 `run` |
| `EmbedNative`（Win32 嵌入窗口） | 未验证 | 官方用于 VS Code 预览面板场景，UWP 侧无对应宿主 |

### `run` / `screenshot` 为什么在 UWP 上不可达

不是缺入口工具。`IApplicationActivationManager` 是 COM 接口，几十行代码就能带参拉起应用
（`--devtools list` 就是这么验的）。挡住的是**时机**：

- devtools 的分发在 `ReactorApp.Run<TRoot>` 第一行，也就是 `Application.Start` **之前**。
  桌面宿主上 `Process.Start(exe, args)` 把参数放进命令行，那里读得到。
- UWP 的应用参数不进命令行，只随 `LaunchActivatedEventArgs.Arguments` 到达 `OnLaunched`，
  晚于 `Main`。这一层已在本仓补上：`Run` 存下当次窗口参数，`StartPrimaryUi` 拿到激活参数
  后再分发一次。
- 但 `run` / `screenshot` 的实现各自 `RunOnSta(() => … Application.Start(…))`，而
  `RunOnSta` 在 UWP 上就是内联执行——同一个进程里第二次 `Application.Start` 会以
  stowed exception `0xc000027b` 崩在 `Windows.UI.Xaml.dll`，调用方只拿到一个
  `0x80040904`。所以这两个子命令在延迟分发点被显式拒绝，而不是让它崩。

要让它们在 UWP 上真正可用，需要给框架加一个公开钩子（`ReactorApp.Options` 现在是
`internal`，`Reactor.Devtools` 是独立程序集）：`run <component>` 等价于把
`Options.RootFactory` 换成该组件再走常规建窗，`screenshot` 等价于对已有窗口做
`ScreenshotCapture`。这是契约设计，不是移植工作。

`--devtools list` 能跑通还有一层原因：它只做反射枚举、不初始化 XAML，所以对时机不敏感。

## 相对官方的改动

只有三处，都是 WinUI 3 → UWP 投影差异，没有改逻辑：

1. **命名空间**：`Microsoft.UI.Xaml.*` → `Windows.UI.Xaml.*`、
   `Microsoft.UI.Dispatching` → `Windows.System`、`Microsoft.UI.Colors` → `Windows.UI.Colors`。
   与本仓 `Reactor` / `Reactor.Advanced` 的投影一致。
2. **`Window.DispatcherQueue`**（WinUI 3 独有）→ `UwpWindowCompat.DispatcherQueueOf(window)`，
   走本仓 `ReactorApp.UIDispatcher`，退回当前线程队列。
3. **`Window.Title`**（WinUI 3 独有）→ `UwpWindowCompat.GetTitle/SetTitle`，
   读写 `ApplicationView.Title`。

`WindowRegistry` 已经同时持有 `Window` 与 `ReactorWindow` 反向引用（官方原版即如此），
本仓 `ReactorWindow.NativeWindow` 正好对上，无需改造。

## 依赖

- `System.Drawing.Common` 10.0.14 — 截图（GDI+）。**UWP 运行时可用性待验**
- `MessageFormat` 8.0.0 — 日志格式
- `Microsoft.Extensions.Logging.Abstractions` — 经框架传递

版本号必须与 `Reactor.csproj` 一致（`Version` 属性），否则 `TryReportPackageMismatch`
会拒绝启动。发布时由 `-p:Version=...` 统一覆盖。

## 安全模型

沿用官方三道门，未放宽：

1. **构建期 + 启动期双重 opt-in。** `Reactor.DevtoolsSupport` MSBuild 开关是构建期门，
   `--devtools run` / `--devtools app` 是会话期门；两者都在才启用 MCP server、捕获服务、
   日志器和应用内菜单。样例把这个开关保持 Debug 条件，Release/AOT 构建完全不携带 devtools。
2. **只绑 loopback。** MCP `HttpListener` 绑 `http://127.0.0.1:{port}/`，不暴露到任何
   非 loopback 网卡；`ScreenshotCapture` 只读本地窗口。
3. **v1 无认证。** 本机任意进程都能连 MCP 端口。不要在存在不可信本地进程的环境下启用，
   不要把 devtools 开关带进面向终端用户的 Release 构建，不要把它暴露到 localhost 之外。
