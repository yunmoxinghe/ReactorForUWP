# BLOCKERS — 暂时无法适配的问题

> 登记规则：先查明官方 API 实际用途、确认 UWP 无对应能力、尝试最小替换失败后，才允许登记 BLOCKED。
> 每条必须写清：官方用法、阻塞点、已尝试方案、后续解锁条件。

| 编号 | 文件/位置 | 官方用法 | 阻塞点 | 已尝试 | 解锁条件 |
|---|---|---|---|---|---|
| B-001 | `src/Reactor/Reactor.csproj`（原 `Microsoft.Windows.SDK.BuildTools.MSIX` 引用） | 官方注释：给消费者兜底的 MSIX 打包工具链版本下限（修 WinAppSDK#6795/#6394 的 PRI 展开与 .pri 丢失问题） | 该包是 WinAppSDK 打包管线组件，UWP（AppX/.NET 9+ UWP 工具链）无对应物 | 阶段2① 最小处理：整体移除引用并在 csproj 就地保留官方注释原文 | 阶段 3 评估 UWP 侧 PRI/资源打包链路后确认是否需要替代物；若确认无需求，改为正式关闭 |
| B-002 | `src/Reactor/Core/RenderContext.cs:99`（hook setter 跨线程编组回退） | 官方（WinUI 3）进程单 UI 线程，`ReactorApp.UIDispatcher` 即唯一 UI 线程，跨线程 setState 编组到它即正确 | 多视图（CreateNewView）下每个视图有自己的 UI 线程；`UIDispatcher` 恒指主视图线程：第二视图组件的跨线程 setState 先编组到主视图，work 项在**错误视图线程**上触碰第二视图组件状态（与该视图 Reconciler 并发，存在状态竞争窗口）；渲染路径因 `OwningDispatcher` 二次编组而侥幸无害 | 2026-11-03 review 识别（多视图探针未覆盖跨线程 setState，故探针 PASS 而隐患仍在）。未改代码：RenderContext 无宿主队列可用，需构造时捕获 | 把宿主（视图）队列带进 RenderContext：构造时捕获所在视图 `DispatcherQueue`，替换进程级 `UIDispatcher` 回退；需核对全部 RenderContext 构造点后实施 |
| B-003 | `src/Reactor/Hosting/ReactorApp.cs` `_uiThreads`（多视图 UI 线程登记表） | 官方无此表（WinUI 3 单 UI 线程，`DispatcherQueue.HasThreadAccess` 即权威判据） | 表只增不减：视图关闭后其线程 ID 仍留表内；.NET 托管线程 ID 会复用，后续无关后台线程撞上旧 ID 会被 `ThreadAffinity` 误放行（绕过 UI 亲和检查） | 2026-11-03 review 识别；触发需"视图已关闭 + 线程 ID 恰好被复用"两个低概率条件叠加，暂不改代码 | 视图 teardown 可感知点（如 ReactorWindow.Dispose 能拿到所属视图信息时）按线程 ID 注销；或改存 `DispatcherQueue` 强引用判活 |
| B-004 | `src/Reactor/Hosting/ReactorWindow.cs`（`UwpWindowOps` 及 `ApplyWindowStyleBits`/`ApplyExtendedStyleBits`/`ApplyWindowLevel`/`ApplyCornerStyle`/`ApplyTaskbarVisibility`/`NativeOwnership.SetOwner`/`ApplyOpacity`/`SetNoActivate`/`SetIgnorePointerInput`，以及 `Move`/`SetPosition`/`Hide`/`Show`） | 官方（WinUI 3）经 `AppWindow`/Win32 HWND 直接改窗口样式位（WS_*/WS_EX_*、layered、owner、z-order、圆角、任务栏可见性）与位置/显隐，实现边框/置顶/透明度/老板键/位置等桌面窗口特性 | 这些语义在 UWP 无等价 API：UWP 窗口是 `ApplicationFrameWindow` 下的 `CoreWindow` 子 HWND，直接改其样式位会在框架窗口内造出"可独立改大小的无边框黑块"（即此前误判的"假窗口"表象）；`ApplicationView` 仅暴露 `Title`/`TryResizeView`/`TryEnterFullScreenMode`/`TryEnterViewModeAsync(CompactOverlay)`，无位置/层级/透明度/owner/圆角/Alt-Tab 可见性/显隐 API | 2026-11-04 桥接：UWP 有等价物的已全接（Title→`ApplicationView.Title`、Resize→`TryResizeView`、FullScreen→`TryEnterFullScreenMode`、CompactOverlay→`TryEnterViewModeAsync`、扩展标题栏→`CoreApplicationViewTitleBar.ExtendViewIntoTitleBar`+`Window.SetTitleBar`、标题栏 12 色槽→`ApplicationViewTitleBar`、窗口几何/拖拽区度量→`Window.Bounds`+`ApplicationView.VisibleBounds`+`CoreApplicationViewTitleBar`、还原演示者→`ExitFullScreenMode`+`TryEnterViewModeAsync(Default)`、启动几何→`PreferredLaunchViewSize`/`PreferredLaunchWindowingMode`）；其余（Move/位置、Owner、ToolWindow/Alt-Tab 隐藏、layered 透明度、图标、程序化最小化/最大化、隐藏关闭按钮）确实无 UWP 等价 API，改为 `ReportUwpUnsupported` 一次性告警 no-op（调用点形状不变、业务分支不删），停止"和 hwnd 较劲" | 解锁条件：UWP 运行时若放宽（如 `Windowing` 命名空间下放宽），或接受"UWP 设计上本就不支持这些桌面窗口特性"而正式关闭并移除调用点 |

## 历史参考

- `docs/parity/migration-blockers.md`：旧策略（示例探针驱动）下的卡点台账，354 个卡点的分桶结论仍有效，阶段 2/3 处理 WinUI 3→2 API 差异时应优先对照。
- `tools/migration/out-of-scope.md`：Charting 子系统在旧策略下登记为范围外；新策略已把 `Reactor.Advanced` 整体纳入复制范围，该登记在新基线下的口径待阶段 2 复核。
