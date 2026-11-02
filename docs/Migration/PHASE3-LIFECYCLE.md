# 阶段 3 · 生命周期实跑验证（UWP）

日期：2026-11-03
载体：`UwpLifecycleProbe`（新工程，引用迁移后的 `src/Reactor`，松散注册的 UWP 包）
证据：`artifacts/p3-lifecycle/lifecycle-run.log`

## 1. 为什么单独立一个探针

编译零错误只能证明 API 面对得上，证明不了"应用能起来、能更新、能关掉"。上一阶段结束时 9 个
src 工程全是 0 错误，但**一次都没在 UWP 上真正启动过**。冒烟工程 `UwpSmoke` 引用的是旧仓
`Reactor.uwp`，测不到迁移后的代码。因此新建 `UwpLifecycleProbe`，走框架自己的启动链
（`ReactorApp.Run<ProbeRoot>`），把生命周期压成一条约 3 秒的时间线，每步落一行证据。

判定不看"看起来没问题"，只看日志。

## 2. 时间线与判定口径

| 阶段 | 期望证据 | 判定 |
|---|---|---|
| 进程入口 | `MAIN thread=… apartment=…` | Main 起跑 |
| 启动链 | `EVT_WINDOW_OPENED` → `ROOT_RENDER#1` → `ROOT_MOUNT_EFFECT` | OnLaunched→挂载 |
| UI dispatcher | `UI_THREAD dispatcher=non-null hasThreadAccess=True uiDispatcherMatches=True` | 与 `ReactorApp.UIDispatcher` 同一实例 |
| 状态更新 | `STATE_SET tick=1..3` + `ROOT_RENDER#2..4` | 增量更新（未整树重建） |
| 子树卸载 | `STATE_SET showChild=false` → `CHILD_CLEANUP` | cleanup 真的跑 |
| 无泄漏 | `GC_PROBE childAlive=False` | 框架静态表/池未攥住已卸载组件 |
| 关窗 | `CLOSE_REQUEST` → `EVT_WINDOW_CLOSED windowsLeft=0` → `ROOT_CLEANUP` | 关闭链完整 |
| 退出 | `APP_EXITING CoreApplication.Exiting` + 进程消失 | 干净退出 |
| 异常面 | 无 `APPDOMAIN_UNHANDLED` / `MAIN_THROW` / `UNOBSERVED_TASK` | 无未处理异常 |

最终结果：**9/9 PASS**（`VERDICT: PASS`）。

## 3. 实跑暴露的缺陷与修法

### 3.1 HWND 通道：`WindowNative.GetWindowHandle` 在 UWP 不存在

`WinRT.Interop.WindowNative.GetWindowHandle(window)` 依赖 `IWindowNative`，UWP 的
`Windows.UI.Xaml.Window` 是 WinRT 对象，不实现该接口。实测（`UwpSmoke`，旧仓代码）：

```
FATAL OnLaunched: System.InvalidCastException: Specified cast is not valid.
   at WinRT.Interop.IWindowNativeMethods.get_WindowHandle(Object)
   at WinRT.Interop.WindowNative.GetWindowHandle(Object)
   at Microsoft.UI.Reactor.ReactorWindow..ctor(WindowSpec)
```

底层 HRESULT 是 E_NOINTERFACE(0x80004002)。UWP 的唯一可行路线是 `CoreWindow` 上的
`ICoreWindowInterop`（GUID `45D64A29-A63E-4CB6-B498-5781D298CB4F`，vtable 第 4 槽）。
新增 `src/Reactor/Hosting/UwpWindowInterop.cs` 用 `Marshal.QueryInterface` + vtable 直读实现，
**不走** `(ICoreWindowInterop)(object)coreWindow` —— CsWinRT 投影对象不是经典 RCW，那个写法在
ComWrappers 下不可靠。4 处调用点改指。

### 3.2 启动链：三处 UWP 时间点/线程约束

1. **`RunOnSta` 必须原地执行**。UWP 入口线程就是 UI 线程（实测 `apartment=MTA`，
   而它正是 `Application.Start` 认的那条线程）。按 WinUI 3 规则另起 STA 线程再调
   `Application.Start`，XAML statics 抛 `COMException 0x8001010E`「应用程序调用一个已为另一线程整理的接口」，
   随后 `0xe0434352` fast-fail。
2. **`XamlControlsResources` 引导必须在 `OnLaunched`，不能在 `Application` 构造函数**。
   构造期构造 MUX 资源字典抛 E_UNEXPECTED(0x8000FFFF) → stowed exception 0xc000027b。
3. **扫描宿主元数据 provider 要跳过 `Application` 子类**。应用类自身实现了
   `IXamlMetadataProvider`（由 `ReactorApplication` 带来），`FindXamlMetadataProviderInAssembly`
   扫到它并 `Activator.CreateInstance` 会二次构造 `Application` —— 进程内只允许一个，
   抛 E_UNEXPECTED 并包成 `TargetInvocationException` 冒到 FirstChance。该调用点正好在
   `OnLaunched → BootstrapWinUi2Resources` 关键区上，必须过滤。

### 3.3 关闭链：UWP 不允许程序关闭主窗口

```
InvalidOperationException(0x8000000E): 在意外的时间调用了方法。
Closing main window is not allowed.
```

UWP 语义是"关主窗口 = 退出应用"。`CloseNativeWindowOnce` 捕到该 HRESULT 后就地补完
`OnNativeClosed`（Closed 事件 → 拓扑摘除 → 关停策略 → Dispose），再经
`ReactorApp.ExitForRefusedMainWindowClose` 请求事件循环退出。顺序不能反：`UnregisterWindow`
里的 `EvaluateShutdownPolicy` 是进程寿命的唯一决策点，先跑它，`ShutdownPolicy.Explicit`
之类的策略才有机会生效；随后无论如何都要退出，因为主窗口还在屏幕上、UWP 没有"无窗口驻留"。

### 3.4 元素池：`ForceDetach` 的摘父技巧在 UWP 反向失效

原实现把元素塞进一个 scratch `StackPanel` 再摘出来，借的是 WinUI 3「Add 会先把元素从旧父级
摘掉」的隐式行为。UWP 的 `UIElementCollection.Add` 直接抛「Element is already the child of
another element」。栈证据：

```
UIElementCollection.Add ← ElementPool.ForceDetach ← ElementPool.Return
  ← Reconciler.UnmountAndPool ← Reconciler.RemoveChildWithExitTransition
```

后果比噪音严重：那个 catch 把元素判为"状态损坏、不可入池"，**UWP 下池化等于全废**。
改为沿父级显式摘除（Panel / Border / ContentControl / ContentPresenter / Popup）。

### 3.5 探针自身的两个坑（不是框架缺陷，但会误判）

- `GC.WaitForPendingFinalizers()` 在 UWP UI 线程死锁：终结器队列里的 WinRT 对象要回 UI 线程
  释放，而 UI 线程正卡在等它们。日志停在 `GC_COLLECT#1`，进程被运行器超时杀掉。
- 证据通道：UWP 应用的 `Path.GetTempPath()` 落在包内 `TempState`，宿主进程读不到。
  早期判定脚本一直在读空文件，于是每轮都是"全项 FAIL"。判定口径已改为包内 `LocalState`。

## 4. 仍然未验证的面

| 项 | 状态 | 说明 |
|---|---|---|
| Suspend / Resume | 未实测 | 探针 3 秒自退，只接通 `Application.Suspending` 挂点，不冒充已验证 |
| 多窗口 | 不可用 | UWP 单窗口模型，`Window.Current` 即唯一窗口（见 semantic-mapping.md P4） |
| 视觉正确性 | 未测 | `TitleBar` / `ItemsView` / docking 分隔条的观感需 Gallery 实跑 |
| 输入 | 未测 | 光标、焦点、Tab 导航仅编译通过 |
