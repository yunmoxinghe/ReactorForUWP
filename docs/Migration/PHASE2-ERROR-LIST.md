# PHASE2-ERROR-LIST — UWP 形态全量错误清单（首轮）

> 日期：2026-11-02。形态：`net10.0-windows10.0.26100.0` + `UseUwp` + Microsoft.UI.Xaml 2.8.7（WinUI 2 投影），对齐本仓 `Reactor.uwp` 既有形态（用户拍板"现代 .NET 系列"）。
> 数据文件：`compile/uwp-errors-Reactor.csv`（2247 条去重错误）、`compile/uwp-build-Reactor.Advanced.log`（全量原始日志）。

## 总览（如实读数）

| 项 | 值 |
|---|---|
| restore | 9/9 项目成功（Microsoft.UI.Xaml 2.8.7、Win2D.uwp 1.28.3 正常解析） |
| 编译 | Reactor 失败：编译器报告 **2449 错误 / 75 警告**；去重后 **2247 个唯一 (文件,行,错误码) 位置** |
| Reactor.Advanced | 首轮未轮到（依赖 Reactor）。2026-11-03 Reactor 编过后采集：全量 Rebuild **22 条唯一错误**，分两类（`Microsoft.UI.Input`×3、`TabView`/`TabViewItem`/`TabViewWidthMode`×19），修复后 **0 错误 / 48 警告**，产出 Reactor.Advanced.dll（1.1 MB），证据 `compile/adv-iter1..4.txt` |
| 其余 7 项目 | 未受影响（netstandard2.0 / net10.0，与平台无关） |

## 错误码分布（去重后 2247 条）

| 错误码 | 数量 | 含义 | 归属分类（AGENTS.md 七类） |
|---|---|---|---|
| CS0246 | 1281 | 类型找不到（UIElement 475、FrameworkElement 237、Brush 50、DependencyProperty 41、DependencyObject 24、ElementTheme 18、Window 15、IXamlMetadataProvider 15…） | ④ WinUI3→2 API 差异 |
| CS0234 | 722 | 命名空间找不到（`Microsoft.UI.Xaml.Controls` 386、`Microsoft.UI.Xaml` 221、`Microsoft.UI.Xaml.Media` 28、`…Controls.Primitives` 27…） | ④ WinUI3→2 API 差异 |
| CS0314 | 99 | 泛型约束不满足 | ④ 连带（基类型缺失所致） |
| CS0759 | 45 | partial 方法缺实现 | 待查（疑似 XAML 编译/生成物差异） |
| CS0311 | 39 | 泛型类型不可转换 | ④ 连带 |
| CS0122 | 38 | 成员不可访问 | 待查 |
| CS0103 | 8 | 名称不存在 | 待查 |
| CS0535/CS0538/CS0738/CS0305/CS0677/CS0452 | 18 | 接口实现/返回类型/泛型实参等 | 连带 |

> 判读：约 89%（CS0246+CS0234）是同一根因——上游代码活在 WinUI 3 命名空间（`Microsoft.UI.Xaml.*` 全套）与 WinUI3 隐式全局 using 里；UWP 下系统 XAML 在 `Windows.UI.Xaml.*`，`Microsoft.UI.Xaml.*` 投影只含 WinUI 2 控件。本仓旧 `Reactor.uwp` 已验证的解法是：全局 using `Windows.UI.Xaml.*` + 源码层命名空间改写。这属于"逐条修复"阶段的工作，本轮不动。
> CS0314/CS0311/CS0759 等是否全部为连生错误，待修复命名空间后复测确认（不预判、不隐瞒）。

## 错误最集中的文件 Top 10

| 文件 | 错误数 |
|---|---|
| Core/Element.cs | ~914 |
| Core/Reconciler.cs | ~810 |
| Elements/ElementExtensions.cs | ~366 |
| Core/V1Protocol/Descriptor/PropEntry.cs | ~122 |
| Yoga/FlexPanel.cs | ~116 |
| Core/V1Protocol/ControlEventPayloads.cs | ~112 |
| Core/Navigation/TransitionEngine.cs | ~108 |
| Core/V1Protocol/Descriptor/ControlDescriptor.cs | ~92 |
| Hosting/ReactorWindow.cs | ~88 |
| Core/V1Protocol/ChildrenStrategy.cs | ~88 |

（按 (文件,行,错误码) 去重前的出现次数，含编译器级联重复报告，仅供定位热点用。）

## 本轮改动（全部已登记）

- `src/Reactor/Reactor.csproj`、`src/Reactor.Advanced/Reactor.Advanced.csproj`、`src/Directory.Packages.props` → FILE-MAPPING 已置 MODIFIED，ADAPTATION-LOG 各有条目。
- BLOCKERS 新增 B-001（Microsoft.Windows.SDK.BuildTools.MSIX 移除待复核）。
- 版本核实（2026-11-02，nuget.org flatcontainer）：Microsoft.UI.Xaml 最新稳定 2.8.7；Win2D.uwp 最新 1.28.3；Microsoft.Extensions.Logging.Abstractions 最新稳定 10.0.14（CPM 现钉 10.0.13，支持 netstandard2.0，暂不 bump）。

## 探针对照（2026-11-02，用户拍板"先探针再定"）

探针文件：`Core/Element.cs`（基线 447 条）、`Core/Reconciler.cs`（基线 357 条）。

| 方案 | 全项目去重错误 | Element.cs | Reconciler.cs | 说明 |
|---|---|---|---|---|
| 基线 | 2247 | 447 | 357 | 仅 TFM 切换 |
| B：纯全局 using（csproj +18 条 `Windows.UI.Xaml.*`） | 959（-57%） | 294 | 95 | 不动任何官方 .cs；`using Microsoft.UI.Xaml.*` 显式指令仍全部 CS0234 |
| A：B + 两文件源码改名（`Microsoft.UI.Xaml`→`Windows.UI.Xaml`） | 735 | 156（-65% vs B） | 9（-91% vs B） | 改动即旧仓"改名"路线 |

**结论证据**：全局 using 解决无显式 using 文件的基准盘；热点文件的错误大头在显式 `using Microsoft.UI.Xaml.*` 指令本身，只有源码改名能消。两案不互斥，组合最优。

**改名后剩余错误的性质（探针文件抽样）**——全部是真实的 WinUI 3→2 API 差异，分三小类：

1. **WinUI 2 控件被误改名**（ItemsRepeater、TeachingTip、Expander、NumberBox、InfoBar、BreadcrumbBar、AnimatedIcon、AnimatedVisualPlayer 等）：它们在 UWP 侧仍属 `Microsoft.UI.Xaml.Controls`（2.8.7 投影），一刀切改名改过了头 → 需要例外清单或 `MuxControls` 别名（旧仓方案）。
2. **WinUI 3 独有 API**（TitleBar、SelectorBar、`Microsoft.UI.Dispatching`）：UWP 无对应或路径不同（Dispatching → `Windows.System.DispatcherQueue`/CoreDispatcher）→ 阶段 2 ④/阶段 3 逐点处理。
3. **Composition 命名空间**（Compositor、Visual）：WinUI3 `Microsoft.UI.Composition` → UWP `Windows.UI.Composition`，补充全局 using 可解。

日志：`compile/probeB-build-Reactor.log`、`compile/probeA-build-Reactor.log`。

## 全量改名后（2026-11-02，提交 9091361..9cf4272 共 9 批 178 文件 890 处）

- 数据：`compile/postrename-build-Reactor.log`、`compile/postrename-errors-Reactor.csv`。
- 读数：编译器报告 443 错误；去重（文件,行,错误码）**408 条**。轨迹：2247 → 959（全局using）→ 735（两文件探针改名）→ **408（全量改名）**。
- 错误码：CS0234×254、CS0246×96、CS0759×45（与基线持平，疑生成物相关，独立排查）、CS0103×4、CS0738×3、CS0535×3、CS0104×2、CS0677×1。
- 注意：MSBuild 日志每条错误出现两次（编译段+汇总段），解析须先剥 `     1>` 节点前缀再按 (文件,行,错误码) 去重。

### 408 条的分类处置计划（证据见 compile/ 下 CSV）

| 类 | 规模 | 内容 | 处置 |
|---|---|---|---|
| ① WinUI 2 误伤 | ~110 处，41 个类型名 | ItemsRepeater/TabView/WebView2/TeachingTip/Expander/NumberBox/BreadcrumbBar/InfoBar/ScrollView/AnimatedIcon/PipsPager/RadioButtons/AnimatedVisualPlayer/InfoBadge/Layout + Scrolling*枚举 + 各 EventArgs（均在 `compile/mux-2.8.7-types.txt` 投影清单内） | 全限定引用 `Windows.UI.Xaml.Controls.X` → `MuxControls.X` 机械替换；非限定引用按错误 (行,列) 定点插入 `MuxControls.`；每个涉及文件加 `using MuxControls = Microsoft.UI.Xaml.Controls;`（对齐旧仓 Reactor.uwp） |
| ①b 生成器硬编码 | CS0234×9（生成物 .g.cs）+ 语义性失配 | Reactor.Wrappers.Generator 源码 27 处硬编码 `Microsoft.UI.Xaml.*`（符号比较 + 生成模板）；Reactor.Analyzers 8 文件同类字符串 | 同 5 条改名规则扩到这两个项目的字符串字面量；注意 WrapElementSlotAnalyzer/WrapperGenerator 里 `GetTypeByMetadataName`/`ToDisplayString ==` 比较失败是**静默**行为错误（不报错但生成物缺失），必须改 |
| ②a Dispatcher | CS0234×21 + CS0246×15 | `Microsoft.UI.Dispatching` → UWP `Windows.System.DispatcherQueue`（16 个真实源文件） | using 重指向 `Windows.System`；API 差异逐点核对 |
| ②b WinAppSDK 窗口/激活 | CS0234×6+5+1、CS0246×36 | Microsoft.UI.Windowing/WindowId/AppWindow/DisplayArea/OverlappedPresenter/SystemBackdrop/TitleBarTheme；Microsoft.Windows.Storage.Pickers/AppLifecycle/ApplicationData（Component.cs/RenderContext.cs/Pickers.cs/ReactorApp.cs/UnpackagedAppDataStore.cs/JumpList.cs） | UWP 对应物逐点查（Windows.Storage.Pickers、Windows.ApplicationModel.Activation、Windows.Storage.ApplicationData 等）；无对应 → 阶段3 或 BLOCKED |
| ②c WinUI 3 独有控件 | CS0234×55+ | TitleBar(32)、ItemsView(9)+ItemContainer(9)、SelectorBar(7)、AnnotatedScrollBar(3)、PipsPagerWrapMode(2)、ItemsViewSelectionMode(1) 等（**不在** mux 投影清单） | 用户已拍板"抄 WinUI 3"：从 WinUI 3 源码移植实现；工作量大，独立轮次 |
| ②d 搬家类型 | 少量 | MapControl(3)→`Windows.UI.Xaml.Controls.Maps`；WindowSizeChangedEventArgs→`Windows.UI.Core`；WindowEventArgs/WindowActivatedEventArgs→`Windows.UI.Core`；LaunchActivatedEventArgs→`Windows.ApplicationModel.Activation`；PickerLocationId/PickerViewMode→`Windows.Storage.Pickers` | 逐点重指向 |
| ③ CS0759×45 | 45 | partial 方法缺实现（基线就有，疑源生成器输出差异） | 独立排查，疑似 Wrappers.Generator 静默失配（①b）所致，先修 ①b 再复测 |

## 分类处置执行进度（2026-11-02）

轨迹：2247 → 959（全局using）→ 735（探针改名）→ 408（全量改名）→ 16（①MuxControls，表象）→ **368（①b 生成器修复后真实错误面浮出，REACTORGEN001→10）** → **256（②a Dispatching + ②d 搬家类型，证据 compile/d-fix-build-Reactor.log / d-fix-errors-Reactor.csv）** → **154（②b 窗口系统）** → **77（②c 自包含实现完成：8 个缺失类型 + 2 个枚举全部落地，②c 类错误归零；证据 compile/e2c-after-shims.txt）** → **109 真实面（用 `-t:Rebuild` 复测发现此前增量构建截断了编译，真实剩余含 ②a/②b 残留，证据 compile/e2c-iter3-unique.txt）** → **41 → 24 → 7 → 2（分批修正：MuxControls 误伤回指、DispatcherQueue、NavigationView 2.8.7 成员、WebView2 投影引用、IconSource 双重性）** → **0（2026-11-03 全量 Rebuild：0 错误 / 45 警告，产出 Reactor.dll 3.0 MB，证据 compile/iter10.txt）**。

- ① MuxControls 回指：✅ 完成（26 文件，提交 780278a/feab7c0）。
- ①b 生成器/分析器硬编码改名：✅ 完成（14 文件 60 处，提交 093ce2d）。剩余 REACTORGEN001×10 待查（疑似 mux 控件基类判定）。
- ②a Dispatching→Windows.System：✅ 完成（26 文件 55 处，提交 f81446a/d7ee593）。
- ②d 搬家类型：✅ 完成（8 文件；`WindowEventArgs` 与 PickFileResult 等 WinAppSDK 形状差异项移交 ②b）。
- ②b WinAppSDK 窗口/激活/Pickers：✅ 完成（Pickers/激活/持久化见前序提交；窗口系统 2026-11-02 适配：AppWindow/Windowing/WindowEventArgs/DisplayArea/OverlappedPresenter/SystemBackdrop/TitleBarTheme→UWP 等价，②b 类错误归零；②c 控件类保留，见下）。
- ②c WinUI3 独有控件：✅ 完成（2026-11-03）。在 `src/Reactor/WinUI3Shims/` 自包含实现 6 个类型文件：`TitleBar`(+`TitleBarTemplateSettings`)、`ItemsView`(+`ItemsViewSelectionMode`/`ItemInvoked`/`SelectionChanged` args)、`ItemContainer`、`SelectorBar`(+`SelectorBarItem`/+args)、`AnnotatedScrollBar`(+`Label`/`Scrolling`/`DetailLabelRequested` args)、`PipsPagerWrapMode` 枚举；另补 `LinedFlowLayout`（WinUI 3 独有，以 `StackLayout` 派生近似）。全部落在 `Windows.UI.Xaml.Controls` 命名空间（改名后引用点指向该命名空间），基类用 `Grid`/`UserControl` 等无需 ControlTemplate 的原语，避免 UWP 无默认样式导致不渲染。
  - `ItemsView` 忠实复刻官方内部结构：`MuxControls.ScrollView` + `ItemsRepeater`，因此 `Reconciler.KeyedItemsBinding` 经 `ItemsView.ScrollView.Content` 取 repeater 的既有路径无需改动。
  - 唯一真实能力缺口：`AnnotatedScrollBar` 依赖 WinUI 3 新 `ScrollView` 的 `IScrollController` 做双向滚动同步，UWP 无对应物，当前保留完整公共 API + 标签轨绘制，不做实时同步（已在文件头与 ADAPTATION-LOG 记录）。
  - `ScrollingAnchorRequestedEventArgs` 实为 WinUI 2 类型（`Microsoft.UI.Xaml.Controls`），仅需 `MuxControls.` 限定，非移植。
- ③ CS0759：45→4（①b 后大部分消除），余 4 条随 ②b/②c 复测。
- 其他残余：CS0104×4、CS0106×2、CS0118×2、CS0538×2（见 d-fix-errors-Reactor.csv）。
- 事故记录：②d 执行中 PS 数组展平事故致 5 文件字符级损坏，已从 HEAD 恢复并重做（详见 ADAPTATION-LOG 执行备注）。


## 阶段2⑤ — Reactor.Advanced（2026-11-03）

Reactor 零错误后暴露的真实面。全量 `-t:Rebuild` 轨迹：**22 → 3 → 24 → 0**（证据 `compile/adv-iter1..4.txt`）。

### 首轮 22 条（两类，均为机械/结构差异）

| 类 | 数量 | 内容 | 处置 |
|---|---|---|---|
| A `Microsoft.UI.Input` | 3 | `ChartAlternateViewWrapper`/`ChartKeyboardNavigator` 的 `InputKeyboardSource.GetKeyStateForCurrentThread`、`KeyChord.IsDownNow` | 新增 `KeyStateUwp`（`CoreWindow.GetKeyState`），语义等价 |
| B `TabView` 系 | 19 | `DockTabGroupRenderer`/`DockTabTearOff` 的 `TabView`/`TabViewItem`/`TabViewWidthMode` 裸引用 | ① 类：TabView 是 **WinUI 2 控件**（在 `mux-2.8.7-types.txt` 内），改 `MuxControls.` 限定；**注意 `TabView(tabs)` 是 Reactor DSL 工厂调用，不可加前缀** |

### 修完 A/B 后浮出的 24 条（结构性，WinUI3 把成员下放到 UIElement）

| 类 | 数量 | 内容 | 处置 |
|---|---|---|---|
| C `Focus(FocusState)` | 4+1 | `DataGridComponent`（`TryFocusEditor`/`ParkFocusOnGridRoot`/focus-debt 修复）、`DockDropTargetOverlayControl` 的按钮聚焦 | UWP 只有 `Control.Focus`：按 `Control` 收窄，非 `Control` 根退到"首个可聚焦子元素" |
| D `IsTabStop`/`UseSystemFocusVisuals`/`ProtectedCursor` on Grid/Border | 7 | `DockSplitterControl`、`DockDropTargetOverlayControl`、`ResizeGripControl` | 探针确证：UWP 这些成员**只在 Control 上**（Grid/Border 全无）。两个控件基类改 `UserControl`（内部 `_root` Grid 承接原子元素），drop-target 按钮 `Border`→`Button`（裸模板）；光标改 `CoreWindow.PointerCursor` + 进出切换 |
| E `DispatcherQueue` on FrameworkElement | 3 | `DataGridComponent`、`DockHostLiveAnnouncer`×2 | `Windows.System.DispatcherQueue.GetForCurrentThread()`；LiveAnnouncer 改为**注册时捕获 `CoreDispatcher`**（跨线程排队语义不能靠线程级入口还原） |
| F `Window.Title` | 2 | `DockFloatingWindow` 改浮窗标题 | 框架补 `ReactorWindow.SetTitle`（Win32 `SetWindowText`，同步写回 Spec） |
| G `ReactorWindow.AppWindow` | 1 | `DockTabTearOff.PositionFloating` 的 `AppWindow.Move(PointInt32)` | 框架补 `ReactorWindow.SetPositionPhysical(int,int)`（物理像素直驱，保留"绕过 DIP 往返"的原意） |

### 语义缺口（已记录，非阻塞）

- `UwpControlCompat.AttachPointerCursor`：UWP 无按元素光标，改进程级 `CoreWindow.PointerCursor` + PointerEntered/Exited 切换；指针直接离开窗口时可能停留到下次进入元素。
- `Button` 的裸模板经 `XamlReader.Load` 生成；无 XAML 运行时的宿主退回默认按钮 chrome（功能不受影响，视觉略异）。
- `DockSplitterControl`/`DockDropTargetOverlayControl` 基类改 `UserControl`：外部仍按 `FrameworkElement` 使用，内部 `Children` 已迁移到 `_root`，布局/命中测试行为不变。

## 下一步（原指令，已部分执行）

1. ~~逐条修复从 ④ 开始~~：全局 using + 全量改名已落地（9 批提交）。例外清单维护形式已按证据定为 **MuxControls 别名**（对齐旧仓）。
2. ~~Reactor 编过后采集 Reactor.Advanced 的错误清单（含 Win2D 差异）~~：✅ 2026-11-03 完成，0 错误（见阶段2⑤）。
