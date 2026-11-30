# ADAPTATION-LOG — 适配修改日志

> 每次修改官方代码（含布局调整）必须在此登记。字段：日期 / 文件或编号 / 原因 / 原实现 → 新实现 / 语义是否变化。
> 阶段 1 原则上是纯复制，本表应只有布局类条目；出现第二种类型的条目说明越界了。

| 日期 | 对象 | 类型 | 原因 | 原 → 新 | 语义变化 |
|---|---|---|---|---|---|
| 2026-11-01 | D-001（见 BASELINE） | 布局 | 避免覆盖本仓根部 UWP 用 `Directory.Build.targets` | 上游根部 5 个构建文件 → `src/` 下同内容文件 | 无（内容逐字节相同，仅作用域收窄到 src 子树） |
| 2026-11-01 | D-002（见 BASELINE） | 布局 | 许可合规 + 避免与本仓 LICENSE 混淆 | `LICENSE`/`ThirdPartyNoticeText.txt` → `src/*.microsoft-ui-reactor.txt` | 无 |
| 2026-11-02 | D-003（见 BASELINE） | 布局/补复制 | 阶段 2 `dotnet restore` 报 NU1301：`nuget.config` 引用的本地源 `local-nupkgs` 不存在（阶段 1 复制清单漏了该目录） | 上游 `local-nupkgs/.gitignore` → `src/local-nupkgs/.gitignore`（逐字节相同，SHA256 `c4ec477b…`） | 无 |
| 2026-11-02 | `src/Reactor/Reactor.csproj` | 阶段2② TFM/SDK + ① 依赖 | 生成 UWP 错误清单的前置：WinUI3/WinAppSDK 形态在 UWP 不可用；用户拍板走"现代 .NET 系列"，对齐本仓 `Reactor.uwp` 已验证形态 | TFM `net10.0-windows10.0.22621.0`→`net10.0-windows10.0.26100.0`；`UseWinUI`→`UseUwp`；MinVersion 17763→19041；删 `SupportedOSPlatformVersion`；删 `Microsoft.Windows.SDK.BuildTools.MSIX` 引用（官方注释原文已就地保留，登记 B-001）；新增 `Microsoft.UI.Xaml`（2.8.7，经 nuget.org 核实最新稳定） | 编译目标平台变化（预期内）；包内容/业务逻辑未动 |
| 2026-11-02 | `src/Reactor.Advanced/Reactor.Advanced.csproj` | 阶段2② TFM/SDK + ① 依赖 | 同上 | TFM/UseUwp/MinVersion 同上；删 `WindowsPackageType=None`（WinAppSDK 打包属性）与 `SupportedOSPlatformVersion`；`Microsoft.Graphics.Win2D` 1.4.0→`Win2D.uwp`（1.28.3，经 nuget.org 核实最新稳定，提供 net8.0-windows10.0.19041.0 资产） | 编译目标平台变化（预期内） |
| 2026-11-02 | `src/Directory.Packages.props` | 阶段2① 依赖 | 上两条新增的包需要 CPM 版本钉版 | 追加 `Microsoft.UI.Xaml` 2.8.7、`Win2D.uwp` 1.28.3 两条 `PackageVersion`；原有 WinAppSDK/Win2D 钉版保留未动 | 无（纯新增） |
| 2026-11-02 | `src/Reactor/Reactor.csproj`（探针B） | 阶段2④ 命名空间桥接探针 | 用户拍板"先探针再定"：验证纯全局 using 的错误削减量 | csproj 追加 18 条全局 `Using Include="Windows.UI.Xaml.*"`（清单对齐本仓 Reactor.uwp）；不改任何 .cs | 无（仅编译解析范围变化）。效果：2247→959 |
| 2026-11-02 | `src/Reactor/Core/Element.cs`、`src/Reactor/Core/Reconciler.cs`（探针A） | 阶段2④ 命名空间桥接探针 | 同上：验证源码改名路线的削减量 | 两文件内 `Microsoft.UI.Xaml`→`Windows.UI.Xaml`、`Microsoft.UI.Text`→`Windows.UI.Text`（正则整体替换，含 using 指令与 `global::` 限定；`Microsoft.UI.Reactor.*` 不受影响） | 命名空间指向变化（探针目的即此）；已知误伤：WinUI 2 控件被改到不存在的命名空间，需例外清单（见 PHASE2-ERROR-LIST 探针节）。效果：两文件 804→165 |
| 2026-11-02 | `src/Reactor` + `src/Reactor.Advanced` 共 178 个 .cs（探针两文件之外的全量） | 阶段2④ WinUI3→2 命名空间改名（全量） | 探针 A/B 已证明显式 `using Microsoft.UI.Xaml.*` 是热点文件错误大头，只有源码改名能消；用户拍板"都接 WinUI 2 / 或者抄 WinUI 3" | 5 条纯字符串机械替换：`Microsoft.UI.Xaml`→`Windows.UI.Xaml`、`Microsoft.UI.Text`→`Windows.UI.Text`、`Microsoft.UI.Composition`→`Windows.UI.Composition`、`Microsoft.UI.ColorHelper`→`Windows.UI.ColorHelper`、`Microsoft.UI.Colors`→`Windows.UI.Colors`（共 890 处命中；均不匹配 `Microsoft.UI.Reactor`，自身命名空间不受影响）。**刻意不动** `Microsoft.UI.Dispatching/Input/Windowing/WindowId/Win32`（UWP 无 1:1 对应，留待逐点处理）。已知误伤：WinUI 2 控件（NumberBox/TeachingTip 等）被改到不存在的 `Windows.UI.Xaml.Controls` 类型，下一轮按 `mux-2.8.7-types.txt` 例外清单用 `MuxControls` 别名回指 | 命名空间指向变化（预期内）；业务逻辑零改动。分 9 批提交（每批 ≤20 文件），逐批同步 FILE-MAPPING |
| 2026-11-02 | `src/Reactor` 25 个 .cs + `src/Reactor.Advanced` 1 个 .cs（清单见本表下方"MuxControls 回指"） | 阶段2④ WinUI 2 误伤回指（处置计划①） | 全量改名把 WinUI 2 投影类型（ItemsRepeater/TabView/TeachingTip 等 43 个，证据 `compile/mux-2.8.7-types.txt`）改到了不存在的 `Windows.UI.Xaml.Controls` 成员；按既定计划用 `MuxControls` 别名回指（对齐旧仓 Reactor.uwp 方案） | `WinUI.{43类型}`→`MuxControls.{同}`（252 处）、全限定 `Windows.UI.Xaml.Controls.{43类型}`→`MuxControls.{同}`（41 处）、CS0246 裸名定点加 `MuxControls.` 前缀（21 处）；26 个涉及文件各加 `using MuxControls = Microsoft.UI.Xaml.Controls;`（ControlEventPayloads.cs 无 using 块，插在 #pragma 后） | 命名空间指向变化（预期内，即修正改名误伤）；业务逻辑零改动。编译去重错误 408→16（注意：16 是表象，生成器 ①b 静默失配导致包装代码未生成，REACTORGEN001 警告成批，真实错误面待 ①b 修复后复测） |

MuxControls 回指涉及文件（26）：Reactor.Advanced/Docking/Native/DockTabGroupRenderer.cs；Reactor 下 Controls/Virtualization/VirtualListElement.cs、Core/Element.cs、Core/Element.NavigationView.cs、Core/Element.TabView.cs、Core/ElementFactory.cs、Core/ElementPool.cs、Core/IItemsRepeaterFactorySource.cs、Core/ItemsViewAnchoring.cs、Core/Reconciler.cs、Core/Reconciler.KeyedItemsBinding.cs、Core/Reconciler.Mount.cs、Core/Reconciler.RichTextScrollAnchor.cs、Core/Reconciler.Update.cs、Core/V1Protocol/ChildrenStrategy.cs、Core/V1Protocol/CompositeLifecycle.cs、Core/V1Protocol/ControlEventPayloads.cs、Core/V1Protocol/Descriptor/Descriptors/ItemsRepeaterDescriptor.cs、Core/V1Protocol/Descriptor/Descriptors/ItemsViewDescriptor.cs、Core/V1Protocol/Descriptor/Descriptors/LazyStackDescriptor.cs、Core/V1Protocol/Handlers/ExpanderHandler.cs、Core/V1Protocol/LazyStackLifecycle.cs、Elements/Dsl.cs、Elements/ElementExtensions.cs、Hooks/UseFocus.cs、Yoga/FlexPanel.cs

| 2026-11-02 | `src/Reactor.Wrappers.Generator` 2 文件 + `src/Reactor.Analyzers` 12 文件（①b） | 阶段2④ 生成器/分析器硬编码改名 | 生成器用硬编码 `Microsoft.UI.Xaml.*` 做符号比较（GetTypeByMetadataName/ToDisplayString）与生成模板，改名后失配是**静默**的（REACTORGEN001 警告成批、包装代码不生成、CS0759 消失是假象） | 同 5 条改名规则应用到字符串字面量，60 处（Microsoft.UI.Xaml×53、Microsoft.UI.Colors×7） | 符号比较目标随源码改名同步变化（预期内）；生成逻辑未动。复测：REACTORGEN001 警告→10，真实错误面 368 条浮出 |
| 2026-11-02 | `src/Reactor` 20 文件 + `src/Reactor.Advanced` 4 文件 + `src/Reactor.Analyzers` 1 文件 + `src/Reactor.Analyzers/UIThreadAffinityAnalyzer.cs`（②a） | 阶段2④ Dispatching 重指向 | WinUI3 `Microsoft.UI.Dispatching` → UWP `Windows.System` 有同名全套 API（DispatcherQueue/Timer/Priority/Handler，17763+，API 形状一致） | `Microsoft.UI.Dispatching`→`Windows.System` 机械替换 55 处/26 文件（含分析器语义字符串 `DispatcherQueueTypeName`）；无重复 using | 命名空间指向变化；API 调用形状不变。复测 368→256 |
| 2026-11-02 | `src/Reactor` 8 文件（Element.cs、ElementExtensions.cs、RenderContext.cs、ReactorWindow.cs、Pickers.cs、WindowEvents.cs、TrayFlyoutHostWindow.cs、ReactorApp.cs）（②d） | 阶段2④ 搬家类型重指向 | MapControl 在 UWP 属 `Windows.UI.Xaml.Controls.Maps`；WindowSizeChangedEventArgs/WindowActivatedEventArgs 属 `Windows.UI.Core`；LaunchActivatedEventArgs 属 `Windows.ApplicationModel.Activation`；PickerLocationId/PickerViewMode 属 `Windows.Storage.Pickers` | `WinUI.MapControl`→`global::Windows.UI.Xaml.Controls.Maps.MapControl`（3 处）；`Windows.UI.Xaml.WindowSizeChangedEventArgs`→`Windows.UI.Core.WindowSizeChangedEventArgs`（2 处）；Pickers.cs using 重指向；3 文件补 `using Windows.UI.Core;`；ReactorApp.cs 补 `using Windows.ApplicationModel.Activation;` | 命名空间指向变化；语义不变。**未动**：`WindowEventArgs`（UWP 无对应，归 ②b）、PickFileResult/PickFolderResult/FileOpenPicker 等（WinAppSDK 形状差异，归 ②b） |
| 2026-11-02 | `src/Reactor/Hosting/ReactorWindow.cs`、`ReactorApp.cs`、`ReactorHost.cs`、`WindowIcon.cs`、`Hosting/Shell/TrayFlyoutHostWindow.cs`（②b 窗口系统） | 阶段2④ 窗口系统适配(②b)  | WinAppSDK 窗口系统类型（AppWindow/Windowing/WindowEventArgs/DisplayArea/OverlappedPresenter/SystemBackdrop，及原生 `Microsoft.UI.Windowing.TitleBarTheme`）在 UWP 不存在，按 Reactor.uwp 已验证先例替换为 UWP 等价实现  | `AppWindow`→`UwpWindowOps`(UwpWindowOps/NativeShell 嵌套类)+Win32 HWND 直操；`AppWindow.TitleBar.PreferredTheme`/`TitleBarTheme`/`TryResolveCaptionTheme`/`ToNativeTitleBarTheme`/`_titleBarThemeBaseline`→纯状态簿记(无原生写入，UWP 无对应 API)；`WindowEventArgs`→`object`；`TypedEventHandler<object,WindowEventArgs>`→`Windows.UI.Xaml.WindowClosedEventHandler`；`DisplayArea`→`NativePlacement`(RECT/MONITORINFO+MonitorFromWindow/Point)；`OverlappedPresenter`→`ApplyWindowStyle`(Win32 GWL 直操)；`FindWindowForXamlRoot` 的 `ContentIslandEnvironment.AppWindowId` 匹配→UWP 单窗口模型(返回首个未关闭窗口)；`WindowIcon.Apply(AppWindow)`→`Apply(nint hwnd, WM_SETICON)`；`Window.DispatcherQueue`→`Windows.System.DispatcherQueue.GetForCurrentThread()`  | 窗口系统底层实现替换；窗口创建/定位/居中/图标/关闭语义在 UWP 单窗口模型下等价；原生标题栏主题写入在 UWP 不可用（由 ②c TitleBar 控件承接）。编译复测：②b 类错误归零(0)，②c 控件类错误(TitleBar/ItemsView/SelectorBar/ItemContainer/AnnotatedScrollBar/PipsPagerWrapMode 等)按计划保留(148) |
| 2026-11-03 | `src/Reactor/WinUI3Shims/`（新目录 7 文件：`TitleBar.cs`、`ItemsView.cs`、`ItemContainer.cs`、`SelectorBar.cs`、`AnnotatedScrollBar.cs`、`PipsPagerWrapMode.cs`、`LinedFlowLayout.cs`）+ `src/Reactor` 31 文件（②c 与残留） | 阶段2④ WinUI 3 独有控件自包含 + ①残留回指 | WinUI 3 的 8 个控件/枚举类型在 WinUI 2.8.7 投影中不存在（证据 `compile/mux-2.8.7-types.txt`）；按用户决策「能补则补，补不了就自包含 WinUI 3 代码」在 Reactor 内重建，只覆盖 Reactor 实际消费的 API 面 | **②c**：`TitleBar`/`TitleBarTemplateSettings`、`ItemsView`/`ItemsViewSelectionMode`/`ItemsViewItemInvokedEventArgs`/`ItemsViewSelectionChangedEventArgs`、`ItemContainer`、`SelectorBar`/`SelectorBarItem`/`SelectorBarSelectionChangedEventArgs`、`AnnotatedScrollBar`/`AnnotatedScrollBarLabel`/两个 args、`PipsPagerWrapMode` 全部定义在 `Windows.UI.Xaml.Controls`（改名后引用点指向该命名空间，零改动解析）；基类取 `Grid`（`TitleBar`/`ItemContainer`/`SelectorBar`/`AnnotatedScrollBar`）与 `IList`/`ObservableCollection` 容器，**不设 `DefaultStyleKey`**——UWP 的 `ContentControl` 无默认样式，设键会导致整棵视觉树不渲染；`ItemsView` 用 `MuxControls.ScrollView` + `ItemsRepeater` 复刻官方内部结构，`ScrollView.Content` 即 repeater，`Reconciler.KeyedItemsBinding` 既有取用路径不变；`LinedFlowLayout` 以 `StackLayout` 派生近似（无行打包）。**①残留**：43 处 `WinUI.{StackLayout/UniformGridLayout/ImageIcon(Source)/RadioMenuFlyoutItem/IAnimatedVisualSource2/ScrollingScroll*} → MuxControls.*`；52 处 `WinUI.NavigationView*` → `MuxControls.NavigationView*`（含 `NavigationViewEventPayload` 与 5 个枚举）；`IconSource` 双重性统一到 `MuxControls.IconSource`（`IconResolver`、`TitleBarIconDefault`、`AnimatedIconElement.FallbackIconSource`、`TitleBar`）；`ExtendsContentIntoTitleBar` → `CoreApplication.GetCurrentView().TitleBar.ExtendViewIntoTitleBar`；`x.DispatcherQueue` → `Windows.System.DispatcherQueue.GetForCurrentThread()`（7 处）；`IsTabStop`/`XYFocus*` → `WinUI.Control` 成员；`Microsoft.UI.Input.*` → `Windows.UI.Input`/`Windows.Devices.Input`/`CoreWindow.GetKeyState`；`AppliedIcon.Source`、`TitleBarIconDefault.ResolveForResync` 返回类型改 `MuxControls.IconSource`；`ProgressRing` 池化分支改 `MuxControls.ProgressRing`；`InfoBarSeverity` 加 `MuxControls.`；`ReactorApp`：`DispatcherShutdownMode` 注释保留（P4 同 Reactor.uwp）、`EnqueueEventLoopExit`→`CoreApplication.Exit()`、`XamlTypeInfo` 改 `Microsoft.UI.Xaml.XamlTypeInfo`、`InitializeComponent()`→程序化 `XamlControlsResources` 合并（本工程 xaml-free）；`Path`/`CompositionTarget` 歧义加全限定；`FocusManager` 对非 `Control` 返回 false；`ReactorHost`→`CoreWindowActivationState`；`Element.cs` 两处 `MuxControls.ExpandDirection MuxControls.ExpandDirection` 属性名重复修正；Devtools `MenuFlyoutItemBase` 歧义改 `Microsoft.UI.Reactor.Core.` 全限定。**构建配置**：`Reactor.csproj` 新增 `Microsoft.Web.WebView2` 引用 + `WebView2EnableCsWinRTProjection=true`（该包默认判定看 `UseUwpTools`/`MicrosoftWindowsAppSDKPackageDir`，本仓均不匹配，导致 `Microsoft.Web.WebView2.Core.Projection` 未被引用）；版本按 CPM 规则放 `src/Directory.Packages.props`。 | 命名空间/实现替换（预期内）。控件行为：`TitleBar` 用面板重建视觉（拖拽区域 `IsDragRegion` 仅存值不消费、`RecomputeDragRegions()` 空实现）；`ItemsView` 选择/调用语义保留，扩展选择按多选处理（无 Shift 区间），无项过渡动画；`AnnotatedScrollBar` 提供 API + 静态标签轨，**无**与 `ScrollViewer` 的双向滚动同步；`LinedFlowLayout` 无行打包（每项独占一行）。以上缺口逐条记录在对应源文件头部注释。**编译复测（`-t:Rebuild` 全量）**：154 → 77（②c 落地）→ 109（发现增量构建截断，真实面浮出）→ 41 → 24 → 7 → 2 → **0 错误 / 45 警告，产出 Reactor.dll 3.0 MB**（证据 `compile/iter10.txt`）。 |

| 2026-11-03 | `src/Reactor.Advanced` 11 文件 + 2 新文件（`KeyStateUwp.cs`、`UwpControlCompat.cs`）+ `src/Reactor/Hosting/ReactorWindow.cs`（新增 2 个 API） | 阶段2⑤ Advanced 编译适配 | Reactor 零错误后 Advanced 首次编过：WinAppSDK 输入栈（`Microsoft.UI.Input`）在 UWP 不存在；WinUI 3 把焦点/光标/Dispatcher 成员下放到 `UIElement`，UWP 仍只在 `Control` 上；`Window.Title` 与 `AppWindow.Move` 在 UWP 无对应物 | **输入**：`Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread` → 新增 `KeyStateUwp.GetKeyStateForCurrentThread`（`CoreWindow.GetKeyState`，无 CoreWindow 时返回 `None`），3 处调用点改指该 helper。**①类回指**：`DockTabGroupRenderer`/`DockTabTearOff` 的 `TabView`/`TabViewItem`/`TabViewWidthMode` → `MuxControls.*`（TabView 属 WinUI 2 控件，见 `mux-2.8.7-types.txt`）；`TabView(tabs)` 是 DSL 工厂调用，**不加前缀**；属性名恰为 `TabView` 的 `Hook.TabView` 及其赋值/实例访问（`CapturePointer`/`XamlRoot`/`TabItems`/`SelectedIndex`/`ReleasePointerCaptures`）保持裸名。**焦点**：`DataGridComponent.TryFocusEditor`/`ParkFocusOnGridRoot`/focus-debt 修复改 `Control.Focus` 收窄 + 首个可聚焦子元素回退；`DockDropTargetOverlayControl` 的按钮聚焦随之可用。**结构**：探针确证 UWP 中 `IsTabStop`/`UseSystemFocusVisuals`/`ProtectedCursor`/`Focus`/`DispatcherQueue`/`XYFocus*` 均不在 `Grid`/`Border` 上（`TabFocusNavigation` 仍在 `UIElement`）；故 `DockSplitterControl`、`DockDropTargetOverlayControl` 基类 `Grid`→`UserControl`（内部 `_root` Grid 承接原 `Children`），drop-target 按钮 `Border`→`Button`（`UwpControlCompat.BareButtonTemplate` 裸模板，仅 ContentPresenter）。**光标**：`ProtectedCursor` → `UwpControlCompat.AttachPointerCursor`（进程级 `CoreWindow.PointerCursor`，PointerEntered/Exited 切换）。**Dispatcher**：`FrameworkElement.DispatcherQueue` → `Windows.System.DispatcherQueue.GetForCurrentThread()`（`DataGridComponent`）；`DockHostLiveAnnouncer` 改为注册时捕获 `CoreDispatcher`，`TryEnqueue` → `CoreDispatcher.RunAsync`。**框架补 API**：`ReactorWindow.SetTitle(string)`（Win32 `SetWindowText` + 同步写回 `Spec`，替代 `Window.Title`）；`ReactorWindow.SetPositionPhysical(int,int)`（物理像素直驱，替代 `AppWindow.Move(PointInt32)`，保留绕过 DIP 往返的原意）。 | 命名空间/实现替换（预期内）。语义差异：① 光标为进程级而非按元素，指针直接离开窗口时可能停留；② 裸模板经 `XamlReader.Load`，无 XAML 运行时（headless 宿主）退回默认按钮 chrome，颜色/内边距略异；③ 两个控件基类改 `UserControl` 后，外部代码若曾把它们当 `Grid` 访问 `Children`/`RowDefinitions` 会失败（当前无此用法，已核查）；④ `KeyStateUwp` 在无 CoreWindow 时把「未知」折算为「未按下」（与原 `InputKeyboardSource` 返回 0 一致）。**编译复测（`-t:Rebuild` 全量）**：22 → 3 → 24 → **0 错误 / 48 警告**，产出 `Reactor.Advanced.dll`（1.1 MB），证据 `compile/adv-iter1..4.txt`。 |

| 2026-11-03 | `src/Reactor/Hosting/UwpWindowInterop.cs`（新）+ `ReactorWindow.cs`、`ReactorApp.cs`、`Hosting/Messaging/WindowMessageMonitor.cs`、`Hosting/Shell/TrayFlyoutHostWindow.cs`、`Core/ElementPool.cs`、`src/Reactor.Advanced/Docking/Native/DockFloatingPaneRouter.cs` | 阶段3 运行时生命周期验证与修复 | 编译零错误 ≠ 跑得起来。新建 `UwpLifecycleProbe`（引用 `src/Reactor`，松散注册 + 证据日志），把"启动→挂载→首帧→状态更新→增量更新→子树卸载→关窗→退出"压成 3 秒时间线实跑，逐条按日志判定 | **① HWND 通道**：`WinRT.Interop.WindowNative.GetWindowHandle(Window)` 依赖 `IWindowNative`，UWP 的 `Windows.UI.Xaml.Window` 不实现它（实测 `InvalidCastException` / E_NOINTERFACE 0x80004002，栈 `IWindowNativeMethods.get_WindowHandle ← ReactorWindow..ctor`）。新增 `UwpWindowInterop.GetHwnd`：`CoreWindow` → `Marshal.QueryInterface(ICoreWindowInterop)` → vtable 第 4 槽取句柄（不经 `[ComImport]` 强转，CsWinRT 下不可靠），4 处调用点改指（含 `DockFloatingPaneRouter`）。**② 启动链**：`RunOnSta` 改为原地执行（UWP 入口线程即 UI 线程，另起 STA 会让 XAML statics 抛 0x8001010E）；`XamlControlsResources` 引导从 `ReactorApplication` 构造函数移到 `OnLaunched`（构造期构造 MUX 资源字典抛 E_UNEXPECTED）；`FindXamlMetadataProviderInAssembly` 跳过 `Application` 子类——应用类自身实现了 `IXamlMetadataProvider`，被扫到后 `Activator.CreateInstance` 会二次构造 `Application` 抛 E_UNEXPECTED。**③ 关闭链**：UWP 禁止程序关闭应用主窗口（`Window.Close()` 抛 `InvalidOperationException` 0x8000000E「Closing main window is not allowed.」），`CloseNativeWindowOnce` 捕到该 HRESULT 后就地补完 `OnNativeClosed`（Closed 事件 → 拓扑摘除 → 关停策略 → Dispose），再经新增 `ReactorApp.ExitForRefusedMainWindowClose` 请求退出。**④ 元素池**：`ElementPool.ForceDetach` 原靠"塞进 scratch 面板再摘出"借 WinUI 3 的隐式摘父，UWP 的 `UIElementCollection.Add` 直接抛「Element is already the child of another element」，异常被 catch 后每个元素都被判为不可入池 —— 改为沿父级显式摘除（Panel/Border/ContentControl/ContentPresenter/Popup）。**⑤ 探针自身**：`GC.WaitForPendingFinalizers()` 在 UWP UI 线程死锁（实测卡死在 `GC_COLLECT#1` 之后），改为仅两轮 `GC.Collect()`；判定口径从宿主 `%TEMP%` 改为包内 `LocalState`（`Path.GetTempPath()` 在应用容器内指向 `TempState`，宿主读不到，早期版本一直在判空文件） | 运行时行为修复（预期内，均为 UWP 平台差异）。**证据**：`artifacts/p3-lifecycle/lifecycle-run.log` 九项检查全 PASS —— Main 起跑 / OnLaunched→挂载 / UI 线程 dispatcher（`hasThreadAccess=True`、与 `ReactorApp.UIDispatcher` 同一实例）/ 状态更新 / 子树卸载 cleanup（`CHILD_CLEANUP`）/ 卸载后无强引用（`childAlive=False`）/ 窗口关闭事件（`windowsLeft=0`）/ 干净退出（`CoreApplication.Exiting`，进程消失）/ 无未处理异常。**知悉的噪音**：关闭主窗口时平台必抛一次 `InvalidOperationException`，被框架捕获，因此日志里会留一条 `FIRST_CHANCE`——这是平台硬限制，不是漏捕。**未验证面**：Suspend/Resume 未实测（探针 3 秒自退，只接通挂点）；多窗口在 UWP 单窗口模型下仍不可用（见 semantic-mapping.md P4）。

| 2026-11-03 | `docs/Migration/PHASE3-LIFECYCLE.md`、`ReactorWindow.cs`、`ReactorApp.cs`、`Shell/TrayFlyoutHostWindow.cs`（仅注释/异常文案） | 纠错（订正自身错误结论） | 复核官方文档后发现两处**事实错误**被写进了注释与台账：①「UWP 单窗口模型」不成立——平台有 `CoreApplication.CreateNewView`，每个视图自带独立 ASTA，`Window.Current` 是 per-view 取值，同线程连开两次才撞同一个窗口；②「file/protocol 激活在 UWP 无等价物」不成立——`Application` 有 `OnActivated`/`OnFileActivated` 等 8 个可覆盖入口，`Windows.ApplicationModel.AppInstance`（1803+/contract v6）有 `GetActivatedEventArgs()`；原注释否定的只是 WinAppSDK 的 `AppActivationArguments` 类型名 | 「UWP 单窗口模型」→「本线程只有一个视图，第二窗口需 `CreateNewView` + 该视图 Dispatcher」；`FindWindowForXamlRoot` 由「单窗口模型退化」改为「按首个未关闭窗口退化，多视图下不正确需改归属」；`ReactorWindow` 构造异常文案由「UWP 单窗口模型」改为「需在该视图 Dispatcher 上创建」；`semantic-mapping.md P4` 引用去掉 | 无（不动语义，只订正注释、异常文案与台账；行为未变：多视图仍未接） |

| 2026-11-03 | `src/Reactor.Advanced/Docking/Native/DockHostLiveAnnouncer.cs` | 回改（撤销过度适配） | 上一轮把 `FrameworkElement.DispatcherQueue` 换成 `CoreDispatcher`，理由是"UWP 没有 DispatcherQueue"——前提错误：`Windows.System.DispatcherQueue` 自 16299 起就在 UWP（`HasThreadAccess` 需 18362，本仓 MinVersion 19041） | `CoreDispatcher` 捕获 + `RunAsync(CoreDispatcherPriority…)` → 注册时 `DispatcherQueue.GetForCurrentThread()` 捕获宿主队列 + `TryEnqueue`；`HostEntry.Dispatcher`→`HostEntry.Queue` | 无（与 WinUI 3 原实现同构）。实测 `DQ_ENQUEUE landed=True onUiThread=True from=5` |
| 2026-11-03 | `src/Reactor/Hosting/ReactorApp.cs`（`ReactorApplication` 与 `ReactorApp`） | 阶段3 补齐（非 Launch 激活 + 生命周期事件） | 原实现只覆盖 `OnLaunched`：file/protocol/share 激活会起进程但不开窗；`Application` 的挂起/恢复事件也一个都没接，全靠应用自己挂 | 覆盖 `OnActivated`/`OnFileActivated`/`OnSearchActivated`/`OnShareTargetActivated`/`OnFileOpenPickerActivated`/`OnFileSavePickerActivated`/`OnCachedFileUpdaterActivated`，统一进 `HandleActivation`→`StartPrimaryUi`（有窗口→抛 `ReactorApp.Activated`；无窗口→建首窗）；新增 `ParseActivatedArgs` 映射 Protocol/File/Toast；新增 `ReactorApp.Suspending/Resuming/EnteredBackground/LeavingBackground/Activated` 事件与 `AppContext` 公开读；构造函数挂 `Application` 的四个实例事件；`_startupInvoked` 防重入 | 新增能力：协议/文件冷启动可开窗、挂起/恢复可被应用观测。同时修正实测到的误判——AUMID 激活的命令行含 `-ServerName:App.AppX…mca`，旧 `TryReadCommandLineArguments` 把它当应用参数，导致普通启动被判成 `JumpList`；现过滤 `-ServerName:`/`-Processid:`/`-Embedding`，判为 `Normal` |
| 2026-11-03 | `src/Reactor/Hosting/ReactorApp.cs`（`OpenWindowAsync`/`RegisterUiThread`）、`ReactorWindow.cs`（`_viewQueue` + 跨视图 `Close`）、`ThreadAffinity.cs` | 阶段3 补齐（多视图） | 同线程连续 `OpenWindow` 只会拿到同一个 `Window.Current`；UWP 真正的第二窗口要 `CreateNewView` + 新视图 ASTA，原框架没有入口 | 新增 `OpenWindowAsync`：`CreateNewView` → 新视图 `Dispatcher.RunAsync`（登记 UI 线程、读 `ApplicationView.Id`、建 `ReactorWindow`）→ `TryShowAsStandaloneAsync`；`ThreadAffinity` 增加"已登记 UI 线程"放行；`ReactorWindow` 构造时记住本视图 `DispatcherQueue`，跨视图 `Close()` 排队到目标视图线程 | 新增能力：同进程多窗口（各带独立 ASTA）。跨视图 `Close()` 语义变为"请求关闭"（异步完成）；实测 61ms 内落定 |
| 2026-11-03 | `UwpLifecycleProbe/`（`Program.cs`、`ProbeRoot.cs`、`Package.appxmanifest`、`run-probe.ps1`） | 探针 | 为上面三项提供可复跑的判据 | 新增 protocol 扩展 `reactorlifecycle`、`-Activate protocol` 模式、`-MultiView` 模式与 `MV2_*` 证据；判定项 9 → 11（默认）/13（协议）/16（多视图） | 无（仅测试载体） |

## 执行备注

- 2026-11-02 **损坏事件（已恢复）**：②d 首次执行用 PowerShell 函数批量替换时，单元素数组被 PS 展平导致 `.Replace` 收到单字符参数，对 Element.cs、ElementExtensions.cs、RenderContext.cs、ReactorWindow.cs、Pickers.cs 执行了全文 `W→i` 等字符级替换。发现后立即 `git checkout --` 从 HEAD 恢复全部 5 文件（损坏均为未提交的工作区改动，HEAD 干净，零损失），改用 Edit 工具逐点重做。教训：**批量文本替换脚本必须先干跑核对命中数，且数组传参要防展平**。


- 2026-11-01 阶段 1 复制：提交历史中存在**两个「批次1/31」**（`cabcff0`、`b5956a2`）。原因是复制脚本首版在提交循环里误用 `$it`（应为 `$_`），导致批次清单除 CSV 外全为空路径，`cabcff0` 只落入了 CSV + 1 个文件；修复后重跑产生后续全部批次。期间终端回显与实际 git 状态一度不一致（回显称"无变化"、实际已提交），**最终判定一律以 `git log` / `git ls-files` 为准**。最终态经三方核对（上游 hash / 本地 hash / CSV 登记 hash）：614/614 逐字节一致。

| 2026-11-03 | `Reactor.uwp/Hosting/ReactorWindow.cs:520`、`Core/RenderContext.cs:2052,2065`、`Hosting/Messaging/WindowMessageMonitor.cs:89`、`Hosting/Shell/TrayFlyoutHostWindow.cs:77` | 排查登记（窗口 API 对接偏差 / 接线分歧） | 运行时载体 `UwpApp.csproj` 引用 `..\Reactor.uwp\Reactor.uwp.csproj`，即**实际跑的是 `Reactor.uwp`（旧端口）**，不是 `src/Reactor`（新基线）。`Reactor.uwp` 仍走 `WinRT.Interop.WindowNative.GetWindowHandle(Window)`——这是 WinUI 3 的 `IWindowNative` 通道；UWP 的 `Windows.UI.Xaml.Window` **不实现该接口**，实测抛 `InvalidCastException`/E_NOINTERFACE 0x80004002（与 2026-11-03 `src/` 登记的描述一致）。正确的 UWP 取 HWND 通道（`CoreWindow` → `ICoreWindowInterop` vtable 第4槽）已在 `src/Reactor/Hosting/UwpWindowInterop.cs` 实现并接入 `src/Reactor`，但**未同步到 `Reactor.uwp`**——这是"窗口里面画窗口 / 没正确对接窗口api"的根因 | `WinRT.Interop.WindowNative.GetWindowHandle(window)` → `UwpWindowInterop.GetHwnd(window)`（含 RenderContext 两处 picker 取 HWND） | 未解决：取决于接线决策——UwpApp 改为引用 `src/Reactor`（新基线，已含修复+生命周期探针全 PASS），或把 `UwpWindowInterop` 回填 `Reactor.uwp`。未决策前运行时窗口 API 对接不正确 |

> **接线分歧（待用户拍板）**：`src/Reactor` 是 2026-11-01 起的新迁移基线（编译零错误、生命周期探针 PASS），且已含 `UwpWindowInterop` 修复；`Reactor.uwp` 是此前已能跑的旧端口。`UwpApp` 当前仍指向旧端口，故看到的"窗口里面画窗口"是旧端口的窗口 API 未对接症状，而非 `src/` 的问题。


| 2026-11-03 | `src/Reactor/Hosting/ReactorApp.cs:868` | 纠错（恢复官方注释形状） | 上一轮编辑把官方两行注释合并成一行（`…in the slot the    // public OpenWindow path doesn't expose.`），与上游 `ReactorApp.cs:780-781` 不符 | 恢复为上游两行 | 无（纯注释） |
| 2026-11-03 | `src/Reactor/Hosting/ReactorApp.cs`（`StartPrimaryUi`） | 补防（幂等守卫覆盖 Path 2） | `_startupInvoked` 守卫原来只包住 Path 1（startup 回调）；legacy 桥（Path 2）重复进入会开第二套窗口——OnLaunched 与冷启动非 Launch 激活先后到达时可能发生 | 守卫提升到 `StartPrimaryUi` 两条路径共用处，进入即置位 | 收紧：重复激活只进一次 UI 启动（与 Path 1 原语义一致；无窗口场景不受影响） |
| 2026-11-03 | `src/Reactor/Hosting/ReactorApp.cs`（`FindWindowForXamlRoot`） | 修正（多视图按视图 HWND 归属） | 原"首个未关闭窗口"退化在多视图下把第二视图的 XamlRoot 归到第一视图窗口；唯一调用方 `RegisterEmbeddedTitleBar`（Element.cs:5385）正是 #1396/#537 堆损坏防护路径，归错窗口有实际风险。同批已接入 CreateNewView，原注释"接 CreateNewView 时必须改"的前提已成立 | 调用方（Loaded 回调）必然在所属视图 UI 线程上：取 `Window.Current` → `UwpWindowInterop.GetHwnd` 按 HWND 精确匹配；`Window.Current` 为 null（测试/无头宿主）保留原退化；取到但不属于任何 ReactorWindow（纯 WinUI Window 宿主的 embed）返回 null（与 RegisterEmbeddedTitleBar 注释语义一致） | 行为变化：多视图下 TitleBar 归属由"恒第一窗口"变为"本视图窗口"；单视图行为不变（HWND 精确命中同一窗口）。Reactor/Advanced 编译 0 错误 |
| 2026-11-03 | `src/Reactor/Hosting/ReactorWindow.cs`（构造/Dispose，新增 `s_boundHwnds`） | 兑现登记过的拦截（同线程二次开窗） | 构造注释（本批引入）称"此处先拦下"、更早注释称"降级为抛出"，但代码从未拦截：同一线程第二次同步 OpenWindow 会把同一 `Window.Current` 再包一层 ReactorWindow——标题 SetWindowText、关闭流水线、消息监视器、UwpWindowOps shim 全部双份互踩 | 构造时按 HWND 登记 `s_boundHwnds`，重复绑定抛 `InvalidOperationException`（文案指路 `OpenWindowAsync`）；Dispose 解绑，允许旧窗口关闭后同视图重开 | 行为变化：非法二次绑定从静默双包变为响亮失败；`OpenWindowAsync`（新视图、各自 HWND）路径不受影响。编译 0 错误 |
| 2026-11-04 | `src/Reactor/Hosting/ReactorWindow.cs` | 阶段3 窗口 API 桥接（CoreWindow 子 HWND 不再碰样式位） | 用户结论："假窗口"不是独立窗口，而是 CoreWindow 子 HWND 被 Win32 shim 当顶层窗口套样式位；停止"和 hwnd 较劲"，改桥标准 CoreWindow/ApplicationView API | ① 新增 `_appView = ApplicationView.GetForCurrentView()` 捕获（ctor，try/catch 容错）；`UwpWindowOps` 重写：`Resize`→`ApplicationView.TryResizeView`(DIP，按 `_dpi` 换算)、`Move/Hide/Show`→`ReportUwpUnsupported` no-op、`Position/Size` 只读保留；3 处 `SetWindowText`→`_appView.Title`；② presenter 分支：`FullScreen`→`TryEnterFullScreenMode`、`CompactOverlay`→`TryEnterViewModeAsync(CompactOverlay)`（取代原"降级告警"）；③ 样式位写入 `ApplyWindowStyleBits`/`ApplyExtendedStyleBits`/`ApplyWindowLevel`/`ApplyCornerStyle`/`ApplyTaskbarVisibility`/`NativeOwnership.SetOwner`/`ApplyOpacity`/`SetNoActivate`/`SetIgnorePointerInput` 全部改为 `ReportUwpUnsupported` no-op（新增 `_uwpUnsupportedReported`+`ReportUwpUnsupported` 一次性告警 helper；调用点形状不变） | 语义变化：边框/置顶/透明度/老板键/圆角/Alt-Tab 可见性/窗口位置/显隐 在 UWP 下不再产生任何原生效果（符合 UWP 设计，并消除"假窗口"黑块表象）；标题/尺寸/全屏/紧凑覆盖走标准 API 等价实现。新增 `using Windows.UI.ViewManagement;`。编译 0 错误 |
| 2026-11-04 | `src/Reactor/Hosting/ReactorWindow.cs`（`UwpWindowOps`/`CloseNativeWindowOnce`/`SetExtendViewIntoTitleBar`）+ `UwpLifecycleProbe/ProbeDebug.cs`/`ProbeRoot.cs` | 阶段3 桥接补缺（扩展标题栏 + 关闭 API 修正） | 用户复核指出 `UwpWindowOps`（AppWindow shim）漏接扩展标题栏 API，且关闭主窗口仍依赖 `Window.Close()` 抛 0x8000000E 再捕获的脆弱路径。联网核实（Microsoft Learn）：UWP 主窗口不可程序关闭，"关主窗口"语义即退出应用，正确 API 为 `Application.Current.Exit()`/`CoreApplication.Exit()`；`Window.SetTitleBar` 是 `Windows.UI.Xaml` 真实 API，须配合 `CoreApplicationViewTitleBar.ExtendViewIntoTitleBar=true` | `UwpWindowOps` 新增 `ExtendViewIntoTitleBar`(复用宿主 `ExtendsContentIntoTitleBar`→`CoreApplicationViewTitleBar.ExtendViewIntoTitleBar`) 与 `SetTitleBar(UIElement)`(`Window.Current.SetTitleBar`)；`ReactorWindow.SetExtendViewIntoTitleBar(bool)` 作公开入口；`CloseNativeWindowOnce` 对主窗口（`ReferenceEquals(this, ReactorApp.PrimaryWindow)`）直接走退出流水线（`OnNativeClosed`+`ExitForRefusedMainWindowClose`），不再先调注定抛异常的 `Window.Close()`；探针新增"扩展标题栏"调试按钮 | 语义变化：扩展标题栏 API 在桥接层正式接通（此前仅宿主/Element 层间接驱动）；主窗口关闭改为直接退出应用，消除"依赖异常当控制流"的脆弱实现，结果行为不变（主窗口消失=进程退出） |
| 2026-11-04 | `src/Reactor/Hosting/ReactorWindow.cs` / `WindowEnums.cs`；`UwpLifecycleProbe/ProbeDebug.cs` / `ProbeRoot.cs` / `run-probe.ps1` | 阶段3 窗口 API 桥接第一批（当时的收口结论，2026-11-05 复核推翻「已全接」）+ 还原演示者竞态修复 | 用户「能接的都接了然后跑测试」。联网核实（Microsoft Learn）后确认上轮只桥了 Title/Resize/FullScreen/CompactOverlay/ExtendViewIntoTitleBar/SetTitleBar，仍缺标题栏颜色、几何与拖拽区度量、还原演示者、启动几何；探针实测又发现 `RestoreDefaultPresenter` 用 `ViewMode==CompactOverlay` 当守卫会在异步切换在途时误判跳过（首采 800x600、1.5s 后变 320x180.67，CompactOverlay 粘住） | ① `WindowEnums.cs` 新增 `WindowTitleBarColors`（12 个可空 `Color` 槽，整组读写，null=交回系统默认）与 `WindowTitleBarMetrics`（Bounds/VisibleBounds/Height/LeftInset/RightInset/IsVisible）；② `UwpWindowOps` 新增 `NativeTitleBar`（`ApplicationView.TitleBar`）、`TitleBarColors` 12 槽整组 get/set、`Metrics`（`Window.Bounds`+`ApplicationView.VisibleBounds`+`CoreApplicationViewTitleBar` 度量）、`EnterFullScreen`/`EnterCompactOverlay`/`RestoreDefaultPresenter`；③ `ReactorWindow` 新增公开入口 `TitleBarColors`/`ResetTitleBarColors`/`TitleBarMetrics`/`SetPreferredLaunchSize`/`GetPreferredLaunch`/`ResetPreferredLaunch` 及 `TitleBarLayoutMetricsChanged`（订阅 `LayoutMetricsChanged`，Dispose 退订）；`ApplyTitleBarTheme` 由纯状态簿记改为把 Light/Dark 主题翻译成 12 色槽（`_titleBarColorsBaseline` 还原 + `_titleBarColorsExplicit` 应用优先）；④ 还原竞态：`_nonDefaultPresenterRequested` 记录是否请求过非默认模式，还原时不再依赖异步尚未更新的 `ViewMode`，无条件发 `TryEnterViewModeAsync(Default)` 并按 `IsFullScreenMode` 退出全屏；⑤ 探针新增 7 个调试动作/8 个按钮、DebugAuto 13 步 + 1.5s 延迟复采（读回实际 ViewMode/IsFullScreen），`run-probe.ps1` 新增 7 条判据 | 语义变化：声明式 `TitleBarTheme` 在 UWP 下真正生效（此前只是簿记 no-op）；切回 Overlapped 会真正撤销视图模式；B-004 列出的无等价 API 仍保持 no-op。编译 0 错误；`run-probe.ps1 -DebugAuto` 全项 PASS。实测读数：标题栏 12 色槽写读一致（`#FF6495ED`/`#FFFFFFFF`/`#00FFFFFF`），重置后读回 `null`；启动几何 `0x0/Auto → 800x600/PreferredLaunchViewSize → 800x600/Auto`；还原竞态修复后延迟复采 `mode=Default isFullScreen=False bounds=640x480`；`CoreApplicationViewTitleBar.IsVisible` 首采 False、1.5s 复采 True（对象有效），但 Height/SystemOverlay*Inset 在默认态、延迟态、`ExtendViewIntoTitleBar=true` 扩展态三次对照中恒为 0 —— 判定为松散注册探针环境无系统覆盖区，非读取路径错误；该组度量未冒充已验证，待正式打包/真机复核；**本行「UWP 有等价物的全接」结论已于 2026-11-05 复核推翻**：逐条比对 `ApplicationView` / `Windows.UI.Xaml.Window` 成员全集后，发现 `SetPreferredMinSize`、`IsViewModeSupported`、`VisibleBoundsChanged`、`PersistedStateId`、`IsScreenCaptureEnabled`、`SetDesiredBoundsMode`、`FullScreenSystemOverlayMode`、`ShowStandardSystemOverlays`、`Window.Visible`/`VisibilityChanged` 全仓零引用，另有三处注释与实现不符，已在本文件后续两行补齐 |
| 2026-11-04 | `src/Reactor/Hosting/ReactorWindow.cs`（`ForTitleBarTheme`/`ThemeToTitleBarColors`/`ApplyTitleBarTheme`/`SetExtendViewIntoTitleBar`）、`WindowEnums.cs`；`UwpLifecycleProbe/ProbeDebug.cs` / `ProbeRoot.cs` / `run-probe.ps1` | 标题栏配色逐槽审计 + 透明规则纠错 | 用户「检查下标题栏配色，每个值对应正确吗」。联网复核 Microsoft Learn《Title bar customization》：① 设任一颜色须显式设全 12 槽；② 写 `null` 回系统默认；③ 只有 4 个按钮背景槽（Button/Hover/Pressed/Inactive BackgroundColor）在 `ExtendViewIntoTitleBar=true` 时保留 alpha，其余槽（含全部前景槽）一律忽略 alpha，扩展态为 false 时**所有**槽忽略 alpha；④ 关闭按钮 hover/pressed 背景由系统接管。查出两处问题：`ForTitleBarTheme` 无条件把 buttonBg 设 `Transparent`，非扩展态下 `#00FFFFFF` 被当成不透明白，Dark 主题标题栏按钮会冒白块；原探针 12 槽中多个槽共用 White/Transparent，一旦位置串槽根本测不出来 | ① `ThemeToTitleBarColors(theme, extended)` / `ForTitleBarTheme(dark, extended)` 增加扩展态参数，`buttonBg = extended ? Transparent : bg`；`ApplyTitleBarTheme` 传 `ExtendsContentIntoTitleBar`，`SetExtendViewIntoTitleBar` 切换后重算主题色；② `WindowEnums.cs` 透明规则注释更正为文档的准确表述；③ 探针改为 12 槽各用互不相同的不透明色逐槽写读比对（`DBG_TITLEBAR_SLOT`），新增「主题配色」按钮与 `ProbeTitleBarTheme`：走真实 `Update → ApplyTitleBarTheme → TitleBarColors.set` 链路核对 Dark 调色板 12 槽，并加 `ExtendsContentIntoTitleBar=true` 扩展态对照（两个 buttonBg 槽应为 `#00FFFFFF`，hover/pressed 保持不透明）；④ `run-probe.ps1` 判据从"日志里有这一行"收紧为 `matched=12/12` 且无 `MISMATCH` | 语义变化：非扩展态 Dark/Light 主题按钮背景由透明白改为标题栏同色。三层映射（record struct 声明顺序 → getter 位置构造 → setter 命名赋值 → 主题翻译表 → 探针命名实参）逐级核对一致，无串槽、无漏写。编译 0 错误；`run-probe.ps1 -DebugAuto` 27 项全 PASS。实测读数：roundtrip 12/12（`#FF102030`…`#FFCBDBEB` 每槽唯一）、Reset 12/12 归 null、Dark 非扩展态 12/12（ButtonBg=`#FF202020`）、Dark 扩展态 12/12（ButtonBg=`#00FFFFFF`）、关闭链路 `CLOSE_REQUEST → APP_EXITING → CLOSE_RETURNED` 无异常 |
| 2026-11-04 | `src/Reactor/Hosting/ReactorWindow.cs`（`ExtendsContentIntoTitleBar`/`SetExtendViewIntoTitleBar`/`SetTitleBar`/`ApplyTitleBarTheme`/`Metrics`）、`WindowEnums.cs`、`src/Reactor/Core/Element.cs`（`RegisterWithWindow`）；`UwpLifecycleProbe/*` | 标题栏语义复核（命令式所有权 bug + 三处过度声称） | 用户「标题栏语义正确吗？」。联网核实 Microsoft Learn《Windowing functionality migration》《Title bar customization》《Window.SetTitleBar》《CoreApplicationViewTitleBar.ExtendViewIntoTitleBar》：12 色槽与扩展态确为 1:1 同名等价，但发现 ① 命令式 `SetExtendViewIntoTitleBar` 只写原生属性不写回 spec，而 `ApplyChrome` 每次以 `spec.ExtendsContentIntoTitleBar ?? _titleBarControlMounted` 重放，导致下一次无关 `Update` 把扩展态打回 false（上一轮主题扩展态对照被迫绕道用 spec 驱动即此症状）；② `Element.RegisterWithWindow` 只在 spec 为 null 时补写扩展态，spec 显式 true 反而漏写，`SetTitleBar` 前置条件不牢；③ `PreferredTheme` 等价物、`GetWindowRect` 等价物、`SetTitleBar`「已由上方属性保证」三处注释与事实不符；④ 主视图 `ExtendViewIntoTitleBar` 跨会话持久化 | ① `ExtendsContentIntoTitleBar` 提升为 public get / private set，补齐 WinUI 3 对称读侧；② `SetExtendViewIntoTitleBar` 同步写回 `_spec`（与 `SetTitle` 一致），命令式设置不再被 `Update` 重放覆盖；③ `RegisterWithWindow` 去掉 `is null` 条件，显式 true 也无条件确保原生扩展态为 true（幂等）；④ 更正注释：`PreferredTheme` 用 12 色槽只是固定 RGB 近似（不跟随系统主题/高对比度/强调色）、`Bounds` 近 `GetClientRect` 且 UWP 无 `GetWindowRect`、`SetTitleBar` 前置条件由调用方保证并写明系统接管指针输入/交互控件不得作子元素；⑤ 探针新增 `ProbeExtendOwnership`（命令式设 true → 无关字段 Update → 读回扩展态）、「扩展所有权」按钮与判据 | 行为变化：命令式扩展态在后续 Update 中保持；spec 显式 true 时挂载 TitleBar 控件也会先确保扩展态。语义差异按 B-005 登记，不冒充等价。编译 0 错误；`run-probe.ps1 -DebugAuto` 27 项全 PASS（`DBG_EXTEND_OWNERSHIP afterSet=True specAfterSet=True afterUpdate=True specAfterUpdate=True held=True`，12 槽 roundtrip / Dark / Dark 扩展态均 12/12，关闭链路 `CLOSE_REQUEST → APP_EXITING → CLOSE_RETURNED`，读数见 lifecycle-run.log） |
| 2026-11-05 | `src/Reactor/Hosting/ReactorWindow.cs`（`OnAppViewConsolidated`/`FireClosing`/`Close`/`CloseNativeWindowOnce`/`Dispose`）、`src/Reactor/Hosting/ReactorApp.cs`；`UwpLifecycleProbe/ProbeDebug.cs` / `ProbeRoot.cs` / `run-probe.ps1` | 关闭链重构：关窗不再等于杀应用 | 用户「关闭窗口的操作还是有问题」。根因三处：① `CloseNativeWindowOnce` 对主窗口伪造 `OnNativeClosed` 并调 `ExitForRefusedMainWindowClose()` 无条件 `RequestEventLoopExit()`，把「关窗口」实现成「杀应用」，击穿 `ShutdownPolicy.Explicit` / 托盘常驻；② 公开 `Closing` 事件与 `RegisterClosingGuard` 声明齐全却从未触发，Cancel 形同虚设；③ 只订阅 `Window.Closed`，而 UWP 主视图点 X 只是被平台隐藏（consolidate）、Window 实例存活，该事件不会为此触发。联网核实 Microsoft Learn《ApplicationView.TryConsolidateAsync》《ApplicationView.TerminateAppOnFinalViewClose》《ApplicationView 类》：`TryConsolidateAsync()` 是 "programmatic equivalent to a user closing the app"，只隐藏视图、不销毁（永久关闭需 `CoreWindow.Close`）；`Consolidated` 在用户执行关闭手势或从最近使用列表移除时触发；`TerminateAppOnFinalViewClose` 决定最后一个窗口关闭时应用是否终止。**据此推翻本表 2026-11-04 第 1 行的结论**：`Application.Current.Exit()` / `CoreApplication.Exit()` 是「退出应用」而非「关闭窗口」，上轮把两个语义混为一谈，仅在主窗口恰好等于整个应用时才碰巧等价 | ① 构造期订阅 `ApplicationView.Consolidated`（Dispose 退订），`OnAppViewConsolidated` 补齐框架关闭链；② 新增 `FireClosing`，`Close()` 真正跑公开 `Closing` + 守卫谓词并可 Cancel；③ 主视图改走 `TryConsolidateAsync()`，关闭前按 `ShutdownPolicy` 写 `TerminateAppOnFinalViewClose`（仅 `OnPrimaryWindowClosed` 为 true），进程寿命交回 `EvaluateShutdownPolicy`；④ `_closeChainStarted` 幂等、`op.Completed` 补链兜底平台不发 Consolidated、程序化路径不覆写 `AppClosed` 理由也不二次触发 Closing；⑤ 移除 `ReactorApp.ExitForRefusedMainWindowClose()`；⑥ 探针新增 `ProbeCloseChain`（Cancel 演练 + 事件计数 + 平台开关哨兵）、「关闭链演练」按钮与 3 条判据 | 行为变化：主窗口关闭不再无条件终止进程，Explicit / 托盘策略可保留进程；程序化 `Close()` 可被 `Closing` 取消；关窗理由保持 `AppClosed`。语义差异见 B-006。编译 0 错误；`run-probe.ps1 -DebugAuto` 31 项全 PASS。实测读数：`DBG_CLOSE_CHAIN_CANCEL fired=1 reason=AppClosed keptWindow=True closedCount=0 terminateFlagBefore=False`，`DBG_CLOSE_CHAIN_FINAL closingCount=2 closedCount=1 reason=AppClosed terminateFlag=True`，`EVT_WINDOW_CLOSED windowsLeft=0` → `APP_EXITING`。**未观测到 `EVT_APPVIEW_CONSOLIDATED`**（订阅成功、无 hook 失败日志），关闭链由 `TryConsolidateAsync` 的 Completed 补链落地，已登记 B-006 待正式打包 / 真机复核 |
| 2026-11-05 | 无源码落盘（仅 `docs/Migration/BLOCKERS.md` / `ADAPTATION-LOG.md`） | B-006 用户关闭手势负向对照（实验后整体回退） | 上轮交付把「用户点 X 路径」标为待真机复核。为在松散注册环境复现该手势，临时给探针加 `-UserClose` 对照组：取顶层 CoreWindow HWND（`GA_ROOT`，实测 `parent=0`）投递 `WM_CLOSE` 绕开 `ReactorWindow.Close()`，并以 `WM_NULL` 作投递对照、复用 `ProbeCloseChain` 的 Closing/Closed 计数 | 首跑 `DBG_USER_CLOSE_THROW MarshalDirectiveException` —— 禁用运行时编组下 `[DllImport(SetLastError=true)]` 不受支持；去掉该标记后读数 `HWND_CHAIN[USER_CLOSE] isWindow=1 wmNull=1 wmClose=0`，句柄有效、普通消息可投递、唯独 `WM_CLOSE` 被平台拒投，进程不自退（40s 超时强杀），`Consolidated` 无从触发。据此判定该路径在松散注册环境不可模拟，实验涉及的 4 个探针文件（HwndChain / ProbeDebug / ProbeRoot / run-probe）**整体回退**，不留永远 FAIL 的回归开关，也不回到 HWND 路线（B-004 既定方向）；patch 备份在 `%TEMP%\reactor-userclose-experiment.patch` | 行为变化：无，源码回到 `efea067`。验证：3 次 `-UserClose` 对照实测均为上述负向结果；结论已升级写入 B-006，解锁条件收紧为「只能正式打包 / 真机由真实手势触发」。未解决：真实 `Consolidated` 到达时机、`Explicit` 策略下窗口仍可见的处置仍待真机复核，不冒充已验证 |
| 2026-11-05 | `src/Reactor/Hosting/ReactorApp.cs`（`SafeExit`）；`UwpLifecycleProbe/run-probe.ps1` | 关窗收尾改由 UWP 平台接管，推翻「`APP_EXITING` = 进程干净退出」判据 | 用户「我点关闭窗口看着没问题，你弄就是崩溃退出？」。日志复核：系统 Application 日志近 6h 无错误级事件、WER 报告目录无新增、证据日志无 `FIRST_CHANCE`/`APPDOMAIN_UNHANDLED`/`MAIN_THROW`（计数 0）→ **无原生崩溃**；但 `-DebugAuto` 与 `-AutoExit` 收尾完全一致：`CLOSE_RETURNED → APP_SUSPENDING → EVT_WINDOW_CLOSED → APP_EXITING → ROOT_CLEANUP → TIMER_CLEANUP`，`RUN_RETURNED`/`PROCESS_EXIT` 从不出现。联网核实 Microsoft Learn：`CoreApplication.Exit` 自 Win10 起 "no longer treated as an app crash"，而 app-lifecycle 明确 "We recommend that apps not close themselves programmatically unless absolutely necessary"、用户关闭应用由系统先挂起且终止时不发通知 | 做了一次可证伪的短期实验：把 `SafeExit()` 里的 `RequestEventLoopExit()` 摘掉后，`APP_EXITING` 消失、进程仍由平台收走、日志完整跑到 `ROOT_CLEANUP/TIMER_CLEANUP`；而该次旧判据「进程干净退出」反而 FAIL —— 证明它此前是靠 app 主动 `Exit()` 的自杀信号通过的（测试放水）。正式改：`SafeExit()` 读 `ApplicationView.TerminateAppOnFinalViewClose`，为 true 时直接 return 交平台接管，为 false / 读取失败才保留托管 `Exit()` 兜底（`Explicit`、托盘、次视图收尾、启动期零窗口不受影响）；`run-probe.ps1` 完成信号从「`PROCESS_EXIT` / 进程消失」改为「关窗链收尾证据」，判据 '关窗链完整收尾' 要求 `APP_SUSPENDING`+`EVT_WINDOW_CLOSED`+`ROOT_CLEANUP`，`-DebugAuto` 新增 '应用未主动 Exit 自杀'（不得出现 `APP_EXITING`），证据齐但进程仍挂起时明确输出「脚手架清理，非 app 崩溃」 | 行为变化：手动点关闭与程序化关闭现在同走平台接管，app 不再在关窗回调里同步杀自己；根因是 Win32 式「关窗=进程退出」被硬套到 UWP。验证：编译 0 错误；`-DebugAuto` 32 项全 PASS、`-AutoExit` 11 项全 PASS、交互常驻 11 项全 PASS；最终收尾 `EVT_WINDOW_CLOSED → ROOT_CLEANUP → TIMER_CLEANUP → APP_SUSPENDING`（挂起发生在托管收尾之后），`APP_EXITING` 为 0。两次回归中平台一次立即终止进程、一次保留挂起进程（脚本打印「脚手架清理，非 app 崩溃」），该时机不确定性登记 B-007；正式打包 / 真机下 `TerminateAppOnFinalViewClose` 的终止时机与 `Explicit` 窗口可见性仍待复核，不冒充已验证 |
| 2026-11-05 | `src/Reactor/Hosting/ReactorWindow.cs` / `WindowEnums.cs`；`UwpLifecycleProbe/ProbeDebug.cs` / `ProbeRoot.cs` / `run-probe.ps1` | 阶段3 窗口 API 缺口补齐（推翻上上轮「已全接」结论） | 用户「窗口的 api 都接了吗」。逐条比对 Microsoft Learn 的 `ApplicationView` / `Windows.UI.Xaml.Window` 成员全集，发现此前收口过度声称：`SetPreferredMinSize`、`IsViewModeSupported`、`VisibleBoundsChanged`、`PersistedStateId`、`IsScreenCaptureEnabled`、`SetDesiredBoundsMode`、`FullScreenSystemOverlayMode`、`ShowStandardSystemOverlays`、`Window.Visible`/`VisibilityChanged` 全仓零引用；另查出 `SetTitle` 注释称走 Win32 `SetWindowText`（实际 `av.Title`）、`SetPositionPhysical` 注释称走 `SetWindowPos`（实际 no-op 降级）、`_appWindow` 字段注释仍称「Win32 shim」、构造期事件订阅注释称 UWP 无对应通知，四处与实现矛盾 | ① `UwpWindowOps` 接 `SetPreferredMinSize`（构造期 Activate 前，DIP）、`IsViewModeSupported` 能力探测、`WindowApplicationViewState` 只读状态快照、`PersistedStateId`、`IsScreenCaptureEnabled` 往返、`SetDesiredBoundsMode`/`FullScreenSystemOverlayMode`/`ShowStandardSystemOverlays`；② `ReactorWindow` 公开 `ViewState`/`NativeWindowVisible`/`PersistedStateId` 及 `VisibleBoundsChanged`/`VisibilityChanged` 事件，构造期订阅、Dispose 退订；③ `WindowEnums.cs` 新增 `WindowViewState` 只读状态快照值类型；④ 四处注释按实际实现更正；⑤ 探针新增 `ProbeRemainingWindowApis` 与按钮、DebugAuto 一步，`run-probe.ps1` 补 6 条判据（含两个平台事件的**真实到达**，首轮注释误以为只能验订阅，实测 `DBG_WINDOW_APIS_EVT visibility=True` 与多条 `visibleBounds=` 均到达，已同步更正注释） | 语义变化：只读状态与能力探测从「无 API」变为可查询；最小尺寸只有写入、无读侧，登记 B-008；`MaxWidth`/`MaxHeight` 仍无等价物。编译 0 错误，`-DebugAuto` 43 项 / `-AutoExit` 11 项 / 交互 11 项 / `-MultiView+AutoExit` 16 项全 PASS |
| 2026-11-05 | `src/Reactor/Hosting/ReactorWindow.cs`（`UwpWindowOps.TitleBarColors.set` / `ApplyTitleBarTheme` / `ResetTitleBarColors` / `ExtendsContentIntoTitleBar.set`）；`UwpLifecycleProbe/ProbeDebug.cs` / `ProbeRoot.cs` / `run-probe.ps1`；`docs/Migration/BLOCKERS.md` / `FILE-MAPPING.csv` | 标题栏改色时序修复（消除「改色时闪好几下」） | 用户「你检查下改标题栏色时序，改色时闪了好几下」。证据日志里 6 个改色动作挤在 180ms 内（+1.342s→+1.521s）。根因三层：① `TitleBarColors.set` 无条件写满 12 个 `ApplicationViewTitleBar` 属性，每个 setter 都是独立 WinRT 调用、可能各触发一次重绘，且先写背景后写前景导致中间帧对比度反了；② `ApplyChrome` 对任何 spec 变化都无条件 `ApplyTitleBarTheme()` 全量重写 12 槽，无 diff 无缓存；③ `ResetTitleBarColors` 先写 baseline/系统默认（闪回默认色一帧）再写主题色（第二帧），`SetExtendViewIntoTitleBar` 每次都写扩展态并重算主题 | ① setter 改 diff 写入（12 次读侧 get 换掉无谓 set，命中相同值即跳过），不可见槽优先、常显槽最后；② `ExtendsContentIntoTitleBar.set` 加无变化短路，挡掉 `ApplyChrome` 每次 Update 触发的平台标题栏布局重建；③ `ApplyTitleBarTheme(WindowTitleBarColors? resetBaseline = null)` 新增还原目标参数，`ResetTitleBarColors` 取出基线后一次算出终态写入，不再产生默认色中间帧，其余 6 个调用点保持默认参数、行为不变；④ 新增 `TitleBarColorSlotWrites` 诊断计数与 `ProbeColorTiming` 取证动作，在「窗口声明 Dark 主题」场景下逐段量测；⑤ `run-probe.ps1` 补 5 条时序判据 + 6 条剩余窗口 API 判据；⑥ B-004 与第 56 行的「已全接」过度声称更正，新增 B-008 / B-009 | 语义变化：颜色终态不变（12 槽逐槽 roundtrip、Dark/扩展态主题仍 12/12），只减少平台写入次数与中间帧；UWP 无批量颜色事务 API，diff 后仍可能有最多 N 帧（N=变化槽数），登记 B-009，不声称「完全不闪」。实测 `DBG_COLOR_TIMING set=12 repeat=0 update=0 reset=12 extend=2 total=26`（旧路径 72 次为代码级推导，未跑旧版 A/B 实测，不冒充对照）；编译 0 错误，四种模式 43/11/11/16 项全 PASS |
| 2026-11-05 | `src/Reactor/Hosting/ReactorWindow.cs`（`TitleBarVisibilityChanged` / 构造期订阅 / Dispose 退订 / `TitleBarColors.set` 注释）、`WindowEnums.cs`；`UwpLifecycleProbe/ProbeDebug.cs` / `run-probe.ps1`；`docs/Migration/BLOCKERS.md` / `FILE-MAPPING.csv` | 联网复核标题栏官方文档并据此补漏 | 用户「联网搜索」。复核 Microsoft Learn《ApplicationViewTitleBar 类》《Title bar customization - UWP》《AppWindowTitleBar 类》《窗口功能迁移》《UISettings.ColorValuesChanged》《CoreApplicationViewTitleBar.IsVisibleChanged》。结论：① `ApplicationViewTitleBar` 成员全集只有 12 个属性、无方法/事件/批量 API，B-009 的核心依据成立；② **但 Windows App SDK 的 `AppWindowTitleBar` 同样是 12 个独立 `Nullable<Color>` 属性、也无批量 API**，B-009 原写「WinUI 3 由合成器统一提交」是无文档依据的推断，已删；③ 官方原文 "we **recommend** that you explicitly set all the colors" 是建议非强制，我们注释写成「要求」属过度声称；④ 中文版「无法设置透明颜色，alpha 被忽略」是**简单自定义（非扩展态）**语境，英文《Color and transparency in caption buttons》明确扩展态下 4 个按钮背景槽保留 alpha，我们 `extended ? Transparent : bg` 正确；⑤ 检索未找到官方/社区对 UWP 标题栏改色闪烁的已知问题记录，「逐槽重绘产生中间帧」只能标为运行时推断；⑥ 官方 Full customization 示例明确订阅 `CoreApplicationViewTitleBar.IsVisibleChanged`（全屏下系统标题栏被唤出时），全仓零引用，是上一轮盘点的漏网项 | ① 注释「要求」改为 "we recommend" 原文措辞并说明 diff 保证的是终态；② `WindowEnums.cs` 把「setter 会一次写全 12 个槽」更正为「保证终态 12 槽确定、只写变化槽」；③ 新增 `public event EventHandler<bool>? TitleBarVisibilityChanged`，构造期订阅 `ctb.IsVisibleChanged`、Dispose 一并退订（复用 `_titleBarMetricsSubscribed` 标记），handler 转发 `sender.IsVisible`；④ 探针加第三个事件挂钩与 `DBG_WINDOW_APIS_EVT titleBarVisible=` 判据，订阅数 2/2→3/3；⑤ B-009 三列按上述核实结论重写并把推断部分显式标注，B-005 补 `UISettings.ColorValuesChanged` 的官方签名与社区佐证 | 语义变化：新增标题栏显隐变更通知（与窗口级 `VisibilityChanged` 区分），其余为文档措辞更正、颜色行为不变。验证：编译 0 错误；`-DebugAuto` 连跑 3 轮 44 项全 PASS（每轮 `titleBarVisible` 均真实到达 1 次，非仅订阅成功），`-AutoExit` 11 项 / 交互常驻 11 项 / `-MultiView+AutoExit` 16 项全 PASS；`DBG_COLOR_TIMING` 读数保持 `set=12 repeat=0 update=0 reset=12 extend=2 total=26` |
| 2026-11-05 | `src/Reactor/Hosting/BackdropApplier.cs`、`Core/BackdropKind.cs`、`Elements/BackdropExtensions.cs`、`Hosting/ReactorWindow.cs`（新增 `Backdrop` 属性）；`UwpLifecycleProbe/ProbeDebug.cs` / `ProbeRoot.cs` / `run-probe.ps1` | 阶段3 平台适配：接上 Mica 与 Acrylic | 用户「对了，接一下云母和亚克力」。迁移初版把官方 `BackdropKind` 降级成 Mica→null、Acrylic→`new AcrylicBrush()` 空构造，两种材质实际都不可用。联网复核 Microsoft Learn《Apply Mica with WinUI 2 for UWP》《BackdropMaterial Class》《Acrylic material》《AcrylicBrush Class》，并在本地 `microsoft.ui.xaml 2.8.7` 包的 winmd / `Microsoft.UI.Xaml.Projection.dll` / XML 文档三处确认 `BackdropMaterial` 与 `SetApplyToRootOrPageBackground(Control,bool)` 存在 | 原：Mica/MicaAlt→null（注释声称「UWP 无窗口级 Mica」）、DesktopAcrylic/AcrylicThin→同一个默认 `AcrylicBrush`、Transparent→null。新：Mica/MicaAlt→WinUI 2 `BackdropMaterial` 附加属性（Win11 22000+，Win10 由控件回退纯色）；因该附加属性只接受 `Control` 而 Reactor 根实测为 `StackPanel`，建立稳定 `ContentControl` 宿主并在每次 render pass 末尾做引用级校验/重挂，宿主背景留透明（实测平台自行写 `#00000000` 的 `SolidColorBrush`）；DesktopAcrylic→系统资源 `SystemControlAcrylicWindowBrush`（HostBackdrop）、AcrylicThin→`SystemControlAcrylicElementBrush`（Backdrop），资源缺失才退化为只设 `BackgroundSource` 的默认 tint 画刷；MicaAlt/Transparent 明确降级并登记 B-010/B-011。命令式 `ReactorWindow.Backdrop` 与 `TitleBarColors` 同风格，立即应用并写回 spec。三处过时注释（`Window.SystemBackdrop`、「UWP 无 Mica」等）同步更正 | **是**：原降级把 Mica 变成无背景、把两种 Acrylic 变成同一种画刷；新实现恢复官方语义。Mica 生效期间 `Window.Content` 多一层 `ContentControl`（B-011）；MicaAlt 仍无 alt 变体、Transparent 仍无对应物（B-010）。编译 0 错误；`-DebugAuto` 52 项、`-AutoExit` 11 项、交互常驻 11 项、`-MultiView -AutoExit` 16 项全 PASS；新版 `Add-AppxPackage -Register status=Ok` |
| 2026-11-05 | `src/Reactor/Hosting/ReactorWindow.cs`（`UwpWindowOps.TitleBarColors.set` / `WholeSame` / `CommitTitleBarColors` / `ColorCommits` / `TitleBarColorCommits`）、`WindowEnums.cs`；`UwpLifecycleProbe/ProbeDebug.cs` / `run-probe.ps1` | 用户要求「一次改完所有颜色」并「安上新版」：上一轮 diff 写入虽把重复/无关调用收敛为 0，但一次真正改色仍是「只写变化的 N 槽」、扩展态只补 2 槽，颜色分批到位 | 原：逐槽 diff，只写与平台当前值不同的槽（`set=12 repeat=0 update=0 reset=12 extend=2 total=26`）→ 新：`TitleBarColors.set` 先整组读回 12 槽比对，终态相同则整体短路（0 写入），不同则在**一个同步块内一次写齐全部 12 槽**（不可见槽优先、常显槽最后）；5 处散落写入点收口到 `CommitTitleBarColors` 唯一提交点；新增 `ColorCommits` / `TitleBarColorCommits` 计数，探针同时量测「槽写入数」与「提交次数」交叉取证 | 语义变化：一次逻辑改色 = 一次提交 + 12 槽全部到位，不再有「分批补槽」；颜色终态不变，12 槽 roundtrip / Dark / 扩展态主题仍 12/12。**平台下限不变**：UWP 无批量颜色 API（B-009），物理上仍是 12 次独立属性 set，这里的「一次」是一次逻辑提交、一个同步块，不冒充原子写入。实测 `DBG_COLOR_TIMING set=12 repeat=0 update=0 reset=12 extend=12 total=36` + `DBG_COLOR_TIMING_COMMITS set=1 repeat=0 update=0 reset=1 extend=1 total=3`（总写入 26→36，但 3 次改色各仅 1 次提交、2 个终态不变动作 0 提交）。`run-probe.ps1` 构建固化 `-m:1` 串行（此前 csc 反复 "Out of memory" 崩溃，非代码错误）。验证：编译 0 错误；`-DebugAuto` 44 项 / `-AutoExit` 11 项 / 交互常驻 11 项 / `-MultiView+AutoExit` 16 项全 PASS。已重新构建 + `Add-AppxPackage -Register` 安装新版（`status=Ok`）并留出交互常驻窗口，PASS 证据归档 `artifacts/p3-lifecycle/color-commit-evidence.log` |
| 2026-11-05 | `src/Reactor/Hosting/BackdropApplier.cs`（`s_micaHostMarker` / `IsMicaHost` / `EnsureMicaHost` / `ReleaseMicaHost`）；`UwpLifecycleProbe/ProbeDebug.cs`（`ProbeBackdrop` 压力段 / `ProbeMicaSteady` 稳态取样 / `Capture` 可视树与命中链读数）、`ProbeRoot.cs` / `run-probe.ps1`；`docs/Migration/BLOCKERS.md` / `FILE-MAPPING.csv` | 用户反馈「材质把按钮都挡住了」：证据日志出现 `FIRST_CHANCE ArgumentException(0x80070057)`，栈为 `ContentControl.set_Content <- BackdropApplier.EnsureMicaHost <- Apply <- ReactorWindow.set_Backdrop`；用户操作序列为 云母 → 桌面亚克力 → 再点云母 | 原：Mica 宿主在运行时 re-parent `Window.Content`，而 `ReactorHost` 每次 render 也会重写 `Window.Content`（探针未设 `ContentTarget`）；两者互相顶，切换材质时窗口残留旧宿主，`EnsureMicaHost` 把 `ContentControl` 塞进另一个 `ContentControl.Content`，抛异常并吞掉整棵内容树 → 新：给宿主打 `Tag` 标记，`EnsureMicaHost` 先把残留宿主内的真实内容解包并禁止自引用，`ReleaseMicaHost` 统一先摘内容再按「常规还原 / 迁移到后继宿主 / 外部已放新根则丢弃」三条分支落位，不再出现宿主嵌套与内容丢失 | 语义变化：只改宿主所有权与还原路径，不改 `Window.Content` 结构、不改 Mica/Acrylic 材质映射。诊断读数：稳态 `tree=count=1[ContentPresenter]`、`hit=count=7[TextBlock,ContentPresenter,Button,StackPanel,StackPanel,Border]`；3 轮 云母→桌面亚克力→应用内亚克力→关闭 压力切换后 `rootRestored=True`；`EnsureMicaHost` 异常栈消失。新增 3 条判据（稳态内容可见可命中 / 反复切材质内容根不丢 / 材质切换不抛内容根异常）。验证：编译 0 错误；`-DebugAuto` 55 项 / `-AutoExit` 11 项 / `-MultiView+AutoExit` 16 项 / 交互常驻 11 项全 PASS；已重新构建 + `Add-AppxPackage -Register` 安装新版（`status=Ok`）并留交互常驻窗口，PASS 证据归档 `artifacts/p3-lifecycle/backdrop-evidence.log`。**未验证**：真机目视画面（窗口被平台挂起、`PrintWindow` 对 DirectComposition 返回纯黑），见 B-012 |
| 2026-11-05 | `src/Reactor/Hosting/BackdropApplier.cs`（新增 `InstallStableRoot` / `SetMica`，重写 `Apply` / `Reset` / `CurrentRoot`，删除 `EnsureMicaHost` / `ReleaseMicaHost` / `s_micaHostMarker` / `IsMicaHost`）、`src/Reactor/Hosting/ReactorWindow.cs`（构造期 `InstallStableRoot` 接线）、`UwpLifecycleProbe/ProbeDebug.cs`（`ProbeBackdrop` 双基线 / `LogTitleBarMica` / `DescribeAfterClick` / `ProbeMicaSteady` 点击复现）、`ProbeRoot.cs`（`ForceStateChange`）、`run-probe.ps1`；`docs/Migration/BLOCKERS.md` / `FILE-MAPPING.csv` | 用户反馈「点一下内容就没了？还有标题栏的默认云母咋没了？」并要求从架构上给最优方案、不依赖截图 | 原：上一条修复仍是「每帧 render 末尾把 Mica 宿主抢回 `Window.Content`」，`ReactorHost` 每次状态更新也重写同一槽位，两个所有者持续竞态，点击触发的重渲染必然再撞一次 → 新：首次 render 之前一次性建立稳定根 `Window.Content = ContentControl(_root) → Border(_slot)`，并把 `_slot` 交给官方 `ReactorHost.ContentTarget`；`Window.Content` 全生命周期只写一次，`ReactorHost` 每帧只写 `_slot.Child`，材质切换只改 `_root` 附加属性 / `_slot.Background`，`Reset` 也不拆容器；未接线的宿主如实记 no-op，不再偷偷抢根 | 语义变化：不改 Reconciler、不改材质映射（Mica / MicaAlt / DesktopAcrylic / AcrylicThin / Transparent 全部保持），只消除 `Window.Content` 的双重所有权；`ReactorHostControl`（window=null）仍 no-op。诊断读数：`windowStable=True` 贯穿全部材质切换与 3 轮压力；真实点击（状态更新 → 重渲染）后 `content=ContentControl attached=True inner=Border buttons=24 texts=30 total=88 hit=count=5[TextBlock,ContentPresenter,Button,StackPanel] windowStable=True`，`FIRST_CHANCE` 异常栈为空。标题栏读数 `extend=False bg=null fg=null btnBg=null btnInactiveBg=null inactiveBg=null specTheme=null specBackdrop=null`，证明框架没写 12 槽纯色、没强制扩展，颜色所有权在平台（B-013）。验证：编译 0 错误；`-DebugAuto` 59 项 / `-AutoExit` 11 项 / `-MultiView+AutoExit` 16 项 / 交互常驻 11 项全 PASS；`Add-AppxPackage -Register status=Ok`；PASS 证据归档 `artifacts/p3-lifecycle/backdrop-evidence.log`。**未验证**：合成器实际出图 / Z 序（B-012）、Mica 是否延伸进标题栏（B-013） |
| 2026-11-05 | `src/Reactor/Hosting/ReactorWindow.cs`（`ApplyTitleBarTheme` 重写 / `ResetTitleBarColors` / 新增 `ResetTitleBar` / `SetTitleBar(UIElement?)` / `UwpWindowOps.SetTitleBar`）、`src/Reactor/Hosting/WindowEnums.cs`、`src/Reactor/Core/BackdropKind.cs`（删 `AcrylicThin`）、`src/Reactor/Hosting/BackdropApplier.cs`（`CreateWindowAcrylicBrush` / 删 `ElementAcrylicResourceKey`）、`src/Reactor/Elements/BackdropExtensions.cs`；`UwpLifecycleProbe/ProbeDebug.cs`（`ProbeTitleBarColorCommit` / `InspectContent` / `ResetTitleBarColors` / `ProbeBackdrop` 负向检查）、`ProbeRoot.cs`、`run-probe.ps1`；旧仓镜像 `Reactor.uwp` / `UwpApp/ElementGallery.cs`；`docs/Migration/*` | 用户「标题栏配色的代码还是不是一次更新全部，应用内亚克力是给 xaml 元素用的，不是给窗口用的，删掉。重写检查代码，搜索正确的还原标题栏 api」 | 原：`ApplyTitleBarTheme` 三条分支各自 `CommitTitleBarColors`；`ResetTitleBarColors` 写回启动时缓存的 baseline（可能是陈旧自定义色），一 次 Reset 可能落两个中间帧；`AcrylicThin` 把 `AcrylicBackgroundSource.Backdrop`（应用内亚克力）挂在窗口根上，语义错误；检查代码只数框架自报的 `ColorSlotWrites`/`ColorCommits`，命中链固定取窗口中心。联网核实 Microsoft Learn《Title bar customization - UWP applications》《ApplicationViewTitleBar Class》《Window.SetTitleBar》《Title bar customization (Windows App SDK)》：`ApplicationViewTitleBar` 只有 12 个属性、**零个方法**，无 `ResetToDefault()`（那是 WinAppSDK 的 `AppWindowTitleBar.ResetToDefault()`）；官方颜色还原是把每个颜色属性置 `null`（"Setting a color property to null resets it to the default system color."），完整还原是 `SetTitleBar(null)` + `ExtendViewIntoTitleBar=false`；"we recommend that you explicitly set all the colors" 要求整组设齐 | 新：`ApplyTitleBarTheme` 一次算终态、最多一次 `CommitTitleBarColors`（`UwpWindowOps` 一个同步块写齐 12 槽）；删 baseline，改 `_titleBarColorsOwnedByReactor` 标记，`ResetTitleBarColors` 走官方「12 槽全 null」；新增 `ResetTitleBar()` 按官方三步骤完整还原、颜色只提交一次；删除 `AcrylicThin` 枚举项 / `SystemControlAcrylicElementBrush` / `Backdrop` 源分支，窗口级只留 Mica 与 HostBackdrop 亚克力（XAML 元素要用应用内亚克力请自己设 `AcrylicBrush`）；检查代码重写为主判据**直接读平台 12 槽逐槽比对**，计数器只作「一次提交 12 写入」与全局不变量 `writes == 12*commits` 的交叉验证；命中链跟第一个真实 Button 的中心走，不再固定取窗口中心 | 编译 0 错误；`-DebugAuto` 60 项 / `-AutoExit` 11 项 / `-MultiView+AutoExit` 16 项 / 交互常驻 11 项全 PASS；`Add-AppxPackage -Register status=Ok`；PASS 证据 `artifacts/p3-lifecycle/titlebar-backdrop-evidence.log`。关键读数：`DBG_TB_COMMIT_SET matched=12/12 nulls=0/12 writes=12 commits=1`、`REPEAT/UPDATE matched=12/12 writes=0 commits=0`、`RESET/FULL_RESET matched=12/12 nulls=12/12 writes=12 commits=1`、`DBG_TB_INVARIANT writes=108 commits=9 ratioOk=True`、`DBG_BACKDROP_RESOURCES window=AcrylicBrush/src=HostBackdrop enumHasAcrylicThin=False kinds=None,Mica,MicaAlt,DesktopAcrylic,Transparent`。**未验证**：`SetTitleBar(null)` 无读侧 API（B-014）、合成器实际出图（B-012）、Mica 是否延伸进标题栏（B-013） |
| 2026-11-05 | `src/Reactor/Hosting/BackdropApplier.cs`（`CurrentRoot` / `ClearOwnBackground` / `SetMica` / `CreateWindowAcrylicBrush` 重载 / 新增 `GetOrCreateAcrylicBrush` / `OnRootActualThemeChanged` / `AcrylicTintFor` / `InstallStableRoot` 主题订阅）；`UwpLifecycleProbe/ProbeDebug.cs`（`Capture` 读宿主背景 + `slotBg`、`SubscribeWindowEventsEarly`、`DBG_BACKDROP_BRUSH_REUSE`）、`ProbeRoot.cs`、`run-probe.ps1`（3 条新判据）；`docs/Migration/*` | 用户「去看 winui 模板，是怎么做到切换亚克力/云母不闪烁的」+「修复，我们还有什么 api 没迁移」。核实 `Furry-Xiyi/UWP-Blank-Template`（master）与 `microsoft/microsoft-ui-xaml` 的 `winui2/main` 源码：模板无任何动画/双缓冲，靠稳定根 + 同一个 `Control` 上只改两个 DP；`dev/Materials/Backdrop/BackdropMaterial.cpp` 证实 `Set(true)` 由 `BackdropMaterialState` **接管该 Control 的 Background**（有 MicaController 写透明刷，Win10/回退写不透明主题色），`Dispose()` **不还原** Background，官方测试页因此在 `Set(false)` 后自己写回画刷 | 原：Mica 附加属性挂 `_root`、亚克力画刷却写子级 `_slot`（`CurrentRoot()` 返回 `_slot`），`SetMica` 用私有 `_micaAttached` 布尔，`Materialize` 每次切换新建 `AcrylicBrush`（无 tint/fallback），顺序未按模板「先清背景再挂 / 先摘再写」；`Set(false)` 后 WinUI 残留的不透明回退刷留在 `_root`，Win10 / 高对比度下亚克力被双重着色 | 新：材质统一写 `_root`（`_slot` 恒透明），`SetMica` 改用 `GetApplyToRootOrPageBackground` 读回替代私有标记；Mica = 先 `ClearOwnBackground()` 再 `Set(true)`，Acrylic = 先 `Set(false)` 再把画刷写回**同一个** Control；缓存并复用单个窗口级 `AcrylicBrush`，自建分支按模板配方给 `TintColor` / `TintOpacity=0.8` / `FallbackColor`，`ActualThemeChanged` 只原地改 tint 不换对象；平台主题资源刷是共享实例，标 `_acrylicBrushOwned=false` 不改它。检查代码同步改读宿主背景，新增 `slotBg` 透明断言与 `DBG_BACKDROP_BRUSH_REUSE` 复用证据（判据收紧，未放宽）；三个平台变更事件的订阅提前到 DebugAuto 挂载后第一时间（幂等） | 编译 0 错误；`-DebugAuto` 63 项中 61 PASS、2 FAIL（平台一次性异步信号本轮未到达，见 B-015，与材质改动无关）；新增 3 条材质判据全 PASS，读数 `DBG_BACKDROP_MICA ... hostBg=SolidColorBrush/#00000000/op=1 ... slotBg=null`、`DBG_BACKDROP_DESKTOP_ACRYLIC ... brush=AcrylicBrush slotBg=null source=HostBackdrop`、`DBG_BACKDROP_NONE ... brush=null slotBg=null`、`DBG_BACKDROP_BRUSH_REUSE same=True`；`-AutoExit` 11/11、`-MultiView+AutoExit` 16/16、交互常驻 11/11 全 PASS；`Add-AppxPackage -Register status=Ok`。证据归档 `artifacts/p3-lifecycle/backdrop-flicker-evidence.log`。**本轮 API 盘点**（不新建文档，记于此）：已登记未解锁 B-001~B-015；「有等价物但没接」= `Reactor.uwp/Hosting/BackdropApplier.cs:219-228` 旧实现仍把 Mica 降级为 null（UwpApp 侧没有 WinUI 2 Mica）、标题栏未跟随 `UISettings.ColorValuesChanged` 重算 12 槽（B-005）、RenderContext 多视图跨线程捕获（B-002）、`_uiThreads` 表只增不减（B-003）；「平台无等价物」= 12 个窗口操作（B-004）；WinUI 3 残留 API（`Microsoft.UI.Windowing` / `AppWindowTitleBar` / `MicaBackdrop` / `Window.SystemBackdrop` / `ResetToDefault` 等）经检索**全部只出现在注释与 XML 文档**，编译路径里无真实调用。**未验证**：合成器实际出图 / Z 序（B-012）、Mica 延伸进标题栏（B-013，待用户决策）、平台异步事件（B-015） |
| 2026-11-06 | `src/Reactor/WinUI3Shims/`（新增 5 文件：`Microsoft.UI.Xaml.Controls.CompatControls.cs`、`Microsoft.UI.Xaml.Controls.CompatEnums.cs`、`Microsoft.UI.Xaml.Controls.Primitives.CompatEnums.cs`、`Microsoft.UI.Colors.cs`、`Page.cs`） | 阶段6 WinUI3 兼容层 | WinUI 3 把**整套** XAML 对象模型搬进 `Microsoft.UI.*`；WinUI 2 的 MUX 只把"平台没有的新控件"放在那里，经典控件（TextBlock/Border/TextBox/GridView/GridViewItem/AutoSuggestBox/SymbolIcon/ScrollViewer/ItemsWrapGrid）仍在 `Windows.UI.Xaml.Controls`。官方代码原样贴过来会在 `Microsoft.UI.Xaml.Controls` 下找不到它们（CS0234/CS0246）。仓库既有的迁移桥接红线明确禁止"命名空间级别名"（会打断 MUX 的真类型）与"控件类型级别名"（控件名与 Reactor 工厂方法同名），所以走第三条路：**在 Reactor 程序集里补出WinUI 3 的那一层命名空间** | 新增兼容层：① 平台未 sealed 的（TextBox/GridView/GridViewItem/Page）做**真子类**——是平台控件本身，可进视觉树、可 `is`、可作 Style 目标；② 平台 sealed 的（TextBlock/Border/AutoSuggestBox/SymbolIcon/ScrollViewer/ItemsWrapGrid）做**句柄/代理**——转发成员 + 显式转换运算符；③ 枚举（Orientation/ScrollMode/ScrollBarVisibility/SplitViewDisplayMode/ListViewSelectionMode/CalendarViewSelectionMode/PasswordRevealMode/Symbol 共 220 项 + Primitives.PlacementMode 5 项）做**静态类镜像平台常量**——成员类型与平台枚举**完全一致**，赋值给 Reactor 元素属性零改造；④ `Microsoft.UI.Colors` 转发到 `Windows.UI.Colors`（141 项） | 可派生类型多一层子类身份（平台行为全部继承，行为不变）；sealed 类型是句柄而非控件，**不能进视觉树**，`is`/`as` 永不命中——见 BLOCKERS B-016/B-017/B-018 |
| 2026-11-06 | `src/Reactor/Core/V1Protocol/Descriptor/ControlDescriptor.cs`（`Factory` 属性 + 新增 `WithFactory`） | 阶段6 兼容层支撑 | 让引擎实例化"兼容层子类"需要一条替换创建路径的钩子；但 `Factory` 是 `init`-only，而生成器产出的描述符只把 `Customize` 钩子交给作者，拿不到 init 赋值机会 | `public Func<TControl>? Factory { get; init; }` → 改为 `{ get; init; }` + 私有字段；新增 `WithFactory(Func<TControl>)` 流式入口（与既有 `WithUnmount`/`WithAfterChildrenMount` 同形） | 无（公开面仍是 init-only，对象初始化器写法不变） |
| 2026-11-06 | `src/Reactor/Core/Element.cs`（`TextBoxElement.Customize`） | 阶段6 兼容层 | 官方 `ElementRefsPage` 写 `this.UseElementRef<Microsoft.UI.Xaml.Controls.TextBox>()`；`ElementRef<T>.Current` 是 `_inner.Current as T`，被引用控件的运行时类型不是那个镜像类型时**恒为 null**，且 DEBUG 下协调器会在挂载时 `Debug.Fail`（`AssertTypedRefMatch`）——不修就是每次渲染弹断言 | 描述符追加 `.WithFactory(static () => new global::Microsoft.UI.Xaml.Controls.TextBox())`，引擎创建的控件运行时类型即镜像子类 | 控件仍是平台的 TextBox（`AcceptsReturn`/`TextWrapping`/`Value` 等全部行为不变），只多一层子类身份；`Windows.UI.Xaml.Controls.TextBox` 侧的既有判断照常成立 |
| 2026-11-06 | `src/Reactor/Core/V1Protocol/Handlers/GridViewHandler.cs`（`Mount`） | 阶段6 兼容层 | 官方 `GalleryControls` 用 `if (fe is GridView loadedGv)` 判断已实现的控件；`GridView` 在 UWP 侧未 sealed，镜像层做了子类，但引擎必须真的创建那个子类 | `new WinUI.GridView { … }` → `new global::Microsoft.UI.Xaml.Controls.GridView { … }` | 同上（控件仍是平台 GridView，`ItemsSource`/`ContainerContentChanging` 回收契约不变） |
| 2026-11-06 | `src/Reactor/Core/ElementPool.cs`（`TryRent`/`Return`/新增 `PoolKey` + 池键别名表） | 阶段6 兼容层支撑 | 对象池按**运行时类型**分桶（`element.GetType()`）；镜像子类不在 `PoolableTypes` 里，会被直接丢弃——TextBox 的池化会**静默失效**（每次挂载重新分配） | 新增 `s_poolKeyAliases`（镜像类型 → 平台基类型）与 `PoolKey()`；入池按平台键、出池也按平台键，一条池目同时服务平台类型请求与镜像实例 | 池化行为与改前一致（TextBox 仍进池、仍被复用） |
| 2026-11-06 | `samples/ReactorGallery/**`（官方样例导入：121 个 .cs + `ReactorGallery.csproj` + `Package.appxmanifest` + 121 个资源） | 阶段6 官方示例导入 | 用户要求"把官方画廊搞过来，用我们的迁移版渲染，测试框架是否有缺陷"；随后追加"**不要改官方示例项目**"——UWP 特有绕法一律只能落在库侧 | ① 121 个 .cs **只**套用命名空间拆分映射（`Microsoft.UI.Xaml→Windows.UI.Xaml`、`.Media` 同、`.Controls` 保持 MUX 原样），无任何 UWP 绕法；② `ReactorGallery.csproj` 按 UWP 形态重写（`UseUwp` + `Microsoft.UI.Xaml` 2.8.7 + 项目引用 `src/Reactor`/`src/Reactor.Advanced`）；③ `Package.appxmanifest` 按 UWP 形态重写（`Windows.Universal` 权限集 + `reactor-gallery` 协议扩展）；④ `DeepLink/GalleryActivation.cs`、`DeepLink/GalleryProtocol.cs` 按 UWP 语义重写（`AppInstance`/`ActivationRegistrationManager`/`[LibraryImport]` 是 WinAppSDK 独占 API，UWP 无对应能力），对外 API 形状保持，调用方 `Program.cs`/`SettingsPage.cs` 不用动 | ①③④ 有语义变化（UWP 侧等价实现），② 是工程形态变化；**官方示例的业务代码零改动**——`tools/verify-gallery-untouched.py` 可复验（119/121 个 .cs 与"上游 + 命名空间映射"逐字节一致，另 2 个是登记在案的 DeepLink 重写） |
| 2026-11-06 | `tools/gen-winui3-compat.py`、`tools/verify-gallery-untouched.py` | 阶段6 工具 | ① 兼容层要镜像 220+5+141 个平台常量，手抄必错——改从平台元数据面生成；② "不改官方示例"这条要求需要**可执行证据**，不能靠人读 | ① `gen-winui3-compat.py`：读平台程序集元数据，输出枚举镜像与 `Microsoft.UI.Colors`；② `verify-gallery-untouched.py`：把官方克隆那份画廊套上唯一允许的机械变换后与本仓逐字节比对，有未登记差异即退出码 1 | 无（均为离线工具，不进运行时） |

| 2026-11-08 | `src/Reactor/WinUI3Shims/WinUI2ThemeBrushRepair.cs`（本地新增）+ `src/Reactor/Core/Theme.cs` + `src/Reactor/Hosting/ReactorApp.cs` + `src/Reactor/Hosting/ReactorHost.cs` + `samples/ReactorGallery/GalleryTheme.cs` | 主题机制对齐 WinUI 2（Batch 1/3） | 用户拍板「框架层主题机制与 WinUI 2 原生机制对齐」，不再用"共享画刷原地改色 + 全可视树回绑"补丁。设计依据：WinUI 2 每个主题各有一套 Brush 实例，切换是换实例；响应主题的是系统 XAML 对 {ThemeResource} 的重求值；Application.RequestedTheme 运行时不可写 | 原：启动期把 Default/Light 两套字典的画刷统一成自建共享实例并写回字典，主题切换时逐把写 Color 并在首次切换遍历可视树回绑旧实例；Theme 维护共享画刷登记与跨主题快照；ReactorApp 暴露 ApplySharedThemeBrushes；GalleryTheme 写 app 级 RequestedTheme 后显式刷共享画刷。新：WinUI2ThemeBrushRepair 收敛为只读诊断（只统计可配对话刷并写 ReportKey，不建实例/不改字典）；Theme 删除共享登记与快照，Resolve 直接返回主题字典实例；删除 ApplySharedThemeBrushes 及其调用；主题入口只写元素级 RequestedTheme | 是：移除本地补丁语义，回到"每主题字典各自实例"；删除公开 API `ReactorApp.ApplySharedThemeBrushes(bool)`；主题切换不再写 Application.RequestedTheme。**已证伪（2026-11-08 运行时复核）**：控件并非全部随原生 {ThemeResource} 重求值——WinUI 2.8 平台字典里的 Light 画刷在加载期被 `StaticResource` 按 Default 作用域固化成默认色（实测 `Light.TextFillColorPrimary=#E4000000` 而同字典 `Light.TextFillColorPrimaryBrush=#FFFFFFFF`，且与 Default 字典不是同一实例）。复核读数：`THEME_RESOLVE light=#FFFFFFFF dark=#FFFFFFFF`（修复前）。因此"只删补丁"不可行，补丁确实在兜住平台字典缺陷；后续以"每主题字面值覆盖字典 + 绑定化"修复，见下方 2026-11-08 条目 |

| 2026-11-08 | `src/Reactor/Core/Reconciler.cs`、`src/Reactor/Core/Reconciler.Update.cs`、`src/Reactor/Core/ChildReconciler.cs` | 主题机制对齐 WinUI 2（Batch 2/3） | 宿主主题变化被 BeginRootPass 自动升级为全树 resource-refresh（_resourceRefreshActive → 所有 structural skip 失效 + 强制 wrapper 重渲染），与"主题失效范围应与元素的有效主题子树对齐"冲突，也是切主题卡顿的主要框架侧放大项 | 原：`_resourceRefreshArmed |= pending || HostThemeChanged`；Reconcile 中 `theme != _renderedHostTheme` 也置 `_resourceRefreshActive`；`ForceRenderThroughWrapper` 对每个元素放行。新：BeginRootPass 只看 pending；删除 `_renderedHostTheme` 驱动的主题刷新分支；新增 `_themeWaveActive`（宿主主题变化时在根元素开启，元素自身 `prevAmbientTheme != effectiveTheme` 时在子树开启），元素级 skip 与 ChildReconciler 三处 fast-path skip 在波内一律失效；`ReactorHostControl.OnLoaded` 的 `HostThemeChanged` 查询改用 `_lastHostPassTheme` 保留 | 是：主题切换不再自动全量 reconcile、不再强制 Component/Memo 重渲染；改为从有效主题真正变化的元素开始逐层刷新。**已知边界**：Memo 缓存子树内的 `ResourceOverrides.ThemeRef` 不会被下钻重新求值（登记 B-019，不追加补丁）。**未验证**：需运行时复核主题切换后的控件颜色与读数 |

| 2026-11-08 | `src/Reactor/Core/Reconciler.cs`（ApplyStyleToElement）、`src/Reactor/Core/ChildReconciler.cs`（注释） | 主题机制对齐 WinUI 2（Batch 3/3） | 清理上一版为强制 {ThemeResource} 重解析而写的 `Style = null` 抖动；修正与实现不一致的过时注释 | 原：`ApplyStyleToElement` 每次都 `fe.Style = null` 再赋 cachedStyle；ChildReconciler 注释称 ThemeBindings 会让 `CanSkipUpdate` 拒绝跳过（实际只判断 ThemeRef）。新：仅当 Style 引用确实不同时写入，不再强制清空；注释改为与实现一致 | 是（性能语义）：在原生重求值成立的前提下去掉每个 themed 元素两次 DP 写；若运行时验证不成立则回退并登记。**已验证（2026-11-08 读数）**：`ApplyThemeBindings` 消费端 Light `#E4000000` / Dark `#FFFFFFFF`，浅→深→浅往返均正确（见下方条目读数） |

| 2026-11-08 | `src/Reactor/WinUI3Shims/WinUI2ThemeBrushRepair.cs`、`src/Reactor/Core/Theme.cs`、`src/Reactor/WinUI3Shims/SelfContainedNamedStyles.cs`、`src/Reactor/Core/Reconciler.cs`、`src/Reactor/WinUI3Shims/TitleBar.cs` | 主题修复（每主题字面值覆盖 + 绑定化）〔已被下方 2026-11-08 官方三套字典条目取代〕 | Batch 1/3 删除共享画刷补丁后，Light 主题语义画刷全部退回白色（`THEME_RESOLVE light=#FFFFFFFF`）。机理实测定位：WinUI 2.8 `Common_themeresources_any.xaml` 在 `ThemeDictionaries` 内用 `<SolidColorBrush Color="{StaticResource Xxx}"/>` 引用同字典 Color 标记；该 `StaticResource` 在当前 UWP 环境按外层（Default/暗）作用域求值并固化，导致 `Light.TextFillColorPrimary=#E4000000` 而同字典 `Light.TextFillColorPrimaryBrush=#FFFFFFFF`（且 Brush 实例与 Default 字典不同）。平台字典的 Color 标记本身未被污染，故以其为唯一颜色来源 | ① `WinUI2ThemeBrushRepair`：由"只读诊断"改为同时执行修复——启动期遍历 Default/Light 两套平台主题字典，对每条 `XxxBrush`（值 `SolidColorBrush`）取同字典 `Xxx` 的**字面 `Color`** 重建 `SolidColorBrush`，装进自包含 `ResourceDictionary` 的 `ThemeDictionaries`，在 `XamlControlsResources` 之后 `MergedDictionaries.Add`（后合并优先），并保留诊断报告（现含 `override=Default:literal=96,Light:literal=96`）。② `Theme.TryResolveFromThemeDictionaries` 与 `SelfContainedNamedStyles.Walk` 的 `MergedDictionaries` 遍历改为倒序，对齐 XAML 原生"后合并优先"，否则仍会先命中平台被固化的实例。③ `Reconciler.ApplyResourceOverrides` 的 `ThemeRefs`：由"解析实例写 `fe.Resources[key]`"改为生成 `<SolidColorBrush x:Key='XxxBrush' Color='{ThemeResource Xxx}'/>` 的资源字典并合并进 `fe.Resources.MergedDictionaries`（`ReactorState.ManagedThemeRefDictionary` 跟踪，随覆盖变化/清空/池回收移除）；无配对 Color 标记的键仍退回实例解析路径。④ `TitleBar` 标题/副标题前景与 caption 按钮画刷改按 `ActualTheme` 走 `ThemeRef.Resolve`（`ApplyThemeBrushes` 由 `ActualThemeChanged` 重跑，等价 `{ThemeResource}` 重求值） | 是（UWP 侧等价语义）：平台字典不改写，仅新增覆盖层；`ThemeRef`/`ResourceOverrides` 从"一次性实例"变为随元素有效主题重求值；`MergedDictionaries` 优先级与 XAML 原生一致。未改变任何官方 Reactor API 形状与业务逻辑。**读数**：修复前 `light=#FFFFFFFF/dark=#FFFFFFFF`；修复后 `THEME_RESOLVE light=#E4000000 dark=#FFFFFFFF`，`FIX_REF light=#E4000000 dark=#FFFFFFFF secondaryLight=#9E000000 secondaryDark=#C5FFFFFF surfaceLight=#FFF3F3F3 surfaceDark=#FF202020`；A（`{ThemeResource}` 消费端）Light `#E4000000` → Dark `#FFFFFFFF` → Light `#E4000000`；`ResourceOverrides` 绑定画刷 Light `#E4000000` → Dark `#FFFFFFFF` → Light `#E4000000`（旧实例路径对照 B 在 Dark 下仍停在 `#E4000000`）；TitleBar `Light.ReactorTitleBarButtonForeground=#E4000000`（修复前 `#FFFFFFFF`）、`btnFg/iconFg=#E4000000`。**已知边界**：B-019（Memo 子树内 `ResourceOverrides.ThemeRef` 不下钻）仍未解；HighContrast 未覆盖（其画刷颜色来自 `SystemColor*`，平台字典无可配对 Color 标记，保持平台实例） |

| 2026-11-08 | `src/Reactor/WinUI3Shims/ThemeResources/WinUI2ThemeOverrides.xaml`（新增生成物）、`src/Reactor/WinUI3Shims/WinUI2ThemeResources.cs`（新增）、`WinUI2ThemeBrushRepair.cs`（删除）、`src/Reactor/Core/Theme.cs`、`src/Reactor/Core/ResourceLookup.cs`、`src/Reactor/Core/Reconciler.cs`、`src/Reactor/Core/Element.cs`、`src/Reactor/Core/V1Protocol/OverlayLifecycle.cs`、`src/Reactor/WinUI3Shims/SelfContainedNamedStyles.cs`、`src/Reactor/WinUI3Shims/TitleBar.cs`、`src/Reactor/WinUI3Shims/PopupTheme.cs`（新增）、`src/Reactor/Hosting/ReactorApp.cs`、`src/Reactor/Reactor.csproj` | 主题修复（放弃"平台字典重建"，改为 WinUI 2 官方三套字面 ThemeDictionaries） | 上一条"读平台 Color 标记重建覆盖层"上线后用户复测仍错色。取证（探针 `probe-keys/probe-visual/probe-lookup`，见下"读数"）确认两条残余机理：① 平台主题字典里的**控件角色别名**（`StaticResource ResourceKey=NavigationViewItemForeground` 这类写法）同样在加载期被按当时应用主题固化——Default 字典 866 条角色键取到 Light 值（`ButtonForeground Default=#E4000000`），而"同名字面 Color 标记"方案只修画刷、不覆盖这些无 Color 标记的别名；② `ThemeRef` 倒序查找用主题子字典 `TryGetValue`，实测该 API 在子字典缺键时会**回退父/应用作用域**并按当前应用主题求值，于是后合并的、只含 20 个别名的字典对 `ButtonForeground` 也报命中并短路，Dark 解析拿到 Light 值。用户明确要求：不再读平台实例重建，照 WinUI 2 官方模型自带三套字面字典 | 原：`WinUI2ThemeBrushRepair` 启动期遍历平台 Default/Light 主题字典，用同字典 Color 标记重建画刷覆盖层（HC 不覆盖）；`ThemeRef` 解析依赖平台字典 + `MergedDictionaries` 倒序；未配对键退回实例解析。新：① 用官方 `microsoft-ui-xaml-winui2` `release/2.8` 的 `dev/**/*themeresources*.xaml`（非 v1）离线生成 `WinUI2ThemeOverrides.xaml`：`ThemeDictionaries` 三套 `Default`(1718)/`Light`(1283，仅差异)/`HighContrast`(1372)，条目为字面 `Color`/`SolidColorBrush`，文件内**禁止** `StaticResource`；系统色保留 `{ThemeResource SystemColor*}` 以跟随调色板；条目类型按平台运行时实测对齐（35 个 `Color` 键若写成画刷会在原生层崩溃 0xc000027b）。② `WinUI2ThemeResources.Install` 经 `XamlReader.Load` 加载后 `MergedDictionaries.Add`（在 `XamlControlsResources` 之后），并为缺失的 20 个 WinUI 3 角色别名（`SubtleButton*`/`ReactorTitleBarButton*`）按主题从本字典语义键克隆字面画刷。③ `Theme.TryResolveFromThemeDictionaries`、`SelfContainedNamedStyles.FindThemeBrush`、`WinUI2ThemeResources.AddRoleAliases/FindPairedColorKey/FindInstalledOverrides` 一律改本地条目枚举（新增 `ResourceLookup.TryFindOwnEntry`），杜绝主题子字典 `TryGetValue` 回退；Light/HC 缺键显式回落本字典 Default。④ `Reconciler.ApplyResourceOverrides` 的 `ThemeRefs` 只生成 `{ThemeResource ColorKey}` 绑定；删除"未配对键退回实例快照"，未配对仅写 `ResourceOverrides.unpaired` 诊断。⑤ `TitleBar` 前景与 caption/back/pane 按钮改内联 `Style`（`Foreground={ThemeResource ...}`，`BasedOn={StaticResource <官方基准样式>}`），删除硬编码黑白前景与实例直赋（仅 Style 不可用时兜底）。⑥ `PopupTheme`：Flyout/MenuFlyout 打开、ComboBox 下拉打开（独立于用户回调的 `DropDownOpened` 订阅 + `Popup.Opened` + 首帧 Dispatcher 补写）时把当前主题写到弹层内容根 `RequestedTheme`（issue #6577）；ContentDialog 继续由官方 `ContentDialogThemeBinding` 负责。切换只用元素级 `FrameworkElement.RequestedTheme`，不写 `Application.RequestedTheme`、不改任何 `Color` | 是（UWP 侧实现替换，官方语义不变）：颜色来源由"平台实例/运行时重建"改为官方 2.8 字面字典；资源查找优先级与 XAML 原生一致（后合并优先、主题字典命中即止）；未改变任何官方 Reactor API 形状或业务逻辑。**读数（修复前 → 修复后，均为 `probe-*.tsv` 实测）**：① 键解析（Light 60 键 0 变化；Dark 16 个角色键恢复官方暗色）：`ButtonForeground #E4000000→#FFFFFFFF`、`ButtonBackgroundBrush #B3FFFFFF→#0FFFFFFF`、`ContentDialogBackground #FFF3F3F3→#FF202020`、`ContentDialogBorderBrush #E4000000→#FFFFFFFF`、`NavigationViewItemForeground #E4000000→#FFFFFFFF`、`TextBoxForeground #E4000000→#FFFFFFFF`、`CheckBoxForegroundChecked #E4000000→#FFFFFFFF`、`ToggleSwitchForeground #E4000000→#FFFFFFFF`、`ListViewItemForegroundUnselected #E4000000→#FFFFFFFF` 等。② 可视树（17 页、Light→Dark→Light 往返）：Dark 页命中浅色值（`#E4000000/#B3FFFFFF/#9E000000/#72000000`）**834 → 0**；Light 页命中暗色值 **0**；标题栏按钮/图标 Light `#E4000000`、Dark `#87FFFFFF`（Tertiary）且随状态正确。③ 弹层：ComboBox 下拉内容根 `RequestedTheme` **`Default` → `Dark`/`Light`**，条目文字 `#FFFFFFFF`/`#E4000000`，选中底色 `#0AFFFFFF`/`#06000000`，暗色 Popup 背景 `#FF2B2B2B`、浅色 `#FFF9F9F9`。④ 启动报告 `THEME_RESOURCES loaded=Default:1718,Light:1283,HighContrast:1372 aliases=added=60 missing=0 unique=20 mergeMs≈450`。**未通过/未覆盖**：B-020（Default 缺 69 SolidColorBrush +70 AcrylicBrush +137 Reveal*，HC 缺 434 SolidColorBrush +40 Color +75 Reveal*，ToolTip/Pivot/RefreshContainer/TimePicker/Slider 刻度未实测；高对比度环境未实测）；探针 17 页之外的控件未逐一验证 |

| 2026-11-08 | 仓库收敛（删除 990 个跟踪文件）：`Reactor.uwp/`(391)、`UwpApp/`(33)、`UwpSmoke/`(15)、`UwpLifecycleProbe/`(18)、`UwpMultiViewProbe/`(16)、`samples/Reactor.Template/`(64)、`samples/Reactor.Gallery/`(320)、`tests/Reactor.Core.Tests/`(68)、`samples/run.ps1`、`samples/uia-check.ps1`、`samples/uia-scan-pages.sh`、`tests/run.ps1`、`tools/p0/`、`tools/p1/`、`tools/diag/`、`tools/uia/`、`tools/parity/`、`tools/repack.sh`、`tools/add_cctors.py`、`tools/scan_v1_gap.py`、`tools/migration/port_diff.sh`、`tools/migration/section_anatomy.sh`、`packages/Reactor.Uwp.0.1.0-alpha.13.snupkg` | 仓库收敛（用户指令：只保留官方迁移版 `src/Reactor` 与刚迁移的官方示例 `samples/ReactorGallery`，其余旧版/探针/重复工程及其专属脚本删除） | **逐项判据（均以引用关系取证，未按名字猜测）**：① `Reactor.uwp` 是早期自制 UWP 实现（`notes/2026-11-03.md` 判定 legacy、非官方迁移副本），被 `UwpApp`/`UwpSmoke`/`samples/Reactor.Gallery` 项目引用，这三个也一并删除；实现已由 `src/Reactor` 承接。② `UwpApp` 是旧框架的手工探针壳（`Reactor.uwp.csproj` 反向 `InternalsVisibleTo UwpApp`），只有 `tools/diag`、`tools/uia`、`samples/uia-check.ps1` 驱动它。③ `UwpSmoke`/`UwpLifecycleProbe`/`UwpMultiViewProbe` 为探针工程；`UwpMultiViewProbe` 无任何项目引用，`UwpLifecycleProbe` 虽引用 `src/Reactor` 但属被删探针（保留工程都不引用它，依赖方向不影响删除）。④ `samples/Reactor.Template` 以 `PackageReference` 消费旧包 `Reactor.Uwp`（新包 `PackageId` 已不是它）。⑤ `samples/Reactor.Gallery` 是旧框架项目引用版画廊，官方画廊已迁移为 `samples/ReactorGallery`（121 个 .cs），旧画廊只剩 `tools/parity`、`tests/Reactor.Core.Tests` 两个输入方。⑥ `tests/Reactor.Core.Tests` 无 `ProjectReference`，且 `EnableDefaultCompileItems=false` 下 40 余条 `<Compile Include="..\..\Reactor.uwp\...">` 直接链旧工程源码，唯一非旧工程输入是 `..\..\samples\Reactor.Gallery\Pages\DiagnosticsCounters.cs`；输入删除后无编译源，故一并删除。⑦ `tools/parity` 每个脚本都把 `Reactor.uwp`/`samples/Reactor.Gallery` 当测量对象（`sig_gap.sh`/`api_gap.sh`/`check_api.py` 等），对象删除后全部失效。⑧ `tools/p0/baseline-build.ps1` 默认构建 `Reactor.uwp`；`tools/p1/resync.ps1` 只改写 `Reactor.uwp` 的 P1-RESYNC 区块，其 `wrappers-generator` 只被 `Reactor.uwp.csproj` 引用。⑨ `tools/repack.sh` 打旧包并部署到 `Reactor.Template`；`tools/add_cctors.py`/`tools/scan_v1_gap.py` 硬编码 `Reactor.uwp` 路径；`port_diff.sh`/`section_anatomy.sh` 以旧工程文件头与结构为基准。⑩ `samples/run.ps1` 按 `samples/Reactor.$Project` 约定只支持 Gallery/Template（ReactorGallery 自有 `run-ReactorGallery.ps1`）。⑪ `packages/*.snupkg` 是旧包符号包，全仓无引用。**保留例外（看似旧但被保留工程引用，故不删）**：`Reactor.Uwp.Native/`——`src/Reactor/Core/WinUI2ElementFactoryBridge.cs:208` 以 `[LibraryImport("Reactor.Uwp.Native.dll")]` 调用，`samples/ReactorGallery/ReactorGallery.csproj:139-141` 以 `Content` 复制 prebuilt DLL；同时 `.github/workflows/publish.yml` 仍校验包内该 DLL。`tests/Reactor.Migration/` 保留（引用 `src/Reactor`，见下行）。`docs/Migration/`、`notes/`、`tools/migration/` 其余脚本、`tools/gen-winui3-compat.py`、`tools/verify-gallery-untouched.py`、`tools/mica_alt_solver.py` 均与官方迁移/当前示例验证相关，保留 | 删除已跟踪文件用 `git rm -r`（历史可恢复），未跟踪构建产物未动（`artifacts/`/`dumps/` 按上一轮规则保留）；保留的 `src/Reactor` 与 `samples/ReactorGallery` 源码零改动 | 无（删除对象均非迁移目标）；`FILE-MAPPING.csv` 无指向这些旧工程的行（复核 `,Reactor.uwp/` 等模式命中 0），故不改映射表 |

| 2026-11-08 | `ReacrorForUWP.slnx` | 解决方案同步 | 收敛后旧工程路径全部失效，且根解决方案原本漏掉 `samples/ReactorGallery` | 原：`Reactor.uwp`、`tests/Reactor.Core.Tests`、`UwpApp`、`samples/Reactor.Template`、`samples/Reactor.Gallery`（arm64/x64/x86 三平台）。新：只含 `src/Reactor`、`src/Reactor.Advanced`、`samples/ReactorGallery`（x64/ARM64，示例保留 `<Deploy />`）；`tests/Reactor.Migration` 刻意不入解决方案——它是 `OutputType=Library` 的编译错误清单探针（依赖官方克隆 354 个 .cs，设计上会报缺口），放进去会让 `dotnet build` 的"成功/失败"含义被污染 | **验证读数**：`dotnet sln ReacrorForUWP.slnx list` = 3 个工程；`dotnet build ReacrorForUWP.slnx -c Debug` = 0 错误 / 48 警告。`dotnet build src/Reactor/Reactor.csproj -c Debug -t:Rebuild` = 0 错误 / 44 警告；`dotnet build samples/ReactorGallery/ReactorGallery.csproj -c Debug -p:Platform=x64 -t:Rebuild` = 0 错误 / 47 警告。**可运行测试：无**——唯一的通过型测试工程随旧框架删除，仓库内只剩错误清单探针（如上）；此前 `Reactor.Core.Tests` 覆盖的断言（导航/hook/选择/回显等）本轮没有替代载体，登记为收敛代价，后续若要恢复需把断言改锚到 `src/Reactor`（属新工作项，不在本轮擅自动手） | 无（构建配置语义不变，仅成员收敛；旧工程删除导致的测试覆盖面下降已如实登记） |

| 2026-11-08 | `.github/workflows/publish.yml`（只评估，未修改）与 `src/Reactor/Reactor.csproj` 打包段 | 旧 NuGet CI 迁移评估 | 用户要求判断旧发布流水线能否无缝迁移到新包，并只汇报、不擅自改 CI | **原发布方式**：`workflow_dispatch` + tag `v*` 触发；`dotnet pack Reactor.uwp/Reactor.uwp.csproj -c Release -o artifacts`；包 ID `Reactor.Uwp`、`PackageVersion=0.1.0-alpha.14`（硬编码）；签发到 nuget.org（Trusted Publishing/OIDC，`NuGet/login`）；打包后校验 `runtimes\win-x64|win-arm64\native\Reactor.Uwp.Native.dll`。**新工程实测**：① `dotnet pack -c Release` 先挂在编译——`src/Directory.Build.props` 对 Release 开 `TreatWarningsAsErrors`，实测首条 `src/Reactor/Hosting/ReactorWindow.cs:3293 error CS1570`（另有 CS8618/CS8625/CS8622 等）；② 关掉警告升级后 pack 仍失败于 `_PackReactorApplicationXbf`（`Reactor.csproj:254-261`）：UWP 适配下 XAML 未编译、全仓无 `.xbf`，报 `ReactorApplication.xbf was not found`。**结论：不能无缝**。可原样复用：触发条件、OIDC 登录/推送方式、单 TFM（`net10.0-windows10.0.26100.0`，与旧包一致）、`IsPackable=true`/无 `GeneratePackageOnBuild`（不会自产出空包）。必须改：工程路径；`PackageId`（→`Microsoft.UI.Reactor`，消费方破坏性变更）；版本来源（新 csproj `Version` 默认 `0.0.0-local`，注释称 release workflow 传 `-p:Version=`，但本仓 `publish.yml` 未传 → 打 tag 会静默产出 `0.0.0-local`）；Release 告警；xbf 目标；native DLL 打包项（新 csproj 完全没有，`publish.yml:65-67` 的双架构校验因此必失败，且消费方会在 `WinUI2ElementFactoryBridge` 上 `DllNotFoundException`）；`PackageIcon` 指向 `..\..\assets\Icon.png`（`Reactor.csproj:305`，本仓无该文件/目录，预计 pack 校验失败——未实测，被 xbf 先阻断，标注不确定）；agentkit 的 `skills/*.md`、`plugins/reactor/**` 在本仓不存在，`Exists` 项静默跳过、glob 项匹配空（包内 agentkit 静默缺内容）；`MigrationBridge\Usings.cs` 旧包走 `contentFiles`、新 csproj 只 `Compile Remove` 且未打包（是否需要在包内提供桥接别名待确认）。静默风险：`_BundleWrappersAbstractions` 用 `Exists()` 跳过（`Reactor.csproj:239-243`），若 CI 改成 `--no-build` 且未先构建会静默缺 DLL。签名环节无差异（两边都无包签名，仅 nuget.org 推送） | 未改任何 CI/csproj 配置；只把评估结论写入台账，等用户确认后再动 | 无（本轮无运行时/包语义变更） |
| 2026-11-08 | `src/Reactor/Reactor.csproj`、`src/Reactor/build/Reactor.Forwarder.targets`、`src/Reactor/build/Reactor.targets`、`.github/workflows/publish.yml`、`src/Reactor/Hosting/ReactorWindow.cs`、`src/Reactor/WinUI3Shims/{TitleBar,SelectorBar,ItemsView,ItemContainer,AnnotatedScrollBar,PopupTheme}.cs`、`src/Reactor/Core/Diagnostics/RenderDiagnostics.cs`、`src/Reactor/Core/Element.cs`、`src/Reactor/Core/ElementFactory.cs`、`src/Reactor/Hosting/{UwpWindowInterop,ReactorApp,WindowEnums,WindowIcon}.cs`、`src/Reactor/Input/FocusManager.cs` | 发布链路修复（包身份 / 消费面 / Release 编译 / pack / CI） | 用户要求修好发布链路且**包名保持 `Reactor.Uwp` 不改**、目标能真正打包发布；`TreatWarningsAsErrors` 必须保持开启并逐条真修（禁止 `NoWarn`/`#pragma warning disable`/注释代码绕过） | ① **包身份**：`PackageId` `Microsoft.UI.Reactor`→`Reactor.Uwp`；`Version` 默认 `0.0.0-local`→`0.1.0-alpha.15`（CI 用 tag/input 覆盖）；`Description`/`PackageTags` 由 WinUI3/WinAppSDK 文案改写为 UWP/WinUI2 实际；删除官方 `PackageRequireLicenseAcceptance=true`（旧包 nuspec 无该字段，避免消费方额外被要求接受许可）；`PackageLicenseExpression=MIT` 保持。② **消费面（对齐旧包）**：`MigrationBridge\Usings.cs` 以 `contentFiles\cs\any\Reactor.Uwp\Usings.cs` 打包且 `BuildAction=Compile`（旧包同路径、同为编译期注入）；`build\Reactor.Forwarder.targets`→包内 `build\Reactor.Uwp.targets`（单行 forwarder），`build\Reactor.targets`→包内 `buildTransitive\Reactor.Uwp.targets`（正文），文件名取 PackageId 才会被 NuGet 自动导入；`Reactor.targets` 尾部恢复旧包语义：按 `$(Platform)` 从 `runtimes\win-<platform>\native\` 复制 `Reactor.Uwp.Native.dll` 到输出与 `AppX\`（旧包 `build/Reactor.uwp.targets` 行为），并摘除 `Microsoft.Web.WebView2.Wpf` 引用。③ **pack**：删除 `_PackReactorApplicationXbf` 目标及 `TargetsForTfmSpecificBuildOutput`/`AllowedOutputExtensions` 的 `.xbf` 追加项（UWP 不生成 XAML 编译产物，保留则 pack 必然失败，登记 B-021）；新增 `prebuilt\x64|arm64\Reactor.Uwp.Native.dll`→`runtimes\win-x64|win-arm64\native\`（`publish.yml` 双架构校验因此可通过）；`PackageIcon` `..\..\assets\Icon.png`（仓库中不存在）→`..\..\samples\ReactorGallery\Images\Square150x150Logo.png`（仓库现有应用图标）；两条 literal agentkit plugin 项加 `Exists` 条件（本仓无 `plugins/reactor`，否则 pack 报文件不存在）。④ **Release 警告真修**：`ReactorWindow.cs`（CS1570 删多余 `</remarks>`；CS0414 删未用 `HWND_NOTOPMOST`；CS1572 `<param>` 移回所属方法；CS1574 两处 cref 改 `<c>`）、`TitleBar.cs`/`SelectorBar.cs`/`ItemsView.cs`/`ItemContainer.cs`/`AnnotatedScrollBar.cs`（字段/属性/事件与 `TypedEventHandler` 载荷改可空；`?.Invoke(this, null)`→`null!`，官方这两个事件载荷确为 null）、`PopupTheme.cs`（CS4014 `_ = Dispatcher.RunAsync(...)` 显式弃用）、`RenderDiagnostics.cs`（`string dir = null`→`string?`）、`UwpWindowInterop.cs`（`ref iid`→`in iid`）、`Element.cs`（两处 `Items.IndexOf(SelectedItem)` 改 `SelectedItem is { } selected ? ... : -1`，消除 CS8604）、`ElementFactory.cs`/`ReactorApp.cs`/`WindowEnums.cs`/`WindowIcon.cs`/`FocusManager.cs`（无效 cref→`<c>`）。⑤ **CI**：`dotnet pack Reactor.uwp/Reactor.uwp.csproj`→`src/Reactor/Reactor.csproj`；新增"解析包版本"步骤（tag `v*`→去 `v` 前缀；手动 input；两者都没有才回退 `0.1.0-alpha.15`；正则校验失败 `throw`），经 `-p:Version=` 传入；OIDC `NuGet/login`、push、dry-run、双架构校验保持原样 | **实测读数**：`dotnet build src/Reactor/Reactor.csproj -c Release` → **0 警告 / 0 错误**（修复前 35 条 warnings-as-errors）；`dotnet pack src/Reactor/Reactor.csproj -c Release` → 成功产出 `Reactor.Uwp.0.1.0-alpha.15.nupkg`（1,890,533 B）+ `Reactor.Uwp.0.1.0-alpha.15.snupkg`（423,134 B），包内实核：`lib/net10.0-windows10.0.26100/{Reactor.dll, Reactor.Wrappers.Abstractions.dll, Reactor.xml}`、`runtimes/win-x64|win-arm64/native/Reactor.Uwp.Native.dll`、`contentFiles/cs/any/Reactor.Uwp/Usings.cs`、`build|buildTransitive/Reactor.Uwp.targets`、`build|buildTransitive/Reactor.TypeAliases.targets`、`buildTransitive/sourcemap/Reactor.SourceMap.Generator.dll`、`analyzers/dotnet/cs/{Reactor.Analyzers, Reactor.Localization.Generator, Reactor.Wrappers.Generator}.dll`、`LICENSE`/`README.md`/`Square150x150Logo.png`；nuspec 实核 `id=Reactor.Uwp`、`version=0.1.0-alpha.15`、`license type=expression MIT`、无 `requireLicenseAcceptance`；`lib/.../Reactor.dll` PE machine=`0x014C`（AnyCPU 纯 IL，x64/arm64 消费方均可引用）。回归：`samples/ReactorGallery` x64 Debug 0 错误、`ReacrorForUWP.slnx` Debug 0 错误 | **语义变化**：包 ID 回到旧包（消费方引用不断裂）；程序集名仍为 `Reactor.dll`（旧包为 `Reactor.uwp.dll`，仅在显式 `Assembly.Load`/绑定重定向场景可见，常规编译引用无感）；旧包 native 复制与 WebView2 摘除语义已恢复（实现位置不同：旧包写在 `build/Reactor.uwp.targets` 的 forwarder，新包写在 `buildTransitive/Reactor.Uwp.targets` 正文）；**xbf 打包目标语义移除**（UWP 无此产物，见 B-021）；图标改用官方画廊应用图标（非品牌图标）。**未验证**：真实消费方工程以 PackageReference 导入 `build/Reactor.Uwp.targets` 的端到端行为（native DLL 落盘路径、WebView2 引用摘除）未做消费工程实测；AnyCPU 消费方不触发 native 复制（与旧包一致，仅 x64/ARM64 生效）；未 push nuget.org（无凭据，按要求只产出可发布包） |

| 2026-11-08 | `src/Reactor/build/Reactor.UwpEntry.targets`（新）、`Directory.Build.targets`、`src/Reactor/build/Reactor.targets`、`src/Reactor/Reactor.csproj`、`samples/ReactorGallery/{Program.cs,GalleryTheme.cs,ReactorGallery.csproj}`、`samples/ReactorGallery/Diagnostics/GalleryEntryDiagnostics.cs`（新） | 入口对齐官方 Reactor（阶段 3 平台适配） | 官方 WinAppSDK 示例的入口是顶级语句 + 一次 `ReactorApp.Run<TRoot>(...)`，调用方不写 `Main`；早期结论认为 UWP 打包应用不能沿用顶级语句（推断：合成的 `Program` 是全局命名空间 internal 类，清单 `EntryPoint` 激活得 0x800F1000，托管代码未执行即 fail-fast）〔2026-11-08 更正：该结论已被四项 UWP 激活探针证伪，顶级语句在 UWP 可启动；见 B-022 与下方"顶级语句入口最终结论"节〕，本仓仍选择由 `Reactor.UwpEntry.targets` 生成显式 `Program.Main`（形状与官方 UWP 模板 `App.g.i.cs` 生成物一致），应用侧只写 `Start()`，避免"顶级语句与生成 Main 混用"的静默优先级问题 | **原**：`samples/ReactorGallery/Program.cs` 里 `public static class Program { Main() { 日志/崩溃器/单实例/协议/ReactorApp.Run } }`，诊断实现（`Log`/`InstallCrashLogger`/`WriteCrash`/`DescribeButtonVisual`/`BrushText`/整个 configure 回调）也在同一文件；清单 `EntryPoint="WinUIGalleryReactor.Program"`。**新**：① 框架新增 `build/Reactor.UwpEntry.targets`（opt-in 属性 `ReactorUwpEntryType`），在 `CoreCompile` 前生成 `namespace $(RootNamespace) { public static class Program { Main() => global::<类型>.Start(); } }` 并加入 `@(Compile)`；`WriteLinesToFile` 的 `Lines` 以 `;` 分隔，故生成行的分号写成 `%3B`（MSBuild 转义；实测落盘还原为 `;`，写入 `obj\x64\<cfg>\...\win-x64\Reactor.UwpEntry.g.cs`）。② 应用侧只写 `public static class GalleryEntry { public static void Start() { 官方等价的一次 ReactorApp.Run<GalleryShell>(..., configure: ...) } }`；文件名仍为 `Program.cs`（`tools/verify-gallery-untouched.py` 按文件名登记），仅类名改 `GalleryEntry`。③ 原诊断实现平移到 `Diagnostics/GalleryEntryDiagnostics.cs`（逐行不变，`configure` 回调改为 `Configure(ReactorHost)`）；`GalleryTheme.cs` 4 处 `Program.Log` → `GalleryEntryDiagnostics.Log`。④ 接线：根 `Directory.Build.targets` 导入（仓库内 ProjectReference 消费）+ `build/Reactor.targets` 导入（打包后 `buildTransitive` 消费）+ `Reactor.csproj` 把 targets 打到包内 `build\` 与 `buildTransitive\`；两份导入由文件内哨兵 `_ReactorUwpEntryTargetsLoaded` 去重。⑤ `Application.Start`、STA/同步上下文安装、`Options=options()` 先于 `Application.Start` 仍全部由 `ReactorApp.Run` 内部完成，顺序未变 | **语义**：C# 公开 API 零变化（未新增/删除类型或方法）；新增仅 MSBuild 属性 `ReactorUwpEntryType`（不设置时目标完全惰性，其他工程零影响）与两个包内 targets 文件。入口可观察行为不变：生成的 `Program.Main` 调用的 `GalleryEntry.Start` 与旧 `Main` 语句序列逐行一致（日志、单实例重定向、协议注册、同一 `ReactorApp.Run` 参数）。**冷启动读数（Debug x64，17:04）**：`MAIN` 17:04:13.740 → `RUN_BEGIN` 17:04:13.874（+134ms）→ `THEME_APPLY(Start)` 17:04:19.440（+5.700s）→ 首帧诊断末行 `THEME_RESOLVE` 17:04:20.863（**+7.123s**）；与既有 `OnLaunched` 返回 7.39s 基线相比 -0.27s（同量级、无回退；两处判据略有不同：此处以 configure 里 `TryEnqueue` 的首帧诊断末行为准）。**运行验证**：窗口 “WinUI Gallery (Reactor)” 出现，首页（搜索框、分类卡片）正常渲染、深色主题；UIA 点击 “Switch to Light theme” 后日志 `THEME_APPLY reason=SetMode:Light mode=Light theme=Light changed=True`，内容区/卡片转为浅色（截图核对），主题切换仍正确。**环境噪音（如实记录）**：该次启动窗口未取得前台（会话内 `GetForegroundWindow()=0`），PLM 在首帧诊断后把进程挂起（线程全 Suspended、CPU 停滞、1s 定时器未触发）；手动 `ActivateApplication` 恢复后 `TITLEBAR_LAYOUT`/`ANIMATED_*` 自检补打，确认是挂起而非卡死。**编译**：`dotnet build src/Reactor/Reactor.csproj` 与 `dotnet build samples/ReactorGallery -p:Platform=x64 -p:RuntimeIdentifier=win-x64` 各跑 Debug/Release 均 0 错误；VS MSBuild 的 Appx 打包路径在本机报 APPX1101（同一 `Reactor.dll` 同时来自 RID/非 RID 路径的旧产物，属构建输出混用，非入口改动；本轮验证用 `dotnet build` 松散布局）。**与官方仍存差异**：官方入口是顶级语句、清单无 `EntryPoint`；本仓仍需清单 `EntryPoint="WinUIGalleryReactor.Program"`（UWP 激活模型决定），且 `Start()` 里保留两件官方由 WinAppSDK 代劳的 UWP 专属步骤（单实例重定向 = 官方 `AppInstance`；协议注册 = 官方 `ActivationRegistrationManager`）。**未验证**：Release 版未实跑；`PackageReference` 消费方导入包内 targets 的端到端入口生成未做独立消费工程实测 |

| 2026-11-08 | 取证审查（零源码改动）：`src/Reactor/Hosting/**`、`src/Reactor/build/Reactor.UwpEntry.targets`；官方克隆 `%TEMP%\reactor-official`（检出基线 `74791562c11792f7c0e2dd875f1e82b94d70b397`） | 入口/应用初始化 API 对齐审查 | 用户要求入口形状与公开 API 与官方 Reactor 对齐、官方示例代码尽量少改地迁移；并补充要求"官方有而本仓无的能力按自包含内置补齐，不留空壳"。审查前先确认基线无漂移（浅克隆 HEAD 为 `af4ecc4`，已 `fetch --depth 1` 检出 `74791562` 后比对） | 官方 `src/Reactor/Hosting`（含 `Shell`/`Persistence`/`Messaging` 子目录）与本仓逐文件对比：**文件清单完全一致**（本仓仅多 `UwpWindowInterop.cs`）；公开成员逐行比对仅 **3 项**不同，无其它缺失（明细见下方"入口/应用初始化 API 对照"节）。三项中两项是平台类型标识（`UIDispatcher`、`WindowMessageMonitor.ForWindow`），能力均已存在；第三项 `ReactorWindow.AppWindow` 是 WinAppSDK 类型身份，伪造同名类型会得到"看起来一样、行为不同"的 API（用户明令禁止），登记 B-023。**自包含内置结论**：本轮无"可等价实现但缺失"的项，故不新增任何 API；`WindowIcon` 三种来源（路径/`ms-appx`/二进制）在 UWP 侧均已落到 `WM_SETICON`/`CreateIconFromResourceEx`，无空壳 | 无（零源码改动；审查结论写入本表下方对照节） |

| 2026-11-08 | 迁移实测（零源码改动）：临时消费工程 `%TEMP%\reactor-migration-probe`（官方 body + `Start()` 包裹）、`%TEMP%\reactor-probe-toplevel`（官方 `Program.cs` 逐字节原样）；本地包源 `%TEMP%\reactor-feed`（`dotnet pack src/Reactor` → `Reactor.Uwp.0.1.0-alpha.15.nupkg`） | 官方示例入口迁移实测（PackageReference 消费） | 上一轮只验证了仓库内 ProjectReference 路径，包内 `buildTransitive` 的入口生成从未被独立消费工程跑过；同时需要量化"官方入口代码到底要改几处" | **探针 A（零改动）**：官方 `samples/ReactorGallery/Program.cs` **逐字节原样**（顶级语句、全部 `using`、`ReactorApp.Run<GalleryShell>(..., icon: WindowIcon.FromPath(...), configure: ...)`）放入 UWP 消费工程 → 编译 **0 错误**。即：官方入口代码在本仓 API 上**零改动可编译**。原先判断"唯一障碍是激活——清单 `EntryPoint` 指不到编译器合成的 global 命名空间 internal `Program`（入口方法名为 `<Main>$`），托管代码未执行即 fail-fast（B-022）"〔2026-11-08 更正：四项 UWP 激活探针显示顶级语句可启动——EntryPoint 写 `Program`（internal、无 partial）、写 public 无 Main 类型、甚至写不存在的类型，launch 均 `hr=0x00000000` 且 body 执行；launch 路径执行 PE 入口点，不按 EntryPoint 解析托管类型。真正的编译器侧限制是 `StartupObject` 不可用（官方文档明示，实测 CS1558）与合成类不可按名引用（规范 §7.1.3）；清单没有 public+Main 要求。见 B-022 与"顶级语句入口最终结论"节〕。**探针 B（3 行包裹）**：同一 body 包进 `public static class GalleryEntry { public static void Start() { ... } }` + csproj `<ReactorUwpEntryType>` → 编译 **0 错误**，`Main` 由包内 targets 生成；`using` 零改动，`configure` 里的 `XamlInterop.Register` 与 `DockingNativeInterop.Register` 原样编过（后者需 `Reactor.Advanced` 引用，官方画廊本就引用）。**逐条改动清单**：(a) 顶层 3 行包裹（`namespace` + `public static class` + `Start()`）——B-022 固定配方，框架已代生成 `Main`，调用方不写 `Main`/`Application.Start`/同步上下文；(b) 应用 csproj 的 UWP 壳（TFM/`UseUwp`/`UseUwpTools`/`PackageReference`），任何 WinUI3→UWP 移植都要；(c) 画廊专属的单实例/协议注册（官方 `AppInstance`/`ActivationRegistrationManager` → UWP `AppInstance` + 清单协议），属示例业务代码而非入口 API；(d) 若官方调用方显式写 `Microsoft.UI.Dispatching.DispatcherQueue`/`AppWindow`/`WindowMessageMonitor.ForWindow(Window)` 的类型标注，需按平台改类型（能力仍在本仓）。**零改动可编过的部分**：整个官方 `Program.cs` 文件的 `using`、`ReactorApp.Run` 调用、`WindowIcon.FromPath`、`configure` lambda、`return;`。**因内置而消失的改动点**：本轮无新增内置项；既有 `Reactor.UwpEntry.targets` 已消除 `Main` + `Application.Start` + STA/同步上下文样板（约 10 行）。**上条"未验证"闭环**：独立 `PackageReference` 消费工程确实能从包内 `buildTransitive\Reactor.Uwp.targets` 导入入口生成目标并产出 `obj\...\Reactor.UwpEntry.g.cs`（首次未生成是 `~/.nuget/packages/reactor.uwp/0.1.0-alpha.15` 残留旧版包缓存导致，清除后正常；属环境缓存，不是包缺陷） | 无（零源码改动）；新增两条 BLOCKED（B-022/B-023） |

### 入口/应用初始化 API 对照（官方 `74791562` ↔ 本仓）

只列入口与初始化可达的公开面。结论口径：**已一致**＝签名/参数名/默认值/返回类型相同；**签名不同**＝仅平台类型标识不同，能力存在；**缺失**＝成员不存在；**平台约束**＝UWP 激活/类型模型决定。

| 官方 API | 本仓 | 结论 |
|---|---|---|
| `ReactorApp.Run<TRoot>(string title = "Reactor App", double? width = null, double? height = null, bool fullScreen = false, WindowIcon? icon = null, Action<ReactorHost>? configure = null)` | 同签名、同参数名、同默认值（[ReactorApp.cs:526](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L526)） | 已一致 |
| `Run<TRoot>(WindowSpec spec, Action<ReactorHost>? configure = null)` | 同（`ReactorApp.cs:562`） | 已一致 |
| `Run(string title, Func<RenderContext, Element> rootRender, double? width = null, double? height = null, bool fullScreen = false, WindowIcon? icon = null, Action<ReactorHost>? configure = null)` | 同（`ReactorApp.cs:602`） | 已一致 |
| `Run(WindowSpec spec, Func<RenderContext, Element> rootRender, Action<ReactorHost>? configure = null)` | 同（`ReactorApp.cs:631`） | 已一致 |
| `Run(Action<ReactorAppContext> startup)`（多窗口入口） | 同（`ReactorApp.cs:687`） | 已一致 |
| `ReactorApplication : Application`（public 无参构造、程序化创建、静态 `OnUnhandledException`） | 同类型同公开成员；构造期不合并 `XamlControlsResources`（改在 `OnLaunched` 引导）、`InitializeComponent()` 以程序化资源合并替代（xaml-free） | 已一致（实现差异见 2026-11-03 条目） |
| `WindowIcon`（`FromPath`/`FromResource`/`FromBytes`/`FromRgba`；`Source`/`Kind`/`IsResource`/`IsBinary`） | 文件逐字节相同；UWP 侧新增 `internal Apply(nint hwnd)`（`WM_SETICON`）替代 `AppWindow.SetIcon` | 已一致 |
| `WindowSpec`、`ReactorAppContext` | 文件逐字节相同 | 已一致 |
| `ShutdownPolicy`、`TrayIconSpec`、`WindowKey`、`LaunchActivation` | 同定义（`WindowEnums.cs` / `ReactorAppContext.cs`；本仓仅多若干颜色/尺寸枚举） | 已一致 |
| `ReactorApp` 进程级成员：`Windows`/`PrimaryWindow`/`TrayIcons`/`ShutdownPolicy`/`WindowPersistenceStore`/`AppLogger`/`DefaultRenderErrorHandler`/`DevtoolsEnabled`/`RegisterControlAssembly`/`TryRegisterControlAssembly`/`RegisterAllBuiltIns`/`Exit`/`OpenWindow`×2/`OpenTrayIcon`/`FindWindow`/`FindTrayIcon`/`WindowOpened`/`WindowClosed`/`TrayIconOpened`/`TrayIconClosed` | 全部存在；本仓额外提供 `OpenWindowAsync`（UWP 多视图 `CreateNewView`）与 `Suspending`/`Resuming`/`EnteredBackground`/`LeavingBackground`/`Activated` 事件 | 已一致（超集） |
| `ReactorApp.UIDispatcher`：`Microsoft.UI.Dispatching.DispatcherQueue?` | `Windows.System.DispatcherQueue?`（[ReactorApp.cs:100](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L100)） | 签名不同（平台类型；UWP 的 DispatcherQueue 即对应能力） |
| `WindowMessageMonitor.ForWindow(Microsoft.UI.Xaml.Window)` | `ForWindow(Windows.UI.Xaml.Window)` | 签名不同（平台类型） |
| `ReactorWindow.AppWindow`（`Microsoft.UI.Windowing.AppWindow`） | 无该属性；能力由 `SetSize`/`SetPosition`/`SetPositionPhysical`/`SetTitle`/`IsVisible`/`State`/`Activated` 等公开成员提供（内部 `UwpWindowOps`） | 缺失（类型身份不可伪造，B-023） |
| 顶级语句入口（`Program.cs` 直接写 `ReactorApp.Run`） | `samples/ReactorGallery/Program.cs` 就是顶级语句 + 一次 `ReactorApp.Run`（官方 WinAppSDK 版；额外仅有 UWP 专属的单实例/协议步骤）；清单 `EntryPoint="Program"`，csproj 不声明 `StartupObject`/`ReactorUwpEntryType` | 已一致（2026-11-08 起为默认形态）；显式生成 `Program` 保留为可选，见 B-022 |

> 审查方法：递归比对 `Hosting` 下官方 63 个 / 本仓 64 个 `.cs`（本仓多 `UwpWindowInterop.cs`）的 `public` 声明行（文本级）；`ReactorApp.cs` 全文 diff 仅含 WinUI3→UWP 的平台替换；`WindowSpec.cs`/`ReactorAppContext.cs` `Compare-Object` 差异为 0。

### 启动链路对照（UWP 官方模板 ↔ 本仓，2026-11-08）

基准：VS 2026 `Windows_UAP_NET_BlankXamlApplication` 模板源码（`App.xaml.cs`/`App.xaml`）及其构建产物 `obj\x64\Debug\net10.0-windows10.0.26100.0\win-x64\App.g.i.cs`；官方文档 [Application.Start](https://learn.microsoft.com/en-us/uwp/api/windows.ui.xaml.application.start)、[Handle app prelaunch](https://learn.microsoft.com/en-us/windows/uwp/launch-resume/handle-app-prelaunch)、[Getting started with WinUI](https://learn.microsoft.com/en-us/windows/apps/winui/winui2/getting-started)、[Application (Windows 10) manifest schema](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-application)。

| 阶段 | 官方做什么（依据） | 本仓做什么 | 是否一致 | 不一致原因 |
|---|---|---|---|---|
| 进程入口 | 官方模板由 XAML 构建任务生成 `namespace $safeprojectname$ { public static class Program { static void Main(string[] args) { … } } }`，整体包在 `#if !DISABLE_XAML_GENERATED_MAIN` 内；`Main` 无访问修饰符（规范 §7.1.2 明确"入口方法声明的可访问性被忽略"）。官方 WinAppSDK 示例（`samples/ReactorGallery/Program.cs`）则直接写顶级语句 + `ReactorApp.Run` | **默认**：`samples/ReactorGallery/Program.cs` 用顶级语句（与官方 WinAppSDK 示例同形），编译器合成 global 命名空间 `Program`；清单 `EntryPoint="Program"`，csproj 无 `StartupObject`、无 `ReactorUwpEntryType`。**可选**：`Reactor.UwpEntry.targets` 仍可在 `CoreCompile` 前生成同形 `namespace $(RootNamespace) { public static class Program { public static void Main() => <EntryType>.Start(); } }` | 一致（默认形态）；显式生成是可选超集 | UWP 官方模板因有 App.xaml 才生成 Main；本仓/官方 Reactor 示例都没有 App.xaml，直接用顶级语句即可（真实打包实测 hr=0，见 B-022） |
| `Application.Start` / 同步上下文 / `new App()` | `Application.Start(p => { var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()); SynchronizationContext.SetSynchronizationContext(context); new App(); })`（`App.g.i.cs` 原文）。文档 Remarks："The callback runs in the same thread as the main view." | `StartApplication` 内 `Application.Start(_ => { var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()); SynchronizationContext.SetSynchronizationContext(context); new ReactorApplication(); })`（[ReactorApp.cs:733](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L733)） | 一致 | 无；回调体逐语句同构 |
| 进程级初始化 | 生成 `Main` 内无进程级初始化（`App.g.i.cs` 全文） | `RunOnSta` → `InitProcess`（`SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)` + `WinRT.ComWrappersSupport.InitializeComWrappers()`）→ `Options=...` → `Application.Start`（[ReactorApp.cs:720-738](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L720-L738)） | 不一致（多两步） | 继承自官方 Reactor 的桌面入口：WinAppSDK 需要显式 DPI 与 ComWrappers。UWP 的 DPI 感知由平台管理，`SetProcessDpiAwarenessContext` 在 UWP 进程内失败只写 Debug 日志、不影响启动（本轮 Debug/Release 实跑正常）；`InitializeComWrappers` 幂等。位置放在 `Application.Start` 之前，符合"进程级状态必须先于 App 构造就绪" |
| STA | 生成 `Main` **没有 `[STAThread]`**，也不另起线程（`App.g.i.cs` 原文） | `RunOnSta` 在 UWP 下原地执行 `action()`，不换线程（[ReactorApp.cs:1602](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L1602)） | 一致（都不另起线程） | 2026-11-03 实测：另起 STA 线程再调 `Application.Start` 会抛 `COMException 0x8001010E`（Application statics 的线程归属），随后 `0xe0434352` fast-fail。保留方法签名只为调用点与官方结构一致 |
| 配置写入 | 无配置，`App` 无参构造 | `ReactorApp.Options = options()` 在 `Application.Start` 之前写静态 | 一致（时机在 App 构造前） | 机制不同：`Application.Start` 的回调只能无参构造 `App`，配置只能经静态传递（官方 Reactor 同样如此） |
| App 构造期 | `InitializeComponent(); Suspending += OnSuspending;`（模板 `App.xaml.cs`）。XML 注释："This is the first line of authored code executed, and as such is the logical equivalent of main() or WinMain()." | `IXamlMetadataProvider` 实现 + `UnhandledException` + `Suspending`/`Resuming`/`EnteredBackground`/`LeavingBackground` 订阅；构造期只把资源引导 `DispatcherQueue.TryEnqueue(BootstrapWinUi2Resources)` 排进 UI 队列，**不直接访问 Resources**（[ReactorApp.cs:1707-1765](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L1707-L1765)） | 部分一致（资源在构造期不可直接加载，但已排队到首个安全时机） | 2026-11-08 实测两处都太早：① 构造期末尾直接调 `BootstrapWinUi2Resources()`（已先 `XamlControlsXamlMetaDataProvider.Initialize()`）→ `Application.Resources` 的 **getter** 抛 `COMException 0x8000FFFF (E_UNEXPECTED)`（`ABI.Windows.UI.Xaml.IApplicationMethods.get_Resources`），随后 XAML stowed exception `0xc000027b`，`OnLaunched` 之前退出（栈见 `LocalState\crash-firstchance.txt`）；② 在 `Application.Start` 回调里 `new ReactorApplication()` 返回之后、回调返回之前调用 → 同一个 getter、同一个 HRESULT、同样 `0xc000027b`。官方能写在构造期，是因为 `InitializeComponent` 走 XAML 运行时内部加载 App.xaml，不经过该托管属性——属 UWP 投影约束，不是设计选择 |
| 资源引导 | WinUI 2 文档要求在 App.xaml 的 `Application.Resources` 放 `<XamlControlsResources/>`；官方 Reactor 库把这份 XAML 内置在 `src/Reactor/Hosting/ReactorApplication.xaml`（`x:Class=Microsoft.UI.Reactor.ReactorApplication`），由 XAML 编译器在库内生成 `InitializeComponent`，`ReactorApplication` 构造期调用它——消费方不需要 App.xaml | 构造函数 `DispatcherQueue.TryEnqueue(BootstrapWinUi2Resources)`；`StartPrimaryUi` 开头 `if (!_winUi2Bootstrapped) BootstrapWinUi2Resources()` 作同步兜底。例行：`XamlControlsXamlMetaDataProvider.Initialize()` → `new XamlControlsResources(ControlsResourcesVersion.Version2)` 合并 → `WinUI2ThemeResources.Install`（三套字面 ThemeDictionaries）→ `SelfContainedNamedStyles.EnsureRegistered`（[ReactorApp.cs:1778-1847](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L1778-L1847)） | 功能等价（资源在任何 `OnLaunched`/控件创建之前就绪）；时机晚于官方构造期 | 构造期 `Resources` 不可用（见上一行）。实测排队项在 `Application.Start` 回调返回后、`OnLaunched` 之前执行：`CTOR_ENQUEUED 46.429 → QUEUE_BEGIN 46.460 → QUEUE_END 50.438 → ONLAUNCHED 50.525`，且此时 `Resources` 可访问；引导耗时 3978 ms。兜底保证即使队列顺序变化也不会退化为"控件先建、资源后到" |
| `OnLaunched` → 建窗 → `Activate` | `Window.Current.Content is not Frame` → new Frame + `NavigationFailed` → `Window.Current.Content = rootFrame`；`if (e.PrelaunchActivated == false) { if (rootFrame.Content == null) rootFrame.Navigate(typeof(MainPage), e.Arguments); Window.Current.Activate(); }`（模板 `App.xaml.cs`） | `if (args.PrelaunchActivated) return;`（2026-11-08 对齐）→ `StartPrimaryUi(ParseLaunchActivation(args))` → 资源兜底（正常已由构造期排队项完成）→ `UIDispatcher ??= DispatcherQueue.GetForCurrentThread()` → `RegisterUiThread()` → startup 回调 / legacy 桥 → `OpenWindowCore` → `new ReactorWindow` 挂载 → `_window.Activate()`（`_spec.ActivateOnOpen`；[ReactorWindow.cs:864-865](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorWindow.cs#L864-L865)） | 一致（内容先挂载、再 `Activate`；预启动不产生可见 UI） | 官方用 Frame 导航到 MainPage；本仓把声明式组件树直接挂到窗口内容，无导航栈。`PrelaunchActivated` 依据 [Handle app prelaunch](https://learn.microsoft.com/en-us/windows/uwp/launch-resume/handle-app-prelaunch)："Use this flag to run code that should only run when the user explicitly launches the app" |
| 非 Launch 激活 | 模板不覆盖 `OnActivated`/`OnFileActivated` 等 | `OnActivated`/`OnFileActivated`/`OnSearchActivated`/… → `HandleActivation`：热激活转发 `ReactorApp.Activated`，冷激活走 `StartPrimaryUi`（[ReactorApp.cs:1858-1882](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L1858-L1882)） | 不一致（多出） | 官方 Reactor 自身的多窗口/激活 API；模板没有这部分能力，属本仓超集 |
| UI Dispatcher 捕获 | 无（模板不需要跨线程编组） | `OnLaunched` 捕获 `DispatcherQueue.GetForCurrentThread()` 存入 `ReactorApp.UIDispatcher`，并登记 UI 线程 | 不一致（多出） | Reactor 的跨线程 `setState`/窗口编组依赖进程级 UI 队列；官方 Reactor 同样持有 `UIDispatcher`，只是 WinUI 3 侧类型不同 |

### 顶级语句入口最终结论（2026-11-08，联网核实 + 本地实验）

**结论：顶级语句在 UWP 里能用，不是"清单激活"限制。** 旧结论"UWP 清单要求 `EntryPoint` 为 public 类型且名为 `Main`，所以顶级语句不可用"没有任何官方依据，且被本地探针证伪。真正的限制只在编译器侧（`StartupObject` 不可用、合成类不可按名引用），且都可用"显式生成 Program"绕开。

官方原文与实验读数：

| 事项 | 官方依据 | 本地实验 |
|---|---|---|
| 顶级语句的生成物 | C# 规范 §7.1.3（[basic-concepts#713](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/basic-concepts#713-using-top-level-statements)）：语义等价于在 **global 命名空间**声明 `partial class Program { static «AsyncAndReturnType» «Main»(string[] args) { … } }`；`«Main»` 是实现提供的名字，"directly accessible only to the execution environment and cannot be referenced directly from within the application"；`Program` 为 partial，可与其他 partial 声明合并 | 纯顶级语句：运行时 `entryType=Program`、`IsPublic=False`；`public partial class Program { }` 合并后 `IsPublic=True`（编译 0 警告，可运行） |
| 入口方法可访问性 | 规范 §7.1.2："The declared accessibility of a method is ignored for the purposes of qualifying as a candidate entry point." 官方模板生成的 `Main` 本身就是 private（`App.g.i.cs`：`static void Main`） | 不需把 `Main` 写成 public；官方模板即反例 |
| 顶级语句与显式 `Main` 冲突 | 规范 §7.1.5：若候选中有顶级语句，则**选择顶级语句**（优先于命名 `Main`） | 顶级语句 + `partial class Program { public static void Main() }`：编译 0 警告 0 错误，运行输出顶级语句 body（显式 `Main` 未执行） |
| `StartupObject` | [Advanced C# compiler options / StartupObject](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/advanced#startupobject)："This option can't be used for a project that includes top-level statements, even if that project contains one or more `Main` methods." 另见 [CS1558](https://learn.microsoft.com/en-us/dotnet/csharp/misc/cs1558) | `<StartupObject>Program</StartupObject>` → `error CS1558: "Program" does not have a suitable static Main method`（编译器只找命名 `Main`，看不到合成的 `«Main»`） |
| 清单 `EntryPoint` 语义 | [Application (Windows 10)](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-application)：`EntryPoint` 是 "The activatable class ID … normally the fully namespace-qualified name of a Windows Runtime type"；UWP 应用激活要求提供 `EntryPoint`。**没有**"必须 public"或"必须名为 Main"的表述 | ① 探针（松散 MSIX + `IApplicationActivationManager`）四种取值：A `"Program"`（+public partial）、B `"Program"`（internal，无 partial）、C `"ReactorTopLevelProbe.EntryMarker"`（public 类型、无 Main）、D `"ReactorTopLevelProbe.NoSuchType"`（**不存在的类型**）→ 全部 `hr=0x00000000`。② 2026-11-08 **真实打包 + 松散注册复测**（`samples/ReactorGallery`，`Add-AppxPackage -Register` 后经 `ActivateApplication` 启动）：`EntryPoint="Program"` → `hr=0x00000000`、首页渲染、主题切换正常、崩溃 0；`EntryPoint="WinUIGalleryReactor.Program"`（**不存在的类型**）→ 同样 `hr=0x00000000`、`MAIN`/`RUN_BEGIN`/`THEME_APPLY` 正常。说明 launch 路径执行 PE 入口点，不按 `EntryPoint` 解析托管类型 |
| `DISABLE_XAML_GENERATED_MAIN` | 官方符号：定义后 XAML 构建任务不再生成 `Program.Main`（`App.g.i.cs` 的 `#if !DISABLE_XAML_GENERATED_MAIN`）；[App lifecycle migration](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/migrate-to-windows-app-sdk/guides/applifecycle) 与 [A Minimal UWP App](https://learn.microsoft.com/en-us/archive/technet-wiki/46573.a-minimal-uwp-app) 均以它关闭生成 Main | 未单独跑该符号；本轮探针工程本身无 App.xaml，不存在生成 Main |
| 旧 `0x800F1000` 归因 | — | 本轮未能复现"EntryPoint 指向顶级语句合成类 → 0x800F1000"；同类松散注册下 A/B/C/D 全部启动。因此不能再把历史上的 `0x800F1000` 归因于 `EntryPoint` 的类型可见性；具体成因未查明，不作推断 |

**入口形态（2026-11-08 起）：**

1. **默认：顶级语句**（与官方 WinAppSDK 示例同形，本仓 `samples/ReactorGallery/Program.cs` 已切换）。应用不需要额外类、不需要 `StartupObject`、不需要 `ReactorUwpEntryType`；清单写 `EntryPoint="Program"`（合成类的 global 命名空间类型名）。真实打包 + 松散注册实测 `hr=0x00000000`。代价（仍然失去的能力）见下节。
2. **可选：显式生成 `Program`**：`Reactor.UwpEntry.targets` 生成 `namespace <RootNamespace> { public static class Program { public static void Main() => <EntryType>.Start(); } }`，与官方 UWP 模板 `App.g.i.cs` 生成物同形；需要清单 `EntryPoint` 指向真实 public 类型或需要按名引用入口时启用。代价：应用 body 包进 `public static class … { public static void Start() { … } }` 并声明 `<ReactorUwpEntryType>`。
3. **不要混用**：显式生成 `Program.Main` + 顶级语句 → 顶级语句按 §7.1.5 静默胜出，生成的 `Main` 不执行，清单指向的类型与真实入口脱节。

**消费方最小入口示例（UWP，顶级语句）：**

```csharp
// Program.cs —— 全部代码；不需要 App.xaml、StartupObject 或 ReactorUwpEntryType
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Hosting;

ReactorApp.Run<MyShell>("My App");
```

清单只需：

```xml
<Application Id="App" Executable="$targetnametoken$.exe" EntryPoint="Program">
```

对照：本轮之前的最小入口是 `public static class GalleryEntry { public static void Start() { ReactorApp.Run<…>(…); } }` + 生成器 + `<ReactorUwpEntryType>` + 清单指向生成类型——现在应用侧只剩上面一次调用。

**顶级语句路径下失去的能力（实测/规范结论）：**

| 能力 | 是否失去 | 原因与替代 |
|---|---|---|
| `[STAThread]` | 是 | 顶级语句不能给合成入口方法加特性（规范 §7.1.3 的 `«Main»` 不可引用）。UWP 的 `Application.Start` 本身在 UI/STA 线程上执行，不需要该特性；`RunOnSta` 在 UWP 下原地执行，实测无差异 |
| 按名引用入口（如 `Program.Main`） | 是 | 合成类为 global 命名空间、internal，入口名 `«Main»` 为实现定义且应用内不可引用。需要按名引用时改用显式生成形态 |
| `StartupObject` | 是 | 官方文档明示不能用于含顶级语句的工程（实测 CS1558）。替代：清单 `EntryPoint` + PE 入口点（本路径不依赖它选择入口） |
| 清单 `EntryPoint` 指向"真实存在的 public 类型" | 是（可选形态可恢复） | 合成类名是 `Program`、位于 global 命名空间；`EntryPoint="Program"` 可用，且实测任意字符串都不影响激活。若合规上必须指向真实类型，用显式生成形态 |
| XAML 生成 Main / `DISABLE_XAML_GENERATED_MAIN` | 不适用 | 本仓 xaml-free，没有 XAML 生成 Main；若应用带 App.xaml，仍可用该符号关闭生成 Main 并保留顶级语句 |

**遗留未验证**：Store 正式打包/认证阶段是否校验 `EntryPoint` 指向的类型存在（本轮只覆盖松散 MSIX 注册、本机激活与真实打包布局）。

**App.xaml 内置层：官方做法 → 本仓等价实现（2026-11-08）**

| 问题 | 官方 Reactor（WinUI 3） | 本仓（UWP / xaml-free） |
|---|---|---|
| App.xaml 由谁提供 | 库自带 `src/Reactor/Hosting/ReactorApplication.xaml`：根元素 `<Application x:Class="Microsoft.UI.Reactor.ReactorApplication">`，`Application.Resources` 里放 `<XamlControlsResources xmlns="using:Microsoft.UI.Xaml.Controls" />`。仓库里没有显式的 `<ApplicationDefinition>` 项——由 `UseWinUI=true` 的 XAML 默认项机制按根元素识别。消费方示例（`samples/ReactorGallery/Program.cs`）没有 App.xaml | 库内同样有 `src/Reactor/Hosting/ReactorApplication.xaml`，但它只是官方源码档案，不参与本仓构建（`Reactor.csproj` 不含 XAML 编译管线）。消费方同样没有 App.xaml |
| 谁调 `InitializeComponent` | 官方 `ReactorApplication` 构造函数第一行 `InitializeComponent();`。上游注释原文："Loads ReactorApplication.xaml (which references XamlControlsResources) via the XAML-compiled, XBF-deserialized path. Under native AOT, constructing XamlControlsResources programmatically crashes — putting it in an Application-level XAML and letting the XAML runtime activate it through LoadComponent during Application construction matches what App.xaml-based projects do and is AOT-safe."（`src/Reactor/Hosting/ReactorApp.cs:1500-1507`） | 无 `InitializeComponent`。构造函数把 `BootstrapWinUi2Resources` 排进 UI 队列（理由与 HRESULT 见上表"App 构造期/资源引导"两行）。这是 xaml-free 前提下能做到的最早安全时机 |
| 消费方还剩什么 | `Program.cs` 顶级语句 + `ReactorApp.Run<Shell>(...)`；无 App.xaml、无 `Application.Start`、无资源引导 | 完全相同：`Program.cs` 顶级语句 + `ReactorApp.Run<Shell>(...)`；无 App.xaml、无 `Application.Start`、无资源引导 |
| 生命周期挂载 | `Application.Start` 回调里 `new ReactorApplication()`；`ReactorApplication` 订阅 Suspending/UnhandledException 等 | 相同：`ReactorApp.StartApplication` 同样在 `Application.Start` 回调里 `new ReactorApplication()`（[ReactorApp.cs:720-738](file:///c:/Users/gold/source/repos/ReactorForUWP/src/Reactor/Hosting/ReactorApp.cs#L720-L738)） |

**结论**：不需要引入 XAML 编译依赖。官方用 XAML 编译只是为了 Native AOT 安全（避免程序化构造 `XamlControlsResources`），而本仓 UWP 侧在 `Application.Start` 回调之后、`OnLaunched` 之前程序化构造是可行的（实测 `hr=0x00000000`、主题三套字典合并、首页渲染正常）。消费方可见行为与官方一致：库承担"应用定义 + 资源初始化 + 生命周期挂载"。

**启动耗时分段（Debug x64，`startup.log` 时间戳）：**

| 阶段 | 改前（`OnLaunched` 首行同步引导 + 生成 `Program`） | 改后（构造期排队、`OnLaunched` 前执行 + 顶级语句） |
|---|---|---|
| `MAIN` → `RUN_BEGIN`（`InitProcess` 等） | 677 ms（00.918 → 01.595） | 64 ms（19.444 → 19.508，另有探针轮 31 ms） |
| `RUN_BEGIN` → `THEME_APPLY`（资源引导 + 首次建窗/首帧） | 6054 ms | 4552 ms（探针轮）/ 5657 ms（常规轮） |
| 其中资源合并 `mergeMs` | 2085 ms | 1451–2077 ms |
| 资源引导整体（排队项内） | 未单独计时（与 OnLaunched 同段） | 3978 ms（探针轮，含 provider 初始化 + 合并 + 主题字典 + 命名样式） |

读数说明：改后两轮差异较大，主要来自资源合并与机器负载；**没有稳定证据表明启动变快**。本次改动的收益是语义：资源在 `OnLaunched` 与任何控件创建之前就绪（更接近官方"构造期就绪"），而不是性能。资源引导仍在 UI 线程关键路径上，无法与首帧并行（UWP 的 `Application.Resources` 只能在 UI 线程访问）。

**本轮验证读数（2026-11-08）：**
- `dotnet build src/Reactor -c Debug|Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64`：0 错误、0 警告。
- `dotnet build samples/ReactorGallery -c Debug|Release`：0 错误（3 条 `GalleryShell.cs` 既有 nullable 警告，非本轮引入）。
- 入口形态实测（本轮最终形态：`Program.cs` 顶级语句、csproj 无 `ReactorUwpEntryType`）：
  • `EntryPoint="Program"` + 真实打包布局 + 松散注册 → `ActivateApplication hr=0x00000000`，首页渲染、浅↔深切换正常、崩溃 0。
  • `EntryPoint="WinUIGalleryReactor.Program"`（不存在的类型）→ 同样 `hr=0x00000000`，启动日志正常——证明 launch 路径不按 `EntryPoint` 解析托管类型。
- Debug / Release 各自松散注册 + `IApplicationActivationManager` 激活：`hr=0x00000000`；`startup.log` 依次出现 `MAIN`、`RUN_BEGIN`、`THEME_APPLY reason=Start`、`THEME_RESOURCES loaded=Default:1718,Light:1283,HighContrast:1372 aliases=added=60 missing=0`、`THEME_RESOLVE`、`TITLEBAR_LAYOUT`，崩溃事件 0（本轮 Debug `22.239→28.692`，Release `27.527→32.273`）。
- UIA 点击 `Switch to Light theme` → `Switch to Dark theme` → 再次出现 `Switch to Light theme`：Debug/Release 均通过；日志分别出现 `THEME_APPLY reason=SetMode:Light`、`reason=SetMode:Dark`。首页内容（`Reactor WinUI Gallery` / `Home` / `Fundamentals` / `Design` / `System` / `Basic Input` / `Collections`）在 UIA 树中可见。
- 资源引导时机实验（2026-11-08）：
  ① 构造期末尾直接调用（已先 `XamlControlsXamlMetaDataProvider.Initialize()`）→ `Application.Resources` getter `COMException 0x8000FFFF`（`ABI.Windows.UI.Xaml.IApplicationMethods.get_Resources`）→ XAML stowed exception `0xc000027b`，`OnLaunched` 前退出（`crash-firstchance.txt` 存栈）。
  ② `Application.Start` 回调里 `new ReactorApplication()` 返回之后、回调返回之前调用 → 同一个 getter、同一个 HRESULT、同样 `0xc000027b`。
  ③ 构造期 `DispatcherQueue.TryEnqueue(BootstrapWinUi2Resources)` → **成功**：排队项在回调返回后、`OnLaunched` 前执行（`CTOR_ENQUEUED 46.429 → QUEUE_BEGIN 46.460 → QUEUE_END 50.438 → ONLAUNCHED 50.525`），`Resources` 可访问，首页渲染/主题切换正常、崩溃 0。当前实现用 ③，并在 `StartPrimaryUi` 保留同步兜底。

---

## 2026-11-08 启动耗时按构建配置对照（Debug / Release / Native AOT）

### 测量方法

- 三配置各 2 次冷启动：每次先 `Stop-Process` 并等待 800 ms，再松散注册 + `IApplicationActivationManager` 激活。
- 分段全部取 `startup.log` 墙钟时间戳，不做推断：
  - `MAIN → RUN_BEGIN`：入口外壳（`GalleryActivation`/`GalleryProtocol`）到调用 `ReactorApp.Run`。
  - `RUN_BEGIN → THEME_APPLY`：`ReactorApp.Run` → `InitProcess` → `Application.Start` → 构造期排队的资源引导 → 首次建窗 → `GalleryShell.Start` 首次应用主题。
  - `THEME_APPLY → THEME_RESOLVE`：首次首帧渲染、布局与主题解析诊断。
  - `mergeMs`：`WinUI2ThemeResources.Install` 内部实测的三主题字典合并耗时（发生在 `RUN_BEGIN → THEME_APPLY` 窗口内，不与 `THEME_APPLY → THEME_RESOLVE` 重叠）。
- 激活结果：6 轮全部 `hr=0x00000000`，崩溃事件 0。

| 配置 | 轮次 | MAIN→RUN_BEGIN | RUN_BEGIN→THEME_APPLY | THEME_APPLY→THEME_RESOLVE | mergeMs |
|---|---|---:|---:|---:|---:|
| Debug | 1 | 74 ms | 4945 ms | 1817 ms | 1678 ms |
| Debug | 2 | 51 ms | 4535 ms | 860 ms | 1346 ms |
| Release | 1 | 84 ms | 3710 ms | 1000 ms | 1224 ms |
| Release | 2 | 55 ms | 3362 ms | 754 ms | 1270 ms |
| AOT | 1 | 32 ms | 1571 ms | 253 ms | 718 ms |
| AOT | 2 | 25 ms | 1404 ms | 206 ms | 683 ms |

### 差异来源与结论

- **`MAIN → RUN_BEGIN`**：Debug 51–74 ms → Release 55–84 ms → AOT 25–32 ms。这一段是入口外壳与 CLR 启动，AOT 减半；Release 与 Debug 无稳定差异（样本太小，属噪声）。
- **资源引导（`RUN_BEGIN → THEME_APPLY` 主体）**：Debug 4.5–4.9 s，Release 3.4–3.7 s，AOT 1.4–1.6 s。**之前记录的“4–5 s”必须标注为 Debug 配置读数**，不能当作跨配置结论。
- **`mergeMs`**：Debug 1.35–1.68 s，Release 1.22–1.27 s，AOT 0.68–0.72 s。AOT 下字典合并仍占资源引导总耗时约 45–50%，说明“键扫描次数 × 字典条目数”（3 套字典共 1718+1283+1372 条 + 60 个别名）确实是一个与 JIT 无关的成本；但 Debug 的 4–5 s 并非纯算法，其中约 2.5–3.3 s 来自 JIT/调试资源/托管解析。
- **首帧（`THEME_APPLY → THEME_RESOLVE`）**：Debug 0.86–1.82 s，Release 0.75–1.00 s，AOT 0.20–0.25 s。JIT 占比明显，AOT 下降约 4–7 倍。
- **总启动（`MAIN → THEME_RESOLVE`）**：Debug 6.4–7.0 s，Release 4.2–4.9 s，AOT 1.7 s 左右。
- 结论：用户的判断方向成立——Debug 读数放大了资源引导与首帧；但 AOT 下仍有 1.4–1.6 s 的真实成本，其中约 0.7 s 是字典合并算法本身，其余是 `XamlControlsResources` 初始化与首次建窗/布局。要再往下压只能改资源策略（合并次数/字典条目/延迟加载），不是换构建配置能解决的。

### Native AOT 可行性

- **可走通**。构建命令：
  ```powershell
  dotnet publish samples\ReactorGallery -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:ReactorAot=true
  ```
- 产物：`ReactorGallery.exe` 23.13 MB，publish 目录**没有** `coreclr.dll` / `clrjit.dll`，是真正的 Native AOT（不是 self-contained IL 发布）。
- 运行验证：松散注册 + 激活 `hr=0x00000000`；窗口标题 `WinUI Gallery (Reactor)`；首页可见；浅→深→浅切换往返正常；崩溃 0。
- ILC 告警：`IL2036 DynamicDependency type unresolved`（`Reactor_XamlTypeInfo.XamlMetaDataProvider`）。运行时未观测到对应失败，登记为已知告警，未为消除告警改业务语义。
- 结论：UWP + WinUI 2 + Native AOT 的组合本身没有阻塞；AOT 失败只发生在把全局属性传给 netstandard2.0 生成器/分析器时（见下）。

### AOT 构建开关（本轮实际改动）

1. `samples/ReactorGallery/ReactorGallery.csproj`
   - 新增项目级开关：
     ```xml
     <PublishAot Condition="'$(ReactorAot)' == 'true'">true</PublishAot>
     ```
   - 原因：命令行 `-p:PublishAot=true` 是**全局属性**，会传播到全部 `ProjectReference`，包括 netstandard2.0 的 `Reactor.Analyzers`、`Reactor.Analyzers.Internal`、`Reactor.SourceMap.Generator`、`Reactor.Wrappers.Generator`、`Reactor.Localization.Generator`，restore 阶段直接 `NETSDK1207`（AOT 不支持该 TFM）。`-p:ReactorAot=true` 只在本工程求值，不流向被引用工程。
   - 行为语义：默认（不传 `ReactorAot`）与改动前完全一致，`PublishAot` 不开。
2. 曾尝试给 5 个分析器/生成器与 Gallery 的 `SourceMap.Generator` `ProjectReference` 加 `GlobalPropertiesToRemove="PublishAot"`。**实测无效**：restore 阶段仍报 `NETSDK1207`（该元数据对 restore 的全局属性传播不生效）。因此已全部回退，不留无效配置；真正生效的只有 `ReactorAot` 项目级开关。
3. 未新增任何 shim、未改 AOT 相关公开 API、未改业务语义。

---

## 2026-11-08 双向迁移评估（官方 WinUI 3 ↔ 本仓 UWP）

### 度量基线

对比对象：官方 `samples/ReactorGallery`（121 个 `.cs`，无 `.xaml`）与本仓同名目录，按 SHA-256 逐文件比对：

| 项 | 数量 |
|---|---:|
| 官方文件（.cs/.xaml/.json/.md/.csproj/.appxmanifest/.slnx） | 127 |
| 完全逐字节相同 | 3（`GAPS.md`、`reactor-search-index.json`、`ReactorGallery.slnx`） |
| 仅换行差异（CRLF/LF，非迁移修改） | 25 |
| 仅命名空间改写（`using` 或全限定 `Microsoft.UI.Xaml[.Media]` → `Windows.UI.Xaml[.Media]`） | 87 |
| 实质差异 | 12（10 个源/文档文件 + `ReactorGallery.csproj` + `Package.appxmanifest`） |

实质差异集中在：入口（`Program.cs`）、应用清单（`Package.appxmanifest`）、项目文件（`ReactorGallery.csproj`）、深链接（`DeepLink/*` 4 个文件）、外壳（`GalleryShell.cs`）、设置页（`SettingsPage.cs` 增加主题卡片）、`PageRouter.cs`（诊断 `MarkPhase`）、`UserControls/GalleryControls.cs`（注释/协议说明）、`README.md`。其余 87 个文件的差异全部可由“命名空间前缀替换”机械消除。

### 官方 → 本仓：逐条分类

**必须改（否则编译失败或运行出错）**

| 项 | 官方写法 | 本仓要求 | 依据 |
|---|---|---|---|
| 平台命名空间前缀 | `using Microsoft.UI.Xaml;` / `using Microsoft.UI.Xaml.Media;` / 全限定 `Microsoft.UI.Xaml.Media.*` | `Windows.UI.Xaml` / `Windows.UI.Xaml.Media` | WinUI 2 的 `Microsoft.UI.Xaml` 直接类型只有 `XamlContract`；`Microsoft.UI.Xaml.Media` 只有 3 个 MUX 类型（`AcrylicBrush`/`AcrylicBackgroundSource`/`RadialGradientBrush`）。`SolidColorBrush`/`ImageBrush` 等平台类型仍在 `Windows.UI.Xaml.Media`。UWP 无法做命名空间级别名，只能改文件 |
| 文本/合成/输入命名空间 | `Microsoft.UI.Text` / `Microsoft.UI.Composition` / `Microsoft.UI.Input` / `Microsoft.UI.Dispatching` | `Windows.UI.Text` / `Windows.UI.Composition` / `Windows.UI.Input` / `Windows.System` | 类型名与 API 形状基本一致，纯机械替换 |
| 窗口与激活 | `AppWindow`、`AppWindowTitleBar`、`AppInstance`、`ActivationRegistrationManager`、`DisplayArea`、`OverlappedPresenter` | UWP：`Window.Current` + `ApplicationView` + `CoreApplicationViewTitleBar` + 自实现单实例/协议注册 | UWP 没有 WinAppSDK 的窗口/激活对象模型。`ReactorWindow` 侧已桥接 `TitleBarColors`/`TitleBarMetrics`/`ViewState` 等，但 `AppWindow` 属性不存在 |
| 打包与项目 | TFM `net10.0-windows10.0.22621.0`、`UseWinUI=true`、`PackageId=Microsoft.UI.Reactor`、`Microsoft.UI.Reactor.targets` | `net10.0-windows10.0.26100.0`、`UseUwp=true`、`PackageId=Reactor.Uwp`、`Reactor.Uwp.targets`、`Microsoft.UI.Xaml` 2.8.7 包 | 投影模式与包标识不同 |
| 清单 | WinAppSDK 打包清单 | UWP `TargetDeviceFamily`、`EntryPoint="Program"`、`windows.protocol` | 清单 schema 与激活模型不同 |

**建议改（能编但结果/性能/一致性不理想）**

| 项 | 原因 |
|---|---|
| `(Microsoft.UI.Xaml.Controls.Border/AutoSuggestBox/SymbolIcon)el` 这类显式类型转换 | 本仓返回 shim 句柄（转发属性），不是 `UIElement`；官方返回真控件。能用，但 `as`/`is`、入树、成员覆盖都不同（见迁移陷阱） |
| `Orientation` / `ScrollMode` / `ScrollBarVisibility` / `SplitViewDisplayMode` / `ListViewSelectionMode` / `CalendarViewSelectionMode` / `PasswordRevealMode` 的类型位置使用（变量声明、`switch case`、`Enum.Parse`） | 本仓是静态类镜像，值本身是 UWP 枚举常量；只有“值表达式”写法安全 |
| `Microsoft.UI.Color` 显式类型 | 本仓不存在该类型；`Microsoft.UI.Colors` 转发返回 `Windows.UI.Color` |
| `ItemsView` / `ItemContainer` / `SelectorBar` / `AnnotatedScrollBar` / `LinedFlowLayout` 的显式类型引用 | 本仓是自包含复刻，命名空间在 `Windows.UI.Xaml.Controls`，实现/虚拟化/可访问性不等价 |
| 任意 `TitleBar` 的显式类型引用或模板操作 | 本仓 `TitleBar : Grid` 自实现，官方是 `Control` |
| `.xaml` 标记文件（官方 Gallery 没有，其他官方示例有） | `xmlns` 需要按控件来源拆分：MUX 控件保留 `Microsoft.UI.Xaml.Controls`，经典控件改 `Windows.UI.Xaml.Controls` |

**不用改（源级兼容，已验证可编译运行）**

| 项 | 依据 |
|---|---|
| `Component<T>`、`UseState/UseEffect/UseMemo/...`、`Element` 修饰符、DSL 工厂（`Button`/`Grid`/`Border(...)`/`HStack`/`TextBlock` 等） | Reactor 公开 API，`src/Reactor` 未改签名；Gallery 87 个文件的差异可归一化为纯命名空间替换，另有 25 个仅换行差异 |
| `ReactorApp.Run<TRoot>(title, width, height, fullScreen, icon, configure)` 两个重载 | 与官方逐参数相同 |
| `WindowIcon.FromPath`、`XamlInterop.Register`、`Host.Reconciler`、`Component<T>()` | 签名一致 |
| `Backdrop(BackdropKind.Mica)`、`Theme.*`、`ThemeResource.*` | 公开 API 同名；行为差异单列（宿主/材质实现不同） |
| `AutoSuggestBox(...)`、`ItemsView(...)`、`SelectorBar(...)`、`TitleBar(...)`、`ItemsView` 的 DSL 工厂调用 | 工厂方法不是平台类型；Gallery 页面全部原样编译 |

**回答“是否已能做到只改 csproj/清单”：不能。** 最小必要改动是“每个源文件的 using/全限定名机械改写 + 入口与激活外壳的平台实现”。前者可用 `tools/migration/rewrite_usings.ps1` 分文件完成（Gallery 实测：87/124 个差异文件只需命名空间替换，25 个只需统一换行，12 个需要人工处理）；后者无法靠 csproj 解决。

### 本仓 → 官方：反向迁移会遇到什么

**消费方代码（Gallery/应用层）**

- 组件、hooks、DSL、`ReactorApp.Run` 调用：**可原样搬回**（只把 `Windows.UI.Xaml` using 改回 `Microsoft.UI.Xaml`）。
- 用到 `Window.NativeWindow`/`ReactorApp.UIDispatcher` 显式类型：同名不同类型，必须改类型（`Windows.UI.Xaml.Window` → `Microsoft.UI.Xaml.Window`，`Windows.System.DispatcherQueue` → `Microsoft.UI.Dispatching.DispatcherQueue`）。
- 用到本仓新增的窗口桥接成员（`TitleBarColors`、`TitleBarMetrics`、`TitleBarLayoutMetricsChanged`、`VisibleBoundsChanged`、`ViewState`、`SetTitleBar`、`SetTitle`、`SetPositionPhysical`、`SetPreferredMinSize` 等）：官方没有对应公开成员，必须改用 `AppWindow`/`AppWindowTitleBar` 原语或删除。
- 本仓入口外壳（`GalleryActivation` 的 UWP 单实例/协议注册、`HangWatchdog`、`GalleryEntryDiagnostics`）：属于示例自检，不是框架；反向应替换为官方的 `AppInstance`/`ActivationRegistrationManager` 版本。
- `Package.appxmanifest`、csproj：反向恢复为 WinAppSDK 打包与 `UseWinUI`。

**本仓框架改动（`src/` 共 213 个 MODIFIED + 21 个 ADDED-LOCAL）**

| 类别 | 数量（按 FILE-MAPPING 首个原因归类） | 反向处理 |
|---|---:|---|
| 命名空间批量改名（`Microsoft.UI.Xaml/Text/Composition/Colors` → `Windows.UI.*`） | 136 | 机械反向替换 |
| `Microsoft.UI.Dispatching` → `Windows.System` | 24 | 机械反向替换（类型名/成员同名） |
| `MuxControls` 回指（WinUI 2 控件仍留在 `Microsoft.UI.Xaml.Controls`） | 21 | 机械反向（把经典控件引用改回 `Microsoft.UI.Xaml.Controls`） |
| 生成器/分析器硬编码改名 | 14 | 机械反向（字符串表） |
| 搬家类型重指向（`MapControl`→`Maps`、`WindowEventArgs`→`Windows.UI.Core`、`LaunchActivatedEventArgs`→`Activation`、Picker 枚举→`Windows.Storage.Pickers`） | 8 | 机械反向 |
| 窗口系统（`AppWindow`/`Presenter`/`DisplayArea` → `Window.Current`/`ApplicationView`/`CoreApplicationViewTitleBar`/HWND） | 3（文件；改动量大） | **不能机械反向**，需恢复官方实现 |
| TFM/UseUwp/WinUI2 包/WebView2 投影 | 2 | 恢复官方 csproj |
| 其他（主题资源自包含、AOT 构建开关、包元数据） | 5 | 逐项恢复 |

**本仓新增的 shim 清单（反向迁移应删除或替换为官方 API）**

| 文件 | 本仓命名空间/形态 | 官方对应物 | 反向动作 |
|---|---|---|---|
| `WinUI3Shims/Microsoft.UI.Xaml.Controls.CompatControls.cs` | `Microsoft.UI.Xaml.Controls.Border` / `SymbolIcon` / `AutoSuggestBox` 为句柄类；`ScrollViewer` 为静态转发类 | WinUI 3 的真控件 | 删除 shim，改用官方类型 |
| `WinUI3Shims/Microsoft.UI.Xaml.Controls.CompatEnums.cs` | 8 个 `static class` 镜像（7 个枚举 + `Symbol`） | 真枚举 / `Symbol` 枚举 | 删除 shim |
| `WinUI3Shims/Microsoft.UI.Xaml.Controls.Primitives.CompatEnums.cs` | `PlacementMode` 静态镜像 | 真枚举 | 删除 shim |
| `WinUI3Shims/Microsoft.UI.Colors.cs` | `Microsoft.UI` 命名空间，转发到 `Windows.UI.Colors` | WinAppSDK 的 `Microsoft.UI.Colors`（返回 `Microsoft.UI.Color`） | 删除 shim |
| `WinUI3Shims/TitleBar.cs` | `Windows.UI.Xaml.Controls.TitleBar : Grid` | `Microsoft.UI.Xaml.Controls.TitleBar : Control` | 删除，改用官方控件 |
| `WinUI3Shims/ItemsView.cs`、`ItemContainer.cs`、`SelectorBar.cs`、`AnnotatedScrollBar.cs` | `Windows.UI.Xaml.Controls.*` 自包含复刻 | `Microsoft.UI.Xaml.Controls.*` 原生控件 | 删除 |
| `WinUI3Shims/LinedFlowLayout.cs` | `StackLayout` 派生近似（无行打包） | 原生虚拟化 `LinedFlowLayout` | 删除；行为差异必须复核 |
| `WinUI3Shims/PipsPagerWrapMode.cs` | `Windows.UI.Xaml.Controls.PipsPagerWrapMode` 枚举 | `Microsoft.UI.Xaml.Controls.PipsPagerWrapMode` | 删除 |
| `WinUI3Shims/WinUI2ThemeResources.cs`、`ThemeResources/WinUI2ThemeOverrides.xaml`、`SelfContainedNamedStyles.cs`、`WinUI3StyleIdentity.cs`、`PopupTheme.cs` | WinUI 2 命名样式/主题资源补齐 | WinUI 3 平台主题资源 / 命名样式 | 删除；恢复平台资源 |
| `build/Reactor.TypeAliases.targets` | 10 个 global using 别名指向 `Windows.UI.Xaml.Controls.*` | 无（官方类型就在 `Microsoft.UI.Xaml.Controls`） | 删除 |
| `MigrationBridge/Usings.cs` | 消费方 global using 别名指向 `Windows.UI.*` | 无 | 删除 |
| `Hosting/UwpWindowInterop.cs`、`Hosting/WindowEnums.cs` 新增值类型 | UWP 窗口桥接 | `AppWindow` 原语 | 删除/替换 |
| `Reactor.Advanced/KeyStateUwp.cs`、`UwpControlCompat.cs` | UWP 输入/光标/裸模板替代 | `Microsoft.UI.Input.InputKeyboardSource`、`ProtectedCursor`、官方无 chrome 控件 | 删除/替换 |
| `build/Reactor.UwpEntry.targets` | UWP 可选入口生成 | 官方无（WinAppSDK 自带 Main） | 删除或保留为可选（不影响官方） |

**纯平台类型差异（反向机械替换即可）**：`Windows.UI.Xaml.*` ↔ `Microsoft.UI.Xaml.*`、`Windows.UI.Text` ↔ `Microsoft.UI.Text`、`Windows.UI.Composition` ↔ `Microsoft.UI.Composition`、`Windows.System.DispatcherQueue` ↔ `Microsoft.UI.Dispatching.DispatcherQueue`、`Windows.UI.Color` ↔ `Microsoft.UI.Color`、`Windows.Foundation.Rect` ↔ `Windows.Foundation.Rect`（同名同构，无需改）。

### 双向迁移矩阵

| 能力/代码形态 | 官方写法 | 本仓写法 | 双向可原样 | 若不可，差在哪 |
|---|---|---|---|---|
| 应用入口 | `Program.cs` 顶级语句 + `ReactorApp.Run<Shell>(...)` | 同 | ✅ | 示例外壳的激活/单实例/协议实现不同（不是框架 API） |
| 组件/Element/DSL/Hooks | `Component<T>`、`Button(...)`、`HStack(...)` | 同 | ✅ | 无 |
| 平台基类型（`ElementTheme`、`Thickness`、`CornerRadius`、`TextWrapping`、`Visibility`、`Style`、`SolidColorBrush`） | `Microsoft.UI.Xaml.*` | `Windows.UI.Xaml.*` | ❌ | `Microsoft.UI.Xaml` 在 WinUI 2 只含 `XamlContract`，`Microsoft.UI.Xaml.Media` 只含 3 个 MUX 类型；平台类型必须改 using/全限定名 |
| 容器控件类型身份（`GridViewItem`、`ItemsWrapGrid`、`TextBox`、`GridView`、`TextBlock`、`Page`） | `Microsoft.UI.Xaml.Controls.*` | 全局别名 → `Windows.UI.Xaml.Controls.*` | ⚠️ 源级可编 | 反向必须删别名；否则指向 UWP 类型，WinUI 3 无此类型 |
| `Border`/`SymbolIcon`/`AutoSuggestBox` 显式转换 | 真控件 | 句柄类 | ⚠️ 源级可编 | 返回对象不是 `UIElement`；`as`/`is` 失败；成员子集；不能入树 |
| `ScrollViewer` 静态滚动设置 | 真控件上的静态方法 | 静态转发类 | ⚠️ 源级可编 | 不能声明 `ScrollViewer` 变量、不能 `new` |
| 枚举 `Orientation` 等 | enum | 静态类常量镜像 | ⚠️ 值表达式可编 | 类型位置、`case`、`Enum.Parse` 不兼容 |
| `Microsoft.UI.Colors` | 返回 `Microsoft.UI.Color` | 转发返回 `Windows.UI.Color` | ⚠️ 常用写法可编 | 显式 `Microsoft.UI.Color` 声明不存在 |
| `DispatcherQueue` | `Microsoft.UI.Dispatching.DispatcherQueue` | `Windows.System.DispatcherQueue` | ❌ | 同名不同类型；成员同名同形 |
| `Window` / `NativeWindow` | `Microsoft.UI.Xaml.Window` | `Windows.UI.Xaml.Window` | ❌ | 同名不同类型 |
| `AppWindow` | 公开属性 | **不存在** | ❌ | 本仓用 UWP 桥接成员替代 |
| 标题栏桥接（`TitleBarColors` 等） | `AppWindowTitleBar` | 本仓新增公开成员 | ❌ | 官方无这些成员 |
| Mica/Acrylic 背景 | WinAppSDK `SystemBackdrop` | WinUI 2 `BackdropMaterial` + 自建 `ContentControl` 宿主 | ✅ 公开 API 同名 | 实现与系统依赖不同；行为差异见 B-010/B-011 |
| `TitleBar(...)` | `Microsoft.UI.Xaml.Controls.TitleBar` | `Windows.UI.Xaml.Controls.TitleBar : Grid` | ✅ 工厂调用 | 显式类型/模板/拖拽区实现不同 |
| `ItemsView`/`ItemContainer`/`SelectorBar`/`AnnotatedScrollBar`/`LinedFlowLayout` | 原生控件 | 自包含复刻 | ✅ 工厂调用 | 显式类型不兼容；实现/虚拟化/可访问性不等价 |
| `PipsPagerWrapMode` | `Microsoft.UI.Xaml.Controls` | `Windows.UI.Xaml.Controls` | ❌ 显式引用 | 命名空间不同，值相同 |
| 包/构建面 | `Microsoft.UI.Reactor` + `UseWinUI` + TFM 22621 | `Reactor.Uwp` + `UseUwp` + TFM 26100 + WinUI 2 | ❌ | 包名、targets、依赖、TFM 全不同 |
| Native AOT | 官方示例可直接 `PublishAot` | `ReactorAot` 项目级开关 | ⚠️ 可构建 | 本仓需避开全局属性传给 netstandard 生成器（NETSDK1207） |

### 明确回答：现在能不能“同一份应用代码两边都能编”？

**不能。** 能同源的只有 Reactor 的组件/DSL/Hooks/`ReactorApp.Run` 这一层（Gallery 87/124 个差异文件可归一化为纯命名空间替换，25 个仅换行差异）。差的代码集中在三类：

1. **平台命名空间前缀**：`Microsoft.UI.Xaml[.Media]`、`Microsoft.UI.Text`、`Microsoft.UI.Composition`、`Microsoft.UI.Input`、`Microsoft.UI.Dispatching`。准确说法是：C# **有**命名空间/类型级别的 using 别名（`using X = A.B;` 合法），但别名名必须是一个**单个标识符**，不能把带点的 `Microsoft.UI.Xaml` 名字本身重定向；因此全限定写法、`x:Name` 生成的字段类型、按字符串反射取类型名、扩展方法都无法用别名覆盖。简单名类型的桥接已由 `MigrationBridge/Usings.cs` 承担（13 条），剩余部分仍需逐文件改 using/全限定名（机械可自动化）。
2. **WinUI 3 独有 API**：`AppWindow`、`AppInstance`、`ActivationRegistrationManager`、`DisplayArea`、`OverlappedPresenter`、`InputNonClientPointerSource` 等。本仓用 UWP 等价物桥接或自实现，源码形态必然分叉。
3. **同名不同类型/行为的兼容层**：句柄类（`Border` 等）、静态枚举镜像、`Microsoft.UI.Colors` 转发、`TitleBar : Grid`、自包含 `ItemsView` 系列、静态 `ScrollViewer`、`AppWindow` 缺失。这些不是机械改名能消除的。

**最小对齐方案（未实施，需批准后再动）：**

- 保持“Reactor 组件层同源”不动；
- 把平台差异抽到**每平台一个薄文件**：`PlatformNamespaces`（using 改写由构建生成或源生成器统一注入，不再逐文件改）、`PlatformEntry`（`AppInstance`/协议注册 vs UWP 单实例）、`PlatformWindow`（`AppWindow` vs UWP 桥接）；
- 不新增 shim；逐步把 shim 换成“官方类型 + 平台别名”，最终让消费方只保留一个 `PlatformEntry.cs` 的差异。
- 仅靠 csproj/清单**不可能**做到零改动同源，因为命名空间前缀无法在项目层重定向。

### 迁移陷阱（同名不同行为/类型，必须单列）

| 陷阱 | 为什么危险 | 典型失败形态 |
|---|---|---|
| `Microsoft.UI.Xaml.Controls.Border` 是句柄，不是 `UIElement`/真控件 | 同一份代码在官方拿到真控件，在本仓拿到包装对象 | `el as Border` 返回 null（`as` 不走用户定义转换）；`Border b = new Border()` 编译失败（构造私有）；把句柄塞进 `UIElement` 参数编译失败；官方成员（`Transitions`、`BackgroundSizing` 等）不存在 |
| `Microsoft.UI.Xaml.Controls.AutoSuggestBox`/`SymbolIcon` 同样是句柄 | 同上；句柄成员是子集 | `is AutoSuggestBox` 在官方为 true，本仓为 false；`QueryIcon` 等属性通过句柄转发，子控件生命周期不同 |
| `Microsoft.UI.Xaml.Controls.ScrollViewer` 是 `static class` | 官方是真控件 | `new ScrollViewer()`、`ScrollViewer sv;`、`sv = sender as ScrollViewer` 编译失败 |
| `Orientation`/`ScrollMode`/`ScrollBarVisibility`/`SplitViewDisplayMode`/`ListViewSelectionMode`/`CalendarViewSelectionMode`/`PasswordRevealMode` 是静态类 | 官方是 enum | `Orientation o = Orientation.Vertical;` 编译失败；`case Orientation.Vertical:` 失败（非编译期常量）；`Enum.Parse(typeof(Orientation), ...)` 失败；`default(Orientation)` 失败 |
| `Microsoft.UI.Colors` 返回 `Windows.UI.Color` | 官方返回 `Microsoft.UI.Color` | `Microsoft.UI.Color c = Colors.Red;` 在本仓编译失败；存进 `List<Microsoft.UI.Color>` 失败 |
| `PipsPager.WrapMode` 枚举在本仓位于 `Windows.UI.Xaml.Controls` | 官方位于 `Microsoft.UI.Xaml.Controls` | 显式 `Microsoft.UI.Xaml.Controls.PipsPagerWrapMode` 引用编译失败 |
| `TitleBar` 本仓是 `Grid`，官方是 `Control` | 模板/视觉状态/`Control` 成员差异 | `TitleBar tb = new TitleBar(); tb.Template` 本仓失败；`Control` 基类类型判断失败 |
| `LinedFlowLayout` 本仓是 `StackLayout` 派生 | 官方是虚拟化行打包布局 | 可变宽项不换行、`LineSpacing` 语义近似；同一数据源布局结果不同 |
| `ItemsView` 系列本仓是 `ScrollView + ItemsRepeater` 复刻 | 官方是原生虚拟化控件 | 选择/焦点/动画/可访问性行为不同；显式类型引用命名空间不同 |
| `ReactorWindow.AppWindow` 官方存在、本仓不存在 | 反向迁移直接编译失败 | `window.AppWindow.Move(...)` 在本仓无法编译 |
| `NativeWindow` / `ReactorApp.UIDispatcher` 同名不同类型 | 反向迁移类型推断可能“看似通过”但接口不匹配 | 显式声明类型时失败；`var` 写法会把 UWP 类型带入后续调用 |
| 类型别名 `Page` | 本仓 `Page` 指 `Windows.UI.Xaml.Controls.Page` | 官方语义是 `Microsoft.UI.Xaml.Controls.Page`；`typeof(Page)` 在两边得到不同类型；完全限定 `Microsoft.UI.Xaml.Controls.Page` 在本仓不可用 |

相关旧登记：B-016（Border/TextBlock/AutoSuggestBox/SymbolIcon/ScrollViewer 镜像）、B-017（ItemsWrapGrid）、B-018（GridViewItem 样式类型身份）、B-023（`ReactorWindow.AppWindow`）。本节的矩阵与陷阱清单是这些登记的双向汇总，不新增 shim。

### 必要改动清单（本轮）

- 已完成：Gallery/Reactor csproj 的 AOT 开关与 `GlobalPropertiesToRemove`（见“AOT 构建开关”），默认构建行为不变。
- 未实施、需批准：上述“最小对齐方案”（`PlatformNamespaces`/`PlatformEntry`/`PlatformWindow` 抽层）、任何新增 shim、任何 AOT 相关公开 API 调整。按用户约束，本轮停在此处。

---

## 2026-11-08 行为审计：本仓 vs WinUI 2 / 官方 UWP 入口

审计口径：对照 `microsoft-ui-xaml` `release/2.8` 源码、本机 WinUI 2.8.7 运行结果、以及本仓实现；只读为主，实测探针在临时目录完成并已清理。

分类：①机制不同、可观察行为相同；②可观察行为不同；③无法对照（缺证据）。

### A. 主题资源层

| 条目 | WinUI 2 行为 | 本仓行为 | 分类 | 调用方可见的边界/触发条件 | 依据 |
|---|---|---|---|---|---|
| 三套 ThemeDictionaries 的内容 | `Common_themeresources_any.xaml` 内 `Default`/`Light`/`HighContrast` 各自声明 Brush；Brush 的 `Color` 在字典内用 `{StaticResource ColorKey}` 或 `{ThemeResource SystemAccentColor*}` | `WinUI2ThemeOverrides.xaml` 以 4376 个 `x:Key` 复制同三套字典；生成期把字典内 `StaticResource` 别名链解析成同主题字面 Color，只保留 `SystemAccentColor*`/`SystemColor*` 等 `ThemeResource` | ① | 视觉结果一致；但 `Application.Resources` 多出一份 merged dictionary，`TryGetValue`/枚举 `ThemeDictionaries` 能看到本仓的键与字面值；依赖 Brush 实例身份的代码（比较引用、往 `ConditionalWeakTable` 里以 Brush 为键）会拿到不同实例 | `WinUI2ThemeResources.cs` `Install()`；`WinUI2ThemeOverrides.xaml` 头注释；官方文件 37-40/145-148/294-297/402-405/554-557 行 |
| 每主题 Brush 实例身份 | 每个主题字典各有一份 Brush；切主题时 XAML 运行时换字典，控件拿到另一实例 | 本仓每个主题也是独立字典、独立 Brush 实例；但字面 Color 使实例与官方不是同一对象 | ① | 只比较颜色值/类型时看不出；`ReferenceEquals`、`==`（Brush 未重写相等）、把 Brush 当缓存键、序列化资源值（字面 Color vs `{StaticResource}` 表达式）会看出 | 同上；`ThemeRef` 缓存键 `(key,theme)` |
| `{ThemeResource}` 解析时序 | 运行时绑定，主题切换时由 XAML 同步重算 | Reactor 自管 `ThemeRef`：`(key,theme)→Brush` 缓存，根元素 `ActualThemeChanged` 时清缓存并 `RequestRender()`，下一渲染帧才重算 | ②（时序） | 主题切换的同一 tick 内读取依赖 `ThemeRef` 的属性/截图，会看到旧值；官方 `{ThemeResource}` 在事件送达时通常已重算 | `Theme.cs` `ResolveForTheme`/`InvalidateResolutionCache`；`ReactorHost.cs` `AttachThemeListener`/`OnActualThemeChanged` |
| 高对比度 | `HighContrast` 字典用 `SystemColorWindowTextColor` 等系统色；HC 切换由平台驱动，所有控件即时响应 | 覆盖字典的 HC 分支同样写 `{ThemeResource SystemColor*}`；但 `ThemeRef` 只处理 `Default`/`Light`/`Dark`，HC 下走 `Default` 回退 | ② | HC 打开时，平台控件（走 ThemeDictionaries）正确；Reactor 用 `ThemeRef` 解析的属性会拿到 Default 颜色，可能低于 HC 对比度要求 | `Theme.cs` `ResolveForThemeUncached`（只查主题名→`Default`）；`WinUI2ThemeOverrides.xaml` HC 段 |
| `RequestedTheme` 子树继承 | `FrameworkElement.RequestedTheme` 在子树内覆盖；该子树内 `{ThemeResource}` 按该主题解析 | `GetEffectiveThemeName` 先看自身 `RequestedTheme`、再走视觉树祖先、再 `ActualTheme`、再 `Application.RequestedTheme`；解析结果进 `ThemeRef` 缓存 | ①（首次解析）；②（运行期改子树主题） | 首次挂载一致；运行期对某子树改 `RequestedTheme`，本仓没有对应的缓存失效监听，直到下一次因其他原因重渲染才更新 | `Theme.cs` `GetEffectiveThemeName`；`ReactorHost.cs` 仅订阅根元素 |
| 资源查找 `TryGetValue` | 标准 `ResourceDictionary` 查找：本地条目 → merged dictionaries → 父作用域 | `ResourceLookup.TryFind` 用 `TryGetValue`（与平台一致）；`ThemeRef` 另用 `TryFindOwnEntry` 遍历字典自身条目，规避 UWP 主题子字典 `TryGetValue` 回退父作用域的问题 | ① | 消费方用 `TryGetValue` 查一个只存在于平台主题子字典的键，可能因 UWP 回退语义命中父作用域；本仓 `TryFindOwnEntry` 只服务内部 `ThemeRef`，不改变消费方看到的平台行为 | `ResourceLookup.cs` L57-L103；`Theme.cs` `TryResolveFromThemeDictionaries` 注释 |
| 角色别名层（12 `SubtleButton*` + 8 `ReactorTitleBarButton*`） | WinUI 2.8 没有这些键（属 WinUI 3 `Button_themeresources`/`TitleBar_themeresources`） | 通过 `SelfContainedNamedStyles.EnsureRegistered` 写入应用资源：按 `Default`/`Light`/`HighContrast` 从平台语义 Brush 回填，缺失时用字面回退 Brush | ②（新增键） | `Application.Resources` 能查到这些键；消费方若自带同名键，`EnsureRegistered` 只在 `SubtleButtonStyle` 已存在时整体跳过，别名仍可能被追加；键集合与官方 WinUI 2 不同 | `SelfContainedNamedStyles.cs` `SubtleAliases`/`TitleBarAliases`/`EnsureRegistered` |
| 命名按钮样式 | WinUI 2.8 无 `SubtleButtonStyle`/`TitleBar*ButtonStyle` | 用 WinUI 3 原版模板结构注册 3 个 `Style(typeof(Button))`；模板内嵌 `AnimatedIcon`，状态由 VSM + C# 兜底 | ②（新增类型） | `Resources["SubtleButtonStyle"]` 在本仓有值、在 WinUI 2 为缺失；消费方按 WinUI 3 名取样式会成功但视觉细节可能与 WinUI 3 不同（动画源/状态驱动由本仓兜底） | 同上；`AttemptsKey`/`VariantKey` 诊断键 |
| `WinUI3StyleIdentity` | WinUI 2 要求 `Style.TargetType` 是平台原生类型（有 CClassInfo）；CLR 镜像类型不能用于 UWP XAML | 把 CLR 镜像 Style 的 `TargetType` 规范化为平台真类型（GridViewItem/ListViewItem/ComboBoxItem/FlipViewItem/ListBoxItem），`BasedOn` 最多追 8 层 | ① | 应用样式结果一致；反射读 `Style.TargetType` 得到平台类型而非源码里写的镜像类型；`BasedOn` 超过 8 层不再规范化，可能抛原生校验错误 | `WinUI3StyleIdentity.cs` `Normalize`/`MaxBasedOnDepth` |
| `PopupTheme` | WinUI 2 的 Flyout 主题继承宿主；跨 `Popup` 边界时不一定带过去（官方 issue #6577 记录的差异） | Flyout/MenuFlyout 打开时把 `target.ActualTheme` 写到内容根 `RequestedTheme`；`ContentDialog` 走 V1 协议 | ①/② | 与官方 WinUI 3 对齐；与 WinUI 2 原生 Flyout 相比，跨 Popup 的主题继承更“强制”，消费方若依赖原生继承差异可观察到 | `PopupTheme.cs` |

### B. `WinUI3Shims` 逐项

| 条目 | WinUI 2 行为 | 本仓行为 | 分类 | 调用方可见的边界/触发条件 | 依据 |
|---|---|---|---|---|---|
| `Border` | WinUI 2 的真实控件是 `Windows.UI.Xaml.Controls.Border`（`FrameworkElement`，可进树） | `Microsoft.UI.Xaml.Controls.Border` 是 sealed 句柄，内部持有平台 Border，只转发 `BorderBrush`/`BorderThickness`/`CornerRadius`/`Child`/`Background`/`Padding`/`Margin` 等子集；有从平台 Border 的显式转换 | ② | `border is UIElement`/`as FrameworkElement` 为 false；`new Border()` 不可用（ctor 私有）；`VisualTreeHelper` 直接传句柄会经隐式/显式转换落到平台元素，但存进 `object`/`UIElement` 变量后失效；`FindName` 返回平台元素，不能转成句柄；`Transitions`/`BackgroundSizing` 等官方成员不存在 | `Microsoft.UI.Xaml.Controls.CompatControls.cs` L60-L120 |
| `SymbolIcon` | WinUI 2 真实控件是 `Windows.UI.Xaml.Controls.SymbolIcon`（`IconElement`） | 句柄，暴露子集并转发到平台控件 | ② | 同上；`is SymbolIcon`、`FindName`、样式/模板、命中测试都按平台元素而非句柄 | 同上文件后半 |
| `AutoSuggestBox` | WinUI 2 真实控件是 `Windows.UI.Xaml.Controls.AutoSuggestBox`（`Control`） | 句柄，暴露子集；平台控件仍是真实的 `Windows.UI.Xaml.Controls.AutoSuggestBox` | ② | 同上；`sender as AutoSuggestBox` 在事件回调里为 null（sender 是平台控件）；`ItemsSource`/事件若句柄未转发则不可用 | 同上；文件头注释 L22-L30 |
| `ScrollViewer` | WinUI 2 的真实控件是 `Windows.UI.Xaml.Controls.ScrollViewer`；`Microsoft.UI.Xaml.Controls.ScrollViewer` 不存在 | `Microsoft.UI.Xaml.Controls.ScrollViewer` 是 `static class`，只转发 `Set*Scroll*` 附加属性方法 | ② | `new ScrollViewer()`、`ScrollViewer sv;`、`sender as ScrollViewer`、`ScrollViewer.Get*`（若未实现 getter）都编译失败；只能写附加属性 | 同上 L27-L28 |
| 8 个枚举镜像 + `PlacementMode` | 平台 enum（`Windows.UI.Xaml.Controls.*`） | `static class`，字段是平台 enum 常量（`public static readonly`） | ② | `var o = Orientation.Vertical` 可用且类型是平台 enum；`Orientation o;`、`default(Orientation)`、`Enum.Parse(typeof(Orientation))`、`case Orientation.Vertical:`、`is Orientation` 全部失败；反射看到的类型名不同 | `Microsoft.UI.Xaml.Controls.CompatEnums.cs`、`Primitives.CompatEnums.cs` |
| `Microsoft.UI.Colors` | WinUI 2 只有 `Windows.UI.Colors`，返回 `Windows.UI.Color`；WinUI 3 的 `Microsoft.UI.Colors` 返回 `Microsoft.UI.Color` | 转发到 `Windows.UI.Colors`，返回 `Windows.UI.Color` | ②（类型身份） | `var c = Colors.Red` 可用且值与官方一致；显式声明 `Microsoft.UI.Color` 在本仓不存在；把颜色存进 `Microsoft.UI.Color` 容器/互操作边界会失败 | `Microsoft.UI.Colors.cs` |
| `PipsPagerWrapMode` | WinUI 2 的枚举位于 `Windows.UI.Xaml.Controls` | 同样放在 `Windows.UI.Xaml.Controls`，不提供 `Microsoft.UI.Xaml.Controls` 版本 | ② | 官方代码写 `Microsoft.UI.Xaml.Controls.PipsPagerWrapMode` 在本仓编译失败；值本身相同 | `PipsPagerWrapMode.cs` |
| `TitleBar` | WinUI 2 没有 `Microsoft.UI.Xaml.Controls.TitleBar`；官方 WinUI 3 的 `TitleBar : Control` | 本仓是 `Grid` 派生的自绘标题栏（按钮/拖拽区/图标），不是 `Control` | ② | `TitleBar is Control` false；`Template`/`OnApplyTemplate`/`ControlTemplate` 不适用；样式/模板应用、`VisualTreeHelper` 子层级、自动化 peer、`ExtendsContentIntoTitleBar` 等 Control 语义不同 | `TitleBar.cs` 类声明；陷阱表 |
| `ItemsView` / `ItemContainer` / `SelectorBar` / `AnnotatedScrollBar` / `LinedFlowLayout` | 官方是原生虚拟化/选择/焦点/动画/无障碍控件（WinUI 3） | 自包含复刻：`ScrollViewer + ItemsRepeater` / `Grid` / `Grid + StackPanel` / `StackLayout` 派生 | ② | 显式类型可用但行为不同：选择 API、键盘/焦点、项回收、动画、AutomationPeer、`LinedFlowLayout` 不按行打包（可变宽项不换行） | 各文件类声明与注释 |
| `Microsoft.UI.Xaml.Media.AcrylicBrush`/`RadialGradientBrush` | WinUI 2 在 `Microsoft.UI.Xaml.Media` 真实存在 | 本仓直接使用 WinUI 2 类型，不另造 | ① | 无差异（这是 WinUI 2 原生能力） | 官方 WinUI 2 文档/源码 |

### C. 入口、清单与生命周期（官方 UWP 模板 vs 本仓）

实测探针：临时工程 `$env:TEMP\EntryProbe\UwpApp`（从提交 `65fa0a7` 取官方模板，`App.xaml` 挂 `XamlControlsResources`，App 构造函数与 `OnLaunched` 各读一次 `Application.Current.Resources`）。VS MSBuild 构建、松散注册、激活；日志取自 `LocalState\entryprobe.log`：

```
CTOR_BEGIN
CTOR_PRE_INIT_RESOURCES EX COMException hr=0x8000FFFF
CTOR_AFTER_INITIALIZE_COMPONENT
CTOR_POST_INIT_RESOURCES EX COMException hr=0x8000FFFF
CTOR_POST_INIT_TEXTFILL EX COMException hr=0x8000FFFF
ONLAUNCHED_BEGIN prelaunch=False
ONLAUNCHED_RESOURCES OK count=0 textFill=Windows.UI.Xaml.Media.SolidColorBrush
ONLAUNCHED_ACTIVATED
```

| 条目 | WinUI 2/官方模板行为 | 本仓行为 | 分类 | 调用方可见的边界/触发条件 | 依据 |
|---|---|---|---|---|---|
| 入口形态 | 官方 `App.g.i.cs` 生成 `public static class Program { static void Main(string[]) { Application.Start(p => { var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()); SynchronizationContext.SetSynchronizationContext(context); new App(); }); } }` | 顶级语句 + `ReactorApp.Run(...)`；`Run` 内同样 `Application.Start(_ => { var context = new DispatcherQueueSynchronizationContext(...); SetSynchronizationContext(context); new ReactorApplication(); })` | ① | 逐句同构（类名/入口函数名不同）；消费方代码看不到差异 | `ReactorApp.cs` L728-L739；`git show 65fa0a7:UwpApp/obj/.../App.g.i.cs` |
| 清单 `EntryPoint` | 模板写 `EntryPoint="<Namespace>.App"`（真实 public 类型） | 写 `EntryPoint="Program"`（顶级语句合成类，global 命名空间、internal） | ①（运行时）；②（工具/合规） | 激活不解析该字段：实测把值改成任意字符串（乃至不存在的类型）仍 `hr=0x00000000`；会被读取的场景是清单检查、应用合规/认证工具、按名反射找入口的工具。应用代码本身观察不到 | 本仓 `Package.appxmanifest`；ADAPTATION-LOG 上节“入口形态”实测记录 |
| 构造期读应用资源 | 构造期（`InitializeComponent` 前后）读 `Application.Current.Resources` 均抛 `COMException 0x8000FFFF (E_UNEXPECTED)`；`OnLaunched` 时可读（`Resources.Count` 为 0，因为只数本地条目；`TextFillColorPrimaryBrush` 经 merged dictionaries 可解析） | 构造期与 `Application.Start` 回调内同样抛 `0x8000FFFF`，随后可能 `0xc000027b`；`DispatcherQueue.TryEnqueue` 引导在 `OnLaunched` 前完成 | ① | 两边在构造函数里读都失败——“官方能读、本仓不能”不成立；差别只在可用时刻：官方 App.xaml 由 XAML 框架在 ctor 返回后、首个 `DispatcherQueue` 回调前物化（`InitializeComponent` 本身不含 `LoadComponent`），本仓在同一窗口排队引导；消费方没有 API 能在这段窗口里观察（`Application.Current.Resources` 在两边同样坏） | 上述探针日志；`ReactorApp.cs` L1707-L1762 注释（2026-11-08 实测） |
| 资源就绪相对 `OnLaunched` | XAML 框架在 ctor 返回后、首个 `DispatcherQueue` 回调前物化 `App.xbf`，`OnLaunched` 时已就绪 | 队列回调排在 `Application.Start` 回调之后、`OnLaunched` 之前；`StartPrimaryUi` 另有同步兜底 | ① | 消费方在 `OnLaunched` 或启动回调里第一次读资源，两边都成功；在构造期读，两边都失败 | 探针顺序 `CTOR_ENQUEUED → QUEUE_BEGIN → QUEUE_END → ONLAUNCHED`（`ReactorApp.cs` L1726-L1730） |
| `PrelaunchActivated` | 官方模板 `if (e.PrelaunchActivated == false) { Navigate; Activate; }` | `OnLaunched` 首行 `if (args.PrelaunchActivated) return;`，不建窗、不置启动标记，等真正启动再来 | ① | 预启动阶段两边都不显示窗口、不激活；消费方观察不到差异 | `ReactorApp.cs` L1850-L1858 |
| `Activate` 顺序 | 建 Frame → 导航 → `Window.Current.Activate()` | 资源兜底 → 启动回调 → 开窗/挂载 → `MountAndActivate`（激活发生在窗口内容挂载之后，同一 `OnLaunched` 内） | ① | 激活都发生在首帧内容就绪之后；消费方若在 `OnLaunched` 里同步检查 `Window.Current.Visible`，两边时序一致 | `ReactorApp.cs` `StartPrimaryUi`；`MountAndActivate` |
| 生命周期事件订阅 | 官方模板只订阅 `Suspending` | 额外订阅 `Resuming`/`EnteredBackground`/`LeavingBackground`，并转发给 Reactor 的事件 | ①（新增转发） | 消费方多拿到几个事件；不改变官方事件本身的触发时机 | `ReactorApp.cs` L1755-L1758 |

### D. 高频控件默认值/模板抽查

| 控件/资源 | WinUI 2 | 本仓 | 分类 | 边界 | 依据 |
|---|---|---|---|---|---|
| `TextFillColorPrimary` | Default `#FFFFFF`，Light `#E4000000` | 覆盖字典同值 | ① | 直接查资源值/渲染颜色一致；若用 `{StaticResource}` 引用该键，本仓得到字面 Color 生成的 Brush 实例 | 官方 `Common_themeresources_any.xaml`；本仓覆盖字典 |
| `AccentFillColorDefaultBrush` | Default `{ThemeResource SystemAccentColorLight2}`，Light `{ThemeResource SystemAccentColorDark1}` | 同 | ① | 跟随系统强调色变化；两边都走 ThemeResource | 同上 |
| 控件模板 | 由平台 `XamlControlsResources` 提供（本仓不替换模板） | 同样来自平台；只覆盖资源键与 3 个自定义 Button 样式 | ① | 默认模板/视觉状态一致；被覆盖的资源键会改变用到它们的模板颜色 | `ReactorApp.cs` `BootstrapWinUi2Resources` 只合并字典；`SelfContainedNamedStyles` 只加 3 个样式 |

### E. 回归清单（本仓引入，不是 UWP 平台限制）

1. **`ThemeRef` 不处理高对比度**：HC 下回退 `Default`，使用 `ThemeRef` 的属性会低于系统对比度。修复方向：`ResolveForThemeUncached` 先查 `"HighContrast"`，再按平台 `Application.HighContrast` 状态选择；或在 HC 变化时清缓存。
2. **子树 `RequestedTheme` 运行期变更不失效缓存**：`ThemeRef` 缓存不会因为某子树改主题而清空。修复方向：监听需要主题的元素 `ActualThemeChanged`（不只根），或把主题名参与每次解析而不缓存。
3. **主题切换晚一帧**：`ActualThemeChanged` → 清缓存 → `RequestRender()` 异步重渲染。官方 `{ThemeResource}` 同步重算。修复方向：主题事件里同步重算已挂载元素的 `ThemeRef` 值，再请求渲染。
4. **`EntryPoint="Program"` 与清单/工具链**：运行时无影响，但合规/认证工具可能要求真实 public 类型；修复方向：启用已有的显式生成 `Program` 形态（`Reactor.UwpEntry.targets`），或把 `EntryPoint` 改成真实类型。
5. **资源键集合多出 4376 + 别名键**：不是错误，但会让“枚举/比较 `Application.Resources`”的消费方看到不同集合；若目标是“完全不可见”，需要改为不合并到 `Application.Resources` 而走内部查找（代价是 `{ThemeResource}`/平台控件拿不到）。

### F. 判断：若目标是“调用方看不出差别”

- **必须改**：① `ThemeRef` HC 回退；② 主题切换同步性；③ 子树 `RequestedTheme` 失效。这三项会让同一段代码在主题/高对比度场景下产生可见差异。
- **可以接受（但有边界）**：静态枚举镜像、`Microsoft.UI.Colors` 返回 `Windows.UI.Color`、`ScrollViewer` 静态类、资源键新增——只要消费方按“值/调用”使用，不按“类型身份/反射/枚举”使用。
- **无法在不改消费方代码的前提下消除**：`Border`/`SymbolIcon`/`AutoSuggestBox` 句柄、`TitleBar : Grid`、`ItemsView` 系列复刻。它们的差异来自“WinUI 3 类型在 WinUI 2 不存在”，要真正一致只能让消费方改用平台类型名（`Windows.UI.Xaml.Controls.*`）或整个应用改用 WinAppSDK；本仓无法同时提供“同名 + 同类型”。
- **入口层**：形态、时序、`PrelaunchActivated`、`Activate` 顺序与官方模板同构；唯一差异是清单 `EntryPoint` 字符串与资源键集合，运行时不可观察（实测任意 `EntryPoint` 均可激活）。

---

## 2026-11-09 入口对齐实验：构造期访问 Application.Resources

**背景**：要求“在 `ReactorApplication` 构造函数里访问 `Application.Resources` / `XamlControlsResources` 与官方 UWP 模板一致——读得到、不抛异常、不崩进程”。

### 实验 1：官方 UWP XAML 模板（真实 XAML 编译）

- 工程来自 VS 自带模板 `Windows_UAP_NET_BlankXamlApplication`（SDK-style + `UseUwp`），`App.xaml` 的 `Application.Resources` 放 `XamlControlsResources`，`App` 构造函数中 `InitializeComponent()` 之后读取 `Resources`。
- 构建：`dotnet build` **失败**（`CS5001` 无 `Main`、`CS0103` 无 `InitializeComponent`）——确认 .NET SDK 的 `dotnet build` 不运行 UWP XAML 编译器；必须用 VS MSBuild（`...\MSBuild\Current\Bin\MSBuild.exe`）才能生成 `.g.i.cs`/XBF。
- VS MSBuild 构建成功，松散注册后激活 `hr=0x00000000`，进程存活，崩溃事件 0。实测日志：
  ```
  E1 ctor enter
  E2 InitializeComponent ok
  E3X Resources System.Runtime.InteropServices.COMException hr=0x8000FFFF
  E5X Application.Current.Resources ... hr=0x8000FFFF
  L1 OnLaunched
  L2 Resources count=669
  L3 activated
  ```
- **结论：官方模板在 App 构造函数里读 `Application.Resources` 同样抛 `0x8000FFFF`。** 反编译 `CSharpAppPass1.cs` 确认：Application 模板生成的 `InitializeComponent` 只有 `_contentLoaded` 守卫与 DEBUG 钩子，**不含 `LoadComponent`**；`App.xbf` 由 XAML 框架在 ctor 返回后、首个 `DispatcherQueue` 回调前物化（实测 ctor 内 `TryEnqueue` 回调里资源已就绪，且早于 `ONLAUNCHED_BEGIN`）。该属性在 `Application.Start` 回调（含 App 构造与 `ReactorApplication` 构造）期间不可用，首个可用点是 `OnLaunched`。这不是本仓入口形态的差异。

### 实验 2：不引入 XAML 编译的两条替代路径（本仓内探针）

在 `ReactorApplication` 构造函数中依次尝试：

1. `XamlReader.Load("<ResourceDictionary .../>")`：成功（返回空字典），随后读 `Application.Resources` 仍 `0x8000FFFF`。
2. `Resources = new ResourceDictionary()`（只写后读）：**setter 本身**也抛 `0x8000FFFF`。

两条路径均无法让构造期资源可读；进程可捕获异常继续启动，但属性不可用。

### 结论与影响

- “构造期读得到”在 UWP 上不可实现，官方模板行为一致；因此 `ApplicationDefinition` + `.g.i.cs` 的 XAML 编译形态**对本目标没有帮助**，且会给构建引入 VS MSBuild 依赖（`dotnet build` 不可用）。按用户要求，未实施该改造。
- 本仓现状相对官方并非“延后得更晚”：官方在构造期根本没有资源；本仓用 `DispatcherQueue.TryEnqueue` 在 `OnLaunched` 之前完成合并，已比官方更早。
- 消费方零样板保持不变；`xaml-free` 构建边界不变。
- 待用户确认新的验收标准（建议：以 `OnLaunched` 第一行为可读点，且库在 `OnLaunched` 前完成合并）。

## 2026-11-09 WinUI 3 独有控件盘点、搬运顺序与 WrapPanel 试点

### 0. 基线与判据

- WinUI 3 官方镜像：`C:\Users\gold\source\repos\参考仓库\microsoft-ui-xaml-winui3`，`main` @ `54d01b80dabf2b9818c3e6b85eed818fe827e4ee`。
- WinUI 2 官方镜像：`...\microsoft-ui-xaml-winui2`，`release/2.8` @ `771c6af668646e9df50a7c9c6d31710d5e8d3f5f`。
- **可用性判据以 2.8.7 NuGet 投影为准**：`docs/Migration/compile/mux-2.8.7-types.txt`（本仓实际引用的 `Microsoft.UI.Xaml 2.8.7` winmd 类型快照）。`release/2.8` 分支 HEAD 含未随 2.8.7 发布的 `TitleBar` 源码，不能作为“WinUI 2 已有”的依据。
- **“搬源码”的准确含义**：官方控件是 C++/IDL/XAML 实现，不能作为二进制引用。搬运 = 按官方文件与方法结构逐段翻译为 C#，文件头记录官方路径 + commit；`*.xaml` 模板因本工程 xaml-free 不能搬，只能程序化重建或自绘。这是与“复制官方 .cs”不同的成本来源。

### A. 清单 A —— WinUI 3 独有 / WinUI 2 缺失控件

| 控件/类型 | 2.8.7 有无 | 本仓状态 | 差异 | 搬运判断 |
|---|---|---|---|---|
| `WrapPanel`（`WrapPanelItemsStretch`） | 无 | **已搬（本次试点）** | 无行为差异；仅命名空间、预览标记、DP 注册方式不同 | **直接搬源码**（官方 ~160 行 C++，零 WinUI 3 独有 API） |
| `ItemsView`（+2 枚举/2 args） | 无 | 已搬（`WinUI3Shims/ItemsView.cs`，`ScrollViewer`+`ItemsRepeater`） | 无 item transition/增量加载；`Extended` 等同 `Multiple`（无 Shift 范围）；`ScrollView` 属性暴露的是 `ScrollViewer` | 已搬；剩余为行为补全 |
| `ItemContainer` | 无 | 已搬（`Grid` 自绘） | 无官方模板/视觉状态/动画；`Grid` 基类而非 `Control` | 必须换 API（模板→自绘） |
| `SelectorBar`（+`SelectorBarItem`/args） | 无 | 已搬（`Grid` 自绘） | 无官方模板动画与部分键盘行为 | 已搬；剩余为行为补全 |
| `AnnotatedScrollBar`（+Label/args） | 无 | 已搬（`Grid`+`StackPanel` 自绘） | **无与滚动容器的双向同步**、无 detail label 浮层、无平滑滚动 | 必须换 API（`ScrollController`→`ScrollViewer` 事件） |
| `LinedFlowLayout` | 无 | 部分搬（派生 `StackLayout`） | **无行打包**、无 aspect-ratio、无按行虚拟化 | **直接搬算法**（官方 8.1k 行），去掉 `ItemCollectionTransitionProvider` |
| `TitleBar`（+`TitleBarTemplateSettings`） | 无（release/2.8 有源码但未发布） | 已搬（`Grid` 自绘） | 无模板、无系统标题按钮集成、高度计算与官方不同 | 必须换 API（窗口标题栏子系统） |
| `FlowLayout` | 无（WinUI 3 `MUX_PREVIEW`） | 未搬 | 依赖 `VirtualizingLayout`（WinUI 2 已具备）；依赖 `ItemCollectionTransitionProvider`（WinUI 3 独有） | **直接搬算法**（~1.9k 行），去掉 transition |
| `PipsPager.WrapMode` | 控件有，属性无 | 仅枚举 shim（`PipsPagerWrapMode.cs`） | 底层仍是 WinUI 2 `PipsPager`，无法真正换行 | 必须换 API（重写 PipsPager 或自绘分页器） |
| `InfoBar.Opened` / `TeachingTip.Opened` | 无对应 args/事件 | 未搬 | 控件来自 WinUI 2，事件不存在 | 必须换 API（自绘控件） |
| `SystemBackdropElement` | 无 | 未搬 | UWP 无 `SystemBackdrop`/`MicaController`/`DesktopAcrylicController`；`AcrylicBrush` 语义不同 | **不适用**（平台无法实现），只能近似 |
| `TableView` 族 | 无 | 未搬 | 依赖 `LinedFlowLayout`/`ItemContainer`/内部 `SortIndicator`/`ResizeGripper`/adapters；镜像 184 文件 ~3.4 MB | **BLOCKED**（地基不具备） |
| `Charts` | 无 | 未搬 | 镜像 `controls/dev/Charts` 下无实现文件，证据不足 | **UNVERIFIED** |
| `MicaBackdrop` / `DesktopAcrylicBackdrop` | 无 | 未搬 | UWP 只有 `AcrylicBrush`，无 `SystemBackdrop` 基类 | 不适用 |
| `InkCanvas` / `InkToolbar` / `MapControl` | UWP 平台已有 | 已有（`Windows.UI.Xaml.Controls` / `.Maps`） | WinUI 3 只是同源重宿 | 不适用（无需搬） |

### B. 清单 B —— WinUI 2 / 官方 Reactor 控件覆盖

结论先行：**官方 Reactor 的公开控件面在本仓是 100% 同名覆盖**（`Dsl.cs` 174 个工厂方法、67 处控件描述符引用全部编译通过），不存在“官方有、本仓整块缺失”的元素。真实差异只有两类：底层控件被替换/降级，以及自包含 shim 的行为不完整。

| 类别 | 控件 | 本仓状态 |
|---|---|---|
| 真实 WinUI 2 控件 | `AnimatedIcon`、`AnimatedVisualPlayer`、`BreadcrumbBar`、`ColorPicker`、`Expander`、`InfoBadge`、`InfoBar`、`NavigationView`、`NumberBox`、`ParallaxView`、`PersonPicture`、`PipsPager`、`RadioButtons`、`RatingControl`、`RefreshContainer`、`SwipeControl`、`TabView`、`TeachingTip`、`TreeView`、`WebView2`、`ItemsRepeater`、`MenuBar`/`SplitButton`/`DropDownButton`/`ToggleSplitButton`、`CommandBarFlyout` | 直通真实控件，属性/事件由官方包装层驱动 |
| 真实 UWP 平台控件 | `Button`/`TextBox`/`ComboBox`/`ListView`/`Pivot`/`CalendarView`/`MediaPlayerElement`/`VariableSizedWrapGrid` 等 ~50 种 | 直通平台控件 |
| 自包含 shim | `ItemsView`、`ItemContainer`、`SelectorBar`、`AnnotatedScrollBar`、`TitleBar`、`LinedFlowLayout`、`PipsPagerWrapMode` | 行为见清单 A |
| 句柄/静态转发（不是控件实现） | `Border`、`SymbolIcon`、`AutoSuggestBox`（`as` 句柄别名）；`ScrollViewer`（静态转发类） | 类型身份与官方不同，按值/调用使用无差异（见 2026-11-08 审计） |
| 降级/替换 | `ScrollView`→平台 `ScrollViewer`；`LinedFlowLayout`→`StackLayout`；`ItemsView.ScrollView` 返回 `ScrollViewer` | 已在 ADAPTATION-LOG 登记 |
| 官方与本仓均未暴露（可增补，非迁移缺口） | `TwoPaneView`、`PagerControl`、`SwipeItem`/`SwipeItems`、`NavigationViewItem`/`TabViewItem`/`TreeViewItem`、`CommandBarFlyoutCommandBar`、`MonochromaticOverlayPresenter`、`RecyclePool`/`SelectionModel` | 官方 Reactor 没有对应工厂；要加属于“新增能力”，不是“迁移遗漏” |

### C. 搬运顺序（收益 / 成本）

| 排序 | 条目 | 源码规模 | WinUI 3 独有 API | 新 shim | Composition/动画/新布局 | 结论 |
|---|---|---|---|---|---|---|
| 1 | `WrapPanel` | ~160 行 C++ | 0 | 否 | 无 | **直接搬源码**（已完成） |
| 2 | `FlowLayout` | ~1.9k 行 C++ | 低（`ItemCollectionTransitionProvider` 可去） | 否 | 依赖 `VirtualizingLayout`（WinUI 2 有） | 直接搬算法 |
| 3 | `LinedFlowLayout` 补全 | ~8.1k 行 C++ + args | 中（items info 事件） | 否 | 依赖 `VirtualizingLayoutContext`（有） | 直接搬算法，需分批 |
| 4 | `AnnotatedScrollBar` 补全 | 19 文件 ~106 KB | 中（`ScrollController`→`ScrollViewer`） | 否 | 平滑滚动动画需 Composition | 必须换 API |
| 5 | `ItemContainer` 补全 | 小 | 中（模板→自绘） | 否 | 视觉状态过渡 | 必须换 API |
| 6 | `PipsPager.WrapMode` | 中 | 高（需重写控件） | 否 | 无 | 必须换 API |
| 7 | `SystemBackdropElement` | 小 | 高（无 `SystemBackdrop`） | 需 | 是 | 不适用 |
| 8 | `TableView` | ~3.4 MB / 184 文件 | 极高 | 多个内部类型 | 是 | BLOCKED（先补 3/5 再说） |

### D. 试点结论

- **完成 1 个完整试点**：`src/Reactor/WinUI3Shims/WrapPanel.cs`，逐段翻译官方 `MeasureOverride`/`ArrangeOverride`/`UpdateRows` 与 `UvMeasure`/`UvRect`/`Row`；保留遍历顺序、Collapsed 跳过、最后一项拉伸逻辑。`dotnet build -c Debug` 与 `-c Release` 均为 0 警告 0 错误。
- **试点未闭环项（如实记录）**：未做运行期验证。Gallery 没有宿主任意 `FrameworkElement` 的示例入口，验证需要先决定是否给 Reactor 增加 `WrapPanelElement`（属新增公开 API，超出“搬运”范围）。本次只完成源码级搬运 + 双配置编译。
- **试点得到的两条成本结论**：
  1. “换 API”通常不是主要成本；主要成本是**C++/IDL → C# 的逐行翻译量**，以及**XAML 模板不能搬**（`Control` 派生控件的模板行为只能自绘）。
  2. 越靠后的控件越依赖 WinUI 3 独有的布局/过渡抽象（`ItemCollectionTransitionProvider`、`SystemBackdrop`），一旦依赖这些，就不是“小部分换 API”，而是重建地基。
- **下一步（待用户确认）**：① 是否为 `WrapPanel` 增加 Reactor 元素与 Gallery 示例以完成运行验证；② 按 C 表顺序继续 2（`FlowLayout`）与 3（`LinedFlowLayout`）；③ 是否接受 `SystemBackdropElement`/`TableView` 长期 BLOCKED。

## 2026-11-09 入口门禁：库内 Application 根 XAML（Nested）与目标 A 实测

**问题**：能否让库自带 `Application` 根 XAML（默认按 Page 编译 → `Application.LoadComponent(this, "ms-appx:///GateLib/ReactorApplication.xaml", ComponentResourceLocation.Nested)`），在构造函数里调用，使构造期资源可用（目标 B）？

**探针**：`artifacts/entry-gate`（临时工程，验证后删除）。`GateLib`（库）+ `GateProbe`（消费方，`ProbeApp : GateLib.ReactorApplication`，零样板）。VS MSBuild 构建，松散注册 + `IApplicationActivationManager` 激活。

### B 路线实测（构造期 `LoadComponent`）

| 步骤 | 观测 | 结果 |
|---|---|---|
| 构造期 `InitializeComponent()`（生成的 `.g.i.cs` 确认为 `Nested` 形态） | `COMException hr=0x8000FFFF` | 失败 |
| 构造期读 `Resources` | `COMException hr=0x8000FFFF` | 失败（与官方模板一致） |
| `OnLaunched` 读 `Resources.Count` | `0` | 库自带的 Application XAML 从未被框架物化 |
| `OnLaunched` 用同一 URI / `Nested` 重试 `LoadComponent` | `XamlParseException hr=0x802B000A` | 失败（差异说明见下） |
| 激活 / 进程 / 崩溃 | `hr=0x00000000`、进程存活、事件日志 0 | 不崩，但资源缺失 |

生成的代码（`GateLib/obj/.../ReactorApplication.g.i.cs`）与官方生成代码同形：

```
global::System.Uri resourceLocator = new global::System.Uri("ms-appx:///GateLib/ReactorApplication.xaml");
global::Windows.UI.Xaml.Application.LoadComponent(this, resourceLocator,
    global::Windows.UI.Xaml.Controls.Primitives.ComponentResourceLocation.Nested);
```

**关于“启动后重试”的差异（如实记录）**：另一路探针（`LibApp`，`x:Class` 与实例类型一致）报告同一 `LoadComponent` 换到 `OnLaunched` 成功；本探针在 `ProbeApp : GateLib.ReactorApplication` 这个派生实例上重试得到 `0x802B000A`。两者不冲突于“构造期失败”这一主结论；重试差异的候选原因是派生实例与 `x:Class` 不一致，本探针未继续拆分，不作为结论依据。

### C 路线实测（库内 `ResourceDictionary` XAML，运行时 `Source` 合并）

| 步骤 | 观测 | 结果 |
|---|---|---|
| 普通 `ResourceDictionary`（仅自定义 Brush）`Source=ms-appx:///GateLib/GatePlain.xaml` | 自定义键可解析 | 成功 |
| 同一字典内嵌 `<muxc:XamlControlsResources />` | `COMException hr=0x80004005` | 失败 |
| 程序化 `new XamlControlsResources()` 合并（先 `XamlControlsXamlMetaDataProvider.Initialize()`） | `SystemControlBackgroundAltHighBrush` 可解析 | 成功 |

结论：C 只有“用 XAML 承载自定义字典”这一半成立；主题字典不能写在 XAML 里，只能程序化构造。相对现状没有可测收益，且需要 VS MSBuild，故不实施。

### A 路线实测（现状形态，零样板）

同一探针切到现库机制：构造期只 `DispatcherQueue.GetForCurrentThread()?.TryEnqueue(Bootstrap)`，不读 `Resources`、不调 `InitializeComponent`。实测日志（激活 `hr=0x00000000`，崩溃 0）：

```
A1 ctor enter
A2 enqueued
M2 start callback
M3 ProbeApp created
Q1 bootstrap begin
Q2 provider initialized
Q3 mergedCount=1 hasSystemControlBrush=True
L1 OnLaunched
L2 mergedCount=1 hasSystemControlBrush=True
L3 activated
```

即：构造期资源不可用（若读则 `0x8000FFFF`）但进程不崩；队列回调在 `OnLaunched` 之前完成合并，`OnLaunched` 首行资源已可解析；消费方 `ProbeApp` 没有任何入口代码。

### 官方行为（反编译 + 探针，另一路结论）

- `CSharpAppPass1.cs` 显示：Application 模板生成的 `InitializeComponent` 只包含 `_contentLoaded` 守卫与 DEBUG 钩子，**不含 `LoadComponent`**。
- `App.xbf` 进 PRI（`Files/App.xbf`），由 XAML 框架在 ctor 返回后、首个 `DispatcherQueue` 回调前物化；实测 ctor 内 `TryEnqueue` 回调里资源已就绪，且早于 `ONLAUNCHED_BEGIN`。
- 因此“官方在构造期能读资源”不成立；目标 B 是超出官方的增强，且已被门禁证伪。

### 本轮结论

- 目标 B：**不可行**（构造期 `0x8000FFFF`）。不引入 VS MSBuild，不把 `src/Reactor` 改成 XAML 编译形态。
- 目标 C：**无收益**（主题字典不能写在 XAML 里；普通字典可写但不改变可用时机）。
- 保留现状（目标 A）：xaml-free + `DispatcherQueue.TryEnqueue` + `StartPrimaryUi` 同步兜底，执行窗口与官方物化 `App.xaml` 的窗口相同。
- 本轮**未修改** `src/Reactor` 任何入口代码；仅新增本探针与台账记录。`EntryPoint="Program"` vs `App` 按最小改动保持原样（实测两者都能激活，无行为后果）。

### 端到端验证（画廊，2026-11-09）

- `src/Reactor` Debug / Release：均为 0 警告 0 错误。
- `samples/ReactorGallery` Debug x64：0 错误（3 个既有警告，`MSB3277`/`CS8604`/`CS8619`，与本轮无关）。
- 松散注册 + `IApplicationActivationManager`：`hr=0x00000000`、pid=14908、进程存活且 `Responding=True`、崩溃事件 0、包状态 `Ok`。
- `startup.log`：`MAIN → RUN_BEGIN → THEME_APPLY reason=Start mode=System theme=Dark changed=True → THEME_RESOURCES loaded=Default:1718,Light:1283,HighContrast:1372 → TITLEBAR_LAYOUT ...`，首页渲染完成。
- 浅↔深切换与 `ActualThemeChanged` 次数沿用 2026-11-08 已验收结果；本轮未改主题代码，未重跑手动切换。

## 2026-11-09 入口改名 App：清单指向真实被实例化的类型

**动机**：`EntryPoint` 在本地激活路径不做类型解析（2026-11-08 用不存在的类型名也 `hr=0`），但 Store 认证或未来工具链可能校验。占位名 `Program` 属于“假元数据”，改为真实存在、且确实由 `Application.Start` 回调实例化的 `App`。

**改动（全部为加法，不破坏既有消费方）**：

- `src/Reactor/Hosting/ReactorApp.cs`：`StartApplication` 保留原签名并转发到新的 `StartApplication<TApp>() where TApp : ReactorApplication, new()`；新增 `Run<TRoot, TApp>(...)` 两个重载（平铺参数与 `WindowSpec`）。既有 `Run<TRoot>` / `Run<TRoot>(WindowSpec)` 的签名与行为不变，仍 `new ReactorApplication()`。
- `samples/ReactorGallery/App.cs`（新增）：global 命名空间 `public sealed class App : ReactorApplication`，构造函数写 `APP_CTOR type=<GetType().FullName>`。
- `samples/ReactorGallery/Program.cs`：`ReactorApp.Run<GalleryShell>(...)` → `ReactorApp.Run<GalleryShell, App>(...)`。
- `samples/ReactorGallery/Package.appxmanifest`：`EntryPoint="Program"` → `EntryPoint="App"`。

**为什么消费方多一行泛型实参**：不引入反射 / `DynamicDependency` 时，库无法在运行期“发现”消费方的 Application 子类；只能由消费方把类型作为泛型实参传入。`where TApp : ReactorApplication, new()` 在编译期生成 `newobj`，AOT 安全。消费方仍然：无 `App.xaml`、无自写 `Main`、无 `Application.Start`、不读 `Application.Resources`。

**实测（2026-11-09，松散注册 + `IApplicationActivationManager`）**：

- 激活 `hr=0x00000000`（pid=19228），包状态 `Ok`，崩溃事件 0。
- `startup.log`：`MAIN → RUN_BEGIN → APP_CTOR type=App → THEME_APPLY reason=Start mode=System theme=Dark changed=True → THEME_RESOURCES loaded=Default:1718,Light:1283,HighContrast:1372 → TITLEBAR ...`，首页渲染。
- `APP_CTOR type=App` 只可能由被实例化的 `App` 构造函数写下，证明运行期构造的就是清单指向的同一类型（不是仅“编译通过”）。
- 启动时序与之前一致：构造期只排队（探针 `A1 ctor → A2 enqueued → Q1..Q3 → L1 OnLaunched` 不变），`APP_CTOR` 早于主题应用与控件创建。
- 编译：`src/Reactor` Debug / Release 均 0 警告 0 错误；`samples/ReactorGallery` Debug 0 错误（3 个既有警告，与本轮无关）。
- 未做 AOT 验证（本轮未引入 AOT；`new()` 泛型路径本身 AOT 安全）。

---

## 2026-11-17 — 上游基线前滚：74791562 → 68892293（59 commits）

**背景**：开工核查发现上游 main 已从冻结的 `74791562`（10-30）前进到 `68892293`（11-13），共 59 commits、337 文件变更（范围外 tests/docs/CI 占多数）。按 AGENTS.md 漂移规则停下报告后，用户明确授权「检查并合并」。

**做法（官方优先 + 最小修改）**：把上游 `base→head` 差异映射回本仓 84 个范围内文件，`git merge-file` 三方合并（base=官方 74791562、ours=本仓含 UWP 适配、theirs=官方 68892293）。为降低假冲突，先用从本地 diff 学到的命名空间替换规则把 base「UWP 化」后再合并，冲突 hunk 从 27 降到 18。

**落盘分类**：24 个 COPIED 直接前滚（Yoga 7 个文件、ContextScope、AsyncValue 等）；43 个自动合并（perf/diagnostics/VM lifecycle 调用点）；7 个上游新增文件；10 个真冲突逐 hunk 人工解决；`bootstrap.ps1` 本仓不存在，跳过。

**关键适配决策**：
- `Reactor.csproj`：保留 UWP TFM `net10.0-windows10.0.26100.0` + `UseUwp`，只吸收上游 `LangVersion 15`（`AsyncValue<T>` 改用 C# 15 `closed record`，polyfill 随 `ClosedTypeAttributes.cs` 落盘）。本机为此安装 .NET SDK 11.0.100。
- 全量合并后把上游 `Microsoft.UI.Xaml*`/`Microsoft.UI.Composition` 机械换回 `Windows.UI.Xaml*`/`Windows.UI.Composition`；**但保留 `MuxControls = Microsoft.UI.Xaml.Controls` 别名**（NumberBox/TabView/Expander 等 WinUI 2 控件只在 Microsoft.UI.Xaml.Controls，误换后 CS0234 已修）；`MapControl` 恢复 `Windows.UI.Xaml.Controls.Maps.MapControl`；`ItemsRepeater` 用 MuxControls 别名。
- 按钮族 polymorphic content：吸收上游 `WithContent` + `ContentElement`（新文件 `ContentControlContent.cs`），保留本地 UWP 侧的 `Wrap` 桥接调用点。
- Context capture / ContentDialog lifetime / ReactorPerfTrace 三套新机制整体吸收（未删调用、未改算法），UWP 侧只做类型替换。
- `MarkdownSelectionHost.cs`：UWP 无 `ScrollView`/`InputKeyboardSource`，按最小替换原则降级为 `ScrollViewer.ChangeView` 与 `Window.Current.CoreWindow.GetKeyState`；自动滚动的 `ScrollingScrollOptions` 语义退化为「禁用动画」。登记 BLOCKED B-023。

**UWP 适配语义变化**：仅类型投影与两处 API 降级，官方行为语义（context replay、perf 计数、dialog 生命周期、按钮内容优先级）均保留；按钮族 `WithContent` 是本轮引入的上游新语义，本仓此前用本地 guarded SingleContent 实现，现已统一到官方实现。

**验证（诚实读数）**：
- `src/Reactor`：dotnet build（SDK 11.0.100）—— **0 错误 / 4 警告**。
- `samples/ReactorGallery`：默认 AnyCPU 因 VCLibs SDK 不支持 AnyCPU 失败（MSB3779，与合并无关的既有平台约束）；`-p:Platform=x64` —— **0 错误 / 28 警告**。
- 未做功能/运行时验证；新增 Markdown 文本选择、perf trace 等仅在编译层通过。

**工作区保护**：合并前 `rebuild/p0p1` 有 19 个 tracked + 179 个 untracked 改动，完整 patch 备份在 `C:\Users\gold\.workbuddy\backup-reactor-upstream-merge-20261117\`（`tracked.patch` / `untracked.txt` / `head.txt`）。本轮没有 stash、没有切分支、没有提交。

---

## 2026-11-17 — 控件库映射修复：22 个 WinUI 2 专有控件回指 MuxControls

**现象**：控件库（ReactorGallery）里大量控件是原生 UWP 外观而非 WinUI 2 外观。用户指出"很多类控件映射到了原生 UWP 而不是 WinUI 2"。

**根因（有证据，非猜测）**：官方基线 `microsoft-ui-reactor@68892293` 的 `src/Reactor/Core/Element.cs` 里 `using WinUI = Microsoft.UI.Xaml.Controls;`，所有控件的 `GenerateReactorDescriptor(typeof(WinUI.X))` 都指向 WinUI 2 库。本仓阶段 2④ 全量机械替换把别名改成 `Windows.UI.Xaml.Controls`，其中 43 个"仅 Microsoft.UI.Xaml.Controls 存在"的类型（NumberBox/TabView/Expander…）已用 `MuxControls` 别名回指；但另有一批"两边都存在"的双份控件被漏掉——它们在原生 UWP 里同名同形，编译不报错，于是静默落到系统原生实现（原生样式/行为），与官方语义不符。对照证据：官方 Element.cs 同行为 `WinUI.DropDownButton` 等，本仓为 `WinUI.DropDownButton` 但 `WinUI` 已改指原生。

**涉及类型（22 个，均来自官方 WinUI 3 基线 + `compile/mux-2.8.7-types.txt` 交叉确认在 WinUI 2.8.7 存在）**：DropDownButton / SplitButton / ToggleSplitButton / RatingControl / ColorPicker / ProgressBar / ProgressRing / PersonPicture / TreeView(+Node/SelectionMode/EventArgs) / MenuBar(+Item) / CommandBarFlyout / RefreshContainer(+PullDirection) / SwipeControl(+Item/Items/Mode/BehaviorOnInvoked) / ParallaxView，及关联 EventArgs / IconSource / 枚举。

**修改（官方优先 + 最小修改）**：
- 14 个源文件的 177 处 `WinUI.X` / `Windows.UI.Xaml.Controls.X` / 裸名枚举 → `MuxControls.X`：Element.cs、ElementExtensions.cs、Reconciler.cs / .Mount / .Update、ElementPool.cs、Reconciler.TemplatedTree.cs、ChildrenStrategy.cs、OverlayLifecycle.cs、TemplatedTreeViewHandler.cs、OverlayDecoratorHandlers.cs、AppliedModifierMap.cs、ControlEventPayloads.cs；5 个缺别名的文件补 `using MuxControls = Microsoft.UI.Xaml.Controls;`。内置控件（Button/Grid/TextBlock/ListView…）**未动**，仍走平台原生。
- `WrapperGenerator.cs` 的 `.Controlled` 生成模板：`h(s, e)` → `h((controlFqn)s, e)`（单事件 + 多事件两处）。原因：WinUI 2 的 CsWinRT 投影下，控件事件的 `TypedEventHandler<TControl,TArgs>` 首参是 `TControl`，而 `.Controlled` 的 handler 形参 `h` 是 `EventHandler<TArgs>`（首参 object）；原生投影下可隐式转换，CsWinRT 严格导致 ColorPicker/RefreshContainer 的 descriptor 生成代码 CS1662。不修生成器则每次编译重新生成错误代码。

**语义影响**：控件工厂创建的 CLR 类型从系统原生切换到 WinUI 2 库实现（官方行为语义）；属性/事件接线、算法、数据流零改动。业务代码不变。

**验证（诚实读数）**：
- `src/Reactor`：dotnet build（SDK 11.0.100）—— **0 错误 / 4 警告**（警告为 TimePicker/DatePicker g.cs CS8600 与 NU1510，与本轮无关）。
- `samples/ReactorGallery`：`-p:Platform=x64` —— **0 错误 / 21 警告**。
- 运行时/视觉验证：见下（控件库启动）。

---

## 2026-11-17 — 外观对齐 WinUI 3：typed 列表的 ItemContainerStyle 绕过归一化，首页卡片回落老式 UWP 磁贴

**现象**：控件库首页卡片是老式 UWP 外观（灰边/直角/矩形选中），不是 WinUI 3 Gallery 那种圆角 + 透明 hover + 语义画刷的 Fluent 卡片。用户要求"外观默认对齐 WinUI 3"。

**根因（运行时证据，非猜测）**：临时探针读可视树 + Application.Resources：
- `DefaultGridViewItemStyle` / `DefaultListViewItemStyle` / `DefaultComboBoxItemStyle` / `DefaultFlipViewItemStyle` / `DefaultListBoxItemStyle` 5 个隐式基线键全部 `present=True type=Windows.UI.Xaml.Style`（由 XamlControlsResources 提供，非本仓自生成）——修复不是空转。
- 首页 2 个 GridView 的 `ItemContainerStyle` 均为 `basedOn=null setters=2`——裸 Style 没挂基线。
- 链路：`GalleryControls.ControlCardGrid` 用 `.Set(gv => gv.ItemContainerStyle = new Style(typeof(GridViewItem)){...})` 直接写 native 控件。typed GridView（`TemplatedGridViewElement<T>`）走 `TemplatedListLifecycle.MountGridView/UpdateGridView → el.ApplyControlSetters → Reconciler.ApplySetters`，发生在 mount/update **尾部**；而唯一做归一化的 `WinUI3StyleIdentity.ForControl` 在 descriptor setter 里（头部），`.Set` 写入在它之后，完美绕过。`WinUI3StyleIdentity.WithPlatformBase`（`:150-165`）注释早已记着"主页卡片是 WinUI 3 根本没有的 UWP 样式的来源"，但接线没覆盖这条 typed 路径。
- 排除项：`GridViewHandler`/`ListViewHandler`（非 typed）头部已有 ForControl；typed GridView 的 `TemplatedGridViewElement<T>` 没有 `ItemContainerStyle` 属性，无法走 element DSL 正门。

**修改（官方优先 + 最小修改）**：`src/Reactor/Core/V1Protocol/TemplatedListLifecycle.cs` +30 行：
- 加两个私有重载 `NormalizeUserSetContainerStyle(WinUI.GridView/ListView)`：控件有 ItemContainerStyle 时调 `WinUI3StyleIdentity.ForControl(control, style)` 重挂基线。
- 在 `MountListView` / `MountGridView` / `UpdateListView` / `UpdateGridView` 的 `ApplyControlSetters` 之后各调一次（共 4 处）。
- 幂等：`WithPlatformBase` 在 `BasedOn` 已存在时原样返回，重复渲染不会叠加。
- 复用已有归一化入口，未改 WinUI3StyleIdentity、未改 Gallery 示例、未碰样式字典或主题资源。

**语义影响**：仅当调用方用 `.Set` 直接写 ContainerStyle 且该 Style 无 BasedOn 时，补挂 WinUI 2 隐式基线（Fluent 模板）。业务数据流、算法、控件类型零改动；显式给了 BasedOn 的样式被尊重、不变。

**验证（诚实读数）**：
- 修复前探针：`GRIDVIEW_STYLE #1/#2 basedOn=null setters=2`。
- 修复后探针：`GRIDVIEW_STYLE #1/#2 basedOn=Windows.UI.Xaml.Controls.GridViewItem setters=2`（即挂上 DefaultGridViewItemStyle 基线，TargetType=GridViewItem）。5 个基线键仍全在。
- `src/Reactor` 与 `ReactorGallery`（x64）编译均 0 错误。
- 控件库启动 `hr=0x00000000`、进程响应、0 崩溃、包状态 Ok。
- 临时探针已从 `GalleryEntryDiagnostics.cs` 移除，该文件与 `GalleryControls.cs` 最终无 diff；本次正式改动仅 `TemplatedListLifecycle.cs` 一个文件。

---

## 2026-11-17 — Gallery 改名 `Reactor WinUI 2 Gallery` + 窗口最小尺寸取 UWP 下限

**需求**：与本机官方 `microsoft-ui-reactor` 仓库的 WinUI 3 Gallery（标题 `Reactor WinUI Gallery`）并排对比时区分版本；同时把本仓 UWP Gallery 的窗口最小尺寸压到平台允许的最小值。

**依据**：UWP `ApplicationView.SetPreferredMinSize` 官方文档规定合法范围 **192×48 .. 500×500 effective pixels**（超出被 clamp），且必须在 `Window.Activate` 之前调用。本仓 `ReactorApp.OpenWindowCore` 的 `configure` 回调正好在 `window.MountAndActivate(...)` 之前执行（ReactorApp.cs:1016 vs 1018），是正确注入点。

**改动（4 个 Gallery 示例层文件，未动框架）**：
- `samples/ReactorGallery/Program.cs:59`：`ReactorApp.Run` 的窗口标题参数 `"WinUI Gallery (Reactor)"` → `"Reactor WinUI 2 Gallery"`。
- `samples/ReactorGallery/Package.appxmanifest`：Properties / VisualElements / Protocol 三处 DisplayName 同步改名。
- `samples/ReactorGallery/DeepLink/GalleryProtocol.cs:45`：协议显示名常量同步。
- `samples/ReactorGallery/Diagnostics/GalleryEntryDiagnostics.cs`：`Configure` 开头调用 `ApplicationView.GetForCurrentView().SetPreferredMinSize(new Size(192, 48))`，包在 try/catch 里避免诊断失败带崩启动。

**附带清理**：删除上一轮 FlipView 排查留下的临时 `FLIP_PROBE` 定时器（约 74 行），已确认全仓无 `FLIP_PROBE` / `fvProbe` 残留；误删的 `if (FullDiagnosticsEnabled())` 闭合括号已补回。

**语义影响**：仅 Gallery 示例的显示名与窗口最小尺寸，框架、控件映射、渲染逻辑零改动。

**验证（诚实读数）**：`dotnet build ... -p:Platform=x64 -p:RuntimeIdentifier=win-x64` —— **0 错误**；部署 `hr=0x00000000`、pid 12184、0 崩溃、包状态 Ok；startup.log 无 `SET_PREFERRED_MIN_SIZE_FAILED`（API 未抛异常）。UWP CoreWindow 应用的 Win32 `MainWindowTitle` 读空属正常，标题由 `ApplicationView.Title` 与包 DisplayName 承载。

---

## 2026-11-17 — 撤销 FlipView 居中修复：上一轮诊断前提被源码证伪

**背景**：上一轮为解决"FlipView 页卡片靠左、不居中"，在框架层加了 `WinUI3StyleIdentity.EnsureFlipViewCentered`，在两个挂载点调用，注释断言"WinUI 3 的 FlipViewItem 默认 Center、UWP 默认 Stretch"。用户要求查"实际渲染不同的原因"，本轮按"源→证→改"重新取证。

**决定性证据（源码，三方互证，推翻上一轮前提）**：
1. **WinUI 3 官方源码**（本机 `参考仓库/microsoft-ui-xaml-winui3/controls/dev/CommonStyles/FlipViewItem_themeresources.xaml`）：`DefaultFlipViewItemStyle` 里 `HorizontalContentAlignment=Stretch`、`VerticalContentAlignment=Stretch`。
2. **WinUI 2 官方源码**（`参考仓库/microsoft-ui-xaml-winui2/dev/CommonStyles/FlipViewItem_themeresources.xaml`）：同上，两边 `Stretch`。逐属性严格对比（478 vs 473 个属性三元组）差异仅 2 条 `contract7NotPresent:CornerRadius` 回退。
3. **UWP OS 实际生效样式**（`Windows Kits/10/DesignTime/.../10.0.26100.0/Generic/generic.xaml` 的 `<Style TargetType="FlipViewItem">`）：仍是 `Stretch`。
4. **平台归属**：WinUI2 包 `Microsoft.UI.Xaml.winmd` 二进制搜 `FlipView` = **0 命中**，`dev/` 无 `FlipView/` 控件目录 —— UWP 的 FlipView 是 OS 内置控件，走 OS generic.xaml；WinUI3 的 FlipView 才是库控件（`FlipView_Partial.cpp` 1963 行，含 `GetDesiredItemWidth`/`MeasureOverride`）。

**结论**：三处默认样式全是 `Stretch`，"WinUI3 默认 Center"是错误假设。同一份页面源码在两边的默认对齐本就一致；本仓相对官方**唯一**的 FlipView 渲染差异源就是上一轮自己注入的 Center 样式。上一轮"实测 posX=250 已居中"正是这个注入的结果，不是对齐了官方。

**修改（撤销，回到与官方同构）**：
- `WinUI3Shims/WinUI3StyleIdentity.cs`：删除 `EnsureFlipViewCentered`（约 43 行）；保留 `FlipViewItem` 平台类型字段与映射（那是 `ForControl` 归一化既有能力的一部分，非本次引入）。
- `Core/V1Protocol/Descriptor/DescriptorHandler.cs`：删除 `Mount` 里对 FlipView 的居中调用。
- `Core/V1Protocol/TemplatedListLifecycle.cs`：删除 `MountFlipView` 里的居中调用。

**验证**：`dotnet build ... -p:Platform=x64 -p:RuntimeIdentifier=win-x64` —— **0 错误**；全仓 `grep EnsureFlipViewCentered` 无残留。净效果：本仓 FlipView 回到与官方 WinUI3/UWP 一致的 `Stretch` 默认行为，不再有本仓独有的居中覆盖。

**遗留说明（诚实）**：固定 300×200 卡片在 Stretch 容器下贴左，是三版平台的**共同默认行为**，不是 UWP 缺陷。若期望"单页按 viewport 宽度铺满/居中"，那是产品视觉选择，需要在页面侧明确设置 item 尺寸策略，不应伪装成"对齐 WinUI3"。

---

## 2026-11-17 — ScrollView 降级原因坐实：换回原生 MuxControls.ScrollView 后 Gallery 崩溃 0xC000027B

**背景**：用户质疑"WinUI2 明明提供 ScrollView 为何用兼容层"。权威类型清单 `mux-2.8.7-types.txt` 与 `Microsoft.UI.Xaml.Projection.xml` 证实 WinUI2 2.8.7 **原生就有** `ScrollView`/`ScrollPresenter`/`IScrollController` 及全套 `Scrolling*` 枚举。于是把 `ScrollViewElement.Descriptor.cs` 三处（descriptor 宿主、Setters 类型、Element.cs 注释）从 `WinUI.ScrollViewer` 临时换回 `MuxControls.ScrollView`，编译 0 错误，运行时用 `winapp run -c Debug --debug-output` 验证。

**崩溃运行时证据（决定性）**：
1. `debug-19004-20261117-230810.log`：`Second-chance exception (crash): Exception (0xC000027B)`；之前是 `Windows.UI.Xaml.dll 80004005` + `C++ Exception 0xE06D7363` + `Microsoft.Internal.WarpPal.dll 80004002 不支持此接口`。
2. `LocalState/crash-log.txt`：`COMException 0x80004005`（E_FAIL），native stowed `errorHr=0x80004005`，`Last watchdog phase: Shell.Render selectedTag=collections`。
3. `LocalState/startup.log`：自检探针最后一行 `ANIMATED_STATE_SETTLED Normal->PointerOver`（23:09:09.917），崩溃 23:09:16.799。
4. `hang-report.txt`：UI 线程卡死 ~55.7s，最后 phase `Shell.Render selectedTag=home`。

**因果链**：崩溃 phase 是 `Shell.Render selectedTag=collections`，即渲染 **Collections 分类页**；`GalleryShell.CardListPage`（GalleryShell.cs:278-286）根节点正是 `ScrollView(...)`。换回原生 `MuxControls.ScrollView` 后，realize 这一页时 XAML 内核 stowed 异常崩溃。`0xC000027B` 是 XAML 把原生 C++ 异常经 WinRT 边界包装后的二次异常，真实 HRESULT 是 `0x80004005`；日志里的 WarpPal `80004002` 是同一内核路径上的接口查询失败。

**排除的干扰因素**：
- **不是 Debug 启动自检探针**：之前 3 次成功运行（18:50/18:57/20:41 的 debug 日志）同样带 AnimatedIcon 探针路径，均无崩溃；且 crash-log 的 phase 明确是 `collections` 页面渲染，不是标题栏自检。
- **不是主题键缺失**：曾假设旧主题系统缺 11 个 `ScrollViewScrollBars*` 键导致崩溃，补键又撤销（避免 XBF 重生成）；本次换回原生时**未补任何键**仍崩，证明键不是主因。

**处置**：三处改动全部还原，`ScrollViewElement` 继续降级到经典 `WinUI.ScrollViewer`（`ControlDescriptor<ScrollViewElement, WinUI.ScrollViewer>` 已核对）。主题 XAML SHA 回到原值，未触发 XBF 重生成。窗口最小尺寸改名等既有改动不受影响。

**结论**：FlipView/分类页里的根 `ScrollView` 降级到 `ScrollViewer` 不是 bug，而是当前 UWP 松散注册部署形态下绕开原生 ScrollPresenter 内核崩溃的**必要选择**。滚动条样式/AnchorRatio 差异来自这一层，与 FlipView item 的居中/尺寸无关。要真正用原生 `ScrollView`，需在正式 MSIX 完整部署下另测（松散注册环境下已证伪）。

**原生 dump 取证（解析 `crash-19004-20261117-230916.dmp` 的 MINIDUMP 流）**：无 cdb/WinDbg，改用 Python 直接读 minidump 结构拿到确定性原生证据：
- `Exception` 流：`Code=0xC000027B`，`ThreadId=8768`，`Address=0x7FFB0F50E1A3`，`NumParams=2`，`ExceptionInformation[0]=0x1AD579A4800`（stowed 异常对象），`[1]=6`（异常对象计数）；`Context` 1232 字节（AMD64）。
- `Memory64List` 流：2060 段、共 486,514,688 字节完整进程内存，可解析任意地址。
- `ModuleList`：486MB dump 含 `Windows.UI.Xaml.dll`（基址 `0x7FFB0EC00000`）、`Microsoft.UI.Xaml.dll`（`0x7FFA925E0000`）、`dcomp.dll`、`Microsoft.Internal.WarpPal.dll`（`0x7FFB31890000`）。
- **原生抛错点**：`ExceptionAddress 0x7FFB0F50E1A3 = Windows.UI.Xaml.dll+0x90E1A3` —— 异常确实在 UWP 的 XAML 原生 DLL 内部抛出，不是托管代码、不是 Reactor/Gallery 代码。
- 配套 `debug-*.log` 的同一现场：`Windows.UI.Xaml.dll 80004005` + `C++ Exception 0xE06D7363` + `Microsoft.Internal.WarpPal.dll warppal.cpp(783) 80004002 不支持此接口`；`crash-log.txt` 的 restricted error info `errorHr=0x80004005`（desc 空）。

**因果链闭合**：原生抛错点在 `Windows.UI.Xaml.dll`（OS 内置 XAML/ScrollPresenter 内核），phase=`Shell.Render selectedTag=collections`（`CardListPage` 根是 `ScrollView(...)`），A/B 换 `ScrollViewer` 即消失 —— 三方证据一致指向：`MuxControls.ScrollView` 的原生 `ScrollPresenter`/Composition 内核在当前松散注册 UWP 包下，于首次布局时抛 `0x80004005`，经 WinRT stow 成 `0xC000027B`。

**仍无法逐帧给出**：`Windows.UI.Xaml.dll+0x90E1A3` 对应的具体 C++ 函数名需要该 DLL 的 PDB（本机无符号、无 WinDbg），故只能定性到"XAML 原生内核"，不能精确到函数名。这不影响结论——异常来源模块、phase、A/B 三者已足够确定根因与处置。

---

## 2026-11-17 — MSIX 正式安装对照实验：证伪"部署形态导致崩溃"假设

**假设**：上一条结论末尾留了"要在正式 MSIX 完整部署下另测"的口子——猜测松散注册（`Add-AppxPackage -Register`）缺少完整包身份，才是原生 ScrollView 崩溃的原因。本轮实测这个假设。

**实验方法**：
1. 把 `ScrollViewElement` 三处临时换回原生 `MuxControls.ScrollView`（编译 0 错误）。
2. build 出完整 AppX 布局（`win-x64/`，含 exe + AppxManifest.xml + 各 DLL）；用 `makepri` 现场生成 `resources.pri`（缺它会另行触发 0xc000027b）。
3. `winapp package <folder>` 文件夹模式打包（项目模式 publish 会因全局 `TargetFramework` 传播到 netstandard2.0 源生成器触发 NETSDK1005，故走文件夹模式）。
   - 新生成的开发证书 `CN=gold`（A8C3F550…）只在工作用户存储，`Add-AppxPackage -Path` 报 `0x800B0109` 不受信任；改用本机已在 `LocalMachine\Root` + `TrustedPeople` 受信任的 `CN=gold`（EDF4E8E0…）重新签名。
4. `Add-AppxPackage -Path ReactorGallery-native-scrollview-trusted.msix` 安装成功：`Status=Ok`，**`IsDevelopmentMode=False`**（确认是真 MSIX，不是松散注册）。
5. 冷启动 deep link `reactor-gallery-uwp:///category/collections` 直接落到 Collections 分类页（根节点 `ScrollView(...)`）。

**决定性结果——仍崩溃，签名完全一致**：
- `LocalState/crash-log.txt`：`Last watchdog phase: Shell.Render selectedTag=collections`，`COMException 0x80004005`，restricted `errorHr=0x80004005`，进程退出。
- 与松散注册下的崩溃（23:08 那次）逐字段相同：同一 phase、同一 HRESULT、同一 stowed 结构。

**结论（推翻假设）**：原生 `MuxControls.ScrollView` 的崩溃与部署形态无关 —— 松散注册和正式 MSIX 安装下都崩。`0xc000027b` 不是"缺完整包身份"造成的，而是 WinUI 2.8 的 `ScrollPresenter`/Composition 内核在本机 `Windows.UI.Xaml.dll` 上的固有问题。降级到经典 `ScrollViewer` 是**唯一**可行选择，此前的"MSIX 下另测"口子就此关闭。

**处置**：三处改动全部还原到降级版（`ControlDescriptor<ScrollViewElement, WinUI.ScrollViewer>` 已核对，Reactor 编译 0 错误）；原生版 MSIX 包与临时 pfx 已删除，避免误用。文档注释里记录了 MSIX 验证结论。

## 2026-11-19 — XAML-first P0/P1 实际执行：官方 XAML 已在 Framework MSBuild 下编译并打包

**执行通道**：使用隔壁项目 `C:/Users/gold/source/repos/ClashUWP/Tools/UwpBridge` 的一次性构建桥。桥先以 `dotnet build -c Release` 编出 `uwp-bridge.exe`，再由该桥通过 `vswhere` 调用 VS 18 Community 的 Framework `MSBuild.exe`。日志分别落在 `tools/xaml-first-bridge-build.log`、`tools/xaml-first-bridge-pack.log`、`tools/xaml-first-bridge-app-*.log`。

**P0（库编译）通过**：

- 命令：`uwp-bridge.exe -Build src/Reactor/Reactor.csproj -Configuration Debug -Platform x64 -Target Build`，exit=0。
- 编译产物：`obj/x64/Debug/net11.0-windows10.0.26100.0/Hosting/ReactorApplication.g.cs`、`.g.i.cs`、`ReactorApplication.xbf`，以及 `bin/x64/Debug/net11.0-windows10.0.26100.0/Reactor/Hosting/ReactorApplication.xbf`。
- 生成代码 `ReactorApplication.g.i.cs:29` 含 `public void InitializeComponent()`，证明手写入口不再是唯一实现。

**P1（XBF 打包）通过**：恢复官方 `_PackReactorApplicationXbf` 的最小 UWP 适配；`Pack` exit=0；NuGet 包 `Reactor.Uwp.0.1.0-alpha.15.nupkg` 明确包含 `lib/net11.0-windows10.0.26100/Reactor/Hosting/ReactorApplication.xbf`（656 B）。

**本轮实际文件修改**：

1. `src/Reactor/Reactor.csproj`：恢复 `_PackReactorApplicationXbf`、`TargetsForTfmSpecificBuildOutput` 追加与 `.xbf` 扩展白名单。
2. `src/Reactor/build/Reactor.XamlGen.targets`：把 `_ReactorXamlPage` 的 `Include` 从绝对路径改为项目相对路径，避免默认 glob 与显式 Include 形成同一文件的两种身份（`WMC1013`）。
3. `samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj`：新增默认关闭的 `GenerateAppxPackageOnBuild` 局部开关，仅当环境属性 `ReactorXamlFirstVerify=true` 时打开，用于 P2 标准 MSIX 取证；不能做全局 `/p:`，否则 ProjectReference 里的 Reactor 库会触发 `Pack` 循环 `MSB4006`。

**消费侧新发现（未解决）**：

- 默认启用 `[ReactorXaml]` 时，生成的两份 `ReactorXaml/*.xaml` 虽已去重，但 `MarkupCompilePass2` 仍报 `WMC9999`（`Microsoft.Windows.UI.Xaml.Common.targets(456,5)`，空引用）。为隔离本次官方 XAML 验证，使用环境属性 `ReactorDisableXamlGen=true` 临时关闭该生成器；应用本体随后编译成功。该 WMC9999 与官方 `ReactorApplication.xaml` 无关，但属于 `[ReactorXaml]` 走 VS XAML 编译时的独立阻塞。
- SDK 风格应用工程不存在 `Deploy` 目标（`-Target Build,Deploy` → `MSB4057`）。改为生成正式 MSIX 包取证。
- MSIX 包已生成并能用临时 `CN=gold` 自签证书签名；但非交互 PowerShell 不能把自签根证书导入 `Cert:\CurrentUser\Root`，`Add-AppxPackage` 报 `0x800B0109`。因此**P2 运行时证据尚未取得**，不宣称资源加载通过。

**当前边界**：P0/P1 已由真实构建和包清单证明；P2 只到“应用编译成功 + MSIX 生成 + 签名成功”，未做冷启动/资源解析/增量更新验证。手写 `ReactorApplication.AppXaml.cs` 暂不删除，按 XAML-FIRST-PLAN 继续保留回退。

### 2026-11-19 P2 运行取证通过 + WinApp CLI 取证（XAML-first）

**P2 已通过**（推翻上一段"未取得"的旧结论）：用 `Add-AppxPackage -Register` 松散注册本次 `net11.0` Debug 布局（VS F5 同机制，无需证书），卸载了指向 11/17 旧版的注册后重新启动。进程 `UwpTemplateReactor` 路径指向本次布局、`Status=Ok`、窗口标题「UWP 模板」、`Responding=True`、无崩溃事件。详见 `XAML-FIRST-PLAN.md` §7 与 `BLOCKERS.md B-026`。

**WinApp CLI 0.7.1 取证**（命令用法见 `docs/Migration/WINAPP-CLI-GUIDE.md`）：

- `winapp run <layout> --detach` 成功启动（PID 18912 / 2124 / 16088），但 folder mode 首次撞 recipe 路径编码 bug：`ucrtbased.dll` 的来源路径被写成 `C:\Program Files %28x86%29\...`，winapp 未解码就查找，报 "did not produce 1 file(s)"。把 recipe 里 8 处 `%28x86%29` 替换为 `(x86)`（备份 `.bak`，只改中间产物）后成功。
- `winapp ui status/list-windows/inspect/screenshot` 取证结果：
  - `status -a UwpTemplateReactor` 有 PID 但 `Window: (none)`；`list-windows -a` 返回 0——UWP 顶层窗口归 `ApplicationFrameHost`，按进程名过滤不到；`list-windows` 全量能看到 HWND「UWP 模板」(1222x960)。
  - 用 `-w <HWND>` 抓 UI 树：24 个元素，NavigationView / 主页 / 设置 / 「欢迎来到主页，这是一个 UWP 模板应用」/ 「查看Github仓库」按钮全部在，截图 `tools/winapp-shot.png` 页面渲染完整。
- **页面渲染时序**：用户报「页面还没渲染就出窗口」。连拍 40 帧（`tools/startup-frames/`，首帧即可截起）尺寸完全一致、均为完整页面，未复现空白窗口中间态。源码侧确认顺序正确：`ReactorWindow.MountAndActivate`（`ReactorWindow.cs:847-868`）先 `_host.Mount()`（首帧同步渲染，`ReactorHost.cs:933-945`），再 `_window.Activate()`；`OnLaunched → StartPrimaryUi → OpenWindowCore`（`ReactorApp.cs:2111-2185`）全同步，无异步队列把渲染推到出窗之后。故本次未观察到该异常形态，需用户明确「页面没渲染」的具体表现（空白／无内容／旧内容闪现／某控件缺失），再按运行时证据定位，不做猜测性修改。
- `winapp run --debug-output` 的日志（`%LOCALAPPDATA%\Temp\winapp-dumps\debug-<PID>-*.log`）只有 WarpPal `80004002` 与首次异常 `0x40080201`，无 Reactor 启动探针；不据此判定渲染失败。
- `--detach` 与 `--debug-output` 互斥；`WinAppDeployCmd` 只支持远程设备（本机 EXIT 87），不能替代 `winapp run`。

## 2026-11-19 P3 运行验证 — 失败并回退（InitializeComponent 构造期崩溃）

**结论**：P3（构造期调编译器生成的 `InitializeComponent()` + 删手写 `AppXaml.cs`）在最小应用上**启动即崩溃**，验证不通过。已用 `git revert` 回退到 checkpoint `78184c1`，代码树与该 checkpoint 逐字节一致（`git diff 78184c1 HEAD` 为空）。

**运行时证据**（非推测）：
- 崩溃事件（Application Error 1000，20:46/20:47/20:50/20:51 共 4 次）：
  `Faulting application: UwpTemplateReactor.exe` / `Faulting module: Windows.UI.Xaml.dll 10.0.26100.9818` /
  `Exception code: 0xc000027b`（XAML stowed exception）。其中 20:51 那次 `Faulting package: Microsoft.UI.Reactor.UwpTemplate.P3Verify`，确认是 P3 产物。
- P2（回退前的 `BootstrapWinUi2Resources` 路径）在同样环境能正常启动、UI 树完整、无崩溃（见上一条记录 `tools/winapp-shot.png`）。同一环境、仅 P3 改动后开始崩溃 → 明确回归。

**根因**：本机 VS 18 SDK（10.0.26100.9457）把 `ReactorApplication.xaml` 编成 **Page 形态**（`ComponentResourceLocation.Nested`），生成的 `InitializeComponent()` 内含
`Application.LoadComponent(this, "ms-appx:///Reactor/Hosting/ReactorApplication.xaml", Nested)`（见 `obj/.../Hosting/ReactorApplication.g.i.cs:36-37`）。
该路径在构造期触碰 `Application.Resources` → 实测 `COMException 0x8000FFFF`（即 `E_UNEXPECTED`；具体由哪一层原生实现返回尚未证实），再由 XAML 包成 stowed exception `0xc000027b`，进程在 `OnLaunched` 之前退出。
**这恰好命中 `ReactorApp.cs:1840-1846` 历史注释实测结论**——那段注释说的"官方能这么写是因为 InitializeComponent 不经过 Resources 属性"只在 XAML 编成 `ApplicationDefinition` 模板（只有守卫、无 LoadComponent）时成立；本机编成 Page 形态后该前提不成立。P3 提交里的关键事实校正（"以本机产物为准，是真实加载"）方向对，但低估了 Page 形态 LoadComponent 的构造期风险。

**P3 过程中踩到的环境坑（与代码无关，记录下来避免重复）**：
- `winapp run <layout> --debug-output` 会因 debugger attach 失败（`Arg_COMException`）留下一个调试锁定的 UWP 僵尸进程（PID 9000，`Access is denied` 杀不掉、命令行空、占住 AUMID），后续所有 AUMID 激活被它拦截。
- 该僵尸用 `taskkill /F`、`Stop-Process -Force`、进程树终止均无法清除；本机未装 `plmdebug.exe`（Windows Kits Debuggers 目录不存在），无法用 `plmdebug /disableDebug` 解除调试锁。`winapp unregister --force` 只能清注册，清不掉僵尸。`create-debug-identity` 因 `runFullTrust` 功能校验失败（0x80080204）也走不通。
- winapp folder 模式用 recipe 组装布局时按文件大小判 "unchanged"，P3 新旧 `Reactor.dll` 同为 4853248 字节（hash 也相同，因改动进的是 AOT native），不会重新拷贝；AOT native `native/UwpTemplateReactor.exe` 体积 30559744→30560768 才是 P3 真正生效的证据。
- 结论：本机验证 UWP 应用**不要用 `--debug-output`**（会留僵尸堵死后续启动），用 `--detach` 或松散注册 + shell AUMID 激活。

**处置与当前状态**：
- revert 提交：`2b0125b`（文档）/ `36659dd`（代码）；HEAD 代码树 = `78184c1`。
- 手写 `ReactorApplication.AppXaml.cs` 与 `<Compile Remove>` 已恢复；构造函数不再调 `InitializeComponent()`；官方 XAML 仍正常编译、XBF 仍入包（P0/P1 成果保留）。
- 临时改动的中间 manifest/recipe 已从 `.p3bak` 还原；遗留 `AppX.p3old`、`AppX/.winapp/debug`、`.debug` manifest 属中间产物，不影响源码。

**后续（状态更正，2026-11-20）**：P0/P1 的编译与打包通过；P2 只证明含 XBF 布局可由当前 C# dispatcher bootstrap 冷启动，并未证明 `ReactorApplication.xbf` 被运行时加载。P3 当前 Page/Nested `InitializeComponent()` 构造期失败，已回退；真正 `ApplicationDefinition` 与 PRI/入口语义仍需隔离原型，不得将其可行性假定为结论。程序化资源引导继续作为已验证的运行路径。


## 2026-11-20 XAML metadata provider 接回 Framework MSBuild 生成表

**修改文件**：`src/Reactor/Hosting/ReactorApp.cs`（官方来源文件，最初 `OriginalHash` 保留于 `FILE-MAPPING.csv`，状态继续为 `MODIFIED`）。

**原因**：Framework MSBuild 已生成 `Microsoft.UI.Reactor.Reactor_XamlTypeInfo.XamlMetaDataProvider`；生成的 `XamlTypeInfo.g.cs` 类型表包含 `ReactorApplication`、`XamlControlsResources` 等，并在 `OtherProviders` 中委托给 WinUI 2 的 `XamlControlsXamlMetaDataProvider`。但 ReactorApplication 原实现直接实例化 WinUI 2 provider，跳过自身 XAML 编译器生成的类型表。官方 `ReactorApp.cs` 有相同场景的程序集限定查找与 `DynamicDependency` 保活实现。

**原实现与新实现**：原实现固定返回 `new Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider()`；新实现按官方方式查找 `Microsoft.UI.Reactor.Reactor_XamlTypeInfo.XamlMetaDataProvider, Reactor`，对其公有构造函数应用 `DynamicDependency`，找到时实例化生成 provider；没有 Framework XAML 生成物时继续回退到 WinUI 2 provider。同步更正构造函数注释中“本工程没有 XAML 编译管线”的失实描述：当前 XAML 已编译/打包，但输出是 Page/Nested 形态，P3 构造期加载曾失败，所以当前不调用它。

**行为语义**：预期 metadata 查询会先看 Reactor 自身生成类型，再由生成 provider 转发 WinUI 2 控件类型；没有生成表的构建仍保持旧 WinUI 2 provider 行为。此改动不调用 `InitializeComponent`，不改变程序化资源引导和消费者入口。metadata 运行时命中与 AOT 保活效果尚未验证，不标记为通过。

**验证**：本轮读取的生成 `XamlTypeInfo.g.cs` 可见 Reactor/XamlControlsResources 类型表及 WinUI 2 `OtherProviders` 转发。执行 `dotnet build src/Reactor/Reactor.csproj -c Release --no-restore` 失败：`TimePickerElement.Descriptor.g.cs`、`DatePickerElement.Descriptor.g.cs` 报 `CS8600`，并有 `NU1510`；错误位于生成 wrapper，不是 `ReactorApp.cs`，但整体 build 仍判失败。本轮没有重跑 UWP 启动、metadata 查询或 Native AOT/trim。

**未解决**：完成 Framework MSBuild 构建后，以最小 consumer 观测 `ReactorProvider` 实际类型及 `GetXamlType` 查询结果；之后单独验证 AOT/trimming。ApplicationDefinition/根 XAML 运行时物化是另一问题，不由本次 provider 变更解决。


## 2026-11-20 — ApplicationDefinition `App.xaml` basename runtime probe（机制通过，产品集成未通过）

**目的：** 用户要求纯代码 consumer 保持 `ReactorApp.Run<T>()`，同时让框架根 XAML 像官方一样由 UWP 应用启动路径自动读取；不修改 consumer 的入口或根代码。

**已证实的运行机制：** 在 `.work/xamlrootprobe` 隔离副本中，将 `Hosting/ReactorApplication.xaml` 的原内容临时复制为库项目根 `App.xaml`，只把这一个 XAML 作为 `ApplicationDefinition` 编译，并排除原 Page 项。XAML 加入一次性 `RequestedTheme="Dark"` 标记。编译输出包含 `Reactor/App.xbf`（669 B），同步生成了纯代码 consumer 输出。consumer 的 `Program.cs` 只调用 `ReactorApp.Run<TextOnlyRoot>()`，没有自己的 `App.xaml`、自定义 Application 类型或 `InitializeComponent`。通过 `Add-AppxPackage -Register` 激活唯一测试包后，应用 DispatcherQueue 回调读到 `Application.Current.RequestedTheme == Dark` 并写入 LocalState；进程仍运行，启动时无崩溃。该读数证明 UWP 根加载器实际应用了 `App.xaml` 的 XAML 属性，而不是仅证明 XBF 存在。

**重要限制：** 该 probe 临时改变的是 MSBuild 看到的物理文件 basename，不是已落地的生产构建改动。原 `src/Reactor/Hosting/ReactorApplication.xaml` SHA-256 为 `7C852E4317DFC452998F07F26F1297941BE3C1810256B726FA17ACB3A7027FFF`，脚本完成后 hash 相同；`src/Reactor/App.xaml` 不存在；所有 probe 包已卸载。`FILE-MAPPING.csv` 无需变更，因为本轮没有改动任何跟踪的官方源码/项目文件。

**尝试及失败：**
- 用 `Link=App.xaml` / `TargetPath=App.xaml` 映射原始物理名 `ReactorApplication.xaml`，包括清除 Reactor Debug `bin/obj` 后重试，仍由 C# 编译报 `CS2001`：缺 `obj/.../ReactorApplication.g.i.cs`；此路线不视为可用。
- 预声明 `obj/.../App.xaml` ApplicationDefinition 并在 XAML 编译前把源复制进去。Build 日志确认 stage target 执行且报告了目的路径，但 Framework XAML compiler 仍报 `WMC9999`：该路径的 App.xaml 不存在。该项 target 顺序/文件身份仍未查明，不迁入产品。
- consumer 自带 `App.xaml` 而库侧仍保留 Page/Nested XAML 的对照运行，在回调前于 `Windows.UI.Xaml.dll` 崩溃，WER 异常 `0xC000027B`；它与双重 Application/XAML 初始化冲突相符，但因果尚未隔离，不作为确定根因。
- 物理 `App.xaml` 原型在 XAML/C# 编译后，完整 MSIX recipe 因 `WinAppSdkGenerateAppxPackageRecipe` 的 `MRMSupportLibrary.GetLocation` 空引用报 `APPX0002`。松散布局能用于本机运行 probe；正式 NuGet/MSIX 资源/PRI 链仍未验证。其余 build 读数含既有 `NU1510`、两个生成 wrapper `CS8600` warning。

**处置与下一步：** 不把当前 Page/Nested `InitializeComponent()` 接回 `ReactorApplication` 构造函数，不改 consumer 根代码，不移除当前 dispatcher bootstrap 或手写回退。继续研究一个可重复、保持官方 XAML 源文件名与内容不变的 build-time `App.xaml` alias，并验证包内 `Reactor/App.xbf` / consumer PRI；成功后再做干净 PackageReference 运行与 XamlControlsResources/控件验证。当前可标记为“UWP App.xaml basename 根加载机制已实测”，不能标记“产品根 XAML 已对齐”。


## 2026-11-20 — UWP App.xaml 根 ApplicationDefinition 生产接入与双消费者复核

**目的**：按用户要求让共享 Reactor 库像 UWP 根应用一样交由平台发现并载入 `App.xaml`，不改模板与 Gallery 的入口/根组件，不把 probe 用的 `TextOnlyRoot` 当成官方 Gallery 根。

**修改文件与原实现 → 新实现**：
- 新增 `src/Reactor/App.xaml`，内容与本地官方路径 `src/Reactor/Hosting/ReactorApplication.xaml` 逐字节相同（两文件当前 SHA-256 均为 `7C852E4317DFC452998F07F26F1297941BE3C1810256B726FA17ACB3A7027FFF`）。该物理副本只满足 UWP 根发现所需的 `App.xaml` basename；官方命名源文件仍保留不变。
- `src/Reactor/Reactor.csproj`：不再把这两个 XAML 当 Page；将物理 `App.xaml` 作为唯一 `ApplicationDefinition`，根 XBF 打包路径改为 `Reactor/App.xbf`。消费者入口不承担 XBF 模拟或手工资源装载。
- `src/Reactor/build/Reactor.targets`：PackageReference 消费者的输出和 publish 布局由复制旧 `Reactor/Hosting/ReactorApplication.*` sidecar 改为复制 `Reactor/App.xbf`。
- `src/Reactor/Hosting/ReactorApp.cs`：`TryBootstrapCompiledResources` 检查 `Application.Resources` 本身及合并字典中是否已有 `XamlControlsResources`；根 XAML 已提供时复用，不重复合并；缺少时保留原 Version2 C# fallback。Reactor 自有主题资源仍照既有路径加载。
- 两个 `samples/run-*.ps1`：输出根目录从消费者 csproj 读取 TFM，双布局时选 EXE 时间最新者；模板松散注册脚本补齐清单引用的未限定 scale-100 图片名。

**行为语义**：官方 `ReactorApplication.xaml` 内容、`ReactorApp.Run<TRoot>(...)` 入口形状及其应用资源意图不变；平台现在通过 UWP `ApplicationDefinition` 根路径读取 basename 为 `App.xaml` 的 XBF。消费侧入口/根组件没有变化。根资源不可用时仍由既有 C# fallback 补齐控件资源；因此本轮没有删除 bootstrap，也没有声称 UWP/WinUI 2 与官方 WinUI 3 具有相同 WinRT 类型身份或像素级视觉。

**构建与资源索引**：Framework MSBuild 的 Reactor Debug/x64 构建成功，生成 `Reactor/App.xbf`（约 656 B）。模板与 Gallery 的消费端 Build 都生成了 EXE/DLL/清单/PRI/root XBF 产物，但 MSIX recipe 阶段仍报 `APPX0002` / `MRMSupportLibrary.GetLocation` 空引用，故完整 MSIX Build/签名链不通过。分别对两份 `resources.pri` 执行 `makepri dump` 均 exit=0，均见 `ms-resource://…/Files/Reactor/App.xbf`；这不是 MSIX recipe 成功的证据。

**消费者运行复核**：
- `UWPTemplate.Reactor`：松散注册 `Microsoft.UI.Reactor.UwpTemplate` 的包状态 `Ok`；AUMID 激活 `hr=0x00000000`，PID 4468；`UwpTemplateReactor` 当时 `Responding=True`，宿主窗口标题「UWP 模板」。
- `ReactorGallery`：松散注册包状态 `Ok`；`ActivateApplication hr=0x00000000`；启动日志有 `MAIN`、`RUN_BEGIN`、`APP_CTOR type=App`；主题诊断载入 `loaded=xbf`（Default/Light/HighContrast 计数 1718/1283/1372），脚本枚举到可见窗口「Reactor WinUI 2 Gallery」，激活到窗口约 6938 ms；本轮 Application 1000/1001 匹配崩溃事件为 0。再次激活取得 `hr=0x00000000`、PID 24828，LocalState 日志继续写到动画诊断。
- **响应性限制如实保留**：第一次 Gallery 启动后的后续 `Get-Process.Responding` 读数为 `False`，再后续进程/标题查询时两个消费者均不在进程表；没有对应崩溃事件，无法从现有证据区分平台挂起/终止、用户关闭或其他原因。因此“激活与窗口创建通过”，但持续前台响应/交互不标记为通过。Gallery 日志另有两项 `ANIMATED_ICON` XamlParseException，提示 `Animate.State` attachable property 未找到；窗口仍创建、无崩溃，但这两项控件行为未通过验证。
- 两部署脚本 PowerShell AST 语法解析均 0 错误；输出选择分别命中模板 `…\net11.0-windows10.0.26100.0\win-x64` 与 Gallery `…\net11.0-windows10.0.26100.0`。四个 consumer `Program.cs` / `App.cs` 相对 HEAD 均未改动。

**尚未完成**：完整 MSIX recipe (`APPX0002`)；Gallery 稳态 UI 响应与两个 `Animate.State` 诊断；直接记录生产应用 `Application.Resources` 的运行时对象类型；State/增量更新/卸载交互闭环；B-025 `[ReactorXaml]` Pass2 `WMC9999` 仍是独立问题。冻结 `BASELINE.md` 未改；未在 `main` 执行 Git 操作，未 push。


**映射哈希核对（2026-11-21 收尾）**：调查发现 FILE-MAPPING 中的 `OriginalHash=2304cafd…` 是只读上游参考工作树的 CRLF 字节哈希；上游 Git blob 与本地 `Hosting/ReactorApplication.xaml`、派生 `App.xaml` 均为 LF，SHA-256 为 `7C852E4317DFC452998F07F26F1297941BE3C1810256B726FA17ACB3A7027FFF`。CRLF 规范化为 LF 后逐字节相同，不是源码差异，因此保留原 `OriginalHash`，只修正文案说明，不改冻结基线。冻结 commit 对象在当前仓库/只读参考克隆中均不可读；这一事实不作为重新定基线的理由。


## 2026-11-21 — UWPTemplate.Reactor 多尺度包图标资产恢复（样本级修复）
**原因与最小修改：** `samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj` 已有 `<Content Include="Assets\**\*" />`，`Package.appxmanifest` 也继续引用无后缀的 `Assets\Square44x44Logo.png` 等包图标；但样本源目录 `Assets/` 缺失，MSBuild 实际评估 `Content` 为 0 项。原 UWP 模板的 `UWPTemplate.Package.wapproj` 则明确把 52 个多尺度/targetsize PNG 作为 `Content` 交给 UWP 打包。将这 52 个文件原样复制到 `samples/UWPTemplate.Reactor/Assets/`；逐文件 SHA-256 与原模板资产一致。恢复后 MSBuild `-getItem:Content` 返回 52 项。没有修改项目通配符、包清单、EXE 图标属性、Reactor 框架 targets 或框架源码；未使用 `ApplicationIcon` 替代 UWP 包图标。

**PRI 验证：** 构建生成的已注册包根 `samples/UWPTemplate.Reactor/bin/x64/Debug/net11.0-windows10.0.26100.0/win-x64/resources.pri` 为 299,928 字节；`makepri dump` 读出 14 个命名资源，包括 8 个图标/磁贴资源组和 5 个 XBF 资源，`App.xbf` 仍被索引。`Square44x44Logo.png` 有 20 个候选：Scale 100/125/150/200/400 共 5 项，以及 TargetSize 16/24/32/48/256（含 AlternateForm）共 15 项。当前 `Get-AppxPackage` 状态为 `Ok`，InstallLocation 正是该输出目录。dump 证据保存在 `.work/repair-current-root-pri-final.xml`。

**构建与注册限制（未标记完整构建通过）：** `dotnet build ... --no-restore -p:Platform=x64` 完成 C# 编译与资源索引，但在 `Microsoft.Windows.SDK.BuildTools.MSIX` 的 `WinAppSdkGenerateAppxPackageRecipe` 阶段报 `APPX0002`/`MSB4018`，底层为 `MrmSupportLibrary.GetLocation` 空引用。Visual Studio MSBuild 若编译样本生成的 `ReactorXaml/*.xaml`，另遇已记录的 `WMC9999`；临时移出这两个未跟踪生成页并在结束后恢复后，DLL 构建完成、PRI 合并到注册目录，但 recipe 仍报上述空引用。完整 MSIX 构建因此仍未通过（对应 B-028）；PRI 的索引结果单独验证通过。尝试对现有同版本开发模式包执行 `Add-AppxPackage -Register` 收到 `0x80073CFB`（已注册、禁止同版本重注册），未卸载包，以免影响应用数据；故未声称 shell 图标缓存已刷新或完成 UI 目视验证。

**迁移台账范围：** `samples/` 在 `BASELINE.md` 中明确排除于上游 Reactor 复制映射之外；本次只新增样本资产，不改官方映射文件，故 `FILE-MAPPING.csv` 无对应行且保持不变。未提交、未 push。


## 2026-11-21 — UWPTemplate.Reactor 构建重试与松散注册复核
**基线核查与范围：** 按 `BASELINE.md` 执行只读 `git ls-remote` 核查时，GitHub 连接重置（`curl 56 Recv failure: Connection was reset`），因此本轮无法得到上游分支是否漂移的读数。依据用户此前“先不管”该网络基线问题的指示，仅对已排除于上游复制范围的 `samples/UWPTemplate.Reactor` 重试构建；没有改官方源码、项目配置或清单。

**重试构建：** 运行 `dotnet build samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj --no-restore -p:Platform=x64 -v:minimal`，耗时 4:05，退出码 1（4 warnings、2 errors）。Reactor、Reactor.Advanced 和消费样本 DLL 均生成；随后在 `WinAppSdkGenerateAppxPackageRecipe` 报 `APPX0002` / `MSB4018`，异常栈仍指向 `MrmSupportLibrary.GetLocation` 的 `NullReferenceException`，B-028 未解。日志说明该 dotnet 路径没有 UWP XAML 编译器，生成的 ReactorXaml 页面未编译为 XBF，`Load_X()` 使用 `XamlReader.Load` 回退。

**重试后 PRI 状态（以本次新 dump 为准）：** 构建把样本输出根 `resources.pri` 更新为 6,392 字节。对该文件重新执行 MakePri dump 得到 9 个命名资源（8 个 UWP 图标/磁贴资源组及 `Reactor.Uwp.Native.dll`）；`Square44x44Logo.png` 仍有 20 个候选（5 个 Scale、15 个 TargetSize/AlternateForm），但当前 PRI 不含 XBF 资源。这与之前 VS MSBuild 产生 299,928 字节、含 `App.xbf` 的 PRI 是不同构建路径/时点；不把旧 dump 当作本次输出。当前证据为 `.work/retry-current-root-pri.xml`。

**注册复核：** 本轮注册前，当前用户未找到 `Microsoft.UI.Reactor.UwpTemplate` 包；原始 `28AE62C8.FurryXiyi.UWPTemplate` 仍安装于 WindowsApps，身份不同且未动。以用户此前的样本安装授权，对本轮输出的 `AppxManifest.xml` 执行 `Add-AppxPackage -Register` 成功；Reactor 包 `Status=Ok`、版本 `1.0.0.0`，InstallLocation 指向样本 `win-x64` 输出目录。Start 菜单查询返回两个同名入口；Reactor 入口 AppID 为 `Microsoft.UI.Reactor.UwpTemplate_y0tg80em3rma2!App`。未启动应用或目视确认图标锐度；本轮成功的是松散注册，不是完整 MSIX recipe/打包链。

**记录文件：** 构建日志 `.work/uwptemplate-reactor-retry-dotnet-build.log`；当前资源 dump `.work/retry-current-root-pri.xml`。`FILE-MAPPING.csv` 无变更（样本目录被基线排除）；未提交、未 push。


## 2026-11-22 — 官方 Reactor 构建、XBF 与资源分发流程核对
**官方证据（冻结基线 `68892293142959bb51a36cdd497ed6d28f08c08d` 与当前远端 `28a87225540879d357f274c10e29af25cb0aa3bc`）：** 两版本 `src/Reactor/Reactor.csproj` 的核心路径一致：框架项目启用 `UseWinUI`；`Hosting/ReactorApplication.xaml` 由 WinUI 构建；pack target `_PackReactorApplicationXbf` 在 `$(TargetDir)Reactor/Hosting/ReactorApplication.xbf` 不存在时失败，并将该文件以相对路径 `Reactor/Hosting/ReactorApplication.xbf` 加入 `BuildOutputInPackage`，与 `Reactor.dll` 同属 NuGet 的一个 `lib/<tfm>/`。冻结版和当前版 `src/Reactor/build/Reactor.targets` 均通过 buildTransitive 正文承接直接/传递 PackageReference，并把包内 `Reactor.pri`、`Reactor/Hosting/ReactorApplication.xaml`、`Reactor/Hosting/ReactorApplication.xbf` 标为 CopyToOutput/Publish；注释说明 ProjectReference 消费者则由库输出自然取得这些 sidecar。官方 `.github/workflows/release.yml` 的顺序是先 `dotnet build src/Reactor/Reactor.csproj -c Release`，再 `dotnet pack --no-build`，并校验 nupkg 只有一个 lib 目录且框架 XBF 与 DLL 同目录。这是 Reactor 框架自身的 build→XBF→NuGet 分发流程，不是某个消费者的 `.wapproj` 流程。

**图标职责边界：** 官方 Gallery 的图标/磁贴文件仍由消费应用自己的 `ReactorGallery.csproj`、`Package.appxmanifest` 和 `Images/` 内容项声明；框架 `Reactor.csproj` 的 `PackageIcon`/NuGet 图标属于 NuGet 包元数据，不能替代 UWP/MSIX 应用 manifest 的 Logos，也没有证据显示 Reactor.targets 负责生成/覆盖应用图标。来源：冻结/当前项目与 targets（https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/68892293142959bb51a36cdd497ed6d28f08c08d/src/Reactor/Reactor.csproj、https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/68892293142959bb51a36cdd497ed6d28f08c08d/src/Reactor/build/Reactor.targets、https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/src/Reactor/Reactor.csproj、https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/src/Reactor/build/Reactor.targets）；发布检查（https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/.github/workflows/release.yml）；官方消费应用（https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/samples/ReactorGallery/ReactorGallery.csproj、https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/samples/ReactorGallery/Package.appxmanifest）。远端 `main` 当前为 `28a87225540879d357f274c10e29af25cb0aa3bc`，冻结基线仍为 `68892293142959bb51a36cdd497ed6d28f08c08d`；本次只用不可变来源对照流程，没有改 BASELINE 或重新定基线。

**本地对照与处置：** 本地 UWP 适配因 UWP 根 `ApplicationDefinition` 的物理 basename 要求，将官方内容逐字节相同的 `Hosting/ReactorApplication.xaml` 复制为 `src/Reactor/App.xaml`（两文件 SHA-256 均为 `7C852E4317DFC452998F07F26F1297941BE3C1810256B726FA17ACB3A7027FFF`），并将框架 XBF 的 NuGet 路径适配为 `Reactor/App.xbf`；`Reactor.targets` 将本地 `Reactor.pri` 与该根 XBF 复制至消费项目输出/publish。该路径变化是 UWP 适配，不是官方 Reactor 的默认 WinUI 3 路径。样本侧修复后 `Assets/` 为 52 个原模板 PNG，consumer `.csproj` 已通过 `<Content Include="Assets\\**\\*" />` 收集；最新 `dotnet build` 对应的根 PRI dump 有 20 个 `Square44x44Logo` 候选（5 个 Scale、15 个 TargetSize/AlternateForm），但因该次 `dotnet build` 未加载 UWP XAML 编译器，dump 不含 XBF。较早的 Framework MSBuild 产物含 `App.xbf`，是不同构建路径/时点，不能混为一次读数。

**修改与验证结论：** 本次官方流程核对没有改框架源码、targets、consumer 项目或图标清单；没有找到把 Reactor XBF/PRI targets 与 `MrmSupportLibrary.GetLocation` 空引用关联起来的直接证据。最新 `dotnet build` 仍在 `WinAppSdkGenerateAppxPackageRecipe` 以 `APPX0002` 失败（4:05，C# DLL 已生成；日志 `.work/uwptemplate-reactor-retry-dotnet-build.log`）；松散注册为 `Status=Ok` 只证明当前布局可注册，不替代完整 MSIX。B-028 保持开放。未在本轮重跑构建/测试；本条复用上述已有日志和 PRI dump，未在 `main` 操作 Git，未 push，也未提交既有工作区改动。


**官方构建纪律补证（2026-11-22）**：当前官方 `src/Reactor/Reactor.csproj` 同样显式引用 `Microsoft.Extensions.Logging.Abstractions`，因此本地 NU1510 不是与官方流程的依赖差异；当前官方根 `Directory.Build.props` 亦在 Release 启用 `TreatWarningsAsErrors`，并明确 release pipeline 的顺序是先无 `-c Release` 执行 `dotnet restore`，再以 `--no-restore` 做 Release build/pack，避免 NU 前缀 restore warning 被 Release restore 提升为 error。不可变来源：`https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/src/Reactor/Reactor.csproj`、`https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/Directory.Build.props`。本地前两次 Release Rebuild 均未到 XAML 编译：第一次 `/restore` 在 Release restore 将 NU1510 写入 assets 为 Error；第二次复用该 assets 因 `project.assets.json` 中已记录的 NU1510 Error 立即失败。接下来按官方分离 restore/build 顺序重做；不删除官方共有依赖、不放宽 warning-as-error，也不据此改 XBF targets。


| 2026-11-22 | 无源码修改（仅 framework build/XBF/pack 验证） | 按官方分离 Restore → Release build → pack 流程重试 UWP Reactor Framework | `dotnet restore src/Reactor/Reactor.csproj`（SDK 11.0.100）在 NuGet.targets(784) 对多个项目报 `Value cannot be null (Parameter 'path1')`；使用 VS Framework MSBuild `/t:Restore /p:Configuration=Debug /p:Platform=x64` 成功，NU1510 如预期保留为 warning。随后 VS MSBuild `/t:Rebuild /p:Configuration=Release /p:Platform=x64`（不加 `/restore`）确认 NU1510 仍是 warning；UWP XAML compiler 成功生成 `obj/x64/Release/net11.0-windows10.0.26100.0/App.xbf`（641 bytes）与 `App.g.i.cs`，即 XAML/XBF 编译阶段通过。构建随后在 `CoreCompile` 因 WrapperGenerator 生成的 DatePicker / TimePicker descriptor 分别报 `CS8600`（nullable 可能值转换错误）而失败 | XBF 仅在 intermediate `obj`；没有进入 `TargetDir\Reactor\App.xbf` staging，Reactor Release net11 assembly/完整 framework output 未完成，故**没有执行 `dotnet pack --no-build --no-restore`，没有新 nupkg，也未验证 lib/<tfm> 归档与 PackageReference `.pri`/XBF 分发**。不把 intermediate XBF 冒充已分发。未关闭 warnings、未删除官方共有 PackageReference、未手工复制/伪造 XBF、未改消费者 `.wapproj` 或源码。后续先查明生成器/WinUI 2 projection nullability 对这两条 descriptor 的影响；修复前保留 Release build 为验证阻塞，按 B-029 追踪。


**官方/本地 CS8600 差异调查（2026-11-22，结论待精确委托签名复核）**：冻结基线为 `68892293142959bb51a36cdd497ed6d28f08c08d`，只读 `git ls-remote` 当前 main 为 `28a87225540879d357f274c10e29af25cb0aa3bc`；用户已授权漂移时继续，本轮未改基线。冻结版官方 `src/Reactor/Reactor.csproj` 用 `net10.0-windows10.0.22621.0` + `UseWinUI=true`，`Nullable=enable`；本地用 `net11.0-windows10.0.26100.0` + `UseUwp=true` 并引用 WinUI 2 `Microsoft.UI.Xaml`，同样 `Nullable=enable`。两侧官方/本地均接入 `Reactor.Wrappers.Generator`。本地映射记录该 generator 文件已 MODIFIED：命名空间迁移及 CsWinRT sender 显式强转；错误仍落在生成的 DatePicker/TimePicker `.Controlled(... subscribe: (s,e) => h(s,e))` 事件桥接处，暂不能据此称缺失框架文件。外部证据 URL：冻结版官方 generator `https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/68892293142959bb51a36cdd497ed6d28f08c08d/src/Reactor.Wrappers.Generator/WrapperGenerator.cs`；当前 main 同文件 `https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/src/Reactor.Wrappers.Generator/WrapperGenerator.cs`；冻结版官方项目 `https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/68892293142959bb51a36cdd497ed6d28f08c08d/src/Reactor/Reactor.csproj`；Microsoft Learn DatePicker 页 `https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.datepicker?view=windows-app-sdk-2.0`。这些仅作初步对照，是否是 projection nullable 元数据/生成模板边界，待核实实际 `ControlDescriptor.Controlled` 签名与两平台 metadata。


### 2026-11-22 — B-029 精确根因：本地 generator 多出的 sender 强转
- 用 `dotnet build src/Reactor/Reactor.csproj -c Release -p:Platform=x64 -p:EmitCompilerGeneratedFiles=true --no-restore` 做只读诊断性重编译（退出码 1）；生成文件保存在 `.work/generated-net11-release-diagnostic/`。实际源行分别是 `DatePickerElement.Descriptor.g.cs:18,121` 与 `TimePickerElement.Descriptor.g.cs:20,121`，两处都生成了 `h((global::Windows.UI.Xaml.Controls.<DatePicker|TimePicker>)s, e)`；第 121 列正落在该显式强制转换的开头。编译器两处均报 `CS8600`。
- 本地 `WrapperGenerator.cs:1640-1644` 为这两个 descriptor 多发出 control cast，并以“EventHandler 的 sender 是 TControl/TypedEventHandler”为理由；但本地与冻结版官方 `ControlDescriptor.Controlled<TValue,TArgs>` 的签名均是 `Action<FrameworkElement, EventHandler<TArgs>>`，这里是 `System.EventHandler<TArgs>`，并非 `TypedEventHandler<TControl,TArgs>`。Microsoft Learn 的冻结版对应 API 页面也将 WinUI 3 与 UWP 的 DatePicker `DateChanged`、TimePicker `TimeChanged` 都列为 `System.EventHandler<T>`：UWP DatePicker `https://learn.microsoft.com/en-us/uwp/api/windows.ui.xaml.controls.datepicker.datechanged?view=winrt-26100`；UWP TimePicker `https://learn.microsoft.com/en-us/uwp/api/windows.ui.xaml.controls.timepicker.timechanged?view=winrt-26100`；WinAppSDK DatePicker `https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.datepicker.datechanged?view=windows-app-sdk-2.0`；WinAppSDK TimePicker `https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.timepicker.timechanged?view=windows-app-sdk-2.0`。
- 官方冻结基线 generator (`68892293142959bb51a36cdd497ed6d28f08c08d`) 的桥是 `(s, e) => h(s, e)`；本轮只读检查的当前 upstream main (`28a87225540879d357f274c10e29af25cb0aa3bc`) 已换为 `EmitOwnerSubscription` 的 owner bridge，并明确传订阅的 owner、而非转发 event sender。两者均没有本地这一处 nullable sender → 非 nullable 控件的强转。来源：冻结版 `https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/68892293142959bb51a36cdd497ed6d28f08c08d/src/Reactor.Wrappers.Generator/WrapperGenerator.cs`；当前 main `https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/28a87225540879d357f274c10e29af25cb0aa3bc/src/Reactor.Wrappers.Generator/WrapperGenerator.cs`。
- **结论：不是 Reactor 缺少 DatePicker/TimePicker 功能、descriptor 或官方源文件；失败由本地 UWP 适配 generator 插入的强转引起。** 生成位置和诊断列号直接支持 `CS8600` 来自把可能为空的事件 sender 转为非 nullable 控件类型。文档也不支持“这两个平台事件委托类型不同”的解释。恢复官方 sender bridge 是下一步最小适配方向，但本轮仅定位、未编辑 `WrapperGenerator.cs`，未据此宣称 Release 已修好或运行语义已验证。
- 本轮无框架源文件修改、无 `FILE-MAPPING.csv` 状态变化；只更新迁移记录。当前 Release 仍失败，XBF 未 stage 到 `TargetDir`，未执行 pack、没有新的 NuGet 包。


## 2026-11-22 — Controlled event bridge 修复与 Release pack 复核

**最小修改（`src/Reactor.Wrappers.Generator/WrapperGenerator.cs`）：** 单事件和多事件的 `.Controlled` 订阅模板均从 `h((control)s, e)` 恢复为冻结版官方形状 `h(s, e)`；删除把 `EventHandler<TArgs>` 说成 `TypedEventHandler<TControl,TArgs>` 的本地注释及显式 sender 强转。`FILE-MAPPING.csv` 对应项仍为 `MODIFIED`，原始 `OriginalHash` 保持 `cb55b81bc3c112e5757aba7e401db9c97177c0fa28645a953348b3e7f871b92f`，适配理由已记录本次更正。

**行为语义：** 新旧差异仅在事件 sender 的类型强转。现在与冻结版一致，将平台事件实际传来的 `s`、`e` 原样交给 `EventHandler<TArgs>`；没有改为传订阅 owner，没有改事件顺序、订阅/取消订阅策略或 descriptor 算法。正常事件仍由平台控件作为 sender。此修改移除会触发 nullable `CS8600` 的非必要转换，不改变预期事件行为语义。

**Release build：** 使用 VS Framework MSBuild 执行 `MSBuild.exe src\Reactor\Reactor.csproj /t:Rebuild /p:Configuration=Release /p:Platform=x64 /v:m /nologo`，退出码 0。Release `Reactor.dll` 成功生成，`bin\x64\Release\net11.0-windows10.0.26100.0\Reactor\App.xbf` 存在且为 641 bytes；本次日志未见 `CS8600`。保留警告 `NU1510`（`Microsoft.Extensions.Logging.Abstractions` 可移除提示）和 `APPX1901`（未设置 `DefaultLanguage`，回退到 `zh-CN`）。日志：`.work/reactor-release-after-controlled-bridge.log`。

**NuGet pack：** 首次 `dotnet pack -c Release --no-build --no-restore` 未指定平台，pack target 按 AnyCPU 路径查找 `bin\Release\net11.0-windows10.0.26100.0\Reactor\App.xbf`，而已验证的 VS 构建产物位于 `bin\x64\Release\...`，因此报 `App.xbf was not found`；未生成包。随后显式加 `-p:Platform=x64` 重试，XBF 路径检查通过，但 pack 以 24 条 `NU5118` 失败：`src/Reactor/Reactor.csproj:394-397` 将 `Reactor.Xaml.Cli/bin/Release/net11.0/**/*.*` 的所有文件展平到 `tools/net11.0/%(Filename)%(Extension)`，使 `de/es/fr/it/zh-Hans/zh-Hant` 等目录中的 `Microsoft.CodeAnalysis*.resources.dll` 与已打入根目录的同名资源碰撞。当前任务未修改这段独立 pack 配置；两个 `.work/pack-after-controlled-bridge*` 输出目录均未产生 nupkg/snupkg。日志分别为 `.work/reactor-pack-after-controlled-bridge.log`、`.work/reactor-pack-after-controlled-bridge-x64.log`。

**状态与未决项：** DatePicker/TimePicker Release `CS8600` 编译阻塞已解除；NuGet 包仍未成功生成，故尚未验证包内 `Reactor.dll` 与 `Reactor/App.xbf` 是否同处 `lib/<tfm>`，也未验证 buildTransitive 资源复制。需先查清 CLI 运行所需 satellite resource 的包内相对目录，再以最小打包路径修复重跑 x64 pack 并检查包内容。该 pack 阻塞不是 B-028 的消费者 MSIX recipe 问题。未提交、未 push。


## 2026-11-22 — 按冻结版官方 Roslyn satellite 策略解除 Release pack 重复项

**官方依据与最小修改：** 冻结 commit `68892293142959bb51a36cdd497ed6d28f08c08d` 的 `src/Reactor.Cli/Reactor.Cli.csproj` 明确设置 `<SatelliteResourceLanguages>en</SatelliteResourceLanguages>`；注释说明 Roslyn 携带约 13 种本地化 satellite，增加约 1.9 MB，而 CLI 只输出部分 Roslyn 文本，不值得随工具包分发。不可变来源：[冻结版官方 Reactor.Cli.csproj](https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/68892293142959bb51a36cdd497ed6d28f08c08d/src/Reactor.Cli/Reactor.Cli.csproj)。冻结版没有本地的 `Reactor.Xaml.Cli` 项目或相同的扁平 glob；本次不伪称文件逐行同源，而是将官方对 Roslyn satellite 的精确项目属性复制到本地 build-time helper。

本地仅修改 `src/Reactor.Xaml.Cli/Reactor.Xaml.Cli.csproj`：新增同值 `SatelliteResourceLanguages=en` 和对应说明。`Reactor.csproj` 的打包 glob 与 `PackagePath=tools/net11.0/%(Filename)%(Extension)` 均未改；其先前错误地把多文化 satellite 展平的根因由官方同一属性直接消除。该 helper 是 UWP XAML 导出工具，不在 BASELINE 的 9 个官方复制项目或 FILE-MAPPING.csv 中，因此不增造官方映射行；冻结版 `Reactor.Cli` 是该设置的来源。

**行为语义：** 改前工具输出保留 Roslyn 的多语言 satellite；改后只允许英语资源（本次 clean build 未生成 Roslyn satellite 文件，英文中性资源由主程序集提供）。变化限于 Roslyn 诊断消息的本地化覆盖，不改生成 XAML、语法解析、程序集引用或调用流程；与冻结版官方 CLI 的取舍一致。没有删除工具依赖、压制 NU5118、关闭 warning 或改为扁平丢弃重复包项。

**构建与打包：** `dotnet clean` 曾因误带其不支持的 `--no-restore` 返回 MSB1001，未执行清理；改用普通 `dotnet clean ... -c Release` 后退出码 0。随后 `dotnet build src/Reactor.Xaml.Cli/Reactor.Xaml.Cli.csproj -c Release --no-restore` 退出码 0，0 warnings/0 errors；清理后的输出不含 `Microsoft.CodeAnalysis*.resources.dll` 文化目录。已通过 VS Framework MSBuild Release x64 Rebuild 的 Reactor 主项目未变，再执行 `dotnet pack src/Reactor/Reactor.csproj -c Release -p:Platform=x64 --no-build --no-restore --output .work/pack-after-official-satellite-setting`，退出码 0；生成 `.nupkg` 与 `.snupkg`，仅保留 NU1510 提示。日志：`.work/reactor-xaml-cli-release-clean.log`、`.work/reactor-xaml-cli-release-build.log`、`.work/reactor-pack-after-official-satellite-setting.log`。

**nupkg 检查：** `Reactor.Uwp.0.1.0-alpha.15.nupkg` 共 39 项；只有一个 `lib` TFM（`net11.0-windows10.0.26100`），其中 `Reactor.dll` 与 `Reactor/App.xbf` 同处该 TFM；`tools/net11.0/Reactor.Xaml.Cli.dll` 存在，Roslyn localized satellite 数为 0。包内 `buildTransitive/Reactor.Uwp.targets` 存在，并声明从 `lib/**/Reactor.pri` 和 `lib/**/Reactor/App.xbf` 复制到 output/publish，元数据为 `PreserveNewest`。因此 Release NuGet pack 与 XBF 同 TFM 布局验证通过；实际 PackageReference 消费项目运行期复制仍须由独立 consumer probe 验证，不在本次声称通过范围内。

**台账：** 本次新改文件只有 `src/Reactor.Xaml.Cli/Reactor.Xaml.Cli.csproj` 和迁移文档；未改 `Reactor.csproj`、官方基线、XBF targets 或 FILE-MAPPING.csv。此前的 WrapperGenerator `h(s,e)` 修复仍保留，OriginalHash 未变。Release build/pack 阻塞 B-029 可就包结构验证范围关闭；consumer copy 与根 XAML 实际加载仍按 B-027 等条目跟踪。未提交、未 push。


## 2026-11-23 — Reactor.Uwp alpha.15 PackageReference 消费者端到端验证（B-021 / B-027）

**范围与基线：** 对已打包的 `.work/pack-after-official-satellite-setting/Reactor.Uwp.0.1.0-alpha.15.nupkg`（SHA-256 `B47413BCDB408DDC2C679CE229BAEF76908D1003FD91C76963269026498B7E8E`）执行独立消费者测试。消费者只有 `PackageReference Include="Reactor.Uwp" Version="0.1.0-alpha.15"`，独立包身份 `ReactorForUwp.NugetConsumerProbe`；未修改模板/Gallery、框架源码或待测包。只读 `git ls-remote` 得到远端 `main=14172dce0af5887c13493a0e345d76e09241cd33`，与冻结值 `68892293142959bb51a36cdd497ed6d28f08c08d` 不同；依据用户此前“继续”授权仅继续本次不改官方入口/源码/基线的消费者验证，不把远端版本当冻结基线。

**构建探针修正：** 首轮 VS Framework MSBuild 因 NuGet 全局包缓存位于消费者项目目录内，UWP 默认 `**/*.xaml` Page glob 把缓存中的 `Microsoft.Windows.SDK.BuildTools.MSIX` 属性页 XAML 当作应用页面，报 `WMC0001`。MSBuild `-getItem:Page` 显示这些项的 `DefiningProject` 是 VS 的 ModernNET 默认项 props，证实是探针目录布局污染，不是 Reactor XBF 编译错误。仅将探针缓存移至项目目录外的 `.work/nuget-package-consumer-e2e-packages` 并更新该探针的 `NuGet.Config`；重新评估后 `Page` 项数为 0，未用项目侧 `Page Remove` 遮蔽错误，也未改产品文件。

**消费者构建与文件复制：** 使用 VS Framework MSBuild x64 Debug Rebuild；Restore 退出码 0，Rebuild 退出码 1。XAML generator 执行并报告 0 个应用 Page，C# 编译生成消费者 DLL；随后 MSIX `WinAppSdkGenerateAppxPackageRecipe` 报 `APPX0002` / `MSB4018`，栈落在 `MrmSupportLibrary.GetLocation` 的 `NullReferenceException`（与 B-028 同类），所以完整 MSIX recipe 未通过。失败前布局已生成 `AppxManifest.xml`、`resources.pri`、消费者 EXE/DLL、`Reactor.dll`，且 PackageReference buildTransitive target 将包内 `Reactor/App.xbf` 复制到输出根下的 `Reactor/App.xbf`。消费者 XBF 为 641 bytes，SHA-256 `252F06450EF855270B8C1DF26088B3DD8E437C8389D2AF7D2A267BC28D6DE4A7`，与恢复包目录中的包内 XBF 完全一致；这证明文件复制，不等于 XAML 加载。

**PRI 与运行时：** 分别用 Windows SDK MakePri 10.0.28000.0 及构建所用 SDK 10.0.26100.0 对消费者 `resources.pri` 执行 dump，均只有 4 个应用 Assets 命名资源（Square150、Square44、StoreLogo、Wide310），没有 `Reactor/App.xbf`/`.xbf` 条目。随后以唯一身份 `Add-AppxPackage -Register` 成功（`Status=Ok`、InstallLocation 指向隔离布局），通过 `shell:AppsFolder` 激活；约 5 秒后 LocalState 探针记录 `ROOT_RENDERED=1`、`APP_XBF_EXISTS=True`、长度与 SHA-256 与包内相同。实际资源形态为 `APPLICATION_RESOURCES_TYPE=Windows.UI.Xaml.ResourceDictionary`、`APPLICATION_RESOURCES_IS_XAML_CONTROLS_RESOURCES=False`、`MERGED_XAML_CONTROLS_RESOURCES_COUNT=1`。对照本地 `ReactorApp.cs` 的根加载判据注释（§18，约 2015–2020 行）：ApplicationDefinition XBF 物化时 XamlControlsResources 应是 `Application.Resources` 本身且 merged 数为 0；本次是普通字典 + 一份 merged 控件资源，属于 C# fallback 形态。故应用首帧能画出只证明回退启动，不证明根 `App.xbf` 被平台加载。检查未见匹配该测试 EXE 的 Application Error / WER 崩溃事件。

**判定：** PackageReference 包身份、输出复制、独立松散注册、激活和 fallback 首帧渲染均通过；`resources.pri` 未索引根 XBF，且运行时对象树呈 fallback 形态，因此“消费者找到并加载 `Reactor/App.xbf`”端到端验证 **未通过**（更精确地说：物理文件可找到，根 XBF 自动物化未发生/未证实）。完整 MSIX recipe 仍失败，B-028 未解除。没有人工重建/模拟 XBF，也没有修改包或 Reactor 源码。

**清理与证据：** 测试包在证据落盘后已从当前用户移除，复查无该 PackageFamilyName 注册残留。CloseMainWindow 请求后测试进程仍在，故只对路径严格匹配隔离 EXE 的 PID 做了测试清理强停；这不是把它记作应用崩溃或正常退出。主要证据位于 `.work/nuget-package-consumer-e2e/evidence/consumer-build-after-cache-move.log`、`consumer-resources-pri-dump-sdk26100.xml`、`consumer-runtime-probe.log`、`consumer-loose-registration-activation.log`。无官方源码变更，`FILE-MAPPING.csv` 无本次状态变化；未提交、未 push。


## 2026-11-26 — 应用入口封装对齐官方 InitializeComponent 调用

**范围与官方证据**：只处理入口链 `ReactorApp.Run → StartApplication → Application.Start → new ReactorApplication()` 中本地缺失的一步。冻结基线 `6889229` 与当前 main `8ed5346` 两版 `ReactorApp.cs` 的 `ReactorApplication()` 构造第一行均为 `InitializeComponent()`（frozen:1507 / current:1514），随后才挂 `UnhandledException`；两版 `Run<TRoot>` / `StartApplication` 与本地同形（STA→InitProcess→Options→Application.Start→DispatcherQueueSynchronizationContext→new App()）。官方 `ReactorApplication.xaml` 在框架项目里是普通 Page（非 ApplicationDefinition），`Reactor.targets` 注释明确 `ReactorApplication.InitializeComponent loads XAML resources from these sidecar assets`。来源：https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/68892293142959bb51a36cdd497ed6d28f08c08d/src/Reactor/Hosting/ReactorApp.cs 、https://raw.githubusercontent.com/microsoft/microsoft-ui-reactor/8ed5346f9c234136535e7ffd2babf9d82ca908da/src/Reactor/Hosting/ReactorApp.cs 。只读取证副本落在 `.work/official-behavior-20261126/`。

**本地差异根因**：本地 `ReactorApplication()` 构造没有 `InitializeComponent()`；仓库里虽有一份 UWP XAML 编译器生成物的手写等价实现 `Hosting/ReactorApplication.AppXaml.cs`（只置 `_contentLoaded` + DEBUG 钩子、不做 LoadComponent），但 `Reactor.csproj` 无条件 `Compile Remove` 把它排除。结果：VS MSBuild 路径生成 `App.g.i.cs`（含 InitializeComponent）但没人调用；dotnet build 路径连定义都没有。入口形状与官方不一致，且 DEBUG 绑定失败诊断钩子缺失——这是「功能无法加载时缺少诊断信号」的入口侧成因。

**最小修改**：
- `src/Reactor/Hosting/ReactorApp.cs`：`ReactorApplication()` 构造最前面调用 `InitializeComponent()`，位置与官方一致（在 `UnhandledException` 挂载之前）。这是 App.xaml ApplicationDefinition 对应的 UWP 生成形态：`obj/x64/Release/.../App.g.i.cs` 实测只置 `_contentLoaded` + DEBUG 钩子，不调 LoadComponent、不读 `Resources`，因此不会触发 UWP 构造期 `Application.Resources` getter 的 `0x8000FFFF`。旧 `Hosting/ReactorApplication.xaml` 的 Page/Nested 形态生成物带 `LoadComponent(...Nested)`，仍不调用且已由 `Page Remove` 排除；原注释中相关实测结论保留。
- `src/Reactor/Reactor.csproj`：`Compile Remove="Hosting\ReactorApplication.AppXaml.cs"` 改为带条件——仅当 `$(MSBuildExtensionsPath)\Microsoft\WindowsXaml` 存在（VS MSBuild）时排除手写版、用编译生成的 `App.g.i.cs`；dotnet build 路径保留手写版，避免 `InitializeComponent()` 的 CS0103。条件与仓库已有的 `Reactor.XamlGen.targets:_ReactorHasWindowsXamlTargets` 同源；VS 侧该目录实测存在。

**行为语义**：官方在构造期通过 InitializeComponent 使 `Application.Resources` 就是 `XamlControlsResources`；UWP 生成形态不做 LoadComponent、XBF 由平台在构造返回后物化，因此本次只对齐调用形状与 DEBUG 钩子，不声称 Resources 在构造期就绪。控件资源仍由既有排队 C# bootstrap + `StartPrimaryUi` 兜底负责，时机与 2026-11-08 实测一致；未改 bootstrap、未改主题路径。旧 Page/Nested 路径的崩溃约束未被推翻。

**验证**：`dotnet build src/Reactor/Reactor.csproj --no-restore -p:Platform=x64` 退出码 0（1 warning NU1510、0 error），Reactor.dll 生成。VS Framework MSBuild 直接调用被本机安全策略拒绝，本轮未跑 Release 构建；条件排重的 VS 分支依据目录存在性与生成文件实测确认，尚待下次可用 VS MSBuild 时复验。未运行消费者 E2E，未改打包/PRI/targets，未提交、未 push。

**台账**：两条映射项原状态均为 `MODIFIED`，OriginalHash 不变，仅在本条记录修改理由；未新增/删除官方文件。

## 2026-11-27 — 官方三段式 XAML 编译桥接落地（net 下直接产 UWP XBF）

**官方形状**：`microsoft.windowsappsdk.winui/2.2.1` 在 `MSBuildRuntimeType=Core` 时用 `tools/net6.0` 的 `InputSerializer` 把 MSBuild 输入写成 JSON，`Exec` 调 `tools/net472/XamlCompiler.exe`，`OutputDeserializer` 读回生成文件与日志；exe 只是 `CompileXamlInternal` 的薄跳板，错误信息通过 JSON 回传而非退出码。反编译确认官方内核硬编码 `Microsoft.UI.Xaml.Markup.IXamlType`，不能直接编 UWP；Kits UWP 内核硬编码 `Windows.UI.Xaml.Markup.IXamlType`，因此桥接的是 Kits 内核而非官方 exe 本身。

**新增产品文件**：
- `tools/uwp-xaml-bridge/`：`InputModel.cs`、`BridgeEngine/Engine.cs`（反射调用 Kits `CompileXaml` 并提供 `IBuildEngine`）、`Program.cs`、`UwpXamlBridge.csproj`、`UwpXamlBridge.exe.config`，以及 `prebuilt/` 下随仓库携带的 exe/依赖。exe 只做 JSON → Kits task → JSON 的跳板，与官方 exe 角色一致。
- `src/Reactor.Xaml.Interop/`：`InputSerializer` / `OutputDeserializer` 两个 Core MSBuild task + 数据模型/源生成 JSON context，以及 `prebuilt/Reactor.Xaml.Interop.dll`。
- `src/Reactor/build/Reactor.XamlBridge.targets`、`Reactor.XamlBridge.App.xaml`：`_ReactorXamlBridgePass1`（BeforeCompile，产 `.g.cs` 与 saved state）与 `_ReactorXamlBridgePass2`（After Compile，产 XBF 并复制到 `$(TargetDir)$(ReactorXamlResourcePath)`）。默认只在 Core MSBuild + UWP WinExe + 工具齐全时启用；`-p:ReactorXamlBridge=false` 或 `ReactorXamlXbfHost=true` 可让位给 VS 路径。
- 导入点：`src/Reactor/build/Reactor.targets` 与根 `Directory.Build.targets`。`Reactor.csproj` 增加 targets/合成 App XAML/prebuilt 工具的 pack 项。

**关键根因与修正（PoC → 产品）**：
1. `WMC9999: path1` 空参数：Kits 内核只看 `GenXbf32Path/GenXbf64Path`，从 `PlatformXmlDir\Platform.xml` 推 SDK 版本；只设 `GenXbfPath` 或把 `PlatformXmlDir` 指向文件本身都不够。修正为传 SDK 根目录 + UAP 平台版本目录。
2. `XamlDomValidator.ProcessClassName` 空引用：`ReferenceAssemblyPaths` 在 Core 构建为空，补 SDK `UnionMetadata`/`References` 目录与 `@(ReferencePath)` 目录。
3. `WMC1006`/`WMC0901`：WinUI2 `Microsoft.UI.Xaml.Projection.dll` 必须保留，WinUI3 `Microsoft.Windows.UI.Xaml.dll` 必须排除；WinUI2 `Microsoft.UI.Xaml.winmd` 与 SDK `Windows.winmd` 同类型，二选一（保留 WinUI2 winmd）。补 GAC `System.Runtime.WindowsRuntime.UI.Xaml`、`System.Runtime.WindowsRuntime` 与 net11 `System.Security.Permissions.dll` 转发。
4. Pass2 `CSharpTypeInfoPass2.TransformText` 空引用：Kits 无条件调用类型信息生成，`NoTypeInfoCodeGen` 只抑制写文件；示例工程没有 `ApplicationDefinition`，`AppXamlInfo` 为 null。用只喂给编译器的合成 `Reactor.XamlBridge.App.xaml`（不进消费方 `Compile`）补齐，并把它的 XBF 从复制清单中排除。
5. 工具 DLL 自锁（MSB3027）：Core MSBuild 加载 task DLL 的同时经 ProjectReference 重建它会失败；改为随仓库携带 `prebuilt/`（与 `Reactor.Uwp.Native/prebuilt` 同策略），干净检出无需先手工构建工具。

**验证**：`dotnet build samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Debug --no-restore -p:Platform=x64 -t:Rebuild -m:1` 退出码 0，`0 error`；Pass1 生成 1 个 `.g.cs`，Pass2 生成并复制 2 个页面 XBF（`ReactorXaml/ShellSkeleton_BuildHome.xbf`、`ReactorXaml/ShellSkeleton_BuildShellNav.xbf`），合成 App 的 XBF 不再复制。诊断信息显示使用的是 `prebuilt/UwpXamlBridge.exe`。`dotnet pack` 仍因框架自身 `Reactor/App.xbf` + `Reactor.pri` 未由 dotnet 生成而失败（见 BLOCKERS 新条目），本轮未生成 nupkg。`samples/ReactorGallery` 无 `[ReactorXaml]` 页面，桥接在 Pass1/Pass2 静默跳过，同为 0 error；期间修正了 Pass2 重复填充页面项导致的 `WMC1013 duplicate project path`。未提交、未 push。

## 2026-11-27 — 全套测试回归（未改源码）

**测试入口盘点**：仓库没有 `.sln`；`tests/Reactor.Migration` 是官方语料编译探针，不是 xunit/MSTest/NUnit 测试项目；`BASELINE.md` 明确排除上游 `tests/`。因此本轮没有可执行的 `dotnet test` 单元测试，改跑仓库实际存在的构建、样例、工具、探针、打包和发布守门。

**通过项**：
- `src/Reactor` Debug x64 `Rebuild`：0 error / 2 warning（NU1510）。
- `src/Reactor.Advanced` Debug x64 `Rebuild`：0 error / 13 warning（NU1510 + NU1900 + WindowsBase MSB3277）。
- `src/Reactor`、`src/Reactor.Advanced` Release：在显式降级 NuGet 警告（`-p:TreatWarningsAsErrors=false -p:NuGetAudit=false`）后 0 error；严格 CI 口径失败见下。
- `samples/UWPTemplate.Reactor` Debug x64 `Rebuild`：0 error；Pass1 生成 1 个 `.g.cs`，Pass2 生成并复制 `ShellSkeleton_BuildHome.xbf` / `ShellSkeleton_BuildShellNav.xbf`；剩余非致命 `WMC1004`。
- `samples/ReactorGallery` Debug x64 `Rebuild`：0 error；无 `[ReactorXaml]` 页面，桥接 Pass1/Pass2 静默跳过。
- `UwpXamlBridge`、`BridgeEngine`、`Reactor.Xaml.Interop` 及其余 5 个工具工程 Release 构建全部 0 error / 0 warning。
- `tools/Reactor.Xaml.Generator.Verify` 运行退出 0。
- `dotnet publish samples/UWPTemplate.Reactor -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64`：0 error；AOT 产物生成，残留一条非致命 `IL2036`。
- `tools/verify-release-clean.ps1 -SkipLaunch` 对新 AOT exe：8 个诊断锚点全部不存在。
- 完整迁移探针（`--full`，34 组 / 357 文件）跑完：零错误 251，含形状码可搬动 266，去重错误 375，独立卡点 346；分桶 real=3（2 名）。本轮 evidence 存入 `.work/test-run-20261127/`，`probe.manifest.txt` 与 `migration-blockers.md` 已恢复原状，未留下台账漂移。

**失败/阻塞**：
- 严格 CI 口径 Release build/pack 失败：`NU1510`（显式 `Microsoft.Extensions.Logging.Abstractions` 在 SDK 11 自动可用）在 `TreatWarningsAsErrors=true` 下成为 error；本机离线又叠加 `NU1900`（无法访问 nuget.org service index）。降级这两类 NuGet 警告后，Release 编译和 AOT publish 均成功。
- `dotnet pack` 即使降级警告仍因 B-030 失败：`Reactor.csproj:286` 找不到 `$(TargetDir)Reactor\App.xbf`，本轮未生成 nupkg，CI 工作流里的双架构原生桥包内容校验未执行。
- `tools/verify-gallery-untouched.py` 失败：本地官方克隆仍停在 `74791562`，而冻结基线为 `68892293`；`git ls-remote` 因 TLS handshake 失败无法更新/核对远端，故 8 个未登记差异不能据此判定为本地回归。
- 测试结束后 `git status` 与测试前一致；本轮没有新增源码改动。

## 2026-11-27 — 根 XAML/PRI 与 CI 警告门对齐（B-030 解除）

**取证结论**：官方 `microsoft.ui.reactor 0.1.0-preview.16` 的 `Reactor.pri` 只有一条资源：`EmbeddedData` 形式的 `ms-resource://Reactor/Files/Reactor/Hosting/ReactorApplication.xbf`；散落的 `ReactorApplication.xbf` 只是 sidecar。真正被原生 XAML 装载链消费的是 PRI 内嵌数据。Windows Kits 的 `makepri` 默认只把 `.xbf` 编成 Path 候选，必须走 `EMBEDFILES` indexer（`embed\embed.resfiles` + `priconfig.xml`）才能得到与官方同形的 `EmbeddedData`；本机最小探针已实测验证。

**本轮改动**：
- `src/Reactor/build/Reactor.XamlBridge.targets`：新增 `_ReactorXamlBridgeRootPass1` / `_ReactorXamlBridgeRootPass2`，让 Library 形态的 `src/Reactor` 也能走同一套三段式桥。根 App 的 Pass1 只产 saved state，不把生成的 `App.g.i.cs` 塞进 `Compile`，保留手写 `ReactorApplication.AppXaml.cs` 的官方等价实现；Pass2 产出 `$(TargetDir)Reactor\App.xbf`、复制 `Reactor\App.xaml`，并用 Kits `makepri` 把它们打成 `$(TargetDir)Reactor.pri`（PRI map=`Reactor`，资源 URI=`ms-resource://Reactor/Files/Reactor/App.xbf`，Candidate=`EmbeddedData`）。生成中间目录补了 `$(IntermediateOutputPath)` 尚未解析时的回退，避免 `App.g.i.cs` 掉到项目根并被默认 Compile glob 收进去。
- `src/Reactor/build/Reactor.RootPriConfig.xml`：只索引 `embed\Reactor\App.xbf` 的最小 priconfig，形状对齐官方包内 PRI。
- `src/Reactor/Reactor.csproj`：Core MSBuild 下把物理 `App.xaml` 注册为 `ApplicationDefinition` 并打开 root 模式；显式导入桥接 targets（Reactor 自身命中的是 `src/Directory.Build.targets`，不会导入仓库根那份）；排除历史遗留项目根生成目录；移除 `Microsoft.Extensions.Logging.Abstractions` 显式 PackageReference（SDK 11 自动可用，消除 NU1510）；pack 错误文案改为指向 dotnet 构建产物。
- `src/Directory.Build.props`：root 模式属性提前到 targets 导入前求值；Release 下把 `NU1900` 加进 `WarningsNotAsErrors`（离线审计告警，与官方文档守门先例一致；真实 NU1901-NU1904 仍会阻断）。
- 清理了早期桥接误写到 `src/Reactor/ReactorXamlBridge/` 的生成文件。

**验证**：
- `src/Reactor` Debug x64 `Rebuild`：0 error；根 Pass1/Pass2 均运行，产出 `Reactor\App.xbf` + `Reactor.pri`；`makepri dump -dt detailed` 确认只有一条 `EmbeddedData` 资源，URI 为 `ms-resource://Reactor/Files/Reactor/App.xbf`。
- `src/Reactor` Release x64 `Rebuild`（严格警告门，未降级 NU1900）：0 error；剩余 13 warning（NU1900 离线审计 + WMC1004 + 既有 MSB3277）。
- `dotnet pack src/Reactor/Reactor.csproj -c Release -p:Version=0.1.0-test`（CI 默认 AnyCPU 口径）：退出码 0，产出 `.nupkg` + `.snupkg`；包内含 `lib/net11.0-windows10.0.26100/Reactor.pri`、`Reactor/App.xaml`、`Reactor/App.xbf`、`tools/uwp-xaml-bridge/*`，以及 `runtimes/win-x64|win-arm64/native/Reactor.Uwp.Native.dll`；`content/obj/...` 误打包已通过 `Pack="false"` 消除。
- `samples/UWPTemplate.Reactor` Debug x64 `Rebuild`：0 error；消费方桥仍生成 1 个 `.g.cs` + 2 个页面 XBF；`samples/ReactorGallery` Debug x64 `Rebuild`：0 error。
- 证据日志在 `.work/root-xaml-align/`。

**仍未闭环**：我们的根资源 URI 是 `Reactor/App.xbf`（沿用本仓 UWP `App.xaml` basename 与历史 VS 产物），官方是 `Reactor/Hosting/ReactorApplication.xbf`；两者都通过各自 PRI 的 `EmbeddedData` 提供根 XBF。构建与打包闭环已对齐，但 PackageReference 消费方运行时是否按该 URI 自动物化根资源（B-021/B-027）仍未做实机复测，MSIX recipe（B-028）也未复测。未提交、未 push。

### 2026-11-27 网络节点切换：离线阻塞解除，严格 CI 口径全绿

**网络诊断（clashuwp-cli，AppService 通道而非 TCP loopback）**：`doctor --target https://github.com` 数据面 FAIL；`groups` 显示生效订阅 iKuuu_V2 的 7 个日本节点 `delay` 全为 HTTP 504。`--force subuse starlink.aliyundeepsearch.sbs-...` 切到「星链机场」（32 节点）后 github 200/898ms，`git ls-remote origin refs/heads/main` 返回 `73a694d`。`curl -I https://api.nuget.org/v3/index.json` 仍失败（rule 模式下 nuget.org 走 DIRECT）；临时 `mode global` 后 nuget 302 正常、`dotnet restore -p:NuGetAudit=true` 的 NU1900 归零，验证完成即 `mode rule` 恢复。**这是运行时网络配置变更，不改仓库代码**：订阅由 iKuuu_V2 切到星链机场（保持当前可用节点），分流模式已还原 rule。

**联网复测结果**：
- `dotnet restore src/Reactor -p:NuGetAudit=true --force`（global 模式）：NU1900 计数 0；确认此前的 NU1900 是纯离线环境告警，不是代码缺陷。
- `dotnet build src/Reactor -c Release -p:Platform=x64 -t:Rebuild`（严格警告门，无降级）：0 error / 1 warning（仅 WMC1004）。
- `dotnet pack src/Reactor -c Release -p:Version=0.1.0-online`（CI 默认 AnyCPU，无 `-p:Platform`）：退出码 0，产出 nupkg + snupkg；CI 双架构原生桥校验（`runtimes/win-x64|win-arm64/native/Reactor.Uwp.Native.dll`）与根资源（`Reactor.pri` / `Reactor/App.xaml` / `Reactor/App.xbf` / 桥接工具）全部命中。证据日志在 `.work/root-xaml-align/12..15-*`。

**官方语料守门判定（基线不可判 → 可判）**：`git fetch origin --prune` 成功，本地官方克隆从 `74791562` 追到 origin/main `73a694d`；冻结基线 `68892293` 对象存在。用三份语料分别跑 `verify-gallery-untouched.py`：冻结基线 10 个未登记差异、当前 main 21 个、本仓移植所参照的本地克隆 `74791562` **8 个**。对照 `git log --diff-filter=A` 与 ADAPTATION-LOG 第 79/96/300/344 行判定：这 8 个是 2026-11-08/09 有正式提交与台账登记的 UWP 平台适配（`GalleryTheme`/`GalleryShell`/`PageRouter`/`SettingsPage`/`GalleryControls` 的主题机制，入口外壳 `App.cs`，诊断 `GalleryEntryDiagnostics`/`HangWatchdog`），不是本轮偷改官方示例；本仓 `samples/ReactorGallery` git status 干净。守门脚本的 `KNOWN_REWRITES` 只登记了 3 个文件，未跟上这批历史适配——属守门白名单台账欠账，而非 Gallery 回归。日志在 `.work/test-run-20261127/20..22-gate-*`。未提交、未 push。

### 2026-11-27 — winapp CLI 实机验证：B-021/B-027 启动链与 B-028 MSIX

用 `winapp run`（folder 模式，debug-sign + 注册 + 启动）实机跑 `samples/UWPTemplate.Reactor` Debug x64 布局：先用 `run-...ps1 -PriOnly` 备齐 `AppxManifest.xml` / `Assets` / `resources.pri` / 主题与 App XBF（不注册），再 `winapp run <layout> --manifest ... --detach --json`，返回 `AUMID=Microsoft.UI.Reactor.UwpTemplate_y0tg80em3rma2!App`、`ProcessId=25300`。窗口挂在 `ApplicationFrameHost`（PID 9544）下，`ui screenshot` 截到标题「UWP 模板」、`ui inspect --window <hwnd>` 得到 20 个元素：标题、返回/关闭导航、主页文本「欢迎来到主页，这是一个 UWP 模板应用」、「查看Github仓库」按钮，控件样式正常渲染。进程与开发注册均已清理（`winapp unregister` 返回 `Unregistered: ..._x64__y0tg80em3rma2`）。**结论：启动链与 XAML 资源加载在实机正常，未见根 XBF 加载失败症状。**

`winapp package <layout> --no-sign` 对同一布局打 MSIX：退出 0，产出 147 MB / 596 文件包，`09-package.log` 无 `APPX0002` / `MrmSupportLibrary` 错误；`makeappx unpack` 直接解包成功，包内 `AppxManifest.xml` / `resources.pri` / `Reactor.pri` / `UwpTemplateReactor.exe` 齐全。**结论：MSIX 打包在 winapp 路径下可通过**，B-028 原配方（`WinAppSdkGenerateAppxPackageRecipe` 的 NullReference）不是全局不可打包，仅那条 MSBuild recipe 路径仍未修。证据日志/截图在 `.work/winapp-run-20261127/`。未提交、未 push。

### 2026-11-28 — GetXmlnsDefinitions 空数组归一（XAML 能力验证发现）

干净 PackageReference 消费方的能力探针（`CAP_MD XMLNS raw=NULL`）实测：`IXamlMetadataProvider.GetXmlnsDefinitions()` 返回 null，调用方 `.Length` 直接 NullReference。根因是本仓 `ReactorProvider` 在消费方没有生成 provider 时回退到 WinUI2 `XamlControlsXamlMetaDataProvider`，其 `GetXmlnsDefinitions()` 返回 null；官方 WinUI3 生成的 provider 返回数组，因此官方同形实现（`ReactorApp.cs:1741-1764`）在 UWP 上不成立。按接口契约最小修复：`ReactorApp.cs:2425-2426` 对 reactor / host 两侧各加 `?? []`（registered 侧官方本来就有此保护）。未改变 provider 链顺序、类型解析或资源语义。修复后需重新验证 XMLNS 返回空数组且 85 个控件仍全量实例化。未提交、未 push。

### 2026-11-27 — 根 XBF 运行时物化闭环：B-021 / B-027 关闭

此前 P0 开放项「PackageReference 消费方是否真正物化 `Reactor/App.xbf`」以干净消费方 + 实机探针闭环，结论是**已物化**，但物化路径与本仓先前假设不同，纠正如下：

**机制纠正（对齐官方的真实形状）**：官方 `ReactorApplication` 构造函数第一行 `InitializeComponent()`，注释原文 "letting the XAML runtime activate it through **LoadComponent** during Application construction"；库里的 `ReactorApplication.xaml` 走的是 Page/Nested 形状（生成物带 `Application.LoadComponent(this, uri, Nested)`），不是「应用项目 App.xaml 由框架隐式物化」。本仓 §18 早先判断「删掉 LoadComponent、等框架隐式物化」只对**应用自己**的 App.xaml 成立，对**库提供**的 Application 派生类不成立——实测消费方 `Application.Resources` 一直是普通 ResourceDictionary + merged XamlControlsResources（C# fallback），即根 XBF 从未被物化。

**探针实测（决定证据）**：干净 PackageReference 消费方（`0.1.0-online` 包，清单补 `Microsoft.UI.Xaml.2.8` + `Microsoft.VCLibs.140.00.Debug` 框架依赖——缺它会 `0x80040154` 类未注册崩溃），在引导回调里对三个 URI 试 `Application.LoadComponent(this, uri, Application)`：
- `ms-appx:///Reactor/App.xaml` → **HR=0**，`Application.Resources` 变 `Microsoft.UI.Xaml.Controls.XamlControlsResources`、`merged=0`；
- `ms-appx:///Reactor/Hosting/ReactorApplication.xaml`（官方 basename）→ `0x802B000A`；
- `ms-appx://Reactor/Files/Reactor/App.xbf`（PRI 内 XBF 名）→ `0x802B000A`。
构造期同样调用全部 `0x8000FFFF`（§18.3 复现），时机窗口必须在 ctor 返回之后。

**产品改动**：`src/Reactor/Hosting/ReactorApp.cs` 新增 `TryLoadRootApplicationXbf()`，在构造函数排队的 `BootstrapWinUi2Resources` DispatcherQueue 回调最前面用 `ms-appx:///Reactor/App.xaml` 显式 LoadComponent；成功后 `Resources` 即 XamlControlsResources，`TryBootstrapCompiledResources` 的 `hasXamlControlsResources` 守卫复用该实例、不重复叠加控件样式；任何失败（缺 XBF / 类型表不全 / x:Class 不一致）静默回落 C# 路径。Debug x64 Reactor 构建 0 error（仅 WMC1004）。

**实机复验**（同一干净消费方，替换新 Reactor.dll/XBF/PRI 后 winapp folder 模式启动）：`APPLICATION_RESOURCES_TYPE=Microsoft.UI.Xaml.Controls.XamlControlsResources`、`IS_XAML_CONTROLS_RESOURCES=True`、`MERGED_XAML_CONTROLS_RESOURCES_COUNT=0`、`ROOT_RENDERED=1`——官方 App.xbf 物化形态达成，不再是 fallback。证据在 `.work/xbf-final-consumer/21-run-final.json` 与对应 LocalState 探针日志。

**已知边界**：手工 `makepri new`（带 `<indexer-config type="PRI"/>` 的 priconfig）在消费方布局同时存在物理 `Reactor/App.xbf` 与 `Reactor.pri` EmbeddedData 时报 `PRI175/PRI277 Conflicting values for resource 'Files/Reactor/App.xbf'`；winapp 默认索引不合并库 PRI，不触发。该冲突只出现在手工脚本路径，标准 dotnet build / winapp 路径不受影响，未改 targets 的官方对齐分发形态。未提交、未 push。

### 2026-11-29 — AOT 重测 + AOT 包内 XAML 资源复验（含一处样例改动）

**发现测错对象（上一轮的错）**：`tools/clean-pair-startup.ps1` 文件头写的是「生产 AOT vs 官方模板」，但 2026-11-28 C 节实际注册的是 `dotnet build` 输出（0.07 MB apphost + 219 个 DLL + `runtimeconfig.json`），不是 `PublishAot=True` 的原生产物。`samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj:32` 与官方参考 `UWPTemplate/UWPTemplate.csproj:11` 都显式开了 AOT，所以上一轮不是同编译形态对照。

**AOT 重测**：`dotnet publish -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64`（exit=0，237 s），产物 16.27 MB 原生 exe + 4 DLL；`samples/run-UWPTemplate.Reactor.ps1 -Aot` 重新松散注册（`Executable=UwpTemplateReactor.exe`，`Status=Ok`）。交错 8 槽带预热：本仓 317.1/310.8 ms vs 官方 326.0/322.5 ms（-8.9/-11.7 ms），c2v 273.2 vs 278.2 ms，工作集 87.7 vs 85.6 MB。上一轮 +589.9 ms 的差距收敛到 ±10 ms 量级，主因是部署了 JIT 输出。详见审计文档 D 节。

**XAML 资源复验（用户质疑"之前的好像不能"）**：不在独立探针壳里做（该壳在 AOT 下始终 `Application.Start` 阶段 `0xc000027b`，只写出 `PROCESS_START`，已放弃），改为真实样例内挂只读自检。新增 `samples/UWPTemplate.Reactor/ResourceProbe.cs`（默认关闭，`LocalState/resource-probe.on` 触发，日志写 `resource-probe.log`），并在 `samples/UWPTemplate.Reactor/AppShell.cs` 的 `Render()` 首行加一行 `ResourceProbe.TryRun()`。自检只读：`TryGetValue` / `GetXamlType` / `XamlReader.Load`，不改 `RequestedTheme`、不写字典。

实机读数（`.work/57-aot-resource-probe.log`，三轮逐字一致）：`RES type=XamlControlsResources isXcr=True merged=1`、`CONTROLS_VERSION=Version2`、`THEME KEYS=Default|Light|HighContrast` 条目 `2228/2228/2209`、`Dark MISSING`（WinUI2 不发独立 Dark，回退 Default）、样例用到的 9 个命名样式 top 全命中、4 个画刷/度量三套字典均命中、`GetXamlType` 对 NavigationView/InfoBar/XamlControlsResources 全 resolved、`META XMLNS raw=len=0`。设置页截图（`.work/58-aot-settings.png`，用 `clean-pair-startup.ps1 -Probe -NoNormalize -NavCaptureMs 4000` 取得）显示 `SettingsCard`/`SettingsExpander`/`ComboBox`/`ToggleSwitch` 正常渲染。

**遗留边界**：`XAMLREADER[MUX_BUTTON_DEFAULT] FAIL hr=0x802B000A "The type 'Button' was not found"`——运行时字符串 XAML 用 `using:Microsoft.UI.Xaml.Controls` 解析不到 WinUI2 类型。机制：WinRT XAML 无反射查找，`XamlReader.Load` 靠 `IXamlMetadataProvider`，`using:` 前缀需先经 `GetXmlnsDefinitions()` 建映射，而 WinUI2 provider 返回 null/空（已由 `?? []` 归一化）。编译期 XBF 路径不受影响（设置页就是证据）。未在官方模板上复跑同一片段，故不判定为对官方实现的偏离。详见审计文档 E 节。

**现场清理（已逐项验证）**：杀进程、日志归档、删除 `resource-probe.on` 开关、卸载 `ReactorForUwp.AotResourceProbe` 探针包；样例内自检保持默认关闭。

**台账口径**：`samples/UWPTemplate.Reactor` 整体在 FILE-MAPPING.csv 中无既有登记行（历史欠账，非本轮造成），本轮只登记新增的 `ResourceProbe.cs`。审计文档同步改动：B 节加口径提醒、C 节结论标注「已由 D 节更新」、新增 D/E 节、新增对等盘点（一）（官方 Reactor 的 XAML 样例，原称 F 节）、新增对等盘点（二）（对照 `../UWP-Blank-Template/UWPTemplate` 即 XAML 版 UWP 模板的能力面，G 节）、结论摘要加指向最新口径的说明。未提交、未 push。

## 2026-11-29 本地化落地：硬编码双语 → 官方 resw + 生成器 + PRI

**起因**：`Strings.cs` 开头自述「resw 不进 makepri 索引，故把键值内建为双语字典」。这是能力欠账，不是设计选择——现在改成资源文件驱动。

**新增/改动**：

- 新增 `samples/UWPTemplate.Reactor/Strings/{en-US,zh-CN}/Resources.resw`：从 `../UWP-Blank-Template/UWPTemplate.Package/Strings` 逐字迁移 33 条（键名保留官方属性标识符形态 `HomeItem.Content` / `Settings_NavCard.Header`），并新增 1 条 `Copyright`（原模板是 `SettingsPage.xaml.cs` 里硬编码的中文格式串）。
- 改 `samples/UWPTemplate.Reactor/Strings.cs`：门面属性名与全部 40 处调用点保持不变，内部改为「PRI 优先 → 物理 resw 回退」。语言解析顺序：`ApplicationLanguages.PrimaryLanguageOverride` → `Languages[0]` → `CurrentUICulture`。
- 改 `samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj`：显式挂 `Reactor.Localization.Generator`（Analyzer）、`AdditionalFiles` 收 resw、`Content` 随输出/发布拷贝、`CompilerVisibleProperty` expose `ReactorLocDefaultLocale`/`ReactorLocMissingKeySeverity`。
- 新增 `samples/UWPTemplate.Reactor/LocaleProbe.cs` + `App.cs` 构造函数调用：语言覆盖诊断臂（默认关闭，`LocalState/strings-locale.on` 的内容即语言标签，空内容 = 复位）。用于验证双语，不参与产品路径。
- 改 `samples/UWPTemplate.Reactor/Program.cs`：调低诊断块位置（只在 `App` 构造函数里生效，见坑 5）；`Package.appxmanifest` 的语言标签 `ZH-CN` → `zh-CN`（BCP-47 规范大小写）。
- 改 `samples/run-UWPTemplate.Reactor.ps1`：① 资源补偿循环加入 `Strings`；② `createconfig` 后删除 priconfig 的 `autoResourcePackage qualifier="Language"` 并清理遗留 `resources.language-*.pri`；③ publish 布局候选改为「按 exe 时间取较新」（原先固定选带 `$(Platform)` 的路径，会注册到旧 exe）。
- 改 `src/Reactor/Reactor.csproj`：补 `CompilerVisibleProperty` 两项，让 `ReactorLocDefaultLocale` 真正传到生成器（此前一直退化为 en-US）。

**实测读数**（AOT 包，松散注册）：PRI 内 64 个 `NamedResource`（30 Files + 34 字符串），`ms-resource://Microsoft.UI.Reactor.UwpTemplate/Resources/HomeItem/Content` 形态；`HomeItem/Content` 两个候选 `Language=en-US → "Home"` / `Language=zh-CN → "主页"`；主 PRI `<Language>` 为 `zh-CN,en-US`；中文系统界面全中文、`PrimaryLanguageOverride=en-US` 后全英文（`Home / Settings / View GitHub repository`）、复位回中文。生成的 `Loc.g.cs` 注释为中文值，证明 `ReactorLocDefaultLocale=zh-CN` 已生效。

**坑（全部是部署/配置层，不是资源没加载）**：① 缺 `CompilerVisibleProperty`，生成器属性等于没写；② `makepri` 默认按 Language 拆语言资源包，松散注册不装语言包 → 非默认语言取不到；③ `ResourceContext.QualifierValues["Language"]` + `GetValue(name, ctx)` 实测不生效（仍返回 zh-CN 候选），改为遍历 `NamedResource.Candidates` 按 Language 限定符自选；④ `Add-AppxPackage -Register` / `Remove-AppxPackage` 会清掉布局里的 `Strings` 目录，运行时必须读 PRI，且 makepri 前要重新补 resw；⑤ `ApplicationData.Current` 在 `Main` 最早期会抛，语言覆盖必须挪到 `App` 构造函数。

**证据**：`.work/69-pri-resw-indexed.xml`、`.work/70-pri-dual-language.xml`、`.work/71-publish.log`、`.work/72-l10n-zh.png`、`.work/73-l10n-en.png`。

**现场状态**：`strings-locale.on` 与 `reactor-strings.log` 已删除，`PrimaryLanguageOverride` 已复位为空；应用当前注册形态为 AOT / `bin/Release/.../win-x64/publish`。未提交、未 push。

## 2026-11-29 工程与生态面全量核对：代码层 0 缺口，缺的是项目/测试/文档

**口径**：以官方仓库 HEAD `74791562c`（2026-10-30）为基线，按「项目 → 文件 → 公开符号」三层做全量差集，不抽样。

**读数**：

- 项目：官方 14 项 / 本仓 14 项（本仓多 5 个 XAML 工具链工程，少 5 个外围工程）。
- 文件：官方 784 / 本仓 679；**核心 9 个项目的文件集 607 对 607，文件名完全一致**；内容相同 369、不同 238（差异集中在 `Hosting/` 的 UWP 适配）。
- 公开符号：以官方 `skills/reactor.api.txt`（6580 行，官方声明为 `Reactor.dll` public surface 的真源）为基线，1085 个符号**实质缺失 0**；仅有 3 条未命中，2 条是 XAML 编译器生成的 `IComponentConnector`（`Connect`/`GetBindingConnector`），1 条是脚本词元边界误报（`Position` 在本仓有 92 处）。
- 官方近期特性逐项验证全部存在：`JumpList.GetRemovedArgumentsAsync`、`ImperativeBridged` 三回调、五个 picker、`GridSize.MinSize/MaxSize`、`DescribeComponent`/`TrySetState`/`Rerender`/`GetAppliedProperties`/`GetReferenceEdges`、`REACTOR_DYM_006`、`Theme.NotifyResourcesChanged`、`.NoIcon()`、`ErrorBoundary`、导航自有 ConnectedAnimation、`ItemsHost.SetCollection`。
- AOT 约束两边一致：`IsAotCompatible=true` + 15 个 IL2*/IL3* 提升为错误 + `ReactorSkipAotAnalysis` 逃生开关；本仓额外加 `net11.0` TFM 条件。
- `Reactor.Advanced` 的 Charting/Docking 未被排除（`#if` 只在 Win2D 两个文件）；托盘宿主 677 行是真实 Win32 移植，不是空壳。
- `ReactorGallery` 页面：官方 121 个 `.cs` 对 121 个，一页没少；本仓另有 4 个 UWP 支撑文件。

**整块缺失**（177 文件）：`Reactor.Devtools`（26）、`Reactor.Cli`（66）、`vs-reactor`（62）、`vscode-reactor`（9）、`Reactor.Interop.WinForms`（4，UWP 无 WinForms，合理缺）。

其中 `Devtools` 是**契约在、实现缺**：`Hosting/Devtools/Contract/IReactorDevtoolsHost.cs` 存在，但 `ReactorDevtoolsBootstrap.Current` 永远 null → `Factories.DevtoolsMenu()` 静默返回 `Empty()`（`Elements/DevtoolsMenuShim.cs:17`），调用成功且无诊断。

**最大缺口**：`tests/` 官方 29 个目录，本仓 `tests/Reactor.Migration` **零 `.cs` 测试源码**（只有 csproj + probe.manifest.txt）。后果是本仓所有结论只能靠 publish + 注册 + 截图人工取证，无法回归——前几节反复出现的"测错部署形态""探针假象""脚本选错布局"根因都在此。

**顺带记录一条同源问题**：官方用 `Microsoft.Windows.SDK.BuildTools.MSIX >= 1.7.260930100` 修 PRI 展开超 MAX_PATH 与 publish 缺 `.pri`；本仓靠手工 `makepri` 绕过，因而撞上 `PRI175/PRI277`。已写进 BLOCKERS.md B-028 作为参照。

**文档**：`docs/Migration/FRAMEWORK-DIFFERENCE-AUDIT.md` 新增 H 节（H.1 方法 / H.2 零缺口证据 / H.3 五个缺失项目 / H.4 测试 29→0 / H.5 样例与文档 / H.6 同源 PRI 问题 / H.7 优先级建议）。未提交、未 push。

## 2026-11-29 PRI 打包的 UWP 官方最佳实践对照（审计 I 节）

**取证来源**：VS 自带的 `Microsoft.AppxPackage.Targets`（VS 18 Community，行号实测）、MS 官方 MakePri 文档（格式特定索引器 / 配置文件 / 配置新增功能三篇）、本仓 `.work/79-pri-detailed.xml`。

**核心发现（机制级）**：官方 PRI 链是**先合成、后展开**——`_GenerateProjectPriFileCore`（targets:1413）先合成 `resources.pri`，`_ExpandPriFiles`（targets:1417，实现 :1846-1866 用 `ExpandPriContent`）再把 PRI 内容单向导出成布局里的物理文件。物理文件是合成结果的产物，不可能反过来成为合成输入。

本仓手工链把「folder 扫物理文件」与「PRI 合并库 pri」放在同一次 `makepri new` 里，于是同一路径若有两个来源就必然 `PRI175 0x80073b0f Duplicate Entry` + `PRI277 Conflicting values`。**这不是平台限制，也不是 MakePri 缺陷，是顺序抄漏了。** 同型报告见 WindowsAppSDK#6439。

**当前状态安全**：布局里没有 `Reactor/` 物理目录，`App.xbf` 在 `resources.pri` 里只有 `type="EmbeddedData"` 一个候选（`.work/79-pri-detailed.xml:491`），故 B-028 的冲突只在"手工把 xbf 拷进布局"的实验路径出现。

**逐条对照结论**（六项一致 / 三项偏离）：

| 关注点 | 判定 |
|---|---|
| 类库 PRI 合并（PRI 索引器）、EmbeddedData、PRI 索引名（Identity Name）、默认限定符、`isDeploymentMergeable` 默认 true、`embed.resfiles` | 与官方一致 |
| PRI 由谁生成（官方 MSBuild `AppxGeneratePriEnabled` vs 本仓脚本 makepri） | 有理由的偏离：CLI 无 wapproj 时 `AppxPackage != true`，`_GetPriFilesFromPayload` 整段不执行 |
| 合成与展开的顺序 | **偏离**，见上 |
| `.xaml` 与 `.xbf` 并存去重（官方 `_LayoutFileXbfXaml`，targets:1596-1598） | 未处理，潜在重复 |
| Language 分包 | 调试妥协：为松散注册取到 en-US 而删掉，正式 MSIX 应恢复 |

**已落地的改动**：`samples/run-UWPTemplate.Reactor.ps1:148-160` 注释纠正——原文写「makepri new 会**自动合并**布局根下的类库 .pri」，实际是 priconfig 里 `<indexer-config type="PRI"/>` 在起作用；同时补了顺序警告，防止恢复物理 xbf 分发时重踩 PRI175。脚本语法校验 0 错误，行为未变。

**待办（已在 I.3 写明修法，本轮未改行为）**：① 合成前删除与库 PRI 同名的物理资源；② folder indexer 收窄/排除库资源子树；③ 长期把该链搬进 MSBuild target（B-030 已有同类先例）。未提交、未 push。


### 2026-11-29 — PRI 生成链改成官方的三份显式清单形状（I.3 第 1、2 条落地）

**做了什么**：新增 `tools/Build-AppPri.ps1`（`New-AppPriResources`），把应用 `resources.pri` 的生成从 `makepri createconfig` 的 **folder 全目录遍历**改成官方 MSBuild 打包链的形状 —— `layout.resfiles` / `resources.resfiles` / `pri.resfiles` 三份显式清单，各开一个 `<index>`（`RESFILES` / `RESW+RESJSON+RESFILES` / `PRI+RESFILES`）。`samples/run-UWPTemplate.Reactor.ps1` 与 `samples/run-ReactorGallery.ps1` 都删掉各自的 40–180 行内联实现，改为调用这一份，避免两条链再分叉。

**读数（同一布局，改前 → 改后）**：

| 项目 | 条目数 | PRI 字节 | 部署耗时 |
|---|---|---|---|
| 模板 | 1034 → 51 | 407,024 → 45,216 | 6m48s（卡死）→ 6.4s |
| 画廊 | 155 → 118 | 14,240 → 11,624 | 17s |

改前 944/1034 条是二进制，其中 `Files/AppX` 500 条 + `Files/AppX.p3old` 242 条来自嵌套旧布局，另外还把树里 18 个 `.pri`（含嵌套那两份）都当输入合并了。**逐 uri 差集核对：字符串条目 0 丢失**，模板丢掉的两条 `Files/Reactor/Hosting/...xbf` 是嵌套 `AppX/Reactor.pri` 带来的重复项（官方只合并布局根那份）。

**两处新坑（实测，已写进实现注释）**：

1. `.resfiles` **自递归**：清单写在布局根，`RESFILES` 索引器把清单本身当 resfiles 再展开 → `makepri` 空转 318s CPU 不结束。**只在第二次运行时复现**（清单已存在），首次运行正常。同时修掉两个假成功：先删旧 `resources.pri`、并同时校验 `$LASTEXITCODE` 与 `ERROR/PRIxxx` 文本。
2. **嵌套布局双索引**：画廊布局根（TFM 目录）里嵌着完整 `win-x64\`，同批图片被索引两遍（117 → 236）。判据改为「自带 `AppxManifest.xml` 或 `resources.pri` 的子目录整棵跳过」。

**功能复验**：模板 `Files/Reactor/App.xbf` 只剩 `EmbeddedData` 一个候选（不再有双来源 → PRI175 不再可触发）；资源探针 `THEME[Default] count=2228` + 类型元数据全 OK；UIA 读到的界面文本仍为「UWP 模板 / 主页 / 设置 / 欢迎来到主页，这是一个 UWP 模板应用」；`Resources/HomeItem/Content` 的 zh-CN「主页」/ en-US「Home」双候选完好。画廊脚本自检「崩溃事件：0」，`activate->window=2780ms`。

**未做**：审计文档 I.3 第 3 条 —— 把该链搬进 `build/Reactor.targets`，让 `dotnet build` 直出正确 PRI、部署脚本只负责注册。当前语义已与官方逐块对齐，但责任边界仍在脚本。未提交、未 push。

### 2026-11-29 — PRI 生成责任搬进构建（I.3 第 3 条落地）

**做了什么**：新增 `src/Reactor/build/Reactor.UwpLayout.ps1`（唯一实现：清单生成 → 资源增量同步 → 未限定图像回退 → PRI）与 `src/Reactor/build/Reactor.UwpLayout.targets`（`AfterTargets="Build"` 用 `$(OutDir)`、`AfterTargets="Publish"` 用 `$(PublishDir)` 各跑一次）。`src/Reactor/build/Reactor.targets` 与根 `Directory.Build.targets` 各加一条 `Import`，包消费方与仓库内消费方共用同一份。`tools/Build-AppPri.ps1` 退化为三行转发；两个样例的 `run-*.ps1` 删掉「生成清单 / 拷资源 / 拷第三方库 / makepri」四段，只保留布局校验与 `Add-AppxPackage -Register`，新增 `-RebuildLayout` 作为兜底。

**为什么放 `src/Reactor/build/`**：那里在 NuGet 包内也存在，消费方零配置拿到同一条链；`tools/` 不随包分发，留在那儿等于逼每个消费方自己抄一份。

**启用条件**：`UseUwp` + `UseUwpTools` + 工程目录有 `Package.appxmanifest`。`src/Reactor` 虽设 `UseUwp` 但无清单，自动不参与。`-p:ReactorGenerateUwpLayout=false` 可整体关掉（实测 PRI mtime 不变）。

**读数（实机）**：

| 项 | 改前（脚本负责） | 改后（构建负责） |
|---|---|---|
| 模板 `resources.pri` | 脚本生成 51 条 / 45,216 B | 构建自动产出 51 条 / 45,320 B |
| 画廊 `resources.pri` | 脚本生成 118 条 / 11,624 B | 构建自动产出 118 条 |
| 部署脚本 | 清单+资源+库资源+PRI+注册 | 校验 + 注册 |
| 第三方库 `.pri` / `.xr.xml` | 硬编码 CommunityToolkit 8.2.251219 一条 | 从 `@(ReferenceCopyLocalPaths)` 派生，实测带入 4 个 CommunityToolkit `.pri` |

**增量判据（第一版是错的，实测后改的）**：先用 MSBuild `Inputs/Outputs`，Inputs 里列了 `$(IntermediateAssembly)` —— 但 dll 每次构建都会重写，于是每轮都判脏、PRI 无条件重扫，`Inputs/Outputs` 只是看起来像增量。改为脚本内判：清单内容不变不落盘；资源用 `Sync-Tree` 只拷 `(Length, LastWriteTimeUtc)` 不一致的文件；PRI 比较「参与索引的候选文件」最大 mtime 与 `resources.pri` mtime（二进制、`AppX*/`、三份清单自身、`resources*.pri` 均排除）。四连实测：不改→skipped，再跑→skipped，`touch` 布局里一个 `.xbf`→重扫，`touch` 一张 `Assets/*.png`→重扫，仅重写 dll→不触发。

**一个会静默毁变量的 PowerShell 坑**：实现文件被部署脚本 dot-source，同时被 MSBuild 以进程方式调用。若用文件顶部 `param(...)` 接参数，dot-source 时 `param` 会把 `$Layout` / `$ProjectDir` 写进调用方作用域，而 PowerShell 变量名不区分大小写 —— 样例脚本里的 `$layout` 会被覆盖成空串，后续路径全错且不报错。改法：文件不带 `param`，进程模式走 `EnvironmentVariables`（`REACTOR_UWP_LAYOUT_*`），用 `$MyInvocation.InvocationName -ne '.'` 区分执行与 dot-source。

**复验**：模板清单 `ProcessorArchitecture=x64` / `Executable=UwpTemplateReactor.exe` / 两条 `PackageDependency` 均由构建写入；`Files/Reactor/App.xbf` 仍只有 `EmbeddedData` 一个候选；资源探针 `THEME[Default] count=2228`、`NAMED[BodyTextBlockStyle] top=True`、`META TYPE[NavigationView] resolved=True`；UIA 读到「UWP 模板 / 主页 / 设置 / 关闭导航」。画廊崩溃事件 0，`activate->window=6711ms`（首帧口径波动，非本轮改动）。

**仍与官方不同**：官方是「合成到 `obj` → `_ExpandPriFiles` 展开进布局」两段，我们在布局上直接合成一段。松散注册下无可观测差异（`Resources/` 与 `Files/` 条目逐条比对过）；做正式 MSIX 打包时应改回两段。未提交、未 push。

## 2026-11-29 构建接管布局后的两个时序缺陷（审计 I.7）

**背景**：I.6 把「清单 + 资源 + PRI」从部署脚本搬进 `dotnet build`。单次干净构建通过，但做「清空重建 / 换参数重建」的复现时挖出两个只在**特定构建序列**下才出现的缺陷——都不在首次构建里出现，因此容易被当成已完工。

**缺陷一：关掉布局开关的构建会静默删掉类库 PRI**

`_ReactorStageLibraryXamlResources` 原本用 `Condition="'$(_ReactorUwpLayoutEnabled)' == 'true'"`。于是 `dotnet build -p:ReactorGenerateUwpLayout=false`（快速编译验证的常用写法）时该 target 不执行 → 4 个 CommunityToolkit `.pri` 进不了 `FileListAbsolute.txt` → 同一次构建的 `IncrementalClean` 判定它们"上次产过、这次不该产"，把布局里已有的删掉 → 下一次正常构建只剩 `Reactor.pri`，PRI 合并静默少三个控件模板 XBF。

| | 类库 PRI | PRI 条目 | 大小 | `Files/CommunityToolkit.*` |
|---|---|---|---|---|
| 中招后 | 1 | 48 | 9,880 B | 1（只剩物理 `.xr.xml`） |
| 修好后 | 5 | 51 | 45,320 B | 4（`SettingsCard.xbf` / `SettingsExpander.xbf` / `Themes/Generic.xbf` / `.xr.xml`） |

**修法**：条件改成只认 `_ReactorUwpAppDetected`，与布局开关解耦。「带不带 XAML 资源」由程序集引用关系决定，与「这次要不要重算 PRI」无关。

**回归验证**（不是"再构建一次看看"）：① 关闭开关构建后布局根 5 个 `.pri` 全部存活；② 删 `resources.pri` 直接跑脚本 → `libpri=5`，3 个模板条目均为 `EmbeddedData`；③ 模板 `layout=63 resw=2 libpri=5`、画廊 `layout=117 resw=0 libpri=1`。

**缺陷二：清单被写成双 BOM，`[xml]` 直接报错**

`Update-UwpAppxManifest` 为满足「内容不变不落盘」走内存序列化：`XmlDocument.Save(Stream)` 写出 UTF-8 前导码 → `Encoding.UTF8.GetString` 把它还原成 **U+FEFF 字符** → 再以「带 BOM」`WriteAllText` 落盘，文件头就是 `EF BB BF EF BB BF 3C 3F`，不是合法 XML。

**触发条件很隐蔽**：只有源 `Package.appxmanifest` 自带 BOM 时才复现——画廊的带、模板的不带，所以模板一直正常。症状也不是"清单坏了"：`[xml]$m = ReadAllText` 失败，报出来的却是下一行 `$m.SelectNodes('//*')` 的空引用，外层表现为 `MSB3077`（"命令已退出，返回值为 0，但执行过程中检测到错误"）。

**修法**：① 新增 `Read-XmlFile`（`ReadAllText` 后 `TrimStart([char]0xFEFF)`），所有 XML 读取点统一走它；② 序列化后同样 trim，落盘仍是单 BOM；③ **自愈**——内容比对相等不足以判定不用重写（旧版写出的双 BOM 文件内容与期望一致，不额外判就永远修不掉），再读前 6 字节发现双 BOM 就强制重写。

**验证**：画廊清空清单与 PRI 后 `dotnet build` → 0 错误，首字节 `EF BB BF 3C 3F`，`ProcessorArchitecture=x64` / `Executable=ReactorGallery.exe` / PRI 118 条，部署后崩溃事件 0；模板清空重建同样单 BOM、`libpri=5`，资源探针 `THEME[Default] count=2228`。

**对 I.6 结论的修正**：I.6 写的「实测布局里自动出现 4 个 CommunityToolkit `.pri`」只对不关布局开关的构建成立；解耦后在任何构建序列下都成立。

未提交、未 push。

### 2026-11-29 晚 · 从零可重现性核查：`.xr.xml` 补交付、publish 守卫（审计 I.8）

- **纠正上一轮结论**：官方 PRI 直接落 bin 布局（AppxPackage.Targets:294），
  `_ExpandPriFiles` 展开的是类库 PRI（:1849），`_ExpandProjectPriFile` 只在
  `AppxUseResourceIndexerApi == false` 时跑（:1764）。「先合成到 obj 再展开」不成立，
  单段直出与官方同形，这条待办作废。
- **修 `.xr.xml` 交付**：旧规则只在「dll 同目录同名子目录」命中，而这些包把它放在
  `lib/uap10.0.17763/<包名>/`，我们解析到的是 `lib/net9.0-windows10.0.26100/`（只有 .pri）。
  该规则一直空转，此前布局里那份是 VS 打包时代的陈旧文件。新增
  `Repair-UwpXamlTypeRegistration`（布局脚本），按 NuGet 缓存建索引补齐。
  两个实测坑：索引键不能用 `BaseName`（`X.xr.xml` → `X.xr`）；per-dll 通配查找放进
  MSBuild 会 MSB3030（变换结果不展开通配）。
- **publish 守卫**：样例 `PublishAot=True`（官方同款）→ publish 出 39.8 MB 原生单 exe、
  无 `deps.json`，不是可注册布局。新增 `_ReactorPublishIsLayout`，不满足就跳过并提示。
  另修 `_ReactorPublishXamlBridgePayload`：页面 XBF 的 Content 项晚于 AssignTargetPaths，
  publish 不拷（实测 PRI 48 vs 51），从 `$(TargetDir)` 回拷。
- **读数**（删掉 `win-x64` 从零重建）：模板 0 错误，PRI **51 条 / 45,120 B**，含
  `Files/CommunityToolkit.WinUI.Controls.SettingsControls/…xr.xml`；探针
  `THEME[Default] count=2228` / `NAMED[BodyTextBlockStyle] top=True` /
  `META TYPE[NavigationView] resolved=True`。画廊 0 错误，PRI 11,624 B（无 toolkit，
  故无 xr.xml），部署后崩溃事件 0、`activate->window=4033ms`。
- **遗留**：每次 build 都重写 `resources.pri`（XAML 桥 `Copy` 用
  `SkipUnchangedFiles="false"`，xbf mtime 每次变 → 增量判据永远判脏），约 1 s，纯性能。

### 2026-11-29 晚 · 增量判据改成内容指纹（I.8 遗留第 1 条）

**先量再改**。无改动的 `dotnet build` 连跑三次：62.8s / 64.4s / 158s（首次含 CLI 与
wrapper-generator 编译）。`-clp:PerformanceSummary` 给出分布：

| 项 | 耗时 |
|---|---|
| `Exec` 合计（7 次） | 59.1s |
| `_ReactorXamlBridgePass2`（2 次） | 19.3s |
| `_ReactorXamlBridgeRootPass2` | 14.8s |
| `_ReactorXamlBridgeRootPass1` | 11.9s |
| `_ReactorXamlBridgePass1`（2 次） | 10.1s |
| `_ReactorGenerateUwpLayout` | 2.34s |
| `_ReactorRunXamlCli` | 0.78s |

即 62s 里有 56s 是**四趟 XAML 桥无条件重跑**；布局那段 2.34s 里有一半是"本可跳过却重扫"。
本轮只动后者（前者是下一轮的事，见文末遗留）。

**布局脚本的判据换成内容指纹**（`Reactor.UwpLayout.ps1`）：

- 枚举规则抽成 `Get-UwpLayoutPriInput`，**判据与生成同源**。此前判据直接拿 `SkipExt`
  筛"哪些算输入"，而 `.resw` 正好在 `SkipExt` 里 → 判据侧看不到它。当时没出事，是因为
  `Update-UwpAppLayout` 还要求 `$copied.Count -eq 0`，项目侧 resw 一改必然触发拷贝、
  整体跳过判据，属于间接兜住；现在这条间接依赖也去掉了 —— 拷贝、图像补齐、xr.xml 修补
  的效果全部落在布局文件上，由输入集合与指纹统一裁决。
- 判据 = 输入集合（新增/消失）+ 索引名 + 默认语言 + `len:sha256`。mtime 只当"嫌疑人"：
  只有比 `resources.pri` 新的文件才算候选，再按指纹裁决，所以 mtime 抖动不再判脏，
  而内容变化仍然让判据失效。
- 指纹清单落布局根 `pri-inputs.json`（`.json` 不在索引范围）。缺失/版本不符/无法解析
  一律重扫，旧布局自愈。
- 重扫时打一行 `[Reactor] pri-rescan <reason>`（ASCII：经 MSBuild `Exec` 回显，控制台
  代码页不保证 UTF-8）。reason 取值 `manifest-missing` / `content-changed (rel)` /
  `input-added (rel)` / `input-removed (rel)` / `index-changed` / `language-changed`。

**CLI 导出改成"内容不变不落盘"**（`ReactorXamlScanner.ScanAndEmit`）：新增
`pruneStale`，导出完按名册删陈旧页，取代 MSBuild 侧"先删空目录再导出"。删空重建确实
消灭了陈旧页，代价是每个 `.xaml` 的 mtime 每轮都变 —— 与官方代码生成器的
`WriteOnlyWhenDifferent` 相反，下游（XAML 编译、PRI 判据）全部失效。语义等价
（方法删/改名后的残留照样被删，已实测），mtime 稳定。

**读数**：

- 布局脚本：全量生成 2.9s（含 PowerShell 启动 + 70 个输入文件的哈希）；内容无变化时
  1.0s 走 `(up to date, skipped)`（改造前这一档是 2.34s 全量重扫）。
- 连续两次 `dotnet build` 后：`resources.pri` mtime 停在 09:08:29 不动；`ReactorXaml/*.xbf`、
  `resources.pri`、`Reactor.pri`、导出的 `.xaml` 四个哈希与改动前**逐字节相同**；
  `.xaml` mtime 停在 09:09:09（CLI 不再重写）。
- 刻意制造 mtime 抖动（`touch` 一个 xbf、`touch` 项目里的 png）→ 判据仍 skip；
  真改 `Strings/en-US/Resources.resw` → `pri-rescan content-changed (Strings\en-US\Resources.resw)`，
  还原后又回到 skip。

**一个被 `ErrorActionPreference='Continue'` 吞掉的错误**：`@($listA) + @($listB)`
（泛型 `List[object]`）在 PowerShell 5.1 抛 `Argument types do not match`，而 makepri
需要 `Continue` 才能把 stderr 进度当正常输出，于是异常只打印、不中断 —— 现象是 PRI
"生成成功"但指纹没写出来，下一轮又判脏。已改成显式循环（`Get-UwpPriInputEntry`）。

**遗留（下一轮）**：四趟 XAML 桥仍每轮全跑（56s / 62s）。官方 `MarkupCompilePass1/Pass2`
有 `Inputs/Outputs`，不动就不跑。我们这边要补两件事才能照做：① `_ReactorXamlBridgePass1`
产出的 `.g.cs` 是 `@(Compile)` 的输入，target 被跳过时 ItemGroup 不执行，需把"声明"
挪到独立 target（按中间目录 glob）；② 根模式 Pass2 顺带跑 makepri 出 `Reactor.pri`，
跳过时要求该文件仍在。`.xaml` 的 mtime 本轮已稳定，是这件事的前置条件。

## 2026-11-29 开发工具对齐：移植 `Reactor.Devtools`（审计 J 节）

**对象**：新增 `src/Reactor.Devtools/`（26 个官方文件 + `UwpWindowCompat.cs` + `Reactor.Devtools.csproj`）；
新增 `src/Reactor/build/Reactor.Devtools.targets`；改 `src/Reactor/build/Reactor.targets`、
根 `Directory.Build.targets`、`ReacrorForUWP.slnx`、`samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj`。

**原因**：H/J 节记的"契约在、实现缺，且失败是静默的"。官方 `src/Reactor.Devtools` 26 文件全部缺失，
`ReactorDevtoolsBootstrap.Current` 永远 null，`Factories.DevtoolsMenu()` 静默返回 `Empty()`。

| 改动点 | 原 → 新 | 语义变化 |
|---|---|---|
| 26 个源文件的命名空间 | `Microsoft.UI.Xaml.*` → `Windows.UI.Xaml.*`；`Microsoft.UI.Dispatching` → `Windows.System`；`Microsoft.UI.Colors` → `Windows.UI.Colors` | 无（与本仓 Reactor / Advanced 的投影一致） |
| `Window.DispatcherQueue`（13 处） | → `UwpWindowCompat.DispatcherQueueOf(host.Window)`，走 `ReactorApp.UIDispatcher`，退回当前线程队列 | 无（UWP 的 `Window` 无此属性；语义等价于"拿到该窗口所在 UI 线程队列"） |
| `Window.Title` get/set（3 处） | → `UwpWindowCompat.GetTitle/SetTitle`，读写 `ApplicationView.Title` | 无（单窗口语义；UWP 标题就在 `ApplicationView` 上） |
| `Reactor.DevtoolsSupport` 开关的定义位置 | `Reactor.targets` 内联 → 抽到 `Reactor.Devtools.targets`，两处 Import | 无（逻辑逐字搬移，加 `_ReactorDevtoolsTargetsLoaded` 幂等） |

**逻辑零改动**：除上述三类机械替换外，未改任何判断、未删任何功能、未新增分支。

**顺带修复的本仓独有缺口**：`Reactor.DevtoolsSupport` 原本只经 NuGet `buildTransitive\` 分发，
只有 PackageReference 消费方拿得到。根 `Directory.Build.targets` 只 Import 了 `TypeAliases` 一个小文件，
所以本仓样例（ProjectReference）Debug 构建的 `runtimeconfig.json` 里**根本没有这个键**，
`--devtools app` 一律落到 `EmitDevtoolsNotAvailableMessage`；官方样例同配置下是有的。

**实测（从零重建模板，删 bin+obj+ReactorXaml）**：
- 构建 **0 错误 / 82.3 s**；`resources.pri` 45,320 B（与上轮逐字节同值，未受 devtools 影响）；
  resfiles 63/2/5；`.xr.xml` 1。
- `runtimeconfig.json`：`"Reactor.DevtoolsSupport": true`（修前无此键）。
- `Microsoft.UI.Reactor.Devtools.dll` 909,824 B，已进布局。
- `UwpTemplateReactor.exe --devtools list` → `AppShell` / `HandbuiltRoot` / `HomeComponent` /
  `SettingsComponent` / `TextOnlyRoot`（5 个组件名）。
- 版本一致性门生效：版本不匹配时打印 `Microsoft.UI.Reactor: 0.1.0-alpha.15+…` 与
  `Microsoft.UI.Reactor.Devtools: 1.0.0+…` 并拒绝启动；把 Devtools 的 `Version` 对齐后正常放行。
- 编译迭代：85 错误 → 28（命名空间映射后）→ 1（`Window.Title` setter）→ 0。

**未验证（原因不是实现，是入口缺失）**：`--devtools app` / `run` / `screenshot` 的 UI 端到端。
官方入口 `mur devtools`（`Reactor.Cli`，66 文件）未移植；纯 UWP 应用不能直接跑 exe
（`Windows.UI.Xaml.dll` 里 `0xC0000409`，事件日志 `Faulting package full name` 为空），
`Invoke-CommandInDesktopPackage` 崩在 `twinapi.appcore.dll`，`shell:AppsFolder` 能启动但不传参。
连带未验：`System.Drawing.Common`（GDI+）在 AppContainer 下是否可用、MCP HTTP 收发、`EmbedNative`。

**踩坑**：XML 注释不能含 `--`，`--devtools` 写进 `.targets` / `.csproj` 注释会报 MSB4024/MSB4025
（连踩三次）。另：`Add-Type` 与 `Invoke-CommandInDesktopPackage` 在本环境的 PowerShell 工具里
分别被执行策略与平台限制挡住，UIA/COM 激活的自证路径走不通。

### 2026-11-30 · devtools 的 UWP 入口：把分发推迟到激活之后（审计 J.5/J.6 → K）

**先推翻上一条结论再动手。** 上一轮写的是"下一步只要移植 `Reactor.Cli` 里那 8 个文件里的
`ActivateApplication` 调用"。实测不成立：那是 COM 接口，一个 40 行的外部调用方就能带参拉起
应用。真正的问题是**分发时机**。

**证据链**（每步都是实测，不是推断）：

1. `ReactorApp.Run<TRoot>` 第一行就调 `TryRunDevtools`，而 `Run` 在 `Application.Start` 之前执行。
2. 用外部夹具 `ActivateApplication(aumid, "--devtools list <out>")` 激活：`hr=0x00000000`、
   进程存活，`<out>` **不存在**。参数进了进程，但在分发点之后。
3. 先按"换个地方读参数"去改（加一份激活参数字符串、在 `TryRunDevtools` 里合并）——无效，
   因为那一刻激活还没发生。**这个中间版本已回退**。

**改法**：`TryRunDevtools` 把当次 `Run` 的窗口参数绑成闭包存进 `_pendingDevtoolsDispatch`，
`StartPrimaryUi` 拿到 `activation.Arguments` 后再分发一次。命令行那次保留（测试座与桌面式直启
还用得上），对 UWP 永远不命中。判据用"解析出子命令了吗"，不用"命令行是否为空"——UWP 被打包
激活器拉起时常带 `-ServerName:` 之类协议开关。

**改的过程中撞出一个自己引入的崩溃**：`--devtools screenshot` 让应用以
`0xc000027b` / `Windows.UI.Xaml.dll` 崩掉，`ActivateApplication` 只回一个 `0x80040904`。
成因是 `run` / `screenshot` 的实现各自 `RunOnSta(() => … Application.Start(…))`，而
`RunOnSta` 在 UWP 上就是直接内联执行（`ReactorApp.cs:1802`）——同一进程里第二次
`Application.Start`。已改为显式拒绝：写一条能看懂的错误到 stderr、`ExitCode=2`、不崩。

**实测**（从零重建：删 `bin` + `obj` + `ReactorXaml`，0 错误 / 73.8 s，PRI 45,320 B、
resfiles 63/2/5、`xr.xml` 1、devtools dll 在布局里）：

| 激活参数 | 结果 |
|---|---|
| `--devtools list <out>` | 进程退出，`out` 得 5 个组件名 |
| `--devtools tree` | 进程退出（返回值分支通用，非 `list` 特例） |
| `--devtools app` | 进程继续存活（置开关后建常规界面） |
| （空） | 进程继续存活（普通启动未受影响） |
| `reactor://home` | 进程继续存活（深链未被误判成 devtools） |
| `--devtools screenshot --out …` | 退出码 2，事件日志无 `0xc000027b` |

**遗留**：① `run` / `screenshot` 的 UWP 语义需要给框架加公开钩子（`ReactorApp.Options` 是
`internal`，`Reactor.Devtools` 是另一个程序集），`run` 等价于换 `RootFactory`、`screenshot`
等价于对已有窗口 `ScreenshotCapture`；② MCP 往返、`EmbedNative`、GDI+ 可用性都卡在 ① 后面；
③ 单实例吸附——应用已在运行时再 `--devtools list` 不会重跑 `OnLaunched`，分发不发生
（实测第二次激活拿到同一个 pid），与官方"每次 `Process.Start` 都是新进程"不同。
