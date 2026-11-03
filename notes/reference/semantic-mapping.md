# Reactor → UWP 语义对照表（独立交付物）

- 上游权威：`D:\fluentapps\repos\参考仓库\microsoft-ui-reactor\src\Reactor`（下称 U），下表行号为 2026-10-31 实读。
- 本仓库：`d:\fluentapps\repos\ReactorForUWP\Reactor.uwp`（下称 L），行号同日实读；未经实读的论断一律不带行号并注明证据来源。
- 排序：§1 语义错位（严重度降序）→ §2 已核实一致 → §3 待实现/待验收 → §4 平台做不到·降级（单独段）。
- 状态四档：**一致 / 语义错位 / 平台做不到·降级 / 待实现**。
- 本轮新增硬证据：**当前 HEAD（`993f543`）不可编译**——`dotnet build -p:Platform=x64 --no-restore` 两次实测 713 个错误（编译器汇总行），大头为 CS0234（XAML 平台类型缺失，如 `Windows.UI.Xaml.Controls` 下无 `ItemsRepeater`/`TitleBar`/`ItemsView`/`Layout`）、CS0246（类型未找到）、CS0759（分部方法无实现，指向上游源生成器缺失）。完整清单见 `artifacts/p0-baseline-build.log`（构建产物落盘）。`Hosting/ReactorWindow.cs` 最后一次提交停留在 `52bfbba`（WIP namespace transform，提交信息自述 1353 错误）——窗口层源码处于**从未编译通过**的中间态。

---

## §1 语义错位（按严重度排序）

| # | 上游 API/类型（U 路径:行） | 上游语义（契约） | UWP 侧实现/降级（L 位置） | 状态 | 自动化验证方式 |
|---|---|---|---|---|---|
| 1 | `ReactorHost.RenderLoop` U `Hosting/ReactorHost.cs:905-942`：`Render()` 包在 `RenderErrorDispatch.EnterPropagationScope()`（:915）+ `try/finally`（:917-930），`finally` 里必复位 `_renderPending`（:928） | **任何逃逸出 Render 的异常都不会破坏调度状态**：闸门复位是宿主层的无条件保证，后续 setState 照常排渲染；错误按传播策略上抛 | L `Hosting/ReactorHost.cs:432-454`（`RenderLoop()` 方法体）：`Render()`（:439）与 `Interlocked.Exchange(ref _renderPending, 0)`（:442）之间**无 try/finally**。Render 抛异常 → `_renderPending` 永久卡 1 → `RequestRender` 的 CAS（:401）从此全部失败 → 所有后续 setState 静默失效、渲染停摆（若异常未先崩进程） | 语义错位·高 | 新建宿主级异常注入测试：构造一个 Render 一次即抛的组件，断言①异常按策略上报；②抛后再次 `RequestRender` 能重新入队并渲染（`_renderPending` 归零）。纯状态可断言，无需真机 |
| 2 | `ReactorHost.RequestRender` 首帧同步分支 U `Hosting/ReactorHost.cs:880-892`（首帧同步执行的前提是"已在 dispatcher 上且窗口语境就绪"，见 :880 注释） | 首帧同步渲染发生在窗口对象已存在之后；任何窗口 API（DPI/尺寸/title）在首帧内可读 | L 当前树已改序（行号抽查实读）：旧调用 `ReactorApp.AttachPrimaryWindow(host)` 已随上游重构消失（L `Hosting/ReactorApplication.cs:205-209` 注释自述），现行序是 `ReactorApp.PrimaryWindow ??= new ReactorWindow(spec)`（:215-216）→ `window.MountAndActivate(...)`（:225），:223 注释明写"窗口就位之后才渲染首帧——顺序反过来就是那条 2026-10-20 的运行期错"；`ReactorApp.PrimaryWindow`（L `Hosting/ReactorApp.cs:88`）在首帧前已赋值。原"首帧跑在挂窗口之前"的错位（`diag-env-hooks.ps1` 头注实证过）在当前树已不成立 | 待复核（原错位点已改序，运行期 ndjson 复验后可转一致） | `diag-env-hooks.ps1` 现有 ndjson 取证基础上加断言：`env-hooks.ndjson` 首帧行的 `PrimaryWindow` 非 null 且 `Dpi` 非默认值；脚本退出码门禁 |
| 3 | `ControlRegistry` + 分析器体系（U `Core/V1Protocol/ControlRegistry.cs`，`mur check` 对已知 REACTOR_* 诊断给建议，U `SKILL.md`） | 元素注册是**编译期/启动期契约**：漏注册会被测试或分析器当场抓住，不存在"静默白屏" | L 注册靠手工自注册，缺失无失败信号：连续两笔补救 commit（`29a95ba`"补齐 legacy 元素的 V1 自注册"、`993f543`"补齐 V1 自注册缺口"覆盖 BitmapIcon/Rating/TwoPaneView 等一族）证明漏注册直到画廊白屏才发现 | 语义错位·高 | 启动期注册自检（P1 产物）：脚本解析上游 `skills/reactor.api.txt` 的 Factory 清单为期望集，与 L 运行时 `ControlRegistry` 实注册集求差集，断言 `missing ⊆ 白名单文件`（白名单须显式登记且逐项注明"UWP 不支持"理由） |
| 4 | Element/Component 卸载清理：U `Core/Reconciler.cs:7948-7949` 清理走 `RenderErrorDispatch.RunCleanups(..., ref pendingPropagation)`——**逐个执行且错误受传播策略管辖**，一个 cleanup 抛异常不吞掉后续 cleanup | 组件卸载时所有 effect cleanup 都会执行；异常按 RenderError 策略处理而非就地连锁中断 | L `Core/Reconciler.cs:2453-2454`（另 :2852-2853、:6098-6099 两处同型）：顺序直调 `node.Component?.Context.RunCleanups(); node.Context?.RunCleanups();`——前者抛异常则后者被跳过，且无传播策略 | 语义错位·中 | 新建单测：挂载两个 cleanup，第一个抛异常，断言①第二个仍执行；②异常按策略上报而非静默。与 #1 共用异常注入测试基建 |
| 5 | `IElementHandler.Update/Unmount` U `Core/V1Protocol/IElementHandler.cs:50/:55` | 事件回写须防回环：原生属性写入引发的原生事件不得再次触发 Reactor 更新（U 侧 `ChangeEchoSuppressor` 参与点：U `Core/V1Protocol/ReactorBindingT.cs:185`） | L 防回环体系形状齐全（`Core/ChangeEchoSuppressor.cs:49-155`，BeginSuppress(:57)/ArmExpectedEcho(:108)/ShouldSuppressEcho(:140/:155) 全套；`Core/V1Protocol/Handlers/ListViewHandler.cs:74/:103` 无条件订阅镜像上游 `ListViewHandler.cs:201-207` 注释自述无条件订阅），但**WinUI2 控件事件时序与 WinUI3 有差**，抑制参数未在 UWP 上标定——`ListViewHandler.cs:114-132` 注释自认 SelectionChanged 时序处理是按 UWP 特例写的 | 语义错位·中（参数层，框架层形状已对） | 运行期合成事件扫描（P3 量具）：对每个注册控件自动派发合成事件 + 执行一次 state→patch 往返，ndjson 断言"patch 引发的原生事件回流恰好被抑制一次、用户事件回流恰好派发一次"；以 `SelectionGateTests.cs`/`ToggleEchoTests.cs`（L `tests/Reactor.Core.Tests/`，已存在）为种子扩展 |

## §2 已核实一致（逐行号对读过，可作移植信心区）

| # | 语义面 | 上游（U） | UWP 侧（L） | 状态 | 自动化验证方式 |
|---|---|---|---|---|---|
| 6 | 渲染调度主体：CAS 单飞、首帧同步、超帧预算降优先级、渲染中变更以 Low 重入 | `RequestRender` `Hosting/ReactorHost.cs:843`（签名 `internal void RequestRender(bool force = false)`）、CAS :878、首帧 :880-892、优先级选择 :900-902、Low 重入 :937-941；`ReactorHostControl` 同型 :813/:849 | `Hosting/ReactorHost.cs:370`（同签名）、CAS :401、首帧 :407-419（条件 :415、`RenderLoop()` :417）、`RenderPriorityPolicy.PickPriority` :428、Low 重入 :449-452 | 一致 | 纯状态单测：N 次并发 `RequestRender` 只入队一次（现有 `RenderBatcherTests.cs:24` 扩展）；渲染期间 setState 触发 Low 重入（可注入 fake DispatcherQueue 断言入队参数） |
| 7 | 空闲契约：`IsIdle`/`WaitForIdleAsync` 是测试自动化的锚点 | U `Hosting/ReactorHost.cs:1538/:1550`；`ReactorHostControl.cs:859/:874` | L `Hosting/ReactorHost.cs:888/:900`（同语义：无挂起/在途/再请求渲染） | 一致 | 所有真机量具统一用 `WaitForIdleAsync()` 作为"渲染完成"判据后断言 ndjson，替代 sleep（现有 diag 脚本已在等文件，P3 换此锚点） |
| 8 | `UseState`：按调用顺序复用 slot、顺序漂移抛 `HookOrderException`、setter 值比较后才触发重渲染、跨线程 marshal | U `Core/RenderContext.cs:153`（签名）、:89（`MarshalIfOffUIThread`）、:164（异常）、:217（setter 的 marshal 调用点） | L `Core/RenderContext.cs:122`（同签名）、:58、:133、:186 | 一致 | `HookTests.cs`（L `tests/Reactor.Core.Tests/`）断言顺序契约 + 跨线程 setter：后台线程 setState，断言 UI 线程收到且恰好渲染一次 |
| 9 | 跨线程纪律：无 dispatcher / enqueue 失败时抛错，**不静默丢更新** | U `Core/UIThreadMarshal.cs:29`（`internal static class`），`EnqueueOrThrow` | L `Core/UIThreadMarshal.cs:29/:63` | 一致 | 单测：无 dispatcher 环境调 setter 断言抛 `InvalidOperationException`（消息含 hook 名） |
| 10 | keyed diff：keyed 四阶段 + LIS 最小移动 + 重复 key 告警；unkeyed 按位置 | U `Core/ChildReconciler.cs:409`（ReconcileKeyed）、:792（Middle）、:1132（ComputeLISInto）、:50（DuplicateSiblingKeys）；positional :172 | L `Core/ChildReconciler.cs:280/:463/:796/:68`（同构；重复 key 告警路径未逐行对读，算法主干已核） | 一致（主干） | 移植上游 Unit 套件中 reconciliation 用例（P2）：随机 shuffle/delete/insert 序列，断言移动次数 = LIS 语义最优；重复 key 断言告警日志 |
| 11 | V1 元素协议：`Update` 保留 control identity、最小写入；`Unmount` 默认空实现 | U `Core/V1Protocol/IElementHandler.cs:50/:55` | L 同文件 :50/:55（该文件与上游逐字节同源，两端行号相同） | 一致 | 新建契约测试：Update 前后 control 实例引用相等（`ReferenceEquals`），挂 50 次 update 断言 0 次 remount |
| 12 | 组件节点持久复用：`ComponentNode` 跨渲染存活，保存实例/上下文/最后元素；hook 状态随节点走，卸载时随树清理 | U `Core/Reconciler.cs:7682`（`internal class ComponentNode`）；组件更新入口 `ReconcileComponent` :3306 | L `Core/ComponentNode.cs:20`（独立文件；:36 每节点一个 `RenderBatcher`，:88 `RequestRerender`）；更新入口 `UpdateComponent` L `Core/Reconciler.Update.cs:1508`，分发 :221-226 | 一致（本地把组件级批处理下沉进节点，属实现差异、语义等价，已由 `RenderBatcherTests` 锁"N 次 setState 一次渲染"） | 单测：同 key 组件跨列表重排存活（state 保持）；换 key 断言 remount + cleanup 执行（配合 #4 的断言） |
| 13 | 批处理语义：setState 不同步生效，合并到当前调用栈之后；渲染期自触发有上限 | U `Hosting/ReactorHost.cs:843` 注释与实现（首帧唯一同步）；重入上限语义 | L `Core/RenderBatcher.cs:43`（`MaxSelfTriggerRenders = 50`）、:67（TrySchedule）、:93/:103（Begin/EndRender）；注释明引官方契约 | 一致 | `RenderBatcherTests.cs:24-106` 已锁三性质（合并、自触发计数、50 轮抛异常），纳入 P2 回归门禁 |
| 14 | UI 线程断言：窗口宿主公开变更器必须 UI 线程调用，读属性快照可任意线程 | U `Hosting/ThreadAffinity.cs:16/:27`（throw-if-not-UI，dispatcher 未捕获时放行） | L `Hosting/ThreadAffinity.cs:16/:27`（同构） | 一致 | 单测：后台线程调 `ReactorWindow` 变更器断言抛错、读 `Spec/Dpi` 不抛（P4 阶段随窗口层重做复验） |
| 15 | 渲染期动画作用域：`AnimationScope.WithAnimation` 同步包裹（thread-local 曲线），`WithAnimationAsync` 走 `CompositionScopedBatch` | U `Animation/AnimationScope.cs:10`（class）、:16（Current）、:28（WithAnimation）、:63（WithAnimationAsync） | L `Animation/AnimationScope.cs` 同行号、逐方法同构 | 一致（形状/代码层；运行行为见 §3 #19） | 单测：scope 内 setState 的 diff 走 `SetOrAnimate` 路径（`AnimationHelper.cs:20` 两端同号同实现），mock Compositor 断言创建了 CompositionAnimation 而非直接写值 |

## §3 待实现 / 待验收（代码在、验收缺位）

| # | 语义面 | 上游 | UWP 侧现状 | 状态 | 自动化验证方式 |
|---|---|---|---|---|---|
| 16 | 编译基线：整个公开面可编译是所有语义验收的前置 | U 可构建（4 套测试为证，U `TESTING.md`） | **L 当前 HEAD 713 错误（本轮两次实测）**，`artifacts/p0-baseline-build.log`；错误大头：CS0234（ItemsRepeater/TitleBar/ItemsView/Layout 等 WinUI3-only 类型在 `Windows.UI.Xaml.Controls` 下不存在）、CS0246、CS0759×~45（分部方法无实现→上游源生成器 `Reactor.Wrappers.Generator` 等未接入） | 语义错位·阻塞（P0/P1 首个动作） | `tools/p0/baseline-build.ps1`：构建 + 错误分类计数 + 断言（当前记录态；门槛：CS0101=0 为 P1 硬门，总错误数单调下降为趋势线） |
| 17 | 官方 sample 语料可编译性（迁移阻塞探针） | U samples/ 354 语料文件是事实验收集（本仓库旧探针口径） | 探针脚本硬编码旧路径 `D:\fluentapps\repos\test\ReactorForUWP\...`（`diag-run.ps1`/`diag-env-hooks.ps1` 实读确认），迁址后失效；旧读数（real 桶 25 点等）来源文档已在工作区删除（git HEAD 可查 `docs/parity/migration-blockers.md`） | 待实现（P0 修复路径 → P1 复跑出新基线） | P0：脚本改 `$PSScriptRoot` 推导路径；P1：探针分组编译语料，退出码 + 错误数落 `artifacts/p1-probe.json`，门槛 487→<50（旧口径迁移后需重新标定分母，标定过程落档） |
| 18 | 真机量具无人值守化程度 | U SelfTests 进程内跑全管线（`TESTING.md` 套件 2） | L 已有 `diag-run.ps1`（压测页 summary.json）与 `diag-env-hooks.ps1`（ndjson + 应用内自动驾驶），但主题/高对比度/DPI 换屏仍挂真人档；渲染完成判据用轮询文件而非 `WaitForIdleAsync` | 待实现 | P3：量具统一改为 `WaitForIdleAsync` 后断言 ndjson；系统设置类钩子保留真人档并在报告中显式分离"自动面/真人面"两个通过率 |
| 19 | 渲染期动画在 UWP Composition 上的运行行为（implicit 动画、scope 跨 dispatcher 存活） | U `Animation/AnimationHelper.cs:20/:77/:115/:335/:345`（CompositorProvider.EnsureCompositor）；ambient 用 AsyncLocal 跨 async 传播 | L 代码逐行同号（:20…:345 同构），但 UWP 侧 Compositor 获取路径与脏化问题未经运行期标定（`Core/CompositorTaint.cs` 的存在暗示已踩坑，该文件未逐行读，此句仅作线索） | 待实现 | P3 逐 kind 断言：Opacity/Offset/Scale/Rotation 各一例，ndjson 断言①最终值一致；②中间经过合成器（`Compositor.Traits` 或动画创建日志），不经过 XAML 属性系统 |

## §4 平台做不到 · 降级（与实现错误严格分账）

窗口层是降级主体。判据：U 的窗口能力建立在 **Win32 窗口过程 + Windows App SDK 的 `Microsoft.UI.Windowing`** 上，UWP 应用无 HWND 消息拦截权、无 `AppWindow`/`DisplayArea`/`Win32Interop` 类型（P0 轮构建错误实证：当时这些引用 CS0234/CS0246 无法解析。批 E 降级后 L 侧已换 Win32/UWP shim：`_appWindow` 现为 `UwpWindowOps` 字段（L `Hosting/ReactorWindow.cs:70`，原 :69），`Win32Interop.GetIconIdFromIcon` 与 `DisplayArea.GetFromWindowId` **已不在代码里**、仅存注释（前者 L :77-80/:124，后者 L :3245/:3564/:3624-3625）——库已随批 E 全绿）。该文件 P0 时点处于从未编译通过的 WIP 态（最后提交 `52bfbba`），P1 重建时整个文件按本节方案重写，不做逐行搬运。

| # | 上游能力（U 位置） | UWP 现实 | 降级方案 | 影响面 | 自动化验证方式 |
|---|---|---|---|---|---|
| 20 | `ReactorWindow.State`（最大化/最小化/正常）U `Hosting/ReactorWindow.cs:406` | UWP `ApplicationView` 提供 WindowState 模拟但不可控最小化/还原的完整语义 | 子集化：Maximize/Normal 可模拟；Minimize/Restore 降级或放弃并 analyzer 报 | 窗口状态类 samples；L 同名文件 :432（`public WindowState State`）保留形状 | 契约测试：状态往返 Maximize→Normal 断言 `ApplicationView` 对应状态变化；放弃项断言 analyzer 输出诊断码（脚本 grep） |
| 21 | `BeginDragMove` U :3004 / `SetOpacity` U :3139 / `CenterOnScreen` U :3395 | UWP：拖拽走 `Windows.UI.Core.Preview`/`InputNonClientPointerSource` 路径（部分可得）；窗口整体透明度无 API；居中可经 `ApplicationView.TryResizeView`+位置 API 模拟（受限） | BeginDragMove：尝试 UWP 拖拽路径，验证不过则降级为"仅标题栏区域拖拽"；SetOpacity：**放弃**+analyzer；CenterOnScreen：模拟实现并在不支持场景显式抛 `NotSupportedException`（不静默 no-op）（**批 E 实测改判**：三项均以 Win32 shim 实现落地，"放弃"未发生） | 自定义标题栏/工具窗口类示例；L :2834（`BeginDragMove`）/:2970（`SetOpacity`）/:3239（`CenterOnScreen`）——均已接线（游标拖拽循环 / `WS_EX_LAYERED` / `MonitorFromWindow`），原"保留形状待接"已过时 | 每项独立契约测试：拖拽派发合成指针序列断言窗口位置变化；放弃项断言抛错类型与消息（断言"显式失败"而非"静默错"） |
| 22 | `TaskbarItem`（进度/缩略图/Overlay）U :330；`SetAspectRatio`（WM_SIZING 拦截）U `Hosting/ReactorWindow.cs:2932`（拦截链 :1451-1549） | UWP 无任务栏项 API；无 WM_SIZING 拦截，宽高比约束无法在窗口过程层强制 | **放弃**：类型保留为抛 `PlatformNotSupportedException` 的桩 + analyzer 诊断（防"形状在、行为空"再现） | 桌面工具类应用能力；宽高比工具窗 | analyzer 输出断言：引用 `TaskbarItem`/`SetAspectRatio` 的代码产生诊断（脚本编译语料 grep 诊断码） |
| 23 | `WindowSpec`（record 形状：CornerStyle/ResizeMode 等）U `Hosting/WindowSpec.cs:72/:132/:145` | 形状可完整保留；运行时各字段的落地能力不一 | 保留 record 全形状；每个字段在启动时校验，不支持的组合（如 `AspectRatio` + `NoResize` 的上游校验 U :405-406，本地 `ValidateAspectRatio` L :2960-2961 同源）继续抛参错误 | 公开 API 兼容层——这是"无缝迁移"承诺的承载点 | 字段级探针：逐字段赋值断言①支持项生效；②不支持项抛 `PlatformNotSupportedException`（含字段名），双清单落 `artifacts/uwp-window-support-matrix.md` 并纳入 P4 验收 |
| 24 | WinForms 互操作层 U `src/Reactor.Interop.WinForms`（独立项目） | UWP 无 WinForms | 整体放弃，留占位防 using 断裂 | WinForms 互操作示例（U `samples/WinForms`） | L `Interop/InteropNamespace.cs:1-11` 头注自述"运行时没有真正的互操作基础设施"——P1 注册自检（#3）断言该命名空间不出现在任何可用元素清单中，防止"占位被误当可用" |
| 25 | WinUI3-only 控件（ItemsRepeater 原生工厂、ItemsView、TitleBar、NumberBox 部分枚举等） | WinUI2 无对应或行为不同（`ItemsRepeater` 在 WinUI2 属 Microsoft.UI.Xaml.Controls 且功能子集；`TitleBar`/`ItemsView` 不存在） | 逐个判定：ItemsRepeater→ 本地已有自实现虚拟列表 + 原生工厂桥（`Reactor.Uwp.Native` 的 `IElementFactory` C++/WinRT shim，属**UWP 约束逼出的合法特化**，保留）；TitleBar/ItemsView→ 不支持清单 + analyzer（当前构建错误 CS0234 正是这些引用未清账的后果，见 #16） | 元画廊覆盖率；当前 713 错误的直接来源之一 | P1 门槛脚本：CS0234 归零 = 这些引用全部迁入"支持实现或不支持清单"二者的显式结局，无中间态 |

---

## 高风险行摘要（回答用，不重复全表）

1. **#1 调度状态损坏**（L `Hosting/ReactorHost.cs:432-454`）：Render 抛异常 → `_renderPending` 卡死 → 渲染永久停摆。上游在 :917-930 用 try/finally 明确防住；这是"形状对、语义错"的教科书案例，修复是几行、验证是纯单测，应最先修。
2. **#16 当前 HEAD 编译不过**（713 错误，两次实测）：此前"能编译能跑"的结论只对 alpha 产物（`artifacts/Reactor.Uwp.0.1.0-alpha.*.nupkg`）与 10/30 08:01 的旧 dll 成立；HEAD 上窗口层 WIP（`52bfbba`）从未编译通过。所有 P2/P3 语义绿灯都必须等这条线先红转绿。
3. **#3 注册静默缺失**：无失败信号的契约漏洞，每个新元素都可能重演白屏；P1 注册自检是根治。
4. **#2 首帧窗口 null**：已由本仓库诊断脚本实证过的运行期语义错，ndjson 断言方案现成，修复需动启动时序（P3 或窗口层重做时一并）。
5. **#22/#25 窗口与控件的"放弃项"必须显式失败**：降级方案统一原则是"抛 `PlatformNotSupportedException` + analyzer 诊断"，绝不留静默空壳——当前 HEAD 的 713 错误里相当一部分就是历史上"留引用不落地"的利息。

## 限制说明

- 未逐行对读：`Element.cs` 主体（7175/7352 行，仅核 `:23` record 声明）、上游 `ReactorApp.cs`（1627 行）与本地 `ReactorApp.cs` 的逐方法对照、`CompositorTaint.cs`、`Reactor.Uwp.Native` 的 ABI 细节。这些面的语义结论以上一轮诊断报告（`artifacts/rebuild-diagnosis.md`）为准，本轮未推翻也未新增行号级证据。
- #20-#22 的 UWP API 可得性（`Windows.UI.Core.Preview` 拖拽等）陈述基于平台常识，**未经本机实测**；P4 开工第一件事是对这三个方案各跑一个最小可行性探针，实测失败则该行状态从"降级方案"转"放弃"。
- 构建读数为 `--no-restore` + x64 Debug 口径；换 TFM/平台可能改变错误数（但不改变 CS0234 类结论）。

---

## 抽查记录（2026-11-01 行号实证核对）

- **方式**：逐条读真实文件的真实行文本、与所述符号名比对（Read 实读），不以 grep 命中即算。
- **抽查条数**：**115 处**"文件:行号"引用 = 上游 U **50** 条 + 本地 L **65** 条（覆盖 §1-§4 全部 25 条条目与高风险摘要）。
- **命中率**：**78 / 115 ≈ 68%**（上游 42/50 = 84%；本地 36/65 = 55%）。
  本地错位集中在两处：批 C/D/E 大改后的 `Hosting/ReactorHost.cs`（漂移 2-3 行）、
  批 E 重写后的 `Hosting/ReactorWindow.cs`（整段漂移 + 两处引用已从代码退化为注释）。

### 修正清单（原值 → 新值，均已改入正文）

**上游 U（8 处）**

| 位置 | 原值 | 新值 | 依据（实读符号） |
|---|---|---|---|
| §2 #10 | `ChildReconciler.cs:588`（Middle） | `:792` | :792 = `ReconcileKeyedMiddle` 定义 |
| §2 #10 | `ChildReconciler.cs:923`（ComputeLISInto） | `:1132` | :1132 = `ComputeLISInto` 定义 |
| §1 #4 | `Reconciler.cs:7765-7766` | `:7948-7949` | :7948-7949 = `RenderErrorDispatch.RunCleanups(..., ref pendingPropagation)` |
| §1 #4 | `Reconciler.cs:7503`（ComponentNode） | `:7682` | :7682 = `internal class ComponentNode` |
| §1 #4/#12 | `Reconciler.cs:3287`（ReconcileComponent） | `:3306` | :3306 = `ReconcileComponent` |
| §4 #22 | `ReactorWindow.cs:2901`（SetAspectRatio） | `:2932` | :2932 = `SetAspectRatio` 定义 |
| §4 #22 | `ReactorWindow.cs:1440`（拦截链起点） | `:1451` | :1451 = WM_SIZING 拦截起点（:1440 实为 DPI catch 块） |
| §1 #5 | `ListViewHandler.cs:202`（无条件订阅自述） | `:201-207` | :201 = "Mount subscribes both…unconditionally" 注释块起点（:202 是续行；#495 注释在 :209 起） |

**本地 L（29 处）**

| 位置 | 原值 | 新值 | 依据（实读符号） |
|---|---|---|---|
| §1 #4 | `Reconciler.cs:2449-2450` | `:2453-2454` | :2453-2454 = 顺序直调 `RunCleanups()` 两行 |
| §1 #4 | `Reconciler.cs:2846-2847` | `:2852-2853` | 同型第二处 |
| §1 #4 | `Reconciler.cs:6083-6084` | `:6098-6099` | 同型第三处 |
| §1 #1、高风险1 | `ReactorHost.cs:430-452` | `:432-454` | `RenderLoop()` 方法体 :432-454 |
| §1 #1 | `Render()`（:437） | `:439` | :439 = `Render();` 调用 |
| §1 #1 | `Interlocked.Exchange(ref _renderPending, 0)`（:440） | `:442` | :442 = 该语句 |
| §1 #1 | `RequestRender` 的 CAS（:399） | `:401` | :401 = `Interlocked.CompareExchange(ref _renderPending, 1, 0)` |
| §1 #2 | `ReactorApplication.cs:218-220`（attach 时调 `AttachPrimaryWindow`） | 改写为 :205-209/:215-216/:223/:225 实序 | 旧调用已消失；:215-216 建窗、:225 `MountAndActivate`、:223 注释"窗口就位之后才渲染首帧"——原错位在当前树不成立，状态改"待复核" |
| §1 #5 | `Handlers/ListViewHandler.cs:74/:103`（路径） | `Core/V1Protocol/Handlers/ListViewHandler.cs:74/:103` | 行号命中，路径漏了 `Core/V1Protocol/` 前缀 |
| §2 #6 | `ReactorHost.cs:368` | `:370` | :370 = `internal void RequestRender(bool force = false)` |
| §2 #6 | CAS :399 | `:401` | 同上 CAS |
| §2 #6 | 首帧 :405-417 | `:407-419`（条件 :415、`RenderLoop()` :417） | 实读首帧同步分支 |
| §2 #6 | `PickPriority` :425-427 | `:428` | :428 = `RenderPriorityPolicy.PickPriority(...)` 调用 |
| §2 #6 | Low 重入 :447-450 | `:449-452` | :449 `if (_needsRerender)` 至 :452 `TryEnqueue(Low, …)` |
| §2 #7 | `ReactorHost.cs:886/:898` | `:888/:900` | :888 = `public bool IsIdle =>`、:900 = `public Task WaitForIdleAsync(...)` |
| §2 #12 | `Reconciler.Update.cs:1541`（UpdateComponent） | `:1508` | :1508 = `private UIElement? UpdateComponent(...)`（原值越界，文件共 1537 行） |
| §2 #12 | 分发 :221-225 | `:221-226` | 三个 `=> UpdateComponent(...)` 臂止于 :226 |
| §4 引言 | `ReactorWindow.cs:69` 的 `_appWindow` | `:70` | :70 = `private readonly UwpWindowOps _appWindow;`（:69 是其上注释；类型已从 `AppWindow` 换 shim） |
| §4 引言 | `:1145 Win32Interop.GetIconIdFromIcon` | 仅存注释 :77-80/:124 | :1145 现为 catch 块；代码引用批 E 已移除 |
| §4 引言 | `:3370/:3673 DisplayArea.GetFromWindowId` | 仅存注释 :3245/:3564/:3624-3625 | :3370 现为 `finally`、:3673 越界（文件共 3654 行） |
| §4 #20 | L 同名文件 :393（State） | `:432` | :432 = `public WindowState State` |
| §4 #21 | L :2973（BeginDragMove） | `:2834` | :2834 = `public void BeginDragMove()` |
| §4 #21 | L :3108（SetOpacity） | `:2970` | :2970 = `public void SetOpacity(double opacity)`（已接 Win32 `WS_EX_LAYERED` 实现） |
| §4 #21 | L :3364（CenterOnScreen） | `:3239` | :3239 = `public void CenterOnScreen()`（已接 `MonitorFromWindow` 实现） |
| §4 #23 | 本地 :396-397（AspectRatio+NoResize 校验） | `ValidateAspectRatio` :2960-2961 | :2960-2961 = NoResize 组合抛 `InvalidOperationException` |
| §1 #16 | 验证脚本 `artifacts/tools/p0/baseline-build.ps1` | `tools/p0/baseline-build.ps1` | 实际路径（全仓仅此一份） |

### 同轮顺带修正的过时论断（非行号，但由实读直接推翻）

1. **#2 状态**：`语义错位·高` → `待复核`——当前树已是"先建窗、后 Mount"（见上表）。
2. **#21 "保留形状待接" / "SetOpacity 放弃"**：批 E 实测三项均已以 Win32 shim 落地，已在该行标注改判。
3. **§4 引言 "该文件从未编译通过的 WIP 态"**：时点限定为 P0（`52bfbba`）；批 E 后库全绿，已改写为时点陈述。
4. **口径注记**：文中"713 错误 / `993f543` 不可编译"等均为 P0 时点历史读数（头部已钉 commit），本轮未逐条改写；
   当前权威读数见 `artifacts/p1/progress.md`（库 0 错、sample 探针 354 条）。
