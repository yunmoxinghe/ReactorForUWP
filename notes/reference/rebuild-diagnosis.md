# ReactorForUWP 重建诊断报告（先诊断再重建 · 本阶段只读产物）

- 上游权威：`D:\fluentapps\repos\参考仓库\microsoft-ui-reactor`（WinUI 3 框架，Reactor = "React-inspired functional projection for WinUI 3"，见其 SKILL.md 首段）
- 本仓库：`d:\fluentapps\repos\ReactorForUWP`
- 日期：2026-10-31。所有行号为当日实读读数。

---

## 0. 结论（先说清楚）

**本仓库不是"从零手写的形状垫片"，而是一份上游源码的 fork 快照 + 手术式补丁。** 目录结构逐文件对应上游 `src/Reactor`（`Core/Reconciler.cs`、`Core/V1Protocol/`、`Hosting/ReactorHost.cs`、`Animation/`、`Yoga/` 均同名同位），`Core/Element.cs:23` 与上游同为 `public abstract record Element`，`Animation/AnimationHelper.cs` 与上游行数完全一致（332/332）。核心语义件（批处理 `RenderBatcher`、hook 按序存储、跨线程 marshal、keyed 四阶段 diff + LIS）在形状和主干语义上都来自上游。

**"方向性失败"的真正病灶有两个，都不在核心算法，而在"如何维持与上游的语义同步"这个机制上：**

1. **基线漂移**：fork 落后于上游 HEAD（`Reconciler.cs` 本地 5601 行 vs 上游 7179 行；`ReactorHost.cs` 911 vs 1587）。上游的语义以 HEAD 为准（有 4 套测试守护），本地靠"手工摘抄 + 逐处补丁"追，凡没摘到的地方语义**静默缺失**——git 历史已三次证明这类错误静态面全绿、只有真机现读才暴露（UseDpi、首帧窗口时序、快捷键双派发）。
2. **重同步机制性失败**：两次全量重同步实验分别以 3051、1353 个编译错误告终（commit `7f74e90`、`52bfbba`），根因是上游文件与 fork 的平行副本在同一命名空间撞名（CS0101）；`build-core.log` 里 6051 条错误、`build-t3/t4/t5.log` 2700~4800 条，头部全是 `已经包含"Optional"/"AspectRatioBasis"…的定义` 这类撞名。**"手工维护副本"模式已被证明不可持续。**

**能否在现有骨架上修？——核心骨架可保留，但同步机制必须重做。** 具体判定：

- 可保留：`Core` 算法层（Reconciler/ChildReconciler/RenderContext/RenderBatcher/V1Protocol 契约）、测试与诊断量具（`tests/Reactor.Core.Tests`、`diag-*.ps1` + ndjson 取证）、原生桥（`Reactor.Uwp.Native` 的 `IElementFactory` C++/WinRT shim——这是 UWP 平台限制逼出来的必要特化，上游不需要它）。
- 必须重做：**源码获取方式**——从"fork 副本 + 手补"改为"上游源文件原样编译 + 最小化文本变换管线（命名空间改写、using 补全、启动自检）"，消灭平行副本。
- 必须降级定稿：窗口宿主层（上游 `ReactorWindow.cs` 179KB 深绑 WinUI 3 的 AppWindow/DWM，UWP 无对应物）。

不建议推倒核心重写：核心算法与上游同源，推倒等于把已验证的语义再手抄一遍，正是当前失败模式的放大。

---

## 1. 上游语义契约速览（可移植性判断的依据）

| 子系统 | 上游语义（证据） | 平台依赖 |
|---|---|---|
| 渲染调度 | `ReactorHost.RequestRender()`（`Hosting/ReactorHost.cs:843-903`）：首帧在 UI 线程同步执行，之后一律 `DispatcherQueue.TryEnqueue` 批处理；`RenderLoop`（:905-941）结束时若渲染期间又有状态变化，以 `Low` 优先级重入，避免饿死布局/绘制；`ReactorHostControl.cs:766-879` 同型并提供 `IsIdle`/`WaitForIdleAsync` 契约 | DispatcherQueue 抽象可映射 UWP；平台无关程度高 |
| 状态通知 | `UseState` setter（`Core/RenderContext.cs:153-228`）：同线程直接比较后更新并 `_requestRerender`；跨线程经 `UIThreadMarshal`（无 dispatcher / shutdown 抛错，不静默丢更新）；多次 setState 合并为一次 render，**setState 后立即读 UI 是旧值** | 平台无关，可直接移植 |
| 协调/挂载 | `Reconciler.ReconcileComponent`（`Core/Reconciler.cs:3287-3399`）：props/context/memo 跳过判断 + `SelfTriggered` 状态；`ComponentNode`（:7500-7526）持久保存组件实例、RenderContext、最后渲染元素、memo 依赖——**描述对象每轮新建，节点身份持久复用** | 平台无关 |
| 元素协议 | V1Protocol：`IElementHandler.Mount/Update/Unmount`（`V1Protocol/IElementHandler.cs:42-55`）要求 Update 最小化写入并保留 control identity；`ChildrenStrategy`（:26-74）SingleContent/Panel 两档，决定子节点如何复用以保住后代组件状态 | 契约平台无关；具体 Handler 绑 WinUI 控件 |
| 渲染期动画 | `Animations.Animate` + `AnimationScope`（`Core/Animation.cs:31-94`、`Animation/AnimationScope.cs`）：AsyncLocal 环境态跨 async/dispatcher 传播，scope 内的 setState 走 Composition 动画而非直接写值 | 依赖 Windows.UI.Composition（UWP 有，可用性需逐项验证） |
| 窗口 | `ReactorWindow.cs`（179KB）+ `WindowSpec`/`DwmInterop`/`NativeWindowLong`/`WindowIcon`：AppWindow、DWM、任务栏、窗口图标、层级 | **深度 WinUI 3 桌面特化，UWP 无对应物** |
| 测试 | `TESTING.md`：4 套——Unit（算法/协调/Yoga/hooks，无窗口）、SelfTests（进程内真 WinUI 控件跑全管线）、PackagedTests（MSIX 身份）、E2E（UIA 跨进程）。语义断言不依赖截图 | SelfTests/PackagedTests/E2E 需按 UWP 复刻形态 |

---

## 2. 语义差距清单（按严重度排序）

### G1【严重·机制】上游演进未回灌，fork 基线漂移
- **上游语义**：契约 = HEAD，由 4 套测试守护持续演进。
- **现有实现**：fork 停在旧快照，之后靠手工补丁（`Reconciler.cs` 差 1578 行、`ReactorHost.cs` 差 676 行、`ChildReconciler.cs` 差 151 行）。
- **错在哪**：没有可重复的"回灌"机制；摘抄遗漏即语义缺失，且无测试暴露。
- **后果**：任何只看本地仓库的开发者（含 AI）会把旧语义当权威；上游修过的 bug 本地可能还在。
- **修复方向**：见 §4 P1——把"上游源文件 + 变换管线"变成唯一源码来源，副本清零。

### G2【严重·机制】重同步被命名空间分裂 + 副本撞名打爆
- **上游语义**：WinUI 3，核心 XAML 类型在 `Microsoft.UI.Xaml.*`。
- **现有实现**：UWP 核心 XAML 在 `Windows.UI.Xaml.*`，WinUI 2.8.7 包只补部分控件；现有手段是**文本级改名 + 全局 using 补丁**（`Reactor.uwp.csproj` 注释自证："文本转换只把 Microsoft.UI.Xaml.* 改名成 Windows.UI.Xaml.* 但无法补回被省略的 using"、"WinUI2 专属控件保持完全限定"）。两次 resync 尝试 3051/1353 错误（commit `7f74e90`/`52bfbba`），`build-*.log` 头部全是 CS0101 撞名。
- **错在哪**：这是"平台做不到、必须特化"的真约束（不是实现 bug），但应对方式（人肉副本 + 无 using 感知的 sed）本身在制造语义错——漏补 using 会把类型解析到错误的命名空间，属于静默型语义错。
- **后果**：重同步永远失败，漂移（G1）无法收敛。
- **修复方向**：结构化变换管线（using 感知的重写，产出可 diff 的中间源），或 Roslyn-based 改写；WinUI2 独有控件全限定；映射不到的 WinUI 3 控件进"不支持清单"而非静默留空壳。

### G3【高】挂载契约"没注册 = 静默不渲染"
- **上游语义**：V1Protocol 注册是启动期契约，`ControlRegistry` 全量登记；漏注册在上游会被测试/分析器抓住。
- **现有实现**：注册靠手工自注册，连续两笔"补齐 V1 自注册"（commit `29a95ba`、`993f543`，覆盖 BitmapIcon/Rating/TwoPaneView/… 一族）证明漏注册直到画廊白屏才发现。
- **错在哪**：缺失注册没有失败信号——元素画出来是空的，不抛错、不记日志。
- **后果**：每个新元素都可能重演"静默白屏"。
- **修复方向**：启动期自检——对照上游 `skills/reactor.api.txt`（公开 API 全量签名索引）生成期望注册清单，缺一个启动时日志报错（走已有 `Core/Diagnostics/ReactorDiagnostics`）。

### G4【高·运行期语义】首帧渲染跑在窗口挂载之前
- **上游语义**：首帧渲染时 `ReactorWindow` 已就绪，窗口 API 可用。
- **现有实现**：首帧在挂窗口之前执行，`ReactorApp.PrimaryWindow` 为 null（`diag-env-hooks.ps1` 头注自证："抓出过一条静态面全绿的错：首帧跑在挂窗口之前，于是官方能拿到窗口的地方我们给的是 null"，见 api-gap.md §23）。
- **错在哪**：UWP 启动时序与 WinUI 3 桌面不同，移植时未对齐"窗口就绪"的先后契约。
- **后果**：任何在首帧读窗口属性（DPI、尺寸、title）的组件在 UWP 上拿到 null/默认值——运行期才错。
- **修复方向**：首帧 gate 到窗口就绪之后，或提供"窗口就绪"信号让环境钩子重放；以 `env-hooks.ndjson` 断言验收（量具已存在）。

### G5【中·运行期语义】事件回写语义需逐点特化（已有 3 例）
- **上游语义**：WinUI 3 事件模型下的一次派发。
- **现有实现**：UWP 侧至少三处不同——①通用快捷键路径不置 `e.Handled` 就把组合键派发两遍（commit `8d2efb` 已修一族，同类路径未必扫全）；②`UseDpi` 曾取错 DPI 语义（静态面全绿、真机现读才抓到，commit `71f0d67`）；③防回环层（本地 `ChangeEchoSuppressor`/`SelectionWriteGuard` ↔ 上游 V1Protocol 内同型 echo 抑制，形状对齐，但 UWP 控件事件回写频率/时序不同，参数需重标定）。
- **错在哪**：UWP 控件的事件时序与 WinUI 3 有系统性差异，逐点修、修一点漏一点。
- **后果**：输入、选择、回环三类是重灾区，且全是"运行期才现形"。
- **修复方向**：不逐点打补丁，改为以运行期量具系统性扫描（见 §4 P3）：对每个注册控件自动派发合成事件，断言"派发→state→patch"往返只发生一次。

### G6【中·平台限制】窗口能力层只能子集化
- **上游语义**：`WindowSpec`（AspectRatio/CornerStyle/Level/ResizeMode/ShowInTaskbar/TaskbarItem/…）+ `ReactorWindow`（BeginDragMove/SetOpacity/CenterOnScreen/State）直通 AppWindow/DWM。
- **现有实现**：本地 W2.1 自建窗口宿主层，`migration-blockers.md` 的 real 桶 25 个真缺口里约 20 个是 `WindowSpec.*`/`ReactorWindow.*`/`UseWindowPosition`——即窗口族是真缺口的主体。
- **错在哪**：不是写错，是**平台做不到**（UWP 沙盒无 AppWindow/DWM 句柄、无任意窗口图标/层级/任务栏项）。
- **后果**：上游 samples 里桌面窗口类示例永远搬不过来。
- **修复方向/降级**：逐名判定"降级/替代/放弃"并写入白名单：`BeginDragMove`→UWP 部分可得（拖动需走 CoreWindow/`Windows.UI.Core.Preview` 路径，需验证）；`State`（最大化/最小化）→ApplicationView 子集；`TaskbarItem`/`Level`/`ShowInTaskbar`→**放弃**，编译期 analyzer 报"UWP 不支持"而非留空壳。

### G7【中·平台限制】渲染期动画与 Composition 的可用性差
- **上游语义**：`AnimationScope`/`AnimationAmbient`（AsyncLocal）+ Composition 隐式动画，scope 内 state 变更走合成器线程。
- **现有实现**：`Animation/` 与上游行数一致（原样搬），但下游绑定的 Composition API 在 UWP（Windows.UI.Composition）上类型面与 WinUI 3（Microsoft.UI.Composition）不同，且 `CompositorTaint.cs` 的存在暗示已遇到合成器脏化问题。
- **错在哪**：形状搬过来了，运行行为未在 UWP 上逐项标定（属"待验证"而非已确认错）。
- **修复方向**：P3 阶段用运行期量具对每种动画 kind（Opacity/Offset/Scale/Rotation）断言"最终值一致 + 中间经过合成器"。

### G8【低·维护性】诊断脚本硬编码旧路径
- `diag-run.ps1`、`diag-env-hooks.ps1` 内 `$proj = 'D:\fluentapps\repos\test\ReactorForUWP\...'`，仓库已迁至 `d:\fluentapps\repos\ReactorForUWP`——脚本在新位置直接失效。
- **修复方向**：参数化为脚本所在目录推导；纳入 P0 基线固化。

### 已确认**没有**问题的（避免误伤）
- 批处理语义：本地 `RenderBatcher`（MaxSelfTriggerRenders=50、首帧同步、后续合并）与上游 `ReactorHost.RequestRender/RenderLoop` 语义一致，且注释明确引用官方契约。
- `UseState` 按调用顺序存 List、顺序变化抛 `HookOrderException`——与上游一致。
- 跨线程 marshal：本地 `UIThreadMarshal`（`Core/UIThreadMarshal.cs:39-86`）与上游同为"无 dispatcher 抛错，不静默丢"。
- keyed diff：本地 `ChildReconciler` 四阶段 + LIS 与上游同构。

---

## 3. 可移植性分层清单

**A 层 · 平台无关，可直接编译（fork 已含，重同步后原样保留）**
- `Core/`：Reconciler、ChildReconciler、RenderContext、RenderBatcher、ComponentNode、V1Protocol 契约（IElementHandler/ChildrenStrategy/ControlDescriptor）、Context/Callbacks/Observable、`Core/Internal/`（KeyedListDiff、LruCache…）
- `Hooks/`、`Data/`、`Yoga/`（纯托管自算布局，上游仅 `FlexPanel` 等内部使用，无 XAML 依赖）
- `Controls/` 下纯逻辑件（MaskEngine、InputFormatter、Validation 规则核）

**B 层 · 可移植但必须 UWP 特化（变换管线 + 局部覆写）**
- 命名空间桥：`Microsoft.UI.Xaml.*` → `Windows.UI.Xaml.*`（using 感知），WinUI2 独有控件（ToggleSplitButton 等）保持 `Microsoft.UI.Xaml.Controls.*` 全限定——现有 csproj 策略方向正确，需系统化
- V1Protocol 各具体 Handler：控件属性写入路径、事件订阅/回写（G5 重灾区）、防回环参数
- 动画落地层：Composition 类型映射（Microsoft.UI.Composition → Windows.UI.Composition）
- `Reactor.Uwp.Native`：UWP C# 无法实现 `IElementFactory` 要求的接口，必须保留 C++/WinRT shim（上游无此层，是 UWP 逼出来的合法特化）

**C 层 · UWP 平台做不到，必须降级或放弃（与"实现错误"严格分账）**
| 上游能力 | UWP 现实 | 降级方案 | 影响面 |
|---|---|---|---|
| AppWindow 级窗口控制（Level/ShowInTaskbar/TaskbarItem/AspectRatio/CornerStyle） | 无 AppWindow/DWM | 放弃 + analyzer 报不支持 | 桌面窗口类 samples |
| WindowIcon / DwmInterop / NativeWindowLong | 无 DWM 句柄 | 放弃；标题栏图标走 ApplicationView 子集 | 自定义标题栏一族 |
| BeginDragMove / SetOpacity / CenterOnScreen | 部分可经 CoreWindow/interop | 逐项验证，能则特化、不能则放弃 | W2.1 窗口宿主层 |
| WinUI 3 独有控件 | WinUI 2.8.7 无对应 | 不支持清单，不做空壳（空壳 = 又一个 G3 式静默错） | 元素画廊覆盖率 |
| 桌面级自启动/单实例等 Hosting 便利件 | UWP 机制不同 | 换 UWP 实现或放弃 | ReactorApp.BuiltIns |

---

## 4. 分阶段重建路线（每步自动化验收，不点按钮）

**P0 · 基线固化（不动生产代码）**
- 固定上游 HEAD commit 号入档；修复 `diag-*.ps1` 硬编码路径（G8）；把现有六把尺子（api_gap/run_probe/port_diff/section_anatomy…）收拢为一条命令出报告、退出码语义化。
- 验收：一条命令产出"上游对齐度读数 + 编译零撞名检查"，脚本在新仓库路径下无人值守跑通（退出码 0/1）。

**P1 · 同步机制重建（核心动作）**
- 建立"上游源文件原样编译 + 变换管线"目录（如 `upstream/` 生成物 + `overrides/` 手写覆写），删除 fork 平行副本；变换管线做 using 感知的命名空间改写，产物可 diff 审查。
- 验收：①编译零 CS0101；②`migration-blockers` 探针（官方 354 个 sample 语料分组编译）错误数单调下降，先追平当前 487 条、目标 <50；③现有 `tests/Reactor.Core.Tests` 全绿不回退。

**P2 · 核心语义回灌**
- 把上游 `tests/Reactor.Tests` 中平台无关部分（reconciliation/hooks/batch 顺序/挂载卸载顺序/Yoga）移植为本地测试——**上游测试即语义契约**，优先用官方断言而非自写。
- 验收：`dotnet test tests/Reactor.Core.Tests` 全绿；每条上游语义测试在本地源码上跑通后登记入册（沿用本仓库"哨兵"模式：判据先在官方文本上跑一遍再跑我们）。

**P3 · 运行期语义量具（真机、无人值守）**
- 复刻上游 SelfTests 形态：进程内 UWP 控件跑全管线 + 合成事件扫描（G5：对每个注册控件自动派发事件，断言派发→state→patch 往返单次）；首帧/窗口时序断言（G4：ndjson 里断言首帧行的 PrimaryWindow 非 null）；动画 kind 逐项断言（G7）。
- 验收：`diag-run.ps1 -Mode N` + ndjson 断言全绿（退出码 0），证据落盘可回放；主题/高对比度等系统设置项保留真人档，但明确隔离在自动面之外。

**P4 · 窗口层降级定稿**
- 对 G6 的 real 桶逐名判定，产出 UWP 支持矩阵（支持/降级/放弃三档），放弃项配 analyzer 提示。
- 验收：探针 real 桶清零（或全部转入"已决降级"白名单且 analyzer 生效——由脚本断言 analyzer 输出）。

**P5 · 端到端**
- 官方 samples 作最终尺子：分组编译 354 语料零错误；可运行样本（TodoApp/ReactorGallery 等）在 UwpApp 壳内冒烟（ndjson 冒烟断言渲染完成）。
- 验收：脚本化，无人值守，退出码语义化。

**顺序理由**：P1 不先做，P2/P3 的"绿"都会落在漂移基线上（测的是旧语义）；G3 的启动自检在 P1 内顺带落地（它依赖"注册清单"这一变换管线的副产品）。

---

## 5. 限制与证据说明

- 本阶段只读：未改任何生产代码，未动 git 状态（工作区现有未提交删除项保持原样）。报告落在 `artifacts/`，该目录已 gitignore。
- `build-*.log` 内路径为 `D:\fluentapps\repos\test\ReactorForUWP`（旧位置），读数（错误条数/类型）有效，路径已过期。
- 本报告中"上游语义"引自行号实读；"现有实现"引自本地行号实读或本仓库自己的诊断注释（`diag-*.ps1` 头注、`RenderBatcher` 注释、csproj 注释）——这些注释本身就是仓库内已记录的踩坑结论，与用户偏好"日志/运行时证据为权威"一致。
- G7（动画）与 G5 中防回环参数为"待运行期验证"，非已确认错误，已在文中标注区分。
- 未逐行审计全部 V1Protocol Handler（约数十个）：G5 的完整清单需 P3 量具跑出来，本报告只给出已证实的三例与扫描方法。
