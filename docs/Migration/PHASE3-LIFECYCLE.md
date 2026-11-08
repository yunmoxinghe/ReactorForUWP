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
2. **`XamlControlsResources` 引导必须晚于 `Application.Start` 回调、早于 `OnLaunched`**。
   2026-11-08 精确定位：失败点是访问 `Application.Resources` 的 **getter**
   （`ABI.Windows.UI.Xaml.IApplicationMethods.get_Resources`）抛 E_UNEXPECTED(0x8000FFFF)
   → stowed exception 0xc000027b——不是"构造字典"本身。两处实测都失败：构造期末尾
   直接调用；`Application.Start` 回调里 `new ReactorApplication()` 返回后、回调返回前
   调用。官方模板能在构造期加载 App.xaml，是因为 `InitializeComponent` 走 XAML 运行时
   内部加载，不经过该托管属性。当前实现：构造函数 `DispatcherQueue.TryEnqueue(...)`
   ——排队项实测在回调返回后、`OnLaunched` 前执行且 Resources 可访问；
   `StartPrimaryUi` 开头保留同步兜底。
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
| Suspend / Resume | 钩子已挂，未实测 | 框架侧事件（`ReactorApp.Suspending/Resuming/EnteredBackground/LeavingBackground`）已接线，探针挂上了；真触发要系统下手，不冒充已验证 |
| 多窗口 | **已验证** | `ReactorApp.OpenWindowAsync`：`CreateNewView` + 新视图 Dispatcher + `TryShowAsStandaloneAsync`。第二视图独立 ASTA（t7 vs t4）、独立 `ApplicationView.Id`、可单独关闭（§6.3） |
| 非 Launch 激活 | **已验证** | 覆盖 `OnActivated` 等 7 个入口；协议冷启动能开窗并透传 URI（§6.2） |
| 视觉正确性 | 未测 | `TitleBar` / `ItemsView` / docking 分隔条的观感需 Gallery 实跑 |
| 输入 | 未测 | 光标、焦点、Tab 导航仅编译通过 |

## 5. 能力归属：类库能代劳到哪，项目必须自己写什么

判断口径只有两条：**包与构建相关的（`Package.appxmanifest`、csproj）类库碰不到**；
**`Application` 实例由类库自己创建，所以它的虚方法与事件类库全可接管**。

| 生命周期步骤 | 归属 | 依据（代码行 / 文档） |
|---|---|---|
| 进程入口 `Main`（顶级语句默认；可选手写 / App.xaml 生成 / 框架按 `ReactorUwpEntryType` 生成）+ manifest `EntryPoint` | **项目**（默认顶级语句无需额外声明，`EntryPoint` 必须在清单里；可选显式生成时由框架产出 `Main`） | `samples/ReactorGallery/Package.appxmanifest`（`EntryPoint="Program"`）；顶级语句入口 `samples/ReactorGallery/Program.cs`；可选生成器 `src/Reactor/build/Reactor.UwpEntry.targets`（真实打包+松散注册实测 hr=0x00000000，见 B-022） |
| `Application.Start` + 创建 `Application` 子类 | 类库 | `ReactorApp.cs:733` |
| WinUI 2 资源字典引导 | 类库（项目已合并则跳过） | `ReactorApp.cs:1778-1847`（调用点：构造函数 `TryEnqueue` + `StartPrimaryUi` 兜底） |
| `IXamlMetadataProvider` 链 | 类库为主；项目有自定义 XAML 类型时由项目程序集提供 | `ReactorApp.cs:1475-1521` |
| `OnLaunched` → 建首窗 | 类库 | `ReactorApp.cs:1838` |
| `OnActivated` / `OnFileActivated` / `OnSearchActivated` / `OnShareTargetActivated` / `OnFileOpenPickerActivated` / `OnFileSavePickerActivated` / `OnCachedFileUpdaterActivated` / `OnWindowCreated` | 类库可覆盖，**当前未覆盖**（全仓只有 1 个 `protected override`） | [Application 方法表](https://learn.microsoft.com/en-us/uwp/api/windows.ui.xaml.application) |
| 激活参数（含 file / protocol） | 类库可用 UWP 自己的 `AppInstance.GetActivatedEventArgs()`（1803+ / contract v6）；现被注释掉，且注释理由只对 WinAppSDK 的 `AppActivationArguments` 类型成立 | `ReactorApp.cs:1725-1768`；[AppInstance](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.appinstance) |
| Suspend / Resume / EnteredBackground / LeavingBackground | 类库可挂（`Application` 实例事件 + `SuspendingOperation` deferral）；**库内零实现**，目前只有探针自己挂 | `ProbeRoot.cs:100`；[Application 事件表](https://learn.microsoft.com/en-us/uwp/api/windows.ui.xaml.application) |
| 多视图（同进程多窗口，各带 ASTA） | 类库：`CreateNewView` + `ApplicationViewSwitcher` + 新视图 `Dispatcher.RunAsync`；**不需要 manifest** | [CoreApplication](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.core.coreapplication) |
| 多实例（多进程） | **项目**：manifest `uap10:SupportsMultipleInstances="true"`（19041+）或 `desktop4:`，且重定向必须写在 `Main`（`DISABLE_XAML_GENERATED_MAIN`） | [多实例 UWP](https://learn.microsoft.com/en-us/windows/uwp/launch-resume/multi-instance-uwp) |
| 关主窗口 / 退出进程 | 类库（`Close()` 被拒 0x8000000E 后补完关闭链 + `CoreApplication.Exit`） | `ReactorApp.cs:1159-1181` |
| Capabilities / TargetDeviceFamily / VisualElements / 扩展点 / 包身份与签名 | **项目** | manifest 属于应用包，库无法注入 |

结论：项目侧的最小硬清单只有两处 —— **csproj**（`UseUwp` + `Microsoft.UI.Xaml` + 原生桥 Content）、**manifest**（`EntryPoint="Program"` / `TargetDeviceFamily` / Capabilities / 激活扩展）。
入口默认是 **顶级语句**（`Program.cs` 直接 `ReactorApp.Run<TRoot>()`，与官方 WinAppSDK 示例同形），
项目不需要额外类或 csproj 属性；显式生成 `Program`（`ReactorUwpEntryType`）仍是库的可选能力，
供"清单必须指向真实 public 类型/需要按名引用入口"的场景使用。
其余生命周期全部落在类库内，其中四项「类库能改但现在没做」：
非 Launch 激活、激活参数、Suspend/Resume、多视图。

## 6. 本轮：一项回改 + 三项补齐（全部实跑）

### 6.1 DispatcherQueue 回改（无需项目改动）

`DockHostLiveAnnouncer` 原把 `FrameworkElement.DispatcherQueue` 换成 `CoreDispatcher`，
前提是"UWP 没有 DispatcherQueue"——错。`Windows.System.DispatcherQueue` 自 16299 就在 UWP
（`HasThreadAccess` 需 18362，本仓 MinVersion 19041）。回改为在注册时
`DispatcherQueue.GetForCurrentThread()` 捕获宿主队列 + `TryEnqueue`，与 WinUI 3 同构。

证据：`DQ_CURRENT nonNull=True hasThreadAccess=True`、
`DQ_ENQUEUE landed=True onUiThread=True from=5`（线程 5 → UI 线程 4）。

### 6.2 非 Launch 激活（库内，项目零改动）

`ReactorApplication` 现在覆盖 `OnActivated` / `OnFileActivated` / `OnSearchActivated` /
`OnShareTargetActivated` / `OnFileOpenPickerActivated` / `OnFileSavePickerActivated` /
`OnCachedFileUpdaterActivated`，统一收敛到 `StartPrimaryUi`：已有窗口 → 只抛
`ReactorApp.Activated`（交给应用路由）；没有窗口（冷启动）→ 走与 `OnLaunched` 相同的建窗路径。
同时 `ReactorApp.Suspending/Resuming/EnteredBackground/LeavingBackground/Activated` 事件接线。

**顺带修掉一个实测出来的误判**：打包应用由 `IApplicationActivationManager` 拉起时，命令行带着
`-ServerName:App.AppX…mca`，旧实现把它当成应用参数，于是"普通点开"被标成 `JumpList`。
现在过滤 OLE/DCOM 开关，判为 `Normal`。

证据（协议冷启动，manifest 里声明 `windows.protocol name="reactorlifecycle"`）：

```
ACT_MOUNT kind=Protocol args=reactorlifecycle:probe files=0
ROOT_RENDER#1 …
```

13/13 PASS（`artifacts/p3-lifecycle/lifecycle-run-protocol.log`）；默认 Launch 路径 11/11 PASS
（`lifecycle-run-aumid.log`），`ACT_MOUNT kind=Normal`。

### 6.3 多视图（库内，项目零改动）

新增 `ReactorApp.OpenWindowAsync(WindowSpec, Func<Component>, Action<ReactorHost>?)`：
`CoreApplication.CreateNewView()` → 在新视图 `Dispatcher.RunAsync` 里登记 UI 线程、读
`ApplicationView.Id`、建 `ReactorWindow`（此时 `Window.Current` 才是新视图的）→
`ApplicationViewSwitcher.TryShowAsStandaloneAsync`。

配套三处必要修正：

1. **`ThreadAffinity`** 原来只认 `UIDispatcher` 那条线程，新视图线程会被拦；改为额外放行已登记的
   UI 线程（`ReactorApp.RegisterUiThread`）。
2. **`ReactorWindow.Close()`** 跨视图调用会抛 `RPC_E_WRONG_THREAD 0x8001010E`（实测）。窗口构造时
   记住自己视图的 `DispatcherQueue`，跨线程关闭改为排到目标视图线程执行，`Close()` 因此是"请求关闭"。
3. **`CoreApplicationView` 属性只能在新视图线程上读**，在调用方线程读 `IsHosted`/`IsMain` 抛
   `0x8000001F`；全部读取移到视图线程内。

证据（`artifacts/p3-lifecycle/lifecycle-run-multiview.log`，16/16 PASS）：

```
MV2_CREATE_BEGIN windows=1 primaryThread=4
MV2_ROOT_RENDER thread=7 sameThread=False appViewId=-3213855
MV2_MOUNT
MV2_OPENED id=win-2 windows=2
MV2_CLEANUP
MV2_CLOSED windows=1 waited=61ms
```

### 6.4 仍未覆盖

- 挂起/恢复只验到"钩子已挂"（`APP_LEAVING_BACKGROUND_REACTOR` 真触发过一次），暂停/恢复本身未测。
- 退出时关其它视图的窗口走的是"请求"路径，进程退出可能不等它完成；未纳入判定。
- `ReactorApp.UIDispatcher` 仍是**主视图**的队列；多视图下它不代表"当前视图"。

## 7. 真机复跑（2026-11-03）

同一台机器（Windows 10 Pro 26300，开发者模式，松散注册 `Add-AppxPackage -Register`），
三条激活路径各跑一次，全部 PASS：

| 模式 | 命令 | 结果 | 证据 |
|---|---|---|---|
| 默认（AUMID 启动） | `run-probe.ps1 -SkipBuild` | 11/11 PASS，`hr=0x00000000` | `lifecycle-run.log` |
| 协议激活 | `run-probe.ps1 -SkipBuild -Activate protocol` | 13/13 PASS | `lifecycle-run.log` |
| 多视图 | `run-probe.ps1 -SkipBuild -MultiView` | 16/16 PASS | `lifecycle-run.log` |

窗口截图（`artifacts/p3-lifecycle/probe-window.png`）：框架建出的 XAML 树在真机上正常渲染，
可见"迁移后 Reactor · UWP 生命周期探针 / tick = 3 / child = mounted"。截图脚本：
`artifacts/p3-lifecycle/capture-window.ps1`（PrintWindow 优先，黑图退回屏幕裁剪）。

### 7.1 为什么"真实应用"没进这一轮

`UwpApp` / `Reactor.Gallery` 目前**都不引用 `src/Reactor`**，而是引用旧库 `Reactor.uwp`
（两者 csproj 的 `ProjectReference` 仍是 `..\Reactor.uwp\Reactor.uwp.csproj`），且用旧库专有 API
（`ReactorApplication<TRoot>` 泛型宿主、`ReactorLog` + `EchoStats/ReadyStats`、`RecyclingElementFactory`），
这些在 `src/Reactor` 里没有等价物。

实测把引用切到 `src/Reactor` 后的错误数：

| 工程 | 旧库 | 切到 `src/Reactor` | 剩余根因 |
|---|---|---|---|
| `Reactor.Gallery` | 876 | 4 | `ReactorApplication<>`、`Reactor.Uwp.Hosting`、`TreeNodeElement`、`DiagnosticsPage` 的 `ReactorLog` |
| `UwpApp` | 20+ | 20 | 同上 + `RecyclingElementFactory` + CommunityToolkit 包 |

结论：真实应用上机是**独立的迁移收尾任务**（要补宿主泛型、诊断栈、工厂探针页），
不属于本轮生命周期验证；本轮验证的工具是 `UwpLifecycleProbe`（直接引用 `src/Reactor`）。
