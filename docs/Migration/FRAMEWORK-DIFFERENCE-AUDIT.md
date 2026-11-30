# UWP/WinUI 2 与官方 Reactor/WinUI 3 差异审计

审计日期：2026-11-20
范围：`ReactorForUWP` 当前树、迁移台账、已有构建/运行记录，以及本地只读官方仓库。此报告是源码/历史记录审计，不将历史结果冒充本轮重测。

## 结论摘要

> 本节是 2026-11-20 的口径，保留作基线。后续各轮更新按日期追加在下方；启动速度与 XAML 资源的**最新实测结论**见文末 D 节（AOT 重测）与 E 节（AOT 资源复验）。

**消费方保持纯代码入口、不手写 `App.xaml` 已在隔离运行探针中实现；库内根 XAML 自动加载也已证明可行，但仅限物理文件基名为 `App.xaml` 的 `ApplicationDefinition` 原型。** 当前产品仍把 `Hosting/ReactorApplication.xaml` 编为 Page/Nested 并走 C# dispatcher bootstrap；从官方源路径生成 App.xaml basename 的可复用 MSBuild/NuGet 链尚未打通。因此，不能把原型通过写成产品已对齐。

当前 `ReactorApplication` 的 metadata provider 还有一个明确的可修复差异：Framework MSBuild 已生成 `Reactor_XamlTypeInfo.XamlMetaDataProvider`，但运行时主 provider 曾直接创建 WinUI 控件 provider，跳过 Reactor 自己的生成类型表。2026-11-20 已按官方同类的反射查找与 `DynamicDependency` 保活方式接回生成 provider；本轮构建尚未成功，因此运行时效果仍待验证。

建议的产品承诺分四层，不能互相替代：

1. 纯 C# 消费方可用 `ReactorApp.Run<T>()` 启动，无需根 `App.xaml` 或手工入口补丁；
2. Reactor 内部自动初始化 UWP/WinUI 2 能提供的控件资源；
3. 可在承诺范围内解析 XAML metadata、类型和控件；
4. 逐控件验证渲染、交互与布局。
   这不等于 WinAppSDK 的 XAML 类型身份、ApplicationDefinition 路径或像素级视觉一致。

## 八个审计面

| 审计面 | 现状 | 可直接对齐/差异边界 |
|---|---|---|
| 根 XAML 与 Application 初始化 | 物理 basename 为 `App.xaml` 的库 `ApplicationDefinition` 已在隔离纯代码 consumer 中实测自动加载；现有产品仍为 Page/Nested + 队列 bootstrap。 | 机制可行且无需 consumer `App.xaml`；从官方源路径生成 App.xaml basename 的生产 MSBuild alias、XBF/PRI/NuGet 链未通过验证，不能直接把现有 Page 项改型。 |
| Resources、主题、样式 | 运行时先装 WinUI 2 `XamlControlsResources`，再合入自包含主题覆盖和补充样式；不需要消费者 `App.xaml`。 | 常用 Default/Light 路径已有代码及历史探针；高对比度、缺失资源键、直接 `ThemeRef` 路径与专用 Acrylic/Reveal 资源仍未全测。UWP 默认模板是 WinUI 2，不是 WinUI 3 模板。 |
| 控件类型身份/API | 简单 C# 类型名已有 buildTransitive aliases 指向平台原生 UWP 类型；WinUI 2 专属控件映射到 MUX；WinUI 3 独有控件以 shim 近似。 | sealed 类型、DependencyProperty 所有者、`Style.TargetType`、视觉树、XAML metadata 和 Automation 身份不是同一 runtime class，alias/facade 不能伪造。`ItemsView`、`TitleBar` 等 shim 不承诺原生身份。 |
| 渲染、布局、输入、动画 | Reactor 的 Element→Descriptor/handler→Reconciler mount/update 架构保留；`ScrollViewElement`/`ItemsView` 走经典 `ScrollViewer`。 | WinUI 2 ScrollView/ScrollPresenter 有 loose 与 MSIX 首次布局崩溃的历史实测，经典控件规避它但丢失部分 AnchorRatio/现代滚动语义。WrapPanel、Composition 动画、高对比度等尚有未验证区域。 |
| 生命周期、Dispatcher、多视图 | 单视图纯代码入口在历史探针中可启动；UWP 多视图用不同 `CoreApplicationView` 与 dispatcher。 | `RenderContext` 后台 hook state 仍固定回主视图 dispatcher（B-002），视图线程注册缺注销（B-003）；这是库内适配问题，不要求消费者改根入口。 |
| WinRT XAML metadata/CsWinRT/AOT | 生成的本地 XAML metadata provider 包含 ReactorApplication、XamlControlsResources 等，并链到 WinUI 2 provider；曾未接入运行链。 | 已在本轮恢复 provider 查找及静态保活声明；需验证当前 Framework MSBuild 编译与运行、第三方 provider/AOT。纯代码 `new` 控件与 XAML 按名发现/激活是不同能力；仅有 schema stub 不够激活自定义控件。 |
| Generator、XBF、NuGet 消费链 | 官方形态的 XAML 生成、包内 XBF 和 buildTransitive 目标有构建/包记录。 | `[ReactorXaml]` 生成多个 Page 在 Pass2 遇到 WMC9999（B-025）；这是可选生成链，不等同核心纯 C# 启动。干净 PackageReference 消费端到端验证尚缺。 |
| TFM、SDK、官方与本地边界 | 官方本地参考为 WinAppSDK/WinUI 3；本地工程为 UWP/WinUI 2（`UseUwp`、不同 TFM/SDK、`Reactor.Uwp` 包身份）。 | TFM/包/投影/Window/Dispatcher/资源替换是迁移边界，不能直接复制 WinAppSDK 依赖，也不能将近似 shim 说成等价。冻结基线与可用只读克隆/上游当前 main 不同，源码对照需标记版本限制。 |

## 根 XAML 的证据边界

- 官方 `src/Reactor/Hosting/ReactorApplication.xaml` 声明 `Application.Resources` 中的 `XamlControlsResources`，官方 `ReactorApp` 构造路径调用 `InitializeComponent()`。
- 现有产品 `src/Reactor/Reactor.csproj` 将 `Hosting/ReactorApplication.xaml` 编为 Page/Nested 并打包相同物理名的 XBF；`ReactorApplication` 构造函数不调用生成的 `InitializeComponent()`，仍由 dispatcher 回调调用 `BootstrapWinUi2Resources`。
- **2026-11-20 runtime probe：**只在隔离副本把同一 XAML 以 `App.xaml` 名称作为库项目的唯一 `ApplicationDefinition` 编译；纯代码 consumer 仍只调用 `ReactorApp.Run<TextOnlyRoot>()`，没有自己的 `App.xaml`、没有自定义 Application 类、没有手写 `InitializeComponent`。输出中的 `Reactor/App.xbf`（669 B）被 UWP 启动路径自动读取：XAML 中 `RequestedTheme="Dark"` 在首个队列回调读回 `Dark`，LocalState 观测文件成功写入，进程仍在运行且无启动崩溃。原 `Hosting/ReactorApplication.xaml` 已逐字节恢复。此证据证明 UWP 的 ApplicationDefinition 根加载机制可承载库内 XAML，并且纯代码消费入口可保留；它不等于正式 NuGet/MSBuild 路径已实现，也未验收所有资源键或控件视觉。
- 同一 XAML 作为名为 `Hosting/ReactorApplication.xaml` 的库 ApplicationDefinition 时，之前的 marker 探针没有观测到 marker；当前证据指向 **`App.xaml` 文件基名是根发现契约的一部分**，而不只是把任意 XAML 编成 ApplicationDefinition。
- **尚未通过的工程化路线：**对原物理文件设 `Link/TargetPath=App.xaml`，即使清理 Reactor Debug `bin/obj`，Framework 编译仍报 `CS2001`（找不到 `ReactorApplication.g.i.cs`）；预声明 `obj/App.xaml` 并在编译前复制的临时 target 虽记录了复制路径，XAML 编译仍报 `WMC9999`（同一路径文件未找到）。这些均为 `.work/xamlrootprobe` 探针，不是产品改动；不能据此直接改生产 target。
- consumer 自己提供 `App.xaml`、同时保留库侧 Page/Nested XAML 的另一隔离组在启动回调前于 `Windows.UI.Xaml.dll` 崩溃，WER 为 `0xC000027B`。这与双重 Application/XAML 初始化冲突相符，但因果尚未隔离，不能把它当作根名 probe 的必然结果。
- 物理 `App.xaml` 原型的 XAML/C# 编译成功；完整 MSIX recipe 仍因 `WinAppSdkGenerateAppxPackageRecipe` 中 `MRMSupportLibrary.GetLocation` 空引用报 `APPX0002`。松散注册运行证明不受此包 recipe 阻塞，但正式包的 XBF/PRI 复制与 PackageReference 端到端仍待完成。

**决定：** 不把 Page/Nested `InitializeComponent()` 接回构造函数，不修改消费者入口，也不移除当前 bootstrap。下一步把已通过的 `App.xaml` basename 原型做成可复现的构建/包输出链，再用干净 PackageReference consumer 验证；完成前只将它标记为“运行机制已证实、产品集成未完成”。

## 本轮源码适配

文件：`src/Reactor/Hosting/ReactorApp.cs`。

原因：本地 Framework MSBuild 当前生成 `Microsoft.UI.Reactor.Reactor_XamlTypeInfo.XamlMetaDataProvider`；其 `XamlTypeInfo.g.cs` 显示可解析 Reactor/XamlControlsResources 类型，并通过 `OtherProviders` 委托给 `Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider`。运行时却曾直接实例化后者，因而跳过本库编译器生成的类型表。

实现：使用官方同类的程序集限定 `Type.GetType` 查找、`Activator.CreateInstance`，并以 `DynamicDependency` 保活生成类的公有构造函数；若未运行 Framework XAML 编译则回退 WinUI 2 controls provider。同步更正“项目无 XAML 编译管线”的过期注释。

语义：预期让 Reactor 自身/编译 XAML 类型进入 metadata 查询链，并继续经生成 provider 覆盖 WinUI 2 控件；缺少生成物时保持旧 fallback。**此改动不调用根 `InitializeComponent`、不改变启动资源引导、不改消费者入口。** 这是源码可证的目标，运行/AOT 语义尚未验证。

## 当前验证与阻塞

- 历史：2026-11-19 Framework MSBuild 构建、XBF 入包及最小松散注册冷启动有记录；P3 `Page/Nested` 构造期加载失败并已回退。
- 本轮：执行 `dotnet build src/Reactor/Reactor.csproj -c Release --no-restore` 失败：生成的 `TimePickerElement.Descriptor.g.cs` 与 `DatePickerElement.Descriptor.g.cs` 分别报 `CS8600`；另有 `NU1510`。错误在现有生成包装器代码，不是本次 `ReactorApp.cs` 报错，但整体编译未通过，故不把此次 provider 适配标记为构建验证完成。
- 本轮没有重新部署/运行 UWP 应用、没有验证 metadata provider 运行时命中、没有跑 Native AOT/trim，也没有 HighContrast/目视渲染回归。
- 官方 frozen commit 在 `BASELINE.md` 中为 `68892293142959bb51a36cdd497ed6d28f08c08d`；本轮读取上游 `main` 为 `7e3d0254b1e56ca3eba463aecdfb41304417a023`，说明上游已漂移。按本仓基线策略以冻结版本为准；此次按用户授权继续只读审计/本地对齐，不迁移上游漂移内容、不 push。

## 对齐与验收顺序

### P0：纯代码消费者无根入口补丁

干净 `PackageReference` 消费项目只写 `ReactorApp.Run<T>()`：没有 `App.xaml`、没有手写 `InitializeComponent`、没有额外 `Application.Start`。Framework MSBuild 冷启动并创建首屏，记录资源 ready 时序、实际走 C# bootstrap 还是 XAML LoadComponent，以及应用只创建一个 Application/入口。

### P1：根 XAML 与 metadata 分开验收

根 XAML 原型分别测试当前 Page/Nested 和真正 ApplicationDefinition：读取生成 `.g.i.cs`、`Main`、资源 URI、XBF/PRI 所属包与目标 Application 类型；对既有 App.xaml/顶级语句验证无冲突。metadata 测试则直接探测 `GetXamlType(Type/name)` 对 ReactorApplication、XamlControlsResources、WinUI 控件、宿主 XAML 控件和纯代码自定义控件的结果。构建/打包成功不是运行加载通过。

### P2：资源、控件类型与 NuGet

干净 NuGet 消费工程验证 buildTransitive aliases、XAML generator/targets、metadata provider 链和资源复制。覆盖 Default/Light/Dark/HighContrast、ThemeResource/ThemeRef、ToolTip/Pivot/RefreshContainer/TimePicker/Slider/Flyout；记录实际样式 target type、资源键、运行时 provider 和降级分支。

### P3：交互与渲染一致性

验证 WrapPanel 布局、ItemsView 虚拟化/选择/焦点、ScrollViewer 事件节奏、Composition 与 XAML transitions、hover/focus、Popup 主题、多视图与后台 state 更新；需要截图/实际控件读数，不以编译或进程存活代替。

## 不可等价边界

UWP `Windows.UI.Xaml` 与 WinUI 3 `Microsoft.UI.Xaml` 是不同 WinRT/XAML 类型体系；sealed 控件、依赖属性所有者、模板、XAML metadata 与 Automation 身份不能由别名或代理变成同一类型。UWP 缺少的 WinUI 3 控件可以在本地提供有边界的 shim，但不能承诺原生 WinUI 3 身份/完全相同模板行为。目标应是纯代码消费体验一致、平台可提供能力内尽量一致，而非掩盖硬差异。

## 发现的台账过期项

- B-021 的“UWP 不生成 XBF/必须删除 XBF 目标”已与当前工程配置、2026-11-19 构建/包记录相反；应改为“XBF 已生成/打包，但根 XAML 运行时加载未证实；Page/Nested 构造加载失败”。
- B-024 的构造期限制仍成立，但应限定为当前 Page/Nested `LoadComponent`/`Application.Resources` 构造期访问；不再用它否定 Framework MSBuild XAML 编译/打包本身。
- B-016—B-018 关于多个 CLR 控件镜像仍存在的结论，未反映现有 global alias、TargetType 归一化和 2026-11-17 GridViewItem 探针；需区分已由简单名 alias 解决的类型与仍是 facade 的类型。
- `XAML-FIRST-PLAN.md` 的状态/“下一步可进入 P3”与同文 P3 失败日志、ADAPTATION-LOG 回退记录矛盾。
- `PHASE3-LIFECYCLE.md` 对激活/生命周期/多视图仍有旧的未实现表述；当前 B-002/B-003 又仍是真实局部风险，需分开更新。
- FILE-MAPPING 有状态值不符合约定、失效路径、hash/字段结构问题；此次仅对 ReactorApp.cs 记录本轮改动，不做批量台账重写。


## 2026-11-20 本轮行为对照补充：App.xaml 根与消费者运行

本节以本轮实际构建/松散部署读数修订前文根 XAML“产品 alias/PRI 尚未打通”的时间点状态。官方源码参照版本仍受文件开头所述本地只读 clone `74791562…` 与冻结 `BASELINE.md` commit `68892293…` 不一致的限制；这不是一次对冻结 commit 的全量源码重审。

| 行为面 | 官方 Reactor / WinUI 3 形状 | 本地 Reactor / UWP WinUI 2 形状 | 本轮证据与差异结论 |
|---|---|---|---|
| 泛型入口 | 通用 `ReactorApp.Run<TRoot>(...)`；Gallery 根为 `GalleryShell`，probe 的 `TextOnlyRoot` 不是官方 Gallery 组件。 | 保留 `Run<TRoot>`，另有 `Run<TRoot,TApp>` 供已有派生 UWP Application；模板/Gallery 的 `Program.cs`、`App.cs` 未改。 | 四个 consumer 文件相对 HEAD 无差异。官方入口形状可用；消费者仍使用各自既有根和 App 子类。 |
| 根 XAML | 官方源码名为 `Hosting/ReactorApplication.xaml`，资源声明 `XamlControlsResources`；官方应用路径使用其编译入口。 | 为满足 UWP 根发现契约，以字节一致物理副本 `src/Reactor/App.xaml` 编作唯一 ApplicationDefinition；两份 PRI 都包含 `Reactor/App.xbf`。ReactorApp 不调用旧 Page/Nested `InitializeComponent`。 | 隔离 probe 的 `RequestedTheme=Dark` 读回证明机制；生产根 XBF/PRI 路径和两个 consumer 激活已验证。生产运行没有直接输出 `Application.Resources` runtime type，所以资源对象是否由根 XBF 提供仍以平台加载机制 + 源码 guard + probe 交叉支撑，不伪称直接读回。 |
| 控件资源/主题 | 官方由 Application XAML 提供 `XamlControlsResources`，WinUI 3 控件资源与 WinAppSDK 资源体系。 | 根资源存在时复用；缺失时仍以 WinUI 2 Version2 C# fallback 补齐；Reactor 自有主题/别名资源继续独立加载。 | Gallery 报 `THEME_RESOURCES loaded=xbf`，三主题计数 1718/1283/1372；此日志是 Reactor 主题资源，不是 `Reactor/App.xbf` 的直接加载日志。不能由此推论像素或所有控件模板相同。 |
| WinRT/XAML 类型与控件 | `Microsoft.UI.Xaml`、WinAppSDK 控件 CLR/DP/XAML metadata 身份。 | `Windows.UI.Xaml` + WinUI 2/MUX；simple-name alias 与部分 shim 对接，缺少的 WinUI 3 控件无法凭 alias 伪造 sealed CLR 类型/DP/模板身份。 | 本轮 Gallery 创建窗口且无崩溃，但 `ANIMATED_ICON` 的两个 `Animate.State` attachable-property 路径仍记录 XamlParseException；这明确不是全面控件行为等价。 |
| Reconciler、输入、状态 | 官方组件/Element/Reconciler 逻辑是迁移基准。 | 核心更新模型保留，平台差异集中在控件、Dispatcher、WinRT API 适配；本轮没有执行交互、State 更新或增量更新对照。 | 不从本次“启动到窗口”推断状态更新/卸载语义等价；仍按功能验证阶段单独验收。 |
| 窗口与生命周期 | WinAppSDK AppWindow/Windowing 与 Windows App SDK dispatcher/XAML 生命周期。 | UWP ApplicationView/CoreWindow/DispatcherQueue 等价映射；UWP 无对应的桌面窗口特性保留为已登记边界/降级。 | 本轮只验证包激活、启动日志、窗口创建；Gallery 后续进程未再出现且 `Responding=False`，无崩溃事件，持续响应原因未证实。 |
| NuGet/打包 | 官方 XBF sidecar 使用官方 `Reactor/Hosting/...` 包路径。 | UWP 根资源使用 `Reactor/App.xbf`；buildTransitive target 负责 PackageReference output/publish 复制。 | 两 consumer PRI 均索引根 XBF；两消费者 MSIX recipe 仍在 `APPX0002` / `MRMSupportLibrary.GetLocation` 失败。loose registration 成功不等于正式 MSIX 成功。 |
| AOT/全量视觉 | 官方 WinUI 3 基线不与 UWP runtime 自动等价。 | UWP/WinUI2 的 metadata/provider、控件类型、主题、XAML 资源和 AOT 都有各自限制。 | 本轮没有做 Native AOT、trim、截图像素差异、高对比度或完整 PackageReference clean-room 语义对照；这些项目继续保持未验证。 |

**当前结论**：这次已把“UWP 根 XAML basename + 共享库分发 + 原消费者入口”从隔离 probe 推进到生产工程/两消费者的构建产物、PRI 与松散激活；用户无需改入口或根组件。对齐的是根加载路径和应用资源意图，不是整个 WinUI 3/WinAppSDK Reactor 的所有控件、生命周期或视觉语义。当前已知未通过项为 MSIX `APPX0002` 与 Gallery `Animate.State` 诊断；持续响应和状态交互仍未证。

---

## 2026-11-26 差异复核：入口同形化与 net XAML 编译之后

本轮重新对照只读官方仓库、冻结证据 `.work/official-behavior-20261126/` 和当前工作树。**基线告警**：`BASELINE.md` 冻结 commit 为 `68892293142959bb51a36cdd497ed6d28f08c08d`；只读克隆仍停在 `74791562c11792f7c0e2dd875f1e82b94d70b397`；本轮 `git ls-remote` 读到远端 `main = 8ed5346f9c234136535e7ffd2babf9d82ca908da`，与冻结基线不一致。按 `BASELINE.md` 的漂移规则，本节只把冻结版与已取证的上游差异当作参照，不把漂移后的新行为并入对齐结论；克隆仅作只读源码参考。

### 差异总表

| 面 | 官方 Reactor（冻结基线/WinUI 3） | 本地 ReactorForUWP（UWP/WinUI 2） | 判定 |
|---|---|---|---|
| 入口链 | `ReactorApp.Run<T>` → `StartApplication` → `RunOnSta` → `InitProcess` → `Options` → `Application.Start` → `new ReactorApplication()` | 主链相同；额外有 `TryPrewarmXamlTypeInfo()`、`StartXamlApplication<TApp>()` 和 `Run<TRoot,TApp>`，供 UWP manifest `EntryPoint` 与 metadata 预热使用 | **同形，含本地增量**；预热和泛型 App 是新增行为，不是官方原样 |
| 构造第一步 | `ReactorApplication()` 首行 `InitializeComponent()`，官方生成的 WinUI 3 形态在构造期经 XBF 反序列化装载 `XamlControlsResources` | 已恢复首行 `InitializeComponent()`；VS 路径用 `App.g.i.cs` 生成版，dotnet 路径用 `Hosting/ReactorApplication.AppXaml.cs` 手写等价版 | **调用形状已对齐**；仅置 `_contentLoaded` + DEBUG 钩子，不做 `LoadComponent`，**装载语义仍未等价** |
| 资源就绪时序 | 构造期由 XAML 装载提供资源 | UWP 构造期 `Application.Resources` getter 抛 `0x8000FFFF`；`App.xbf` 在 ctor 返回后物化，Reactor 主题字典由 `DispatcherQueue.TryEnqueue(BootstrapWinUi2Resources)` 排队，`StartPrimaryUi` 同步兜底 | **平台硬差异**；已按 UWP 约束取最接近的可观测时序，未验证全部资源键/主题 |
| 根 XAML 内容/路径 | `Hosting/ReactorApplication.xaml`，sidecar 为 `Reactor/Hosting/ReactorApplication.{xaml,xbf}` | 同内容字节一致（仅 CRLF/LF 差异）的 `App.xaml` 作为唯一 `ApplicationDefinition`；同时保留 `Hosting/ReactorApplication.xaml`。分发路径为 `Reactor/App.{xaml,xbf}` + `Reactor.pri` | **内容对齐、路径按 UWP 根发现契约改写**；不能把 `App.*` 说成官方原路径 |
| metadata provider 链 | 生成 provider → `HostAppProvider` → 注册 provider → `CoreProvider`；`DynamicDependency` 保活 | 同一查找/回退/`DynamicDependency` 形状，冻结版字面量一致；上游较新版本改为常量，本轮未合并 | **冻结基线对齐**；运行时命中与 AOT 保活仍未实测 |
| NuGet sidecar 分发 | `Reactor.targets` 复制 PRI + 源 XAML + XBF 到 output/publish；`Reactor.csproj` 把 XBF 打进 `lib/<tfm>` | 已改为同样三件套，但路径是 `Reactor.pri` + `Reactor/App.xaml` + `Reactor/App.xbf`；pack 前要求 VS MSBuild 已生成这些文件 | **形状对齐**；本地 pack 仍依赖 VS 预构建，官方 `dotnet build` 直接产出 |
| XAML → XBF 编译 | `Microsoft.WindowsAppSDK.WinUI` 自带 `tools/net6.0` JSON task + `tools/net472/XamlCompiler.exe`；Core MSBuild 经 JSON + Exec 调独立编译器 | Kits `Microsoft.Windows.UI.Xaml.Build.Tasks.dll` + `genxbf.dll`，net472 task；dotnet 下经 `ReactorXamlXbfHost`/VS Framework MSBuild 子进程编译 | **机制未对齐**；`TaskHostFactory + Runtime=CLR4` 仍 MSB4062，官方 exe 硬编码 WinUI 3 `IXamlType`，不能直接编 UWP |
| 桥接编译器 PoC | 官方 exe = JSON 薄跳板 + 同源 `CompileXamlInternal` | 已用反射调 Kits `CompileXamlInternal.DoExecute()` + 自实现 `IBuildEngine` 跑通到 task 内部；当前卡在 `WMC9999: 值不能为 null，参数名 path1` | **方向可行、未产品化**；尚未进 `tools/uwp-xaml-bridge` / `Reactor.XamlGen.targets` |
| 类型体系/控件身份 | `Microsoft.UI.Xaml`、WinAppSDK 控件 CLR/DP/模板/自动化身份 | `Windows.UI.Xaml` + WinUI 2/MUX，simple-name alias 与部分 shim | **不可等价边界**；alias/facade 不能伪造 sealed 类型、DP 所有者或模板身份 |
| 生命周期/多视图 | WinAppSDK `Window`、`AppWindow`、dispatcher | 额外挂 UWP `Suspending`/`Resuming`/`EnteredBackground`/`LeavingBackground`；后台 hook state 仍回主视图 dispatcher（B-002/B-003） | **本地适配 + 已知偏差**；不等价于 WinUI 3 生命周期 |
| 构建健康度 | 上游 CI 用 `dotnet build` | 本轮 `dotnet build src/Reactor/Reactor.csproj -c Release --no-restore`：**0 error / 1 warning（NU1510）**；手写 `InitializeComponent` 让 dotnet 路径可编译 | **已可编译，但 XBF 仍未由 dotnet 产出**；`obj/.../App.g.i.cs` 是 11-23 VS 构建残留，本轮 dotnet 输出未发现 `App.xbf` |

### 结论

当前与官方的差距已收敛到两个主线：

1. **入口与资源分发形状基本对齐**：`ReactorApplication()` 首行调用、同内容根 XAML、三件套 sidecar、metadata provider 链均已按冻结基线对齐；但 UWP 的 `InitializeComponent` 不执行 `LoadComponent`，资源仍走排队 bootstrap，不能把调用同形说成语义等价。
2. **net 下 XAML 编译仍是最大实质差异**：官方在 `dotnet build` 内由 NuGet 自带编译器直接产 XBF；本地目前仍靠 Kits/VS 子进程或预编译产物。Kits 内核桥接 exe 是验证过的可行方向，但 `path1` 空参数问题未解，未接入产品 targets，也未做干净 consumer E2E。

### 下一步优先级

- **P0**：定位桥接 exe 的 `path1` null 根因，完成 `tools/uwp-xaml-bridge`，接入 `Reactor.XamlGen.targets`；验收标准是 `dotnet build` 能从 UWP XAML 直接产出 XBF，不再要求 VS MSBuild。
- **P1**：在干净 PackageReference consumer 中验证 `InitializeComponent` 调用、`Reactor/App.xbf` 加载、`ReactorProvider` 实际命中、资源在首控件创建前就绪。
- **P2**：若冻结基线获准前滚，再吸收上游 provider 常量/AOT 文档等漂移；当前不得把 `8ed5346` 的新行为算作已对齐。
- **P3**：按 `FRAMEWORK-DIFFERENCE-AUDIT.md` 既有节奏继续做控件身份、主题、交互、多视图与 AOT 的逐项验证。

---

## 2026-11-27 更新：net XAML 编译已对齐（消费方页面），框架 pack 仍待 VS 预构建

上节表中「XAML → XBF 编译」「桥接编译器 PoC」「构建健康度」三行由本轮结果取代；其余行（入口、资源时序、类型体系、生命周期、AOT、MSIX）不变。

| 面 | 官方 Reactor | 本地 ReactorForUWP（本轮后） | 判定 |
|---|---|---|---|
| net 下 XAML → XBF | 包内 `net6.0` JSON task + `net472 XamlCompiler.exe`，Core MSBuild 直接产 XBF | 同形三段式：`InputSerializer` → `prebuilt/UwpXamlBridge.exe`（net472 跳板，内核是 Kits UWP `CompileXaml`）→ `OutputDeserializer`；两遍编译对应 VS `MarkupCompilePass1/2` | **机制已对齐**；差异仅在执行体：官方 exe 编 WinUI 3，本仓 exe 编 UWP/WinUI 2，且依赖消费机 Windows Kits |
| 桥接编译器 | 官方 exe 是薄跳板，错误走 JSON 日志 | `tools/uwp-xaml-bridge` + `src/Reactor.Xaml.Interop` 已产品化，含反射 `IBuildEngine`、WinUI2/WinUI3 winmd 去重、GAC facade、合成 ApplicationDefinition | **已落地**；`path1`、WMC1006/0901、Pass2 `AppXamlInfo` 空引用均已实测修正 |
| 构建健康度 | 上游 `dotnet build` 直接产出 | `dotnet build samples/UWPTemplate.Reactor -c Debug -p:Platform=x64 -t:Rebuild` **0 error**，产出 2 个页面 XBF；`dotnet pack src/Reactor` 仍报框架根 `App.xbf`/`Reactor.pri` 缺失 | **消费方编译通过；框架 pack 未解除** |

**结论修订**：最大实质差异已从「net 下无法编译 XAML」缩小为「框架自身根 XBF/PRI 仍需 VS MSBuild 预构建，且消费者根 XBF 自动加载仍未证实」。XBF 编译链现在与官方同为三段式 JSON 协议，但内核类型体系不同（`Windows.UI.Xaml.Markup.IXamlType` vs `Microsoft.UI.Xaml.Markup.IXamlType`），这不是可消除的实现差异，而是 UWP/WinUI 2 平台边界。

**下一步优先级修订**：P0 已完成；新 P0 是让 `dotnet build` 也能为 Reactor 库自身产出 `Reactor/App.xbf` + `Reactor.pri`（或把 pack 前置条件显式化），然后用干净 PackageReference consumer 验证根 XBF 的 PRI 索引与运行时加载；MSIX `APPX0002`、Gallery `Animate.State`、AOT 与视觉对齐保持原有优先级。

---

## 2026-11-27 再更新：框架根资源与 pack 已对齐，剩余差异回到运行时验证

上一节的「框架 pack 未解除」已由本轮改动关闭：

- `dotnet build src/Reactor -c Release` 现在通过同一三段式桥为框架自身产出 `Reactor/App.xbf`，并用 `makepri EMBEDFILES` 生成 `Reactor.pri`；`makepri dump -dt detailed` 确认资源是 `EmbeddedData`，与官方包内 PRI 的形态一致（官方路径为 `Reactor/Hosting/ReactorApplication.xbf`，本仓 UWP 根契约路径为 `Reactor/App.xbf`）。
- 严格 Release 下移除 `Microsoft.Extensions.Logging.Abstractions` 显式引用消除 NU1510；`NU1900` 作为离线审计告警加入 `WarningsNotAsErrors`，真实 NU1901-NU1904 仍然阻断。
- `dotnet pack src/Reactor -c Release`（CI 默认 AnyCPU）退出码 0；nupkg 内含 `Reactor.pri`、`Reactor/App.xaml`、`Reactor/App.xbf`、桥接工具与双架构原生桥。消费方页面 XBF、Gallery 零页面跳过均回归通过。

因此构建流程层面的差异只剩「编译器内核类型体系不同」这一不可消除的平台边界；启动流程代码仍与官方同形。下一步 P0 转为：在干净 PackageReference consumer 中实测 `ms-resource://Reactor/Files/Reactor/App.xbf` 是否被自动物化，以及主题资源是否在首控件创建前就绪（B-021/B-027）；MSIX `APPX0002`（B-028）与 Gallery 语料守门分别独立跟踪。

### 2026-11-27 再更新：CI 严格口径全绿，Gallery 守门差异定性为台账欠账

联网（clashuwp-cli 切星链机场订阅）复测后，此前挂在「环境/网络」上的两项已闭环：严格 `dotnet restore -p:NuGetAudit=true` 的 NU1900 归零；严格 Release rebuild 0 error（仅 WMC1004）、严格 CI 默认平台 `dotnet pack` 退出码 0 且双架构原生桥 + 根资源齐全。故构建流程与启动流程在**可自动验证的范围内已与官方对齐**，剩下的平台边界仍只有「UWP Kits 编译内核 vs 官方 WinUI3 编译器」这一条。

Gallery 语料守门经三语料对照定性：本仓参照的 `74791562` 报 8 个差异，全部是 2026-11-08/09 有提交与台账登记的合法 UWP 平台适配，不是偷改官方示例；差异来自守门脚本 `KNOWN_REWRITES` 白名单未同步历史适配（台账欠账），不影响框架构建/启动对齐结论。冻结基线 `68892293` 与 origin/main `73a694d` 的额外差异是官方示例自身演进。真正剩余的 P0 仍是运行时实证：B-021/B-027（`ms-resource://Reactor/Files/Reactor/App.xbf` 在消费方的自动物化）、B-028（MSIX `APPX0002`），均需实机启动/MSIX 部署才能判定，与网络无关。

### 2026-11-27 终局更新：根 XBF 物化闭环，启动流程与官方对齐完成

B-021/B-027（PackageReference 消费方根 XBF 物化）已用干净消费方 + 实机探针关闭。机制对齐结论：官方 `ReactorApplication` 构造期的 `InitializeComponent()` 是库 Page/Nested 形状，靠 `LoadComponent` 在构造后显式物化 `<Application.Resources><XamlControlsResources/></Application.Resources>`（注释原文 "through LoadComponent during Application construction"），不是框架隐式物化应用 App.xaml。本仓先前删掉 LoadComponent 的判断只对应用自己的 App.xaml 成立，导致根 XBF 一直走 C# fallback。

修复落在 `src/Reactor/Hosting/ReactorApp.cs`：构造函数排队的引导回调里新增 `TryLoadRootApplicationXbf()`，用 `ms-appx:///Reactor/App.xaml`（唯一实测 HR=0 的 URI）显式 LoadComponent，成功后 `Application.Resources` 直接是 XamlControlsResources（merged=0），失败则回落 C# 路径。实机读回 `IS_XAML_CONTROLS_RESOURCES=True / MERGED=0 / ROOT_RENDERED=1`。这些读数与官方 XBF 反序列化后的可观察结果相近，但**尚未证明**两者的初始化顺序、资源作用域、ThemeDictionaries/MergedDictionaries 状态与生命周期完全等价，因此不称为“语义一致”。

构建链与启动入口链在可自动验证的范围内已对齐；仍存在的平台边界是 UWP Kits 编译内核（`IXamlType=Windows.UI.Xaml.Markup.IXamlType`）vs 官方 WinUI3 编译器，以及两套 XAML 加载语义的等价性尚未证实。仍开放的独立项：B-028 原 MSBuild MSIX recipe 的 `APPX0002`、Gallery 守门白名单台账欠账。

---

## 2026-11-28 证据等级校正：区分源码事实、实测现象与推导原因

外部复核指出，2026-11-27 的调研结论中有些表述把三类证据写成了同等确定性。这里按证据等级重新归档，后续引用以本节为准。

| 结论 | 证据等级 | 可写出的最强表述 |
|---|---|---|
| `0x8000FFFF` 是 `E_UNEXPECTED` | 定义事实 | HRESULT 数值含义确定。 |
| UWP 构造期读/写 `Application.Resources` 返回 `0x8000FFFF` | 本仓实测 | 构造期资源系统不可按“已就绪”假设；把初始化延后到 UI 队列回调有实测支持。 |
| WinUI 3 的 `Resources` 不是简单的 Application 实例字段，且 `LoadComponent` 可在 Core 未就绪时先记录 URI、后续再物化 | WinUI 3 源码事实 | 对 WinUI 3 自身成立。不可直接外推为 UWP 内核机制。 |
| UWP 把 WinUI 3 的 `RPC_E_WRONG_THREAD` 转成 `E_UNEXPECTED` | 推导，未证实 | **撤销该因果表述**。目前只知道 WinUI 3 源码守卫返回 `RPC_E_WRONG_THREAD`，以及 UWP 实测返回 `0x8000FFFF`；中间是否发生 HRESULT 转换、或 UWP 原生实现直接返回 `E_UNEXPECTED`，尚无证据区分。 |
| 官方 Reactor 用 Page/Nested + `LoadComponent`；本仓用 `ApplicationDefinition` + 回调显式加载 | 源码事实 | 两者都避开构造期访问尚未就绪的资源，目标相似。 |
| 两套方案“完全等价” | 证据不足 | 改为：**目标相似，但初始化顺序、资源作用域、ThemeDictionaries/MergedDictionaries 状态与生命周期尚未证明等价。** |

### 初始化阶段的三个不同状态

1. `DXamlCore` 已初始化；
2. `CoreAppHandle` 已创建；
3. `App.xaml` / `App.xbf` 已物化，`Application.Resources` 可解析。

三者不是同一件事。WinUI 3 Desktop 启动链不能据此直接映射到 UWP；本仓只保留“构造期不假设资源就绪、延后到 UI 线程回调”的实测结论。

### 待补验证（2026-11-28 已执行，结果见下）

1. **HRESULT 来源验证**：分别记录 ABI 调用返回值、托管异常 HRESULT 与可用时的原生调用栈，确认 `0x8000FFFF` 的返回层；未取得证据前不写“投影层转换”。
2. **初始化阶段验证**：在 Application 构造期、`DispatcherQueue` 回调、`OnLaunched` 三个点分别探测 `Resources` getter/setter 与资源解析，区分 Core 初始化和资源物化。
3. **资源等价性验证**：在官方 Page/Nested 与本仓 `App.xaml` 两套方案下比较资源查找、`ThemeDictionaries`、`MergedDictionaries` 与 `XamlControlsResources` 初始化结果；未比较前不写“等价”。

---

## 2026-11-28 实机实验读数：三项验证的执行结果

证据目录：`.work/xaml-evidence-20261128/`。主探针日志已归档为 `08-main-run.log`，逃逸异常探针日志为 `09-debug2-rethrow.log`，WER 归档为 `06-wer-report-debug2.wer` 与 `07-wer-events-debug2.txt`。运行采用干净 PackageReference 消费方布局，清单含 WinUI 2 与 VCLibs 框架依赖。

### 实验 1：HRESULT 来源

- 构造期 `Application.Current.Resources` getter：捕获 `COMException`，`HResult=0x8000FFFF`、`ErrorCode=0x8000FFFF`。托管栈明确经过 `WinRT.ExceptionHelpers.ThrowExceptionForHR` → `ABI.Windows.UI.Xaml.IApplicationMethods.get_Resources` → `Windows.UI.Xaml.Application.get_Resources`。
- 构造期 setter：同样 `0x8000FFFF`，栈经过 `ABI.Windows.UI.Xaml.IApplicationMethods.set_Resources` → `Windows.UI.Xaml.Application.set_Resources`。
- 让该异常在独立调试标识中逃逸后：Application Error 1000 记录 `0xc000027b`（XAML stowed exception），故障模块 `Windows.UI.Xaml.dll`；WER 主签名故障模块为 `combase.dll`、异常码 `0x80131604`。
- **判定**：`0x8000FFFF` 是 UWP 的 `Windows.UI.Xaml` ABI 在构造期返回给托管投影的 HRESULT；逃逸后由 XAML 包成 stowed exception。未取得符号化的原生调用栈，因此**仍不能证明**它来自“UWP 投影层把 WinUI 3 的 `RPC_E_WRONG_THREAD` 转成 `E_UNEXPECTED`”；“UWP 原生实现直接返回 `E_UNEXPECTED`”同样未被排除。之前撤销的因果表述继续保持撤销。

### 实验 2：初始化阶段

| 阶段 | getter | setter |
|---|---|---|
| 派生 `Application` 构造期（base `InitializeComponent()` 已执行、bootstrap 已排队） | `0x8000FFFF` | `0x8000FFFF` |
| `DispatcherQueue` 回调（排在 base bootstrap 之后、`OnLaunched` 之前） | `HR=0`，类型 `Microsoft.UI.Xaml.Controls.XamlControlsResources`，`merged=1` | `HR=0`，写回原实例成功 |
| `OnLaunched` 入口（`base.OnLaunched` 之前） | `HR=0`，同一资源形态 | `HR=0`，写回原实例成功 |
| `OnLaunched` 中 `base.OnLaunched` 返回后 | `HR=0`，`merged=0`（探针后续 LoadComponent 已生效） | `HR=0` |

**判定**：构造期不可访问 `Resources`、UI 队列回调起可访问，这一区分有实测支持。`Core` 初始化与 `App.xbf` 物化仍是两个不同状态；WinUI 3 Desktop 的时序链不能据此外推为 UWP 内核机制。

### 实验 3：资源等价性

同一进程内对 `ms-appx:///Reactor/App.xaml` 分别以 `ComponentResourceLocation.Application` 和 `Nested` 调 `LoadComponent`，两者读数一致：

| 读数 | Application 位置 | Nested 位置 |
|---|---|---|
| `HR` | `0` | `0` |
| `Resources` 类型 | `Microsoft.UI.Xaml.Controls.XamlControlsResources` | 同左 |
| `ControlsResourcesVersion` | `Version2` | 同左 |
| `MergedDictionaries` | `0` | `0` |
| `ThemeDictionaries` 键 | `Default / Light / HighContrast`（`Dark` 缺失） | 同左 |
| 主题字典条目数 | `2228 / 2228 / 2209` | 同左 |
| 资源查找 | `ApplicationPageBackgroundThemeBrush`、`ButtonBackground`、`TextControlForeground`、`ControlCornerRadius` 找到；`AccentColor` 未找到 | 同左 |

另一个关键读数：bootstrap 刚结束时 `merged=1`（主题 XBF 合并进 `Resources`），而再次 `LoadComponent` 后 `merged=0`。显式 XBF 装载会整体替换 `Resources`，丢掉此前合并的主题字典。

**判定**：同一 XBF 在两种 `LoadComponent` 位置下产生了相同的基础资源快照；这支持“可观察的资源形态相近”。但它**没有**证明官方 Page/Nested 与本仓 ApplicationDefinition 在初始化顺序、主题叠加作用域或生命周期上等价——`merged=1 → 0` 的变化本身就是作用域差异的直接证据。因此“目标相似、尚未证明完全等价”的措辞继续有效，并比修改前更有依据。

---

## 2026-11-28 联网核对：官方最佳实践与本仓做法的对应

本节只采用 Microsoft Learn 上的官方文档作为“最佳实践”依据；本仓实测只用于说明平台边界，不伪装成官方结论。

### 官方来源

| 来源 | 关键原文 / 要点 |
|---|---|
| [ResourceDictionary and XAML resource references](https://learn.microsoft.com/en-us/windows/apps/design/style/xaml-resource-dictionary) | "Second, you can't add resources in the App's constructor." / "You can avoid both problems if you add the resource in the Application.OnLaunched method." / "The `XamlControlsResources` dictionary overrides many default resource keys and should therefore be added to `Application.Resources` first..." / 运行时新增资源不回填已经解析的 XAML 引用。 |
| [Application.Resources Property (UWP)](https://learn.microsoft.com/en-us/uwp/api/windows.ui.xaml.application.resources?view=winrt-22000) | Windows 8.1 起 "the XAML parser only creates the resources when they're specifically requested"；"Some of the places where you might see evidence of timing changes due to optimized resource loading include when the constructors are called by the parser, for objects like `Application` objects..."。 |
| [Application.LoadComponent Method (UWP)](https://learn.microsoft.com/en-us/uwp/api/windows.ui.xaml.application.loadcomponent?view=winrt-22000) | "LoadComponent exists mainly for infrastructure. You can see LoadComponent as part of the generated InitializeComponent logic..."；多数应用场景应使用 `XamlReader.Load`。 |
| [Get started with WinUI 2 for UWP](https://learn.microsoft.com/en-us/windows/apps/winui/winui2/getting-started) | `XamlControlsResources` 直接作为 `Application.Resources` 根（无 merged）；若有额外资源，官方建议放进 `XamlControlsResources.MergedDictionaries` 以便覆盖。 |
| [Application.Start Method (UWP)](https://learn.microsoft.com/en-us/uwp/api/windows.ui.xaml.application.start?view=winrt-22000) | "Use the callback to instantiate the Application class." / "The callback runs in the same thread as the main view." |
| [Optimize XAML loading](https://learn.microsoft.com/en-us/windows/uwp/debug-test-perf/optimize-xaml-loading) | "ResourceDictionary is optimized to avoid instantiating resources until they're asked for." / "keep the normal XAML compilation steps enabled so the generated markup compile output is available at runtime." |
| [Common HRESULT values](https://learn.microsoft.com/en-gb/windows/win32/SecCrypto/common-hresult-values) | `E_UNEXPECTED = 0x8000FFFF`，描述为 "Unexpected failure"；这是通用 HRESULT，不含组件或原因信息。 |

### 逐条对照

| 本仓做法 / 结论 | 官方最佳实践是否支持 | 说明 |
|---|---|---|
| 构造期不访问 / 不设置 `Application.Resources` | **支持方向，不等于官方给出同一 HRESULT 解释** | 官方明确禁止在 App 构造函数中**添加资源**并建议放到 `OnLaunched`；官方同时说明资源按需创建、`Application` 对象构造时机受优化影响。本仓实测构造期 getter/setter 均返回 `0x8000FFFF`，这是本仓证据，官方文档未就该值说明原因。 |
| 在 UI 线程回调中初始化资源、`StartPrimaryUi` 检查状态 | **支持** | `Application.Start` 的回调即用于构造 Application，且运行在主视图线程；把资源初始化排到 UI 队列与官方“在 OnLaunched 添加资源”的时机一致。 |
| 用 XBF（`Reactor/App.xbf`）而不是运行时解析 XAML | **支持** | 官方建议保持正常 XAML 编译步骤，使生成的 markup compile 产物在运行时可用；这与桥接编译器的方向一致，编译器内核的 UWP/WinUI 3 差异属于平台边界。 |
| `LoadComponent` 显式装载根 XBF 后 `Resources` 为 `XamlControlsResources`、`merged=0` | **形态受支持，语义仍不等价** | 官方 WinUI 2 示例正是 `XamlControlsResources` 作为 `Application.Resources` 根；额外资源应放进它的 `MergedDictionaries`。本仓 C# fallback 的 `merged=1` 不是该官方形态；`LoadComponent` 本身被官方定义为基础设施 API，不宜外推为应用层通用模式。 |
| 不宣称 Page/Nested 与 ApplicationDefinition 完全等价 | **支持继续保守** | 官方规定资源查找顺序、主题字典切换与“运行时新增资源不影响已解析引用”；本仓实测 `merged=1 → 0` 会替换资源字典，说明作用域差异确实存在。仅凭资源快照相近不能证明生命周期等价。 |
| 撤销“UWP 投影层把 `RPC_E_WRONG_THREAD` 转成 `E_UNEXPECTED`” | **支持继续撤销** | 权威资料只定义 `0x8000FFFF = E_UNEXPECTED`（通用失败码），未把它绑定到任何组件或线程守卫；没有符号化原生栈之前不能恢复该因果表述。 |

**总判定**：修复方向与官方最佳实践一致——不在构造期碰资源、延后到 UI 线程/OnLaunched、使用编译后的 XBF、让 `XamlControlsResources` 成为应用级资源根。官方资料没有覆盖的两点是：UWP 构造期 getter/setter 的 `0x8000FFFF` 具体返回层，以及两种 XAML 加载方案的完整生命周期等价性；这两点继续按“本仓实测 / 未证实”标注，不升级为最佳实践结论。

---

## 2026-11-28 其他差异面检查：生命周期、窗口、包与测试

本轮对照两份本地只读源码：官方 `microsoft-ui-reactor` HEAD `74791562`，本仓当前工作树。以下均为源码/包结构事实；“未验证”项不冒充实测。

### 源码与 API

| 面 | 官方 | 本仓 | 判定 |
|---|---|---|---|
| `ReactorApplication` 覆盖的激活入口 | 只覆盖 `OnLaunched`（`src/Reactor/Hosting/ReactorApp.cs:1540`）；File/Protocol/Toast 在 `OnLaunched` 内由 `AppLifecycle` 解析（`:1634`、`:1641-1668`）。 | `OnLaunched`（`:2131`）之外额外覆盖 7 个非 Launch 激活入口（`OnActivated` / File / Search / ShareTarget / FileOpenPicker / FileSavePicker / CachedFileUpdater，`:2151-2157`），由 `HandleActivation` 统一处理；`Activated` 事件与 `AppContext`（`:1486`）记录激活来源。 | **本地增量，平台硬差异**；UWP 把激活做成 Application 虚方法。深链冷启动本轮未实测。 |
| 入口线程模型 | `RunOnSta` 在调用方是 MTA 时**真新建 STA 线程**（官方 `:1384-1404`）。 | `RunOnSta` 只有 `action();`（`:1725-1732`）；另起 STA 实测 `0x8001010E → 0xe0434352`。 | **平台硬差异**；UWP 入口线程即 UI 线程，不能复制官方建 STA 线程的做法。 |
| `Application.Start` 回调 | 固定 `new ReactorApplication()`（官方 `:722-727`）。 | 增加 `StartXamlApplication<TApp>()`（`:812`、`:830-839`），并在回调里安装 `DispatcherQueueSynchronizationContext`。 | **本地增量**；供 UWP manifest `EntryPoint` 与派生 Application 使用，官方无对应泛型 TApp。 |
| UWP 生命周期事件 | 无对应事件。 | `Suspending` / `Resuming` / `EnteredBackground` / `LeavingBackground`（`:1499-1508`）由 Application 事件转发；委托可 `GetDeferral()`。 | **本仓增量、平台特有**；不等于 WinUI 3 生命周期语义。 |
| 多视图创建 | 同步 `OpenWindow(WindowSpec, …)`；`AppWindow.Id` 参与窗口查找（`:883-894`）。 | 额外 `OpenWindowAsync`（`:932`）走 `CoreApplicationView` + `ApplicationViewSwitcher.TryShowAsStandaloneAsync`；无 `AppWindowId`（`:1094` 注释）。 | **平台边界 + 本地适配**；B-002/B-003（后台 hook 回主 dispatcher、视图线程注册缺注销）仍按既有台账跟踪。 |
| `UIDispatcher` 类型 | `Microsoft.UI.Dispatching.DispatcherQueue`（官方 `:99`）。 | `Windows.System.DispatcherQueue`（本仓 `:100`）。 | **类型身份不同**；不是别名可消除的差异。 |
| 入口重载 | `Run<TRoot>` / `Run` / `Run(Action<ReactorAppContext>)`。 | 额外 `Run<TRoot,TApp>` 两处（`:557`、`:621`），供 UWP manifest `EntryPoint` 和派生 Application 使用。 | **本仓增量**；已在 11-26 审计中记录，保持。 |
| 窗口/标题栏互操作 | 基于 `AppWindow` / `ContentIsland`。 | 替换为 UWP `ApplicationView` / `ApplicationView.TerminateAppOnFinalViewClose`（`:1411-1430`）。 | **不可直接对齐**；属于 UWP 桌面窗口能力缺失。 |
| 退出模型 | `app.DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown`（官方 `:275`）由 Reactor 控制退出；`ShutdownPolicy` 提供策略。 | 该赋值只保留为注释（本仓 `:276-278`，注明是 WinUI3/WinAppSDK 专属 API），改用 `ApplicationView.TerminateAppOnFinalViewClose` + UWP 应用生命周期。 | **模型不同**；同为 `ShutdownPolicy` 名称但底层机制不是同一实现。 |
| AOT / trim 接缝 | `ReactorFeatures.cs`（`FeatureSwitchDefinition`/`FeatureGuard`）、`ReactorCoreXamlMetadataProvider.cs` schema-only 兜底；官方 `Directory.Build.targets:15-19` 全局打开 `IsAotCompatible=true`/`TrimmerSingleWarn=false`，`:36` 把 IL2*/IL3* 升为错误；CI 有 NativeAOT 与 trim 证明。 | 同类 `ReactorFeatures.cs`、`ReactorFeatureFlags.cs`、`ReactorCoreXamlMetadataProvider.cs` 已移植（Windows.UI.Xaml 类型表），但本仓构建属性与 CI 没有 AOT 门禁/发布证明。 | **接缝源码已对齐，验证链缺失**；Native AOT 下程序化创建控件/dictionary 的既有实测风险继续保持，不声称 AOT 可用。 |

### 构建、包、清单

| 面 | 官方 | 本仓 | 判定 |
|---|---|---|---|
| TFM / 平台 | `net10.0-windows10.0.22621.0`、`UseWinUI=true`、最低 17763。 | `net11.0-windows10.0.26100.0`、`UseUwp=true`、最低 19041。 | 平台边界，不可消除。 |
| 包身份 / 依赖 | `PackageId=Microsoft.UI.Reactor`；`Microsoft.Windows.SDK.BuildTools.MSIX`、`Microsoft.Extensions.Logging.Abstractions`。 | `PackageId=Reactor.Uwp`；`Microsoft.UI.Xaml 2.8.7`、`Microsoft.Web.WebView2`，无 Logging.Abstractions（NU1510 处理）。 | 有意分包，避免与官方包冲突；依赖集合不同。 |
| 包内额外内容 | `Reactor/Hosting/ReactorApplication.xbf`；`agentkit/`、skills/plugins；SourceMap 生成器在 analyzers 外。 | `Reactor/App.xbf` + `Reactor.pri`；`theme/ReactorThemeOverrides.xbf`；双架构 `Reactor.Uwp.Native.dll`；UwpEntry/TypeAliases/ThemeXbf/XamlGen/XamlBridge targets 与桥接工具。 | 适配性增量；根资源路径差异已记录。**本仓无 `skills/` / `plugins/` 源目录**，但 csproj 仍保留 agentkit 打包项，所以最终 nupkg 不带这些资产；非功能差异，登记为包内容欠账。 |
| 包元数据 | 官方仓库 URL 与发布分支一致。 | nuspec 的 `repository` 仍指 `microsoft-ui-reactor`，`branch=refs/heads/rebuild/p0p1`、`commit=0353ebd…`，与实际包身份 `Reactor.Uwp` 不符。 | **发布元数据欠账**，不影响运行行为。 |
| 全局构建属性 | `Directory.Build.props` 官方版。 | 仅三处变化：`ReactorPublicVersion=0.1.0-preview.18`、Release `WarningsNotAsErrors+=NU1900`、Core MSBuild 下为本库打开 `ReactorXamlBridgeRootApplication=App.xaml`。WindowsAppSDK 版本属性沿用但未用于 UWP。 | 有意适配；配置遗留不影响行为。 |
| Gallery 清单 | `Windows.Desktop`、`runFullTrust`、协议 `reactor-gallery`、包身份 `Microsoft.UI.ReactorGallery`。 | `Windows.Universal`、`internetClient`、协议 `reactor-gallery-uwp`、独立 GUID、`EntryPoint=App`。 | 有意差异，清单内已有注释说明避免与官方包抢协议。 |

### 测试覆盖

官方 `tests/` 有 15 个测试项目（`Reactor.Tests`、`Reactor.AppTests`、`Reactor.PackagedTests`、`Reactor.SelfTests`、perf/fuzz/analyzer 等），约 1332 个 `.cs`。本仓 `tests/` 只有 `Reactor.Migration` 一个**编译探针项目**：它把官方 `samples/apps` 语料编到本库上，产出的是编译错误清单，不运行用例（见 `Reactor.Migration.csproj:5-21`）。

**判定**：本仓没有移植官方测试套件；此前“跑全套测试”覆盖的是构建、迁移编译探针、Gallery 启动与实机 XAML 探针，不是官方回归集。任何“行为等价”结论都不能以本仓测试通过作为回归证据；这是覆盖度差异，而非已发现的运行时缺陷。

**本轮边界**：以上均为源码/包结构审计，除既有实验外没有新增实机读数；未验证项包括深链冷启动、多视图生命周期、`OpenWindowAsync` 的新视图 dispatcher 行为以及官方测试套件的可执行性。

---

## 2026-11-28 UWP 最佳实践合规 + XAML/WinUI2 全量验证 + 启动测速

本轮先验证再测速。证据分三级：**官方文档**（Microsoft Learn 原文）、**源码事实**（file:line）、**本仓实测**（实机日志）。量具自身的疑点单独标注，不把探针假象写成产品缺陷。

### A. UWP 最佳实践合规清单（本轮新增三块）

此前已核对资源加载 / `Application.Start` / XBF / `E_UNEXPECTED`（见上文「联网核对」）。本轮补生命周期、多视图、启动性能：

| 官方建议 | 来源 | 本仓现状 | 判定 |
|---|---|---|---|
| `Suspending` 里保存状态、释放独占资源；异步收尾要 `GetDeferral()`，且 deferral 不延长系统截止时间 | [App lifecycle](https://learn.microsoft.com/zh-cn/windows/uwp/launch-resume/app-lifecycle)、[Handle app suspend](https://learn.microsoft.com/en-nz/windows/uwp/launch-resume/suspend-an-app) | 框架只转发 `Suspending`/`Resuming`/`EnteredBackground`/`LeavingBackground` 静态事件（`ReactorApp.cs:1499-1508`、`:1879-1882`），注释明确不抢 deferral（`:1496`），由应用自己 `GetDeferral()`。 | **符合**（框架不越界替应用决定预算）。 |
| 启动时检查 `PreviousExecutionState`，`ClosedByUser`/`NotRunning` 时不恢复旧状态以加快启动 | [Optimize suspend/resume](https://learn.microsoft.com/zh-tw/windows/uwp/debug-test-perf/optimize-suspend-resume) | `src/Reactor/Hosting` 全仓无 `PreviousExecutionState` 引用。 | **不适用但需说明**：框架无导航栈/页面状态恢复语义，状态由应用自行管理；不写成"已实现"。 |
| 辅助视图用 `CoreApplication.CreateNewView()` + `ApplicationViewSwitcher.TryShowAsStandaloneAsync()`；主视图 `Window.Close()` 会抛，应用退出用 `Application.Exit` | [Show multiple views](https://learn.microsoft.com/zh-cn/windows/uwp/ui-input/application-view) | `OpenWindowAsync`（`:932-979`）正是 CreateNewView → `view.Dispatcher.RunAsync` → `TryShowAsStandaloneAsync`；退出主路径 `Application.Current?.Exit()`（`:1385`），`CoreApplication.Exit()` 作回退（`:1398`）；`TerminateAppOnFinalViewClose` 只读用于策略判断（`:1430`）。 | **符合**。 |
| 跨 windowing host 应改用 `XamlRoot`，不要假定 `Window.Current` 指向目标内容 | [Show multiple views for an app](https://learn.microsoft.com/en-nz/previous-versions/windows/uwp/ui-input/show-multiple-views) | 有 `FindWindowForXamlRoot`（`:1102`）按 XamlRoot 归属视图；`WindowTheme.cs:39-57` 仍读 `Window.Current.Content.ActualTheme`。 | **部分符合**：本仓只支持 CoreWindow/ApplicationView 宿主，不用 AppWindow/XAML Islands，`Window.Current` 成立；若将来扩到 AppWindow 需改读 XamlRoot。 |
| 预启动用 `CoreApplication.EnablePrelaunch(true)`，靠近 `if (e.PrelaunchActivated == false)` | [Handle app prelaunch](https://learn.microsoft.com/zh-tw/windows/uwp/launch-resume/handle-app-prelaunch) | 框架 `OnLaunched` 跳过 `PrelaunchActivated`（`:2139`）；模板 `Program.cs:24` 显式 `EnablePrelaunch(true)`。 | **符合**（应用级 opt-in，不在框架里越权决定）。 |
| 启动路径少引用组件、本地打包内容、渐进式呈现；保持 XAML 编译产物可用 | [App startup performance](https://learn.microsoft.com/zh-tw/windows/apps/develop/performance/app-startup-performance)、[Optimize XAML loading](https://learn.microsoft.com/en-us/windows/uwp/debug-test-perf/optimize-xaml-loading) | 使用编译后 XBF（根 + 主题 + 页面），主题覆盖由源码生成器编译成 C# builder（`ThemeOverridesGenerator.cs:16-45`），避免运行时 `XamlReader.Load`。 | **方向符合**；启动耗时实测见 C 节，未达到官方模板水平。 |

**合规总判定**：没有发现违反 UWP 强制/推荐实践的实现。三处"不适用/部分符合"都是平台边界或应用级职责，按上面写法保留，不升级为"已对齐"。

### B. XAML 能力与 WinUI 2.8.7 全量验证（实机，测速前置）

> 口径提醒：B 节是 `0.1.0-capability` 包 + 非 AOT 探针的读数，不能代表当前 AOT 包；AOT 实际样例的复验见 E 节。

干净 PackageReference 消费方，最终包 `0.1.0-capability`（含本轮 `GetXmlnsDefinitions` 修复）。证据：`.work/xaml-evidence-20261128/23-capability-final.log`。

| 验证项 | 实测读数 | 判定 |
|---|---|---|
| 根 XBF 物化 | `Resources` = `XamlControlsResources` / `ControlsResourcesVersion=Version2` / `merged=0`；`ROOT_RENDERED=1` | **通过**（官方根资源形态）。 |
| 主题字典 | `Default|Light|HighContrast`，条目 `2228 / 2228 / 2209`；`Dark` **缺失**；Default/Light/HighContrast 三方 key 查找均命中（含 `ControlCornerRadius=4,4,4,4`） | **通过（有边界）**：Dark 无独立字典，按 WinUI 约定回退 Default；非缺陷。 |
| 关键画刷 / 命名样式 | `ApplicationPageBackgroundThemeBrush`、`ButtonBackground`、`TextControlForeground`、`ControlCornerRadius` 命中；`AccentButtonStyle`、`DefaultButtonStyle` 命中 | **通过**。`AccentColor` 未命中：它是系统主题资源而非本字典键，不计为缺失。 |
| XAML 元数据 provider | `GetXamlType(string)`：Button / NavigationView / InfoBar / XamlControlsResources 全部 resolved，未知名返回 null；CLR Type 版本 3/3 resolved | **通过**。 |
| `GetXmlnsDefinitions()` | 修复前 raw=**NULL**（调用方 `.Length` 直接 NullReference）；修复后 `len=0` | **发现并修复**：WinUI2 `XamlControlsXamlMetaDataProvider` 返回 null，官方 WinUI3 生成 provider 返回数组；`ReactorApp.cs:2425-2426` 加 `?? []` 归一化（台账已登记）。 |
| WinUI2 控件面 | 反射枚举 `Microsoft.UI.Xaml.Controls` 公开无参构造类 **85 个**，`Activator.CreateInstance` **85 OK / 0 FAIL**（NavigationView / InfoBar / NumberBox / TabView / TeachingTip / BreadcrumbBar / PipsPager / Expander / ScrollView / WebView2 / XamlControlsResources 等） | **全量可实例化**。"styled=True" 只 1/85 是探针查法问题：默认样式以 WinRT `TypeName` 为键，C# `Type` 经 CsWinRT 投影查不中；以 UI 渲染与字典条目数为准，**不写成"样式缺失"**。 |
| 主题切换副作用 | 探针只读比较三套字典，未写 `Application.RequestedTheme` | 观测无扰动。 |

**前置结论**：XAML 编译/资源/元数据/WinUI2 控件能力可进入测速；唯一真实缺口（xmlns 返回 null）已修并复验。

### C. 启动速度实测（Release x64，交错 8 槽 + 独立 10 次复核）

两臂：prod = `Microsoft.UI.Reactor.UwpTemplate` 1.0.0.0（本仓 Release JIT，ProjectReference 源码）；official = `28AE62C8.FurryXiyi.UWPTemplate` 4.0.1.0。同机、同一 t0（`ActivateApplication` 调用开始）、同一"首个可见窗口"判据、逐槽随机交错。原始样本 `.work/37-clean-pair-8slots.csv`，日志 `.work/35-startup-prod.log` / `.work/36-startup-official.log` / `.work/38-clean-pair-8slots.log`。

| 指标 | prod（mean / median） | official（mean / median） | 差值 |
|---|---|---|---|
| Activate → 可见（ExternalMs） | 916.5 / 881.1 ms | 326.6 / 315.4 ms | **+589.9 ms（≈2.8×）** |
| 进程创建 → 可见（CreateToVisibleMs） | 871.9 / 821.4 ms | 290.0 / 275.3 ms | +581.9 ms |
| 可见 → 内容稳定（VisibleToStableMs） | 904.4 / 919.7 ms | 882.2 / 880.2 ms | +22.2 ms（**基本一致**） |
| 工作集首屏稳定 | 124.2 MB | 85.6 MB | +38.6 MB |
| 导航到 Settings | 414.5 ms（n=5） | 681.2 ms（n=3） | prod 更快（样本少，不作结论） |

独立 10 次非交错复核：`prod average=977ms (915–1048)`，`official average=305ms (279–395)`，与交错口径同向。

**量具边界（必须一起读）**：
1. `clean-pair-startup.ps1 -Probe` 首轮 prod 出现 `v2s` 超时与窗口归一化异常（800×632 → 1500×1050）；正式 8 槽采样稳定，`ExternalMs` 与独立脚本一致，故采用其 external/c2v 作为主判据；`v2s` 两臂接近这一读数保留但标注为"窗口内容稳定判据"，不等于架构耗时。
2. prod 是 Release **JIT**、official 是已安装 4.0.1.0 包，编译模型不同；差值不能直接归因为"框架慢 2.8 倍"。
3. 差距主要在**进程创建→可见**，而可见→内容稳定两臂几乎相同：说明多付的钱在启动路径（托管运行时 + 资源引导 + XBF 装载），不在控件树渲染。
4. `InteractionMs` / `NavigationMs` 样本数不足（prod 5/8、official 3/8），不据此下结论。

**结论（C 节原口径，已由 D 节更新）**：启动速度**未达官方模板水平**；优化目标应锁定 c2v 段（约 582 ms），而不是首帧渲染或导航。本轮不实施优化，只交付可复核的基线与量具边界。

### D. AOT 重测：上一轮 590 ms 差距来自 JIT 部署形态，不是启动链

复核动机：`tools/clean-pair-startup.ps1` 的文件头本来就是「生产 AOT vs 官方模板」，但 C 节实际注册的布局是 `dotnet build` 输出（根目录 0.07 MB apphost + 219 个 DLL + `runtimeconfig.json`），不是工程内 `PublishAot=True` 对应的原生产物。两个工程的 csproj 都显式开了 AOT（本仓 `samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj:32`，官方参考仓库 `UWPTemplate/UWPTemplate.csproj:11`），所以 C 节并不是同编译形态对照。

重测准备：`dotnet publish samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64`（exit=0，237 s，日志 `.work/40-aot-publish.log`）；产物 `UwpTemplateReactor.exe` 16.27 MB、仅 4 个 DLL，根 XBF / 主题 XBF / PRI 齐全。用 `samples/run-UWPTemplate.Reactor.ps1 -Aot` 重新松散注册，包内 `Executable=UwpTemplateReactor.exe` 指向该原生 exe，`Status=Ok`。证据：`.work/39-aot-pair-8slots.csv`、`.work/40-aot-pair-8slots-warm.csv`、`.work/41..44-*.log`。

| 指标 | 本仓 AOT | 官方 4.0.1.0 | 差值 |
|---|---|---|---|
| 交错 8 槽（带预热）Activate→可见 mean / median | 317.1 / 310.8 ms | 326.0 / 322.5 ms | **-8.9 / -11.7 ms** |
| 同上 CreateToVisibleMs mean | 273.2 ms | 278.2 ms | -5.0 ms |
| 同上首屏工作集 | 87.7 MB | 85.6 MB | +2.1 MB |
| 独立 10 次（官方先行、本仓后行） | 278 ms | 305 ms | -27 ms |
| 独立 10 次（本仓先行、官方后行） | 366 ms | 297 ms | +69 ms（顺序 / 冷缓存效应；反序即翻转） |

首轮无预热交错 8 槽中两臂前两槽都偏高（prod 950 / 496 ms，official 535 / 485 ms），稳态 3–8 槽 prod 325.2 / official 331.4 ms；带预热复核消除了这一槽位效应。独立脚本先跑的一臂系统性偏高，因此以交错预热口径为主判据。

**结论**：用与官方同形态的 Native AOT 产物后，启动到可见的差距从 C 节的 +589.9 ms 收敛到 ±10 ms 量级，交错与反序复核中本仓甚至略快；工作集差从 +38.6 MB 降到 +2.1 MB。C 节量具边界第 2 条（编译模型不同）由此闭环：上一轮 2.8× 差距的主因是部署了 JIT 输出，**不是**启动链、XAML 或资源引导本身。

**仍需区分的边界**：包内入口实现并未逐字对齐——官方是声明式 `App.xaml` + 生成的 `App : Application`，本仓是纯代码 `App : ReactorApplication` + 构造后排队 `LoadComponent`。D 节只证明同编译形态下端到端启动读数对齐，不证明两者的资源生命周期或 XAML 语义完全等价。

> **口径提醒（2026-11-29 补，来自本地化修复时的副产物）**：`dotnet publish` 的 `PublishDir` 是 `bin/<Config>/<TFM>/<RID>/publish`（不含 `$(Platform)` 层级），而部署脚本原先固定选带 `$(Platform)` 的路径——旧布局里只要有 staler exe 就会一直注册旧包。已改为按 exe 时间取较新（`samples/run-UWPTemplate.Reactor.ps1`）。**D 节这批读数是否取到了当时最新的 AOT exe，未复验**；若要把这些数字当基线引用，建议用修复后的脚本重跑一次交错 8 槽。

### E. AOT 实际样例的 XAML 资源复验（2026-11-29 实机）：能加载，且能渲染

复核动机：B 节的读数是 `0.1.0-capability` 包 + 独立探针壳，不是当前 AOT 产物；而"资源到底能不能用"这件事，探针读到字典条目只证明"查得到"，不证明"渲得出"。本节用**真实样例 + AOT 产物**补这一环。

**方法**：不沿用独立探针壳（它在 AOT 下始终在 `Application.Start` 阶段 `0xc000027b`，只写出 `PROCESS_START`，已放弃该路径），改为在真实样例里挂只读自检 `samples/UWPTemplate.Reactor/ResourceProbe.cs`，由 `AppShell.Render()` 首行调用，默认关闭：只有 `LocalState` 下存在 `resource-probe.on` 才执行，日志写同目录 `resource-probe.log`。自检全程只读（`TryGetValue` / `GetXamlType` / `XamlReader.Load`），不改 `RequestedTheme`、不写资源字典。证据 `.work/57-aot-resource-probe.log`（三轮重复，读数逐字一致）、`.work/58-aot-settings.png`。

| 验证项 | AOT 实测读数 | 判定 |
|---|---|---|
| 根资源物化 | `RES type=Microsoft.UI.Xaml.Controls.XamlControlsResources isXcr=True merged=1`；`CONTROLS_VERSION=Version2`；`MERGED[0] type=Windows.UI.Xaml.ResourceDictionary count=3` | **通过**：根 XBF 确实被装载成 `XamlControlsResources`，且是 Version2 形态。 |
| 主题字典 | `THEME KEYS=Default\|Light\|HighContrast`；条目 `2228 / 2228 / 2209`；`Dark MISSING` | **通过（非缺陷）**：WinUI2 不发独立 Dark 字典，按约定回退 Default。 |
| 样例实际用到的命名样式 | `BodyTextBlockStyle`、`BodyStrongTextBlockStyle`、`SubtitleTextBlockStyle`、`CaptionTextBlockStyle`、`AccentButtonStyle`、`DefaultButtonStyle`、`SubtleButtonStyle`、`TitleBarBackButtonStyle`、`TitleBarPaneToggleButtonStyle` —— 9/9 `top=True`，类型均为 `Windows.UI.Xaml.Style` | **全部命中**。部分样式只在主题字典里（`themes=Default/Light/HighContrast`），部分在顶层，两种位置都能取到。 |
| 关键画刷 / 度量 | `ApplicationPageBackgroundThemeBrush`、`ButtonBackground`、`TextControlForeground`、`ControlCornerRadius`（`CornerRadius`）在 Default/Light/HighContrast 三套字典均命中 | **通过**。 |
| XAML 元数据 provider | `GetXamlType("Microsoft.UI.Xaml.Controls.NavigationView"/"InfoBar"/"XamlControlsResources")` 全 `resolved=True` | **通过**：WinUI2 类型在元数据层可见。 |
| `GetXmlnsDefinitions()` | `META XMLNS raw=len=0`、`values=` 空 | **已知边界**：WinUI2 `XamlControlsXamlMetaDataProvider` 返回 null，本仓 `ReactorApp.cs:2425-2426` 用 `?? []` 归一化（B 节已登记该修复）。 |
| 运行时字符串 XAML | `XAMLREADER[TEXTBLOCK_BODYSTRONG] OK type=Windows.UI.Xaml.Controls.TextBlock`；`XAMLREADER[MUX_BUTTON_DEFAULT] FAIL hr=0x802B000A "The type 'Button' was not found"` | **一条通过、一条失败**，见下方边界说明。 |
| 视觉落地 | 用 `tools/clean-pair-startup.ps1 -Probe -NoNormalize -NavCaptureMs 4000` 点进设置页截图 `.work/58-aot-settings.png`：`SettingsCard`/`SettingsExpander` 圆角卡片、图标、描述文字、`ComboBox`、`ToggleSwitch`、关于区块全部正常渲染，与官方模板视觉一致 | **通过**：AOT 包内 XAML 不只是"能读到资源"，是真的渲出来了。 |

**一处口径差异，先说明**：本节读到 `merged=1`，B 节的干净消费方是 `merged=0`。差别不在根 XBF 的物化方式（两处 `isXcr=True`、`CONTROLS_VERSION=Version2` 一致），而在本样例的配置多合入了一个含 3 个条目的 `ResourceDictionary`（`MERGED[0]`，非 `XamlControlsResources`）。所以"根资源形态"两边一致，合并项数量随消费方配置而变，不构成行为差异。

**`XAMLREADER[MUX_BUTTON_DEFAULT]` 失败的机制与边界**：失败片段是 `<mux:Button xmlns:mux='using:Microsoft.UI.Xaml.Controls' Style='{StaticResource DefaultButtonStyle}' .../>`，报 `The type 'Button' was not found`。这不是"资源没加载"，而是解析器映射不到 `using:` 前缀：

1. WinRT XAML **没有反射式类型查找**，`XamlReader.Load` 靠应用侧 `IXamlMetadataProvider` 回答每个名字；`using:` 前缀要先经 `GetXmlnsDefinitions()` 建立 xmlns→命名空间映射。
2. 本仓实测正好卡在第一步：`GetXamlType("Microsoft.UI.Xaml.Controls.*")` 全部 `resolved=True`（类型本身认识），但 `GetXmlnsDefinitions()` 返回 `len=0`（前缀映射表是空的）。
3. 同一批类型走**编译期 XAML → XBF** 路径完全正常：设置页里的 WinUI2 / Toolkit 控件就是编译进来的，能渲染（截图为证）。所以这只影响"运行时拼字符串写 `using:`"这一条路。

按公开案例，这是 WinRT XAML 的通用限制而非本仓独有（同样是 code-only 应用 + 无生成 provider 时报同一句 `The type 'X' was not found`）。**未在官方模板上复跑同一片段**，因此本节只记"本仓当前行为 + 机制"，不判定它是对官方实现的偏离。

**与 B 节口径的关系**：B 节说"之前不能"的部分要分开看——(a) `GetXmlnsDefinitions` 返回 null 是真缺口，已修并登记；(b) 主题字典 2228/2228/2209、命名样式、画刷这些在 AOT 包里逐字复现，说明 B 节的"通过"站得住；(c) B 节唯一没盖住的是"渲得出"，由本节截图的设置页补上；"styled=True 只 1/85"仍是探针查法问题（WinRT 以 `TypeName` 为键），不写进缺陷。

**结论**：AOT 实际样例的 XAML 资源链路是通的——根 XBF 装载为 `XamlControlsResources`(Version2)、三套主题字典 2228/2228/2209、样例用到的 9 个命名样式与 4 个关键画刷/度量全部命中、设置页完整渲染。遗留边界只有一条：运行时 `XamlReader.Load` 里用 `using:Microsoft.UI.Xaml.Controls` 解析不到 WinUI2 类型（`0x802B000A`），编译期 XBF 路径不受影响。

---

## 2026-11-29 对等盘点（一）：官方 Reactor 仓库里的 XAML 样例

回答"都能做了吗"必须先固定"官方 XAML 版"的实际形状。做法是清点官方仓库 `../参考仓库/microsoft-ui-reactor` 的 45 个 `.xaml`，而不是凭印象；再逐项对本仓证据。判定只有三种：**已实测通过** / **平台死边界（UWP 上不可能）** / **未验证（不能算能）**。

### F.1 官方 XAML 到底用到了什么（源码清点）

作为 UI 的官方 XAML 样例只有 3 个：`samples/InteropFirst`、`samples/ReactorHostControlDemo`、`samples/TransitionComparison.Xaml`。三者的根元素**全是 `<Window x:Class="...">`**（`InteropFirst/MainWindow.xaml:1`、`TransitionComparison.Xaml/MainWindow.xaml:1`）。内容元素集合很小：`Grid` / `StackPanel` / `TextBlock` / `Button` / `Border` / `Page` / `Frame` / `CommandBar` / `AppBarButton` / `ListView`，没有 WinUI 3 独有控件。

用到的高阶面（`InteropFirst` 是全集）：

| 能力 | 官方写法（file:line） |
|---|---|
| 应用级资源 + 合并字典 | `App.xaml:5-9`，`ResourceDictionary.MergedDictionaries` 里放 `<XamlControlsResources xmlns="using:Microsoft.UI.Xaml.Controls"/>`（`:8`） |
| 自定义资源键互相引用 | `App.xaml:18-19`，`<Color x:Key="AccentSampleColor">` + `<SolidColorBrush x:Key="AccentSampleBrush" Color="{StaticResource AccentSampleColor}"/>` |
| 主题画刷 | `MainWindow.xaml:30`/`:32`（另一处 `:67`/`:69`），`{ThemeResource CardStrokeColorDefaultBrush}` / `{ThemeResource CardBackgroundFillColorDefaultBrush}` |
| DataTemplate + 编译期绑定 | `MainWindow.xaml:47-60`，`<DataTemplate x:DataType="models:Order">` + `{x:Bind Id}`/`{x:Bind CustomerName}`/`{x:Bind Amount}`（`:54`/`:55`/`:57`） |
| x:Name + 事件处理器 | `MainWindow.xaml:43`（`x:Name="XamlOrdersList"` + `SelectionChanged="OnXamlSelectionChanged"`）、`:90-91`（两个 `AppBarButton ... Click=`） |
| 在 XAML 里声明 Reactor 宿主 | `MainWindow.xaml:84`（`<reactor:ReactorHostControl x:Name="ReactorHost" .../>`）；同文件 `:82` 给出 `ComponentType="local:MyComponent"` 形态（真实代码里被注释掉，用 `ComponentFactory` 从 code-behind 挂根） |
| 页面 + 导航 | `TransitionComparison.Xaml/PageA.xaml:1`（`<Page x:Class=...>`，UWP 同样有 Page） |

官方样例 XAML 里**没有**：`x:Uid`、`ControlTemplate`、`VisualStateManager`/`Storyboard`、自定义控件在 XAML 里按名实例化（`ComponentType` 那条除外）。也就是说"官方 XAML 版的能力面"比想象中窄，主要就是"外壳用 XAML 描述 + 资源在 XAML 里共享 + Reactor 作为其中一块"。

### F.2 逐项判定

| # | 能力 | 本仓状态 | 判定 |
|---|---|---|---|
| 1 | 库内根 `App.xaml` 提供 `XamlControlsResources` | AOT 包内实测 `isXcr=True`、`CONTROLS_VERSION=Version2`（E 节） | **已实测通过** |
| 2 | 消费方 XAML 编成 XBF | 桥接两遍编译与 VS `MarkupCompilePass1/2` 同构，`dotnet build` 产出 `XamlTypeInfo.g.cs` / `*.g.i.cs` / `*.xbf`（`samples/UWPTemplate.Reactor/obj/.../ReactorXamlBridge/`） | **机制已对齐**，但见 #3 |
| 3 | 手写 `Page`/`UserControl` XAML | 本仓**没有**任何手写页面 XAML：现有 2 个页面 XBF 都是 `[ReactorXaml]` 生成的骨架（`obj/.../ReactorXaml/ShellSkeleton_*.xbf`），`tests/` 下无 `.xaml` | **未验证**（生成物通，手写未跑过） |
| 4 | XBF 运行时 `LoadComponent` 物化并渲染 | `XamlPrefab.cs:35-42` 记录实测：有 XBF 时诊断 `nav/home 均 XBF_HIT`，骨架臂 340 ms vs 全量 332 ms vs 官方模板 307 ms | **已实测通过** |
| 5 | `Window` 作 XAML 根（官方 3 个 UI 样例全用） | UWP `Window` 不是 `DependencyObject`、无内容属性，无法在 XAML 里声明内容 | **平台死边界**：必须改 `Page`/`UserControl` + 代码设 `Window.Content` |
| 6 | 消费方自带 `App.xaml` + `x:Class` 派生 Application | 与库侧根 XAML 并存时，历史隔离组在启动回调前于 `Windows.UI.Xaml.dll` 崩溃（本文档 2026-11-20 第 40 行，WER `0xC000027B`），因果未完全隔离但不可用 | **不能**（入口契约是库提供 Application，消费方保持纯代码） |
| 7 | `{StaticResource}` / `{ThemeResource}` 取键 | 三套主题字典 2228/2228/2209 枚键命中（E 节）；官方用的 `CardStrokeColorDefaultBrush` / `CardBackgroundFillColorDefaultBrush` 在 WinUI2 字典里存在（`WinUI2ThemeOverrides.xaml` 命中 6 处） | **已实测通过（有缺口）**：WinUI3 专有键不全，Default 缺 69 个 `SolidColorBrush`、70 个 `AcrylicBrush`、137 个 `Reveal*`，HighContrast 缺 434/40/75（B-020） |
| 8 | `DataTemplate` + `x:DataType` + `{x:Bind}` | 编译器是同一套 Kits `CompileXaml`，理论上支持；但没有任何运行读数 | **未验证** |
| 9 | `x:Name` + 事件处理器（`Click=`/`SelectionChanged=`） | 同上，桥会产出 `.g.i.cs`，但未跑过手写页面 | **未验证** |
| 10 | `<reactor:ReactorHostControl ComponentType="local:X"/>` | 控件在（`src/Reactor/Hosting/ReactorHostControl.cs:44`，`ComponentType` 在 `:220`）；其实现注释明确依赖"类型在 markup 里出现 → XAML 编译器生成 activator，经 `Application.Current` 的 `IXamlMetadataProvider` 创建"（`:206-219`，实际调用点 `:695`）。本仓消费方 provider 由桥的 `XamlTypeInfo.g.cs` 提供，链路存在但未跑过；另有 UWP 侧 `Type` 属性字符串转换的额外风险 | **未验证**（官方 interop 的主入口，风险最高的一项） |
| 11 | WinUI 3 独有控件写进 XAML（`ScrollView`/`ItemsView`/`TitleBar`/`AnnotatedScrollBar`） | C# 侧有 global alias 与 facade shim（B-016/B-017/B-018），XAML 侧没有任何映射：`using:Microsoft.UI.Xaml.Controls` 之外的类型名解析不到，编译期即失败 | **不能**（只能在 C# 侧用，且身份不等价） |
| 12 | 类型身份等价（`Style.TargetType` / 全限定名 / XAML metadata / Automation） | alias 与 shim 只保证 simple-name 绑定，FQN 与 XAML 类型名不变换（B-016/B-018） | **不等价**（平台边界） |
| 13 | 运行时字符串 XAML（`XamlReader.Load` + `using:`） | `0x802B000A "The type 'Button' was not found"`（E 节） | **不能** |
| 14 | `[ReactorXaml]` 静态骨架（本仓独有，官方没有） | `dotnet build` 通路可用且实测 `XBF_HIT`；VS Framework MSBuild 下生成页在 Pass2 报 `WMC9999`（B-025） | **半通**（dotnet 通、VS 不通） |

### F.3 结论

**主干能，逐字搬运不能，三项未验证。**

- **能（有实测）**：编译期 XAML → XBF → 运行时 `LoadComponent` 物化 → 资源/主题/命名样式/画刷解析 → 控件渲染。这条链在 AOT 包里跑通，且首帧骨架甚至追到官方模板 307 ms 的同一量级（340 vs 332 vs 307）。
- **不能（四类）**：① `Window` 作 XAML 根（官方 UI 样例的唯一形状，UWP 结构上不支持）；② 消费方自带 `App.xaml` + `x:Class`；③ WinUI3 独有控件写进 XAML、以及 WinUI3 专有主题键；④ 类型身份等价。前三类是"照抄官方 XAML 会直接失败"，第四类是"能跑但不是同一个类型"。
- **未验证（不能算能）**：手写 `Page`/`UserControl`、`DataTemplate` + `x:Bind`、`x:Name` + 事件、`ReactorHostControl` 在 XAML 里按 `ComponentType` 声明。这四项正好是官方 interop 样例的主体，而本仓至今**一个手写页面 XAML 都没有**——现有页面 XBF 全来自 `[ReactorXaml]` 生成器。

因此对"官方 xaml 版能做的我们都能做了吗"的准确回答是：**基础设施与资源链路能，官方样例那种"XAML 写外壳 + Reactor 嵌进去"的用法还没被验证过，不能声称能。** 补这一项的最小实验是一个对等样例：手写一个 `Page`（含 `x:Name`、事件、`DataTemplate` + `x:Bind`、`{StaticResource}`/`{ThemeResource}`），里面声明 `<reactor:ReactorHostControl ComponentType="local:..."/>`，用 `dotnet build` 编、松散注册跑、截图核对。跑通即把 #3/#8/#9/#10 四项一起关闭；跑不通则能直接定位到桥的哪一段（生成 `.g.i.cs`、`XamlTypeInfo` 条目、还是 `Type` 转换）。

---

## 2026-11-29 对等盘点（二）：对照「XAML 版 UWP 模板」的能力面

口径澄清：这一节对照的不是官方 Reactor 的 XAML 样例（那是上一节），而是本机 `../UWP-Blank-Template/UWPTemplate`——即测速里 official 臂 `28AE62C8.FurryXiyi.UWPTemplate` 4.0.1.0 的源码，一个**纯 XAML 写成的 UWP 应用**。规模：`App.xaml` 8 行、`MainPage.xaml` 82、`Pages/HomePage.xaml` 24、`Pages/SettingsPage.xaml` 161、`Dialogs/ExternalOpenDialog.xaml` 14，配套 C# 646 行、两套 resw。

### G.1 它用到的 XAML 面（逐文件清点，不是估）

| 能力 | 位置与用量 |
|---|---|
| 页面 + 自定义 32 px 标题栏区（图标 + 应用名） | `MainPage.xaml:7-28`（`Grid x:Name="TitleBarArea" Height="32"` + `Image` + `TextBlock Style="{StaticResource CaptionTextBlockStyle}"`） |
| NavigationView 壳（MenuItem + 设置项 + 返回键） | `MainPage.xaml:31-47`（`:31` 起 `NavigationView x:Name="NavView"`，`:39` `MenuItems`，`:40` `NavigationViewItem x:Uid="HomeItem"`） |
| Frame + Page 导航 | `MainPage.xaml:74-79`（`<Frame x:Name="ContentFrame">`）；页面在 `Pages/HomePage.xaml`、`Pages/SettingsPage.xaml` |
| BreadcrumbBar + 编译期绑定 + 模板 | `MainPage.xaml:63-69`（`ItemsSource="{x:Bind BreadcrumbItems, Mode=OneWay}"` + `<DataTemplate x:DataType="x:String"><TextBlock Text="{x:Bind}"/>`） |
| x:Uid 声明式本地化 | 20 处（`MainPage` 1 / `HomePage` 2 / `SettingsPage` 15 / `ExternalOpenDialog` 2），配 `Strings/{en-US,zh-CN}/Resources.resw` |
| SettingsCard / SettingsExpander | `SettingsPage.xaml` 里 16 行 `SettingsCard`、23 行 `SettingsExpander` |
| ContentDialog | `Dialogs/ExternalOpenDialog.xaml`（3 处 `ContentDialog`） |
| 命名样式 / 主题画刷 | `{StaticResource CaptionTextBlockStyle}`、`{ThemeResource ...}`（`SettingsPage.xaml` 4 处 `StaticResource`、1 处 `ThemeResource`） |

### G.2 模板级逐项对照

| # | XAML 版做的事 | 本仓（Reactor 版）对应 | 判定 |
|---|---|---|---|
| 1 | NavigationView 壳 + 菜单 + 设置项 | `AppShell` 用 `NavigationView` Reactor 元素，事件走 `ItemInvoked`/`BackRequested` | **等价**（设置页截图已验证） |
| 2 | 32 px 自定义标题栏区（图标+应用名+三大金刚配色） | `AppShell.cs:17-24` 说明按官方 `AppThemeManager.CustomizeTitleBar()` 同步；实现见 `AppShell.cs:114-120` | **等价** |
| 3 | Frame + Page 导航（`Navigate`/`GoBack`/`OnNavigatedTo` 生命周期） | 本仓用状态驱动的页面切换（`TemplateState` + 条件渲染），未用 `Frame`；框架有 `FrameElement`（`src/Reactor/Core/Element.cs:7872`，`NavigateOnMount:7927`）但模板未启用 | **部分等价**：导航行为能复刻，Page 实例缓存与 `OnNavigatedTo/From` 这一层生命周期模型无对应物 |
| 4 | BreadcrumbBar + `x:Bind` 集合 + `DataTemplate` | `BreadcrumbNav.cs`（`BreadcrumbBar` 元素 + 模板 Func），注释记录了 Header 槽不占位、必须放内容 Grid 的实测坑 | **等价**（有实测痕迹） |
| 5 | SettingsCard / SettingsExpander ×16/23 | `SettingsControls.cs` 用 `[GenerateReactorWrapper]` 把 CommunityToolkit 控件变成一等元素；模板来自类库 `Themes/Generic.xbf` | **等价**（AOT 设置页渲染截图） |
| 6 | ContentDialog 对话框 | 框架有 `ContentDialog` 元素与 `V1Protocol/ContentDialogThemeBinding.cs`；本模板改用 `Launcher` 直接开链接，未做对话框对照 | **能力有，未逐项实测** |
| 7 | `x:Uid` 20 处 + resw（MRT 按语言选） | 已接：`Strings/{en-US,zh-CN}/Resources.resw`（键名逐字照搬官方 33 条 + 1 条版权行）+ `Reactor.Localization.Generator`（`Loc.*` 常量与缺键诊断）+ `Strings.cs` 门面（PRI 优先、物理 resw 回退）。`x:Uid` 的"编译器展开 `Uid/Property`"由门面按同一套键显式完成 | **等价**（2026-11-29 实测：PRI 内 64 条资源、`Resources/HomeItem/Content` 双语候选各 1，中/英界面互切通过，见 G.6） |
| 8 | `{x:Bind}` 的编译期绑定（属性名写错编译报错） | C# 直接读属性，天然类型安全 | **等价（方向不同）**：强类型来自 C# 编译器而非 XAML 编译器 |
| 9 | `{StaticResource CaptionTextBlockStyle}` / `{ThemeResource}` | 命名样式与主题画刷在 AOT 包里实测命中（E 节） | **等价** |
| 10 | 用 XAML 写可复用 `UserControl` / `Page` | 需要手写 XAML，属 F 节 #3 | **未验证** |
| 11 | 同一份 XAML 交给设计器预览 | 代码 DSL 无设计器可看 | **不能** |

### G.3 真正做不到的：开发方式与工具链

功能面之外，XAML 版最强的是**开发闭环**，这一层差距比控件差距大：

1. **声明式本身**。XAML 版的界面是数据（可 diff、可局部替换、可由设计工具生成）；本仓界面是可执行代码。改动同样的 UI，一边改标记，一边改 C# 表达式树调用。
2. **XAML 设计器 / Blend 预览**。本仓没有；代码 DSL 无法被设计器解析。
3. **Hot Reload / Live Visual Tree**。XAML 版由 VS 提供。官方 Reactor 用 `Reactor.Devtools` 补这一层（其 README 原文：live element-tree inspection, hot reload, preview, and an agent-friendly MCP surface），提供 `reactor.*` 的 inspect/click/screenshot/state/fire 工具。**本仓已移植该工程**（`src/Reactor.Devtools`，26 个官方文件，移植记录见 J 节）：编译 0 错误、程序集被框架懒加载、`--devtools list` 实测可枚举应用组件。但 UI/MCP 端到端尚未验证——官方入口 `mur devtools`（`Reactor.Cli`）未移植，而纯 UWP 应用无法从命令行带参数启动。所以这一维度目前是"有实现、无入口"，比官方 Reactor 少一层入口，比 XAML 版仍差。
4. **XAML 编译期检查**。`x:Name`/`x:Uid`/样式键写错在编译期就报；本仓同类错误靠运行时（样式键写错表现为渲染不对，`XamlReader` 失败是 `0x802B000A` 这种运行期错误）。

### G.4 两边都做不到的（不是我们的差距）

窗口样式位/AppWindow 特性（B-004）、标题栏 `PreferredTheme` 与 `GetWindowRect`（B-005）、可否决的关闭事件（B-006）、`MicaAlt`/窗口级 Acrylic（B-010）——这些是 UWP 平台边界，XAML 版同样没有。不能把它们算成"XAML 版能做我们不能"。

### G.5 结论

**功能面基本能（11 项里 8 项等价或部分等价，其中 7 项有实测；1 项能力有但未逐项实测；1 项未验证；1 项不能），开发方式与工具链不能（3 项硬缺）。**

- 能：导航壳、自定义标题栏、面包屑、设置卡片/展开器、主题与命名样式、对话框、强类型绑定（用 C# 编译器替代 `x:Bind`）、**本地化（resw + 生成器 + PRI，中英实测互切）**。
- 不能：手写 XAML 组件复用（未验证）、设计器预览、Hot Reload/Live Visual Tree（Devtools 本体已移植、`--devtools list` 可用，但缺 `Reactor.Cli` 入口，UI/MCP 端到端未验证）、`x:Uid` 那种"编译器替你展开属性"的声明式写法（语义等价，但属性名要自己拼）。
- 顺序建议：① 先把 F 节那四项用对等样例跑通（决定"能不能用 XAML 写界面"这条根本问题）；② 移植 `Reactor.Cli` 的 Devtools 部分，把已移植的 `Reactor.Devtools` 接上正式入口（详见 J.3）。

### G.6 本地化落地实测（2026-11-29）

把 `Strings.cs` 的硬编码双语换成官方 resw，链路是：`Strings/<locale>/Resources.resw` →（`AdditionalFiles`）生成器产 `Loc.*` 常量 →（`Content` + `makepri`）编进 `resources.pri` → 运行时 `Strings` 门面按 PRI 查键。

实测读数：

- **PRI 真的收进去了**：`makepri dump` 显示 64 个 `NamedResource`（30 个 `Files/*` + 34 条字符串），形态 `ms-resource://Microsoft.UI.Reactor.UwpTemplate/Resources/HomeItem/Content`。resw 的 `Uid.Property` 按 MRT 规则点转分层，与 skill 记录的规则一致。
- **双语候选各一份**：`HomeItem/Content` 有 2 个候选，`Language=en-US → "Home"`、`Language=zh-CN → "主页"`；主 PRI 的 `<Language>` 为 `zh-CN,en-US`。
- **界面互切通过**：中文系统默认中文（`主页 / 设置 / 外观 / 声音 / 导航栏位置 / 控件声音` 全部正常，无键名泄露）；`PrimaryLanguageOverride=en-US` 后 `Home / Settings / View GitHub repository` 全英文；复位后回到中文。
- **生成的 `Loc.g.cs` 是中文注释**，证明 `ReactorLocDefaultLocale=zh-CN` 真的传进生成器了。

过程中踩到 5 个坑，都不是"资源没加载"，而是部署/配置层：

1. **`CompilerVisibleProperty` 缺失**：生成器用 `AnalyzerConfigOptions.GlobalOptions` 读 `build_property.ReactorLocDefaultLocale`，只写 `<PropertyGroup>` 不会自动出现在那里，必须 `CompilerVisibleProperty` 逐项 expose。已在框架 csproj 与样例 csproj 补上。
2. **`makepri` 默认按 Language 拆语言资源包**（`resources.language-en.pri`）。正式 MSIX 安装时系统会装对应语言包，但**松散注册不会**，于是非默认语言取不到——表现为 override 设成 en-US 仍整屏中文。修法：`createconfig` 后从 priconfig 删掉 `autoResourcePackage qualifier="Language"`，并清掉上一次遗留的 `resources.language-*.pri`。
3. **`ResourceContext.QualifierValues["Language"]` + `GetValue(name, ctx)` 不生效**：override=en-US 时仍返回 zh-CN 候选。改为遍历 `NamedResource.Candidates`、按候选自身的 `Language` 限定符匹配，选取过程可见可控。
4. **`Add-AppxPackage -Register` / `Remove-AppxPackage` 会清掉布局里的 `Strings` 目录**（实测：注册前在、注册后消失）。因此运行时不能依赖物理 resw —— 必须读 PRI；同时 `makepri` 之前必须先由脚本从源目录补一份 resw（已加进 `run-UWPTemplate.Reactor.ps1` 的资源补偿循环）。
5. **`ApplicationData.Current` 在 `Main` 最早期不可用**：把语言覆盖写在顶级语句里会被 catch 静默吞掉（marker 放了、界面纹丝不动）。挪到 `App` 构造函数才生效。

另外修掉一个会让人"测了半天没变化"的部署脚本 bug：`dotnet publish` 的 `PublishDir` 是 `bin/<Config>/<TFM>/<RID>/publish`（**不含 `$(Platform)` 层级**），而脚本原先只算带 Platform 的路径，旧布局里恰有 staler exe 时会一直注册旧包。现改为两个候选按 exe 时间取较新。

## 2026-11-29 工程与生态面核对（H 节）：代码层无实质缺口，缺口在项目/测试/文档

**起因**：前几节都在比"某条链路能不能跑"，没有回答"官方仓库里还有什么我们整块没有"。本节换口径：以官方仓库 HEAD（`74791562c`，2026-10-30）为基线，按「项目 → 文件 → 公开符号」三层做全量差集，而不是抽样。

### H.1 方法与可复现口径

| 层 | 方法 | 数据 |
|---|---|---|
| 项目 | `ls src` 目录差集 | 官方 14 项 / 本仓 14 项 |
| 文件 | 递归文件清单 + SHA-256 内容比对（排除 `obj`/`bin`） | 官方 784 / 本仓 679，共有 607，内容相同 369、不同 238 |
| 公开符号 | 以官方 `skills/reactor.api.txt`（6580 行，官方声明 "Source of truth: Reactor.dll public surface"）为基线，逐符号在本仓全仓查找 | 基线 1085 个符号，**实质缺失 0** |

### H.2 代码层的核对结果：零实质缺口

| 检查项 | 结果 |
|---|---|
| 核心 9 个项目的**文件集** | 607 对 607，**文件名完全一致**，一个不多一个不少 |
| 官方 API 基线 1085 符号 | 工厂 152、修饰符 94、引用构建器 2、Hook 1、主题 1、枚举 57、公开类型 778 —— 全部命中 |
| 仅有的 3 条"未命中" | `Connect(int,object)` / `GetBindingConnector(int,object)` 是 **XAML 编译器生成**的 `IComponentConnector` 实现，不是手写 API；`Position` 是脚本词元边界误报（本仓 `Element.cs:2734`、`PropertyGrid/ReflectionTypeMetadataProvider.cs:299` 等 92 处存在） |
| 官方近期特性（CHANGELOG + 最近 40 次提交） | `JumpList.GetRemovedArgumentsAsync`、`ImperativeBridged` 三回调、`PickFileAsync`/`PickMultipleFilesAsync`/`PickFolderAsync`/`PickMultipleFoldersAsync`/`PickSaveFileAsync`、`GridSize.MinSize`/`MaxSize`、`DescribeComponent`/`TrySetState`/`Rerender`/`GetAppliedProperties`/`GetReferenceEdges`、`REACTOR_DYM_006`、`Theme.NotifyResourcesChanged`、`.NoIcon()`、`ErrorBoundary`、导航自有 ConnectedAnimation、`ItemsHost.SetCollection`（`ChildrenStrategy.cs:162`）—— **逐项存在** |
| AOT 硬约束 | 两边 `Directory.Build.targets` 都设 `IsAotCompatible=true` 并把 `IL2026;IL2062;…;IL3050` 提升为错误，都有 `ReactorSkipAotAnalysis` 逃生开关；本仓还额外按 TFM 加了 `net11.0` 条件（`:30`） |
| `Reactor.Advanced` 的 Charting/Docking | 未被 `<Compile Remove>` 排除，`#if` 只出现在 Win2D 两个文件（3 + 1 处），是全量参与编译的 |
| 托盘宿主 `Hosting/Shell/Tray*` | 不是空壳：369 + 308 行，`AppWindow`（WinAppSDK 专属）降级为 Win32 HWND 直操，`IsAlwaysOnTop` 走 Win32 置顶 |
| `ReactorGallery` 页面覆盖 | 官方 121 个 `.cs` 对 121 个，**一个页面都没少**；本仓另有 4 个 UWP 支撑文件（`App.cs`、`GalleryTheme.cs`、`Diagnostics/GalleryEntryDiagnostics.cs`、`Diagnostics/HangWatchdog.cs`） |

238 个"内容不同"的文件里，差异集中在 `Hosting/`（`ReactorWindow.cs` ±2163 行、`ReactorApp.cs` ±933、`BackdropApplier.cs` ±511）——这是把 `AppWindow`/`IWindowNative`/`DisplayArea` 换成 UWP 等价物的结果，属于本节要证明的**有意适配**，不是落后。

### H.3 整块缺失：5 个项目、177 个文件

> **2026-11-29 更新**：`Reactor.Devtools` 已移植（见 J 节），本表其余四项仍缺。下表中 Devtools 一行保留原判断，作为移植前的基线记录。

| 缺的项目 | 文件数 | 是什么 | 对 UWP 的实际影响 |
|---|---|---|---|
| `Reactor.Devtools` | 26 | 应用内检查器 + MCP server：inspect/click/screenshot/state/fire/properties、NodeRegistry、SelectorResolver、PreviewCaptureServer | ~~**契约在、实现缺**：`Hosting/Devtools/Contract/IReactorDevtoolsHost.cs` 与本仓自有，但 `ReactorDevtoolsBootstrap.Current` 永远为 null，于是 `Factories.DevtoolsMenu()` 静默返回 `Empty()`（`Elements/DevtoolsMenuShim.cs:17`）——调用成功、界面什么都没有，且无诊断~~ **已修**：26 文件移植进 `src/Reactor.Devtools`，编译 0 错误，`--devtools list` 实测输出 5 个组件名 |
| `Reactor.Cli`（`mur`） | 66 | `check`（DSL 规则 + 建议器）、`doctor`、`loc`（Extract/Translate/Validate/Prune/Status + Copilot 翻译）、`figma`、`pack`、`templates`、`upgrade` | 其中最可惜的是 `loc`：我们刚手工做完的「resw 提取 → 双语 → 校验」正是它的自动化版本；`doctor` 对应我们靠 B-0xx 台账人工维护的体检 |
| `vs-reactor` | 62 | VS 扩展：预览当前文件、Embed 子进程、JobObject、输出通道 | 设计器/预览这一维完全空缺（对应 G.3 的"不能"） |
| `vscode-reactor` | 9 | VS Code 预览扩展 | 同上 |
| `Reactor.Interop.WinForms` | 4 | XAML Island 宿主、`ReactorComponentTypeConverter` | UWP 无 WinForms，**合理缺**，不算欠账 |

### H.4 最大的实质缺口：测试体系 29 → 0

官方 `tests/` 下 29 个目录，本仓 `tests/Reactor.Migration` 里**只有 `Reactor.Migration.csproj` 和 `probe.manifest.txt`，没有一个 `.cs` 测试源码**（`find tests -name "*.cs" -not -path "*/obj/*"` = 0）。

| 官方测试设施 | 作用 | 本仓对应 |
|---|---|---|
| `Reactor.Tests` / `Reactor.IntegrationTests` | 单元 + 集成回归 | 无 |
| `Reactor.AppTests` + `.Host` | 真机 UI 夹具，含 `--shard` 分片 | 无（我们靠 `tools/clean-pair-startup.ps1 -Probe` 点击 + 截图人工核对） |
| `Reactor.PackagedTests` + `.Host` | 打包形态下的测试 | 无 |
| `Reactor.SelfTests` | 自检语料，AOT 下带 `DefaultAotSkipPatterns` 已知失败清单 | 无 |
| `aot_trim_proof` | AOT 裁剪证明 | 无（只有一次性 `dotnet publish` + 手工跑） |
| `startup_perf` / `perf_bench` / `stress_perf` / `cmd_perf` | 性能基线，CI 每次跑 | 无（`.work/*.csv` 一次性读数，无回归门禁） |
| `Reactor.Fuzz` | 模糊测试 | 无 |

这不是"少几个测试"，而是**本仓所有结论都必须靠人工取证**：一条结论要花一次 publish（约 4 分钟）+ 注册 + 截图 + 读日志，且下次改动无法自动发现回归。前几节反复出现的"测错部署形态""探针假象""脚本选错布局"，根因都在这里。

### H.5 样例与文档生态

- **样例**：官方 15 个目录、约 356 个 `.cs`（`ReactorGallery` 121、`apps/` 132、`ReactorCharting.Gallery` 49、`Reactor.TestApp` 31、`InteropFirst` 6…）。本仓 3 个目录（`ReactorGallery` 125、`UWPTemplate.Reactor` 15、`UWPTemplate` 为外部 XAML 模板）。缺的是 `apps/hello-world-aot`（官方 AOT 金丝雀）、`apps/window-styles`、`apps/widget-creator`、`InteropFirst`、`WinFormsInterop`、`TransitionComparison.Xaml` 这类**专为某个能力点做的对照样例**。
- **文档**：官方 `docs/` 有 `specs/`（60+ 设计规范）、`guide/`、`reference/`、`aot-support.md`、`perf-investigations/`；本仓 `docs/` 只有 `Migration/` 与 `parity/`。
- **技能/插件**：官方 `skills/`（20+ markdown + `reactor.api.txt` 基线）、`plugins/reactor`、`AGENTS.md`/`SKILL.md`/`TESTING.md`/`mkdocs.yml`；本仓全无。
- **包元数据**：本仓 `PackageId=Reactor.Uwp`、Description 已改为 UWP（好），但缺 `PackageRequireLicenseAcceptance`；`TargetPlatformMinVersion` 19041 高于官方 17763（Win10 1809 被排除，需确认是否有意）。

### H.6 一条"同源问题、不同解法"，值得记进阻塞台账

官方在 `src/Reactor/Reactor.csproj:106-113` 用一条**依赖下限**修了两个 PRI 问题：

> `Microsoft.Windows.SDK.BuildTools.MSIX >= 1.7.260930100` fixes PRI expansion past MAX_PATH (issue #1271, WindowsAppSDK#6795) and the app .pri missing from publish output (WindowsAppSDK#6394).

本仓是 UWP，不引 WindowsAppSDK，所以这段被删掉是合理的；但**同样的两个症状我们都有**，解法是 `samples/run-UWPTemplate.Reactor.ps1` 里手工 `makepri new` 生成 `resources.pri`（也正因为手工路径，才撞上 B-028 的 `PRI175/PRI277 Conflicting values for 'Files/Reactor/App.xbf'`）。这条对应关系此前没被记录，容易在下次 PRI 报错时重新踩坑。

### H.7 结论

**「漏掉的细节」不在 API、不在控件、不在渲染链路——那三层已经逐符号、逐文件对齐到 0 缺口。真正的缺口是三块工程设施：**

1. ~~**Devtools**（检查器 + MCP，契约已在、实现缺，且失败是静默的）~~ → 2026-11-29 已移植，见 J 节；剩余是入口（`Reactor.Cli`）与 UI/MCP 端到端验证
2. **测试体系**（29 → 0，导致所有结论只能人工取证）
3. **外围工具与文档**（`mur` CLI、VS/VS Code 扩展、specs/skills）

按"对 UWP 用户的收益 / 投入"排序，建议顺序是：① 补 `tests/` 的最小可回归集（先做 Gallery 冒烟 + AOT 启动读数两条，把现在的人工核对脚本改造成能判红绿的夹具）；② 补 `Reactor.Cli` 的 Devtools 部分（8 文件），给已移植的 `Reactor.Devtools` 接上正式入口；③ 再考虑 `mur loc` 与文档体系。`Reactor.Interop.WinForms` 不必补。

## 2026-11-29 PRI 打包的 UWP 官方最佳实践对照（I 节）

**起因**：H.6 记下"官方用 MSIX build-tools 依赖下限修 PRI 问题、我们靠手工 `makepri` 绕过"，但没说清**手工链要怎么做才等价于官方**。本节直接读 VS 自带的打包 targets 与 MS 官方文档，把机制和偏差逐条对齐。

**证据来源**（可复现）：
- `%ProgramFiles%\Microsoft Visual Studio\18\Community\MSBuild\Microsoft\VisualStudio\v18.0\AppxPackage\Microsoft.AppxPackage.Targets`（下称 targets，行号为实测）
- [MakePri.exe 格式特定索引器](https://learn.microsoft.com/windows/uwp/app-resources/makepri-exe-format-specific-indexers)、[MakePri.exe 配置文件](https://learn.microsoft.com/windows/uwp/app-resources/makepri-exe-configuration)、[MakePRI.exe 配置中的新增功能](https://learn.microsoft.com/windows/uwp/app-resources/makepri-exe-configuration-changes)（`isDeploymentMergeable` / `packaging` 节点）
- 本仓实机读数：`.work/79-pri-detailed.xml`（当前 `resources.pri` 的 detailed dump）

### I.1 官方链的顺序，是这一节最关键的一条

```
_GeneratePrisForPortableLibraries          targets:1408
_GetPriFilesFromPayload                    targets:1409  ← 收集引用库输出的 .pri
_ComputeInputPriFiles                      targets:1410  ← 汇成 @(_PriFile)
_GenerateProjectPriConfigurationFiles      targets:1411  ← 写 pri.resfiles / layout resfiles
_GenerateProjectPriFileCore                targets:1413  ← 调 makepri 合成 resources.pri
_CreateProjectPriFileItem                  targets:1415
_ExpandProjectPriFile                      targets:1416
_ExpandPriFiles                            targets:1417  ← 合成之后，才把 PRI 内容展开成物理文件
```

**顺序是「先合成、后展开」**，`_ExpandPriFiles` 用 `ExpandPriContent` 任务（`targets:1846-1866`）把库 PRI 里的资源单向导出成布局里的物理文件。所以官方链里，物理文件是合成结果的**产物**，永远不可能反过来成为合成的输入 —— 自己跟自己不会冲突。

> 补（I.8）：合成的落点是 bin 布局而不是 `obj`（`ProjectPriFullPath`，`targets:294`），`_ExpandPriFiles` 展开的也只有**类库** PRI（`targets:1849-1852` 排除了 `ProjectPriFile`），`_ExpandProjectPriFile` 在 `AppxUseResourceIndexerApi` 默认 `true` 时不跑（`targets:1757/1764`）。"先合成后展开"描述的是**库 PRI 与布局物理文件**的关系，不要读成"本项目 PRI 要拆两段"。

我们的手工链把两件事放在同一步：`priconfig.xml` 同时挂了 `folder`（扫物理文件）和 `PRI`（扫库 `.pri`）两个 indexer，`makepri new` 一次完成。只要物理 `Reactor/App.xbf` 与 `Reactor.pri` 里的 EmbeddedData 同时存在，同一资源名 `Files/Reactor/App.xbf` 就有两个来源、值不同 → `PRI175 0x80073b0f Duplicate Entry` + `PRI277 Conflicting values`。这不是 MakePri 的 bug，是**顺序反了**。

> 官方 WindowsAppSDK 也有同型报告（[#6439](https://github.com/microsoft/WindowsAppSDK/issues/6439)）：每个库 PRI 各带一份 framework 资源，MakePri 不会去重、直接报 PRI175/277。社区处置方式也是"让同一路径只出现在一个来源"，与本节结论一致。

**当前实际状态是安全的**：布局里没有 `Reactor/` 目录（`ls publish/Reactor` 为空），`reactor.pri` 只有 `Reactor.pri` 一个来源，所以 dump 出来的 `App.xbf` **只有 `type="EmbeddedData"` 一个候选**（`.work/79-pri-detailed.xml:491`）。B-028 报错只发生在有人手工把物理 xbf 拷进布局的实验路径上。

### I.2 逐条对照

| 关注点 | 官方做法（含证据） | 本仓做法 | 判定 |
|---|---|---|---|
| 谁生成 PRI | MSBuild `_GenerateProjectPriFile`，条件 `AppxGeneratePriEnabled=true`（`targets:1440-1443`） | `samples/run-UWPTemplate.Reactor.ps1:249` 手工 `makepri new` | **有理由的偏离**：CLI + 无 wapproj 时 `AppxPackage != true`，`_GetPriFilesFromPayload` 整个 target 不执行（`targets:1543`），SDK 链走不通。风险是与 SDK 语义漂移，正因如此才需要本节把语义抄清楚 |
| 类库 PRI 如何进 app PRI | `_GetPriFilesFromPayload` 从 `@(PackagingOutputs)` 里挑 `.pri`（排除自身 `ProjectPriFile`），`RemoveDuplicatePriFiles` 去重后进 `@(_PriFile)`（`targets:1542-1576`） | 手动把 `Reactor.pri`、`CommunityToolkit...SettingsControls.pri` 拷到布局根，靠 priconfig 的 `<indexer-config type="PRI"/>` 合并 | **等价**。官方文档原话：「在将另一个程序集、DLL、SDK 或类库中的资源编制索引到应用的 PRI 中时，通常会使用它」 |
| 物理文件 vs PRI 内嵌 | 先合成后展开（I.1） | 同一步里两个 indexer 并跑 | **顺序错**，见 I.1。修法：合成前移除与库 PRI 同名的物理资源，或让 folder indexer 排除该子树 |
| `.xaml` 与 `.xbf` 并存 | `_LayoutFileXbfXaml`：有 `.xbf` 就把同名 `.xaml` 从 layout 移除（`targets:1596-1598`） | 未处理 | **潜在重复**。当前布局没有 `Reactor/` 目录所以不触发，一旦恢复物理分发就会撞 |
| PRI 索引名 | `ProjectPriIndexName` = `AppxManifestIdentityName`（packaged）/ `TargetName`（否则），可由 `AppxPriInitialPath` 覆盖（`targets:1388-1391`） | `-in $priName`；dump 得 `ms-resource://Microsoft.UI.Reactor.UwpTemplate/Files/...` | **一致** |
| EmbeddedData（根 XBF 内嵌） | `_SupportEmbedFileResources` 在 `TargetPlatformIdentifier=UAP` 或 `UseUwpTools=true` 时为 true，走 `embed.resfiles`（`targets:1424`、`1435`、`1594`） | 自己写 `embed/embed.resfiles` + `makepri` EMBEDFILES（`Reactor.XamlBridge.targets:238-255`） | **一致**，与官方 EMBEDFILES 索引器的文档描述同形 |
| 语言资源包拆分 | 默认 `autoResourcePackage qualifier="Language"`；官方文档说明可**从限定符列表移除 `Language`** 来禁用自动拆分 | 为让松散注册能取到 en-US，脚本删掉了 `Language` 分包 | **调试妥协**。正式 MSIX 应恢复：否则所有语言进主包（体积翻倍），也不符合资源包（ResourcePack）规范 |
| `isDeploymentMergeable` | 默认 `true`；官方建议 Win8.1+ 显式设或省略，供部署期合并识别 | 未设置 → 默认 true | **一致** |
| 默认限定符 | `createconfig -dq` 必须与清单 `DefaultLanguage` 一致 | `-dq zh-CN`，清单 `zh-CN` | **一致** |

### I.3 可直接落的三条修法

> 三条均已落地：第 1、2 条见 **I.5**（改成官方的三份显式清单形状），第 3 条见 **I.6**（责任搬进构建，`dotnet build` 直出可注册布局）。

1. **把手工 makepri 改成"合成前先清同名物理资源"**。在 `run-UWPTemplate.Reactor.ps1` 调 `makepri new` 之前，删掉布局里与任一库 `.pri` 内资源同名的物理文件（当前只需处理 `Reactor/` 子树）。这样即便有人拷了 xbf 进来，也不会再触发 PRI175/277 —— 防的是"下次又踩"。
2. **给 folder indexer 加排除**。`priconfig` 的 `<index>` 段支持 `startIndexAt`/`root`，把库资源子树从 folder pass 里排除（或把 folder pass 的 root 收窄到 `Assets`/`Strings`），从配置层就杜绝双来源。
3. **长期正解：把这条链搬进 MSBuild target**。B-030 已经为框架自身做过同类事（`dotnet build` 直出 `Reactor/App.xbf` + `Reactor.pri`）。消费方同样可以在 `build/Reactor.targets` 里加一个 `AfterTargets="Build"` 的 PRI 目标，参数抄本节 I.1 的顺序 —— 这样 `dotnet build` 产物自带正确 PRI，部署脚本只负责注册，不再承担构建语义。

**一条注释要改**：`run-UWPTemplate.Reactor.ps1:148` 现在写的是「`makepri new` 会**自动合并**布局根下的类库 `.pri`」。这句会让人以为是无条件行为，实际是 priconfig 里 `<indexer-config type="PRI"/>` 在起作用，删了配置就不合并。应改为"由 priconfig 的 PRI 索引器合并"。

### I.4 结论

**我们的手工 PRI 链在语义上是对的（类库 PRI 合并、EmbeddedData、索引名、默认限定符四项与官方一致），错的是执行顺序：官方「先合成后展开」，我们「扫描与合并一步做」。** 这解释了 B-028 为什么只在手工路径炸、而当前注册包又能正常启动 —— 当前布局里恰好没有物理副本，所以双来源没有形成。

需要明确的是：**这条偏差不是"UWP 平台限制"，而是我们用脚本替代 SDK 链时漏抄了顺序。** 换句话说，它可修，且修法已经具体到三行改动（I.3）。

### I.5 已落地（2026-11-29 深夜）：改成官方的「三份显式清单」形状

I.3 的三条修法里，第 1、2 条已实现，并且实现方式比原设想更彻底：不去事后删除同名物理文件，而是**让库 PRI 覆盖的路径根本不进物理清单**。这样物理副本可以照旧留在布局里（官方布局里也有），只是不再参与索引 —— 与官方「先合成、后展开」的因果完全一致。

**改法**：抽出一份共用实现 `tools/Build-AppPri.ps1`（`New-AppPriResources`），`samples/run-UWPTemplate.Reactor.ps1` 与 `samples/run-ReactorGallery.ps1` 都只调它，避免两条链再次分叉。生成形状对齐官方 `CreatePriConfigXmlForFullIndex` 的产物（`.work/nuget-package-consumer-e2e/obj/.../priconfig.xml` 是它的真实输出样本）：

| index 块 | `startIndexAt` | indexer | 来源 |
|---|---|---|---|
| 1 | `layout.resfiles` | `RESFILES` | 应用自有资源（跳过构建产物、非资源扩展名、库 PRI 已覆盖路径、有同名 `.xbf` 的 `.xaml`） |
| 2 | `resources.resfiles` | `RESW` / `RESJSON` / `RESFILES` | 布局里的 `.resw` |
| 3 | `pri.resfiles` | `PRI` / `RESFILES` | 布局根的类库 `.pri`（不递归） |

**读数（同一台机器、同一布局，改前 vs 改后）**：

| 项目 | 条目数 | PRI 字节 | 构成 |
|---|---|---|---|
| 模板 | 1034 → **51** | 407,024 → **45,216** | 改前 944 条是二进制（含 `Files/AppX` 500 条 + `Files/AppX.p3old` 242 条）；改后 = 34 字符串 + 8 Assets + 4 CommunityToolkit + 2 ReactorXaml + 2 根 xbf + 1 `Files/Reactor/App.xbf` |
| 画廊 | 155 → **118** | 14,240 → **11,624** | 改后 = 110 `Files/Assets/ControlImages` + 6 `Files/Images` + 主题 xbf + `Files/Reactor/App.xbf` |

**差集核对（不是估，是逐 uri 比对）**：模板丢掉的 1034−51 条里，742 条 `Files/AppX*`、236 条根二进制、5 条资源类（`Files/Reactor/Hosting/ReactorApplication.xbf` 与 `Files/Reactor/WinUI3Shims/.../WinUI2ThemeOverrides.xbf` 这 2 条是从**嵌套 `AppX/Reactor.pri`** 里合并进来的重复项 —— 树里共 18 个 `.pri`，官方只合并布局根那份；另 3 条是 `native/*.exe|pdb`、`runtimes/.../WebView2Loader.dll`）。**字符串条目 0 丢失。** 画廊丢掉的 37 条同类，资源 0 丢失。

**两处新坑（均实测复现，已写进实现注释）**：

1. **`.resfiles` 自递归**：三份清单就写在布局根，`RESFILES` 索引器读到同名条目会把清单当 resfiles 格式再展开一次，`makepri` 空转不结束（实测 318s CPU，6 分钟未完成）。**只在第二次运行时复现**（清单已存在），首次运行完全正常 —— 属于最容易漏掉的那类。同时补了两处误判：先删旧 `resources.pri`（否则被强杀后 `Test-Path` 假成功），并同时校验 `$LASTEXITCODE` 与输出里的 `ERROR/PRIxxx`（原来只看文本，进程被强杀时一行错误都没有）。
2. **嵌套布局双索引**：画廊的布局根是 TFM 目录 `bin/x64/Debug/net11.0-...`，里面还嵌着一份完整的 `win-x64\` 布局，于是同一批图片被索引两遍（117 → 236 条）。判据改为「自带 `AppxManifest.xml` 或 `resources.pri` 的子目录整棵跳过」，比按目录名硬编码稳。

**功能复验（改后，实机）**：

- 模板：`resources.pri` 里 `Files/Reactor/App.xbf` **只有 `EmbeddedData` 一个候选**（不再有物理/内嵌双来源）；包 `Status=Ok`；资源探针 `THEME[Default] count=2228`、命名样式、`META TYPE[...NavigationView] resolved=True` 全 OK；UI Automation 读到的界面文本仍是「UWP 模板 / 主页 / 设置 / 欢迎来到主页，这是一个 UWP 模板应用」，即 resw 字符串经 PRI 正常解析。
- 双语候选完好：`ms-resource://.../Resources/HomeItem/Content` 两个候选 `Language=ZH-CN → 主页`、`Language=EN-US → Home`，与 G.6 记录一致。
- 画廊：脚本自检「本次激活之后的崩溃事件：0」，`activate->window=2780ms`。
- 部署耗时：模板从 **6m48s 降到 6.4s**（卡死那次就是 `.resfiles` 自递归），画廊 17s。

**当时仍未做（已由 I.6 完成）**：I.3 第 3 条 —— 把这条链搬进 `build/Reactor.targets`，让 `dotnet build` 直接产出正确 PRI、部署脚本只负责注册。

### I.6 已落地（2026-11-29 晚）：责任边界搬进构建

I.5 的落点是「脚本里的链与官方逐块同构」，但责任仍压在部署脚本上 —— 两个样例各调一次，构建产物本身不含 PRI。这一节把 I.3 的第 3 条做完：**`dotnet build` 直出可注册布局，脚本只剩 `Add-AppxPackage -Register`**。

**新增两件，一实现一接线**

| 文件 | 作用 | 对应官方 |
|---|---|---|
| `src/Reactor/build/Reactor.UwpLayout.ps1` | 唯一实现：清单 → 资源同步 → 未限定图像回退 → PRI（`New-AppPriResources` 原样迁入） | `_GenerateAppxManifest` + `_CopyFilesToLayout` + `_GenerateProjectPriFileCore` |
| `src/Reactor/build/Reactor.UwpLayout.targets` | `AfterTargets="Build"`（布局根 `$(OutDir)`）与 `AfterTargets="Publish"`（`$(PublishDir)`）各跑一次 | `_ExpandPriFiles`（产物理布局） |

实现放在 `src/Reactor/build/` 而不是 `tools/`，因为这里是**包内也有**的位置 —— NuGet 消费方与仓库内消费方共用同一份。`tools/Build-AppPri.ps1` 退化成三行转发（保留 `New-AppPriResources` / `Update-UwpAppLayout` 两个函数名），不再有第二份形状。

启用条件是 `UseUwp` + `UseUwpTools` + 工程目录有 `Package.appxmanifest`。`src/Reactor` 也设 `UseUwp` 但没有清单，自动不参与；仓库里只命中 `samples/` 两个样例。快速编译验证可 `<ReactorGenerateUwpLayout>false</ReactorGenerateUwpLayout>` 或 `-p:ReactorGenerateUwpLayout=false`。

**顺带把第三方控件库资源通用化**：原来脚本里硬编码 `communitytoolkit.uwp.controls.settingscontrols/8.2.251219/lib/uap10.0.17763` 的路径，只拷 `SettingsControls.pri` 和它的 `.xr.xml`。现在 targets 从 `@(ReferenceCopyLocalPaths)` 派生「引用程序集同目录的 `<name>.pri`」与「同目录 `<name>\<name>.xr.xml`」，实测布局里自动出现 4 个 CommunityToolkit `.pri`（SettingsControls / Extensions / Helpers / Triggers）—— 比手工那一个更全，且换包版本不用改代码。语义等价于官方的 `PackagingOutputs`。

**增量的判据不能交给 MSBuild**（实测后改的）

第一版用 `Inputs="$(_ReactorUwpLayoutInputs)" Outputs="$(OutDir)resources.pri"`，Inputs 里列了 `$(IntermediateAssembly)`。结果每次都判脏：**`dll` 每次构建都会重写**，PRI 于是每轮重扫，`Inputs/Outputs` 形同虚设、却看起来像增量。

现在判据放进脚本：

- 清单：生成结果与磁盘内容逐字比较，**没变就不落盘**（mtime 是下游判据的输入）。
- 资源：`Sync-Tree` 只拷 `(Length, LastWriteTimeUtc)` 不一致的文件（`Copy-Item -Force` 全量覆盖会把 mtime 刷成"现在"，同样毁掉判据）。
- PRI：比「参与索引的候选文件」的最大 mtime 与 `resources.pri` 的 mtime，二进制（`.dll/.exe/.pdb/...`）与 `AppX*/`、三份清单自身、`resources*.pri` 都不算。

实测四连：什么都不改 → `(up to date, skipped)`；再跑一次 → 仍 skipped；`touch` 布局里的 `ReactorThemeOverrides.xbf` → 重扫；再跑 → skipped。`touch` 一张 `Assets/*.png` → 重扫；只重写 dll（build）→ 不触发。**代价从"每次 2–6s 无条件"变成"改到资源才 2s"。**

**过程中撞到的一个 PowerShell 坑（会静默毁变量）**

脚本文件被部署脚本 `dot-source`，同时又作为进程被 MSBuild `Exec` 调用。最自然的写法是文件顶部放 `param(...)` 接命令行参数 —— 但 `dot-source` 时 `param` 块会把 `$Layout` / `$ProjectDir` 这些通用名写进**调用方作用域**，而 PowerShell 变量名不区分大小写：样例脚本里的 `$layout`（布局路径）会被就地覆盖成空串，后续所有路径全错、还不报错。

改法：文件不带 `param`，进程模式参数走环境变量 `REACTOR_UWP_LAYOUT_*`（`Exec` 的 `EnvironmentVariables`），并用 `$MyInvocation.InvocationName -ne '.'` 区分「被执行」与「被 dot-source」。

**读数与复验（实机）**

| 项 | 改前（脚本负责） | 改后（构建负责） |
|---|---|---|
| 模板 `resources.pri` | 脚本生成，51 条 / 45,216 B | **构建自动产出，51 条 / 45,320 B** |
| 画廊 `resources.pri` | 脚本生成，118 条 / 11,624 B | **构建自动产出，118 条** |
| 部署脚本职责 | 清单 + 资源 + 第三方库 + PRI + 注册 | **校验布局 + `Add-AppxPackage -Register`** |
| 布局清单 | 脚本每次重建 | 构建产出，内容不变则不重写 |

- 模板：`ProcessorArchitecture=x64`、`Executable=UwpTemplateReactor.exe`、两个 `PackageDependency`（`Microsoft.UI.Xaml.2.8` / `Microsoft.VCLibs.140.00.Debug`）全部由构建写入；`Files/Reactor/App.xbf` 仍只有 `EmbeddedData` 一个候选；资源探针 `THEME[Default] count=2228`、`NAMED[BodyTextBlockStyle] top=True`、`META TYPE[NavigationView] resolved=True`；UIA 读到「UWP 模板 / 主页 / 设置 / 关闭导航」，中文正常。
- 画廊：构建后 `Files/Assets` 110 + `Files/Images` 6 条，与脚本时代一致；脚本自检「本次激活之后的崩溃事件：0」，`activate->window=6711ms`（首帧口径随机器状态波动，非本轮改动）。
- 关闭开关：`-p:ReactorGenerateUwpLayout=false` 构建后 `resources.pri` mtime 保持不变，其余产物正常。

**一处刻意保留的偏离**：`ReactorThemeOverrides.xbf` 与 `ReactorAppResources.xbf` 仍在 `$(OutDir)` 根（包根），PRI 只多两条 `Files/<name>.xbf`。这与官方把 Reactor 侧车资源放包根同构，不算偏离。~~真正与官方仍不同的是「PRI 在 Build 后生成、不在 `obj` 后展开」……对 MSIX 打包会有：那时应改回「合成 → 展开」两段。~~ **这半句在 I.8 被推翻**：官方 PRI 本来就落 bin 布局（`targets:294`），`_ExpandPriFiles` 展开的是类库 PRI（`targets:1849`），`_ExpandProjectPriFile` 默认不跑（`targets:1764`）。单段直出与官方同形，没有「改回两段」这回事。

### I.7 I.6 的回填（2026-11-29 深夜）：两个"只在特定构建序列下才出现"的缺陷

I.6 把责任边界搬进构建后，单次干净构建是好的。本节记录随后做「从零复现」时挖出的两个缺陷 —— 它们的共同点是**不在首次干净构建里出现**，因此很容易被当成已完工。

#### 缺陷一：关掉布局开关的构建会静默删掉类库 PRI

`_ReactorStageLibraryXamlResources`（把 `<name>.pri` / `<name>\<name>.xr.xml` 从 `@(ReferenceCopyLocalPaths)` 派生成 `None` 项）最初的条件与布局开关绑在一起：

```xml
Condition="'$(_ReactorUwpLayoutEnabled)' == 'true'"
```

后果是一条跨构建的时序问题，而不是单次构建问题：

1. `dotnet build -p:ReactorGenerateUwpLayout=false`（快速编译验证的常用写法）→ 该 target 不执行 → 4 个 CommunityToolkit `.pri` 不在 `@(None)` 里 → 不进 `FileListAbsolute.txt`。
2. 同一次构建的 `IncrementalClean` 认为这 4 个文件"上次产出过、这次不该产出"，把布局里已存在的它们删掉。
3. 下一次正常构建，布局根只剩 `Reactor.pri`，PRI 合并时 **静默**少了三个控件模板。

读数（同一布局、同一份代码，只差这一步）：

| | 类库 PRI | PRI 条目 | 大小 | `Files/CommunityToolkit.*` 条目 |
|---|---|---|---|---|
| 中招后 | **1** | 48 | 9,880 B | 1（只剩物理 `.xr.xml`） |
| 修好后 | **5** | 51 | 45,320 B | 4（`SettingsCard.xbf` / `SettingsExpander.xbf` / `Themes/Generic.xbf` / `.xr.xml`） |

掉的那 3 条正是控件模板 XBF —— 症状是「控件能实例化但没默认模板」（空白或 `0xc000027b`），和 I.6 里记的第三方库资源缺失同型，只是触发条件藏在构建序列里。

**修法**：条件改成只认「是不是 UWP 应用」，与布局开关解耦：

```xml
Condition="'$(_ReactorUwpAppDetected)' == 'true'"
```

这两件事本来就该分开：带不带 XAML 资源进布局是**程序集引用关系**决定的，与「这次要不要重算 PRI」无关。

**回归验证**（决定性的一步，不只是"再构建一次看看"）：

1. `-p:ReactorGenerateUwpLayout=false` 构建 → 布局根 5 个 `.pri` 全部存活（修复前会剩 1 个）。
2. 删掉 `resources.pri`，直接跑 `Reactor.UwpLayout.ps1` → `libpri=5`，dump 出来 3 个模板条目均为 `EmbeddedData`。
3. 模板整体：`layout=63 resw=2 libpri=5`；画廊：`layout=117 resw=0 libpri=1`。

#### 缺陷二：清单被写成双 BOM，`[xml]` 直接报错

`Update-UwpAppxManifest` 为了「内容没变就不落盘」（mtime 是 PRI 增量判据的输入），走的是内存序列化再比较：

```powershell
$x.Save($ms)                                              # XmlDocument → UTF-8 with BOM
$newText = [Encoding]::UTF8.GetString($ms.ToArray())      # BOM 三个字节变成 U+FEFF 字符
WriteAllText($manifest, $newText, UTF8Encoding($true))    # 又加一道 BOM → 双 BOM
```

`XmlDocument.Save(Stream)` 会写出 UTF-8 前导码，`UTF8.GetString` 把这三个字节还原成 **U+FEFF 字符**（不是 BOM 语义），再以"带 BOM"落盘就是 `EF BB BF EF BB BF 3C 3F`。这种文件不是合法 XML。

**触发条件很隐蔽**：只有**源 `Package.appxmanifest` 自带 BOM** 时才复现 —— 画廊的带，模板的不带。所以模板一直是好的，画廊在下一次清空重建时崩：

```
Reactor.UwpLayout.targets(104,5): error MSB3077: 命令 ... 已退出，返回值为 0，但执行过程中检测到错误。
Cannot convert value "System.Object[]" to type "System.Xml.XmlDocument" ... the wrong type.
```

错误点还会飘：真正失败的是 `[xml]$m = ReadAllText`，报出来的却是下一行 `$m.SelectNodes('//*')` 的空引用 —— 看起来像别处的 bug。

**修法**三处：

1. 新增 `Read-XmlFile`：`ReadAllText` 后 `TrimStart([char]0xFEFF)`，所有 XML 读取点统一走它（`priconfig`、库 PRI dump、源清单、布局清单）。
2. 序列化后同样 `TrimStart`，落盘仍是单 BOM。
3. **自愈**：内容比对相等还不足以判定"不用重写"—— 旧版本写出的双 BOM 文件内容与期望一致，不额外判一下就永远修不掉。所以再读前 6 字节，发现 `EF BB BF EF BB BF` 就强制重写。

**验证**：画廊清空清单与 PRI 后 `dotnet build` → 0 错误，清单首字节 `EF BB BF 3C 3F`（单 BOM），`ProcessorArchitecture=x64` / `Executable=ReactorGallery.exe` / PRI 118 条；部署后「本次激活之后的崩溃事件：0」。模板清空重建同样单 BOM，`libpri=5`，资源探针 `THEME[Default] count=2228`。

#### 本节对 I.6 的结论修正

I.6 里「实测布局里自动出现 4 个 CommunityToolkit `.pri`」这句只对**不关布局开关**的构建成立。现在条件解耦后，它在任何构建序列下都成立 —— 这正是本节要补的差别。

### I.8 从零可重现性核查（2026-11-29 晚）：`.xr.xml` 其实从没交付过

前几节的读数全部建立在一份**被复用过很多次**的布局上。这一节把布局整个删掉、只靠
`dotnet build` 重建，暴露了三件此前被陈旧文件掩盖的事。

#### 一、"官方先合成到 obj 再展开进布局"是错的

上一版 I.7 结尾的下一步里我写过这个说法，实测不成立，先纠正：

| 断言 | 实测 | 证据 |
|---|---|---|
| PRI 先落 obj | 直接落 **bin 布局** | `ProjectPriFullPath = $(TargetDir)$(AppxPackageArtifactsDir)$(ProjectPriFileName)`（AppxPackage.Targets:294） |
| `_ExpandPriFiles` 展开本项目 PRI | 展开的是**类库** PRI | :1849-1852 取 `@(_PriFilesFromPayload)` 且排除 `OutputGroup == ProjectPriFile / SDKRedistOutputGroup` |
| `_ExpandProjectPriFile` 是常规步骤 | 只在资源索引 API 不可用时跑 | :1764 条件 `'$(AppxUseResourceIndexerApi)' == 'false'`，:1757 默认 `true` |

所以「单段直出」不是我们的简化，而是与官方同形。这条待办作废，不需要改。

#### 二、`.xr.xml` 一直没被交付，之前看到的是陈旧文件

`_ReactorStageLibraryXamlResources` 里的派生规则是「dll 同目录下的同名子目录」。
实际包的形状不是这样：

```
<包根>/communitytoolkit.uwp.controls.settingscontrols/8.2.251219/
        lib/net9.0-windows10.0.26100/          ← 我们解析到的：只有 .pri
            CommunityToolkit.WinUI.Controls.SettingsControls.pri
        lib/uap10.0.17763/                     ← .xr.xml 只在这里
            CommunityToolkit.WinUI.Controls.SettingsControls/
                CommunityToolkit.WinUI.Controls.SettingsControls.xr.xml
```

`Exists()` 永远为假 → 这条规则空转。此前布局里能搜到那份 `.xr.xml`，是 VS 打包
时代留下的；清掉 `win-x64` 从零重建后 PID 里就没了条目（**51 → 48 条**，少的正是
`Files/CommunityToolkit.WinUI.Controls.SettingsControls/…xr.xml`）。

它是 UWP XAML 的**类型注册**：用户 XAML 里 `xmlns:controls="using:…"` 靠它解析。
缺了它，控件能从代码实例化，但 XAML 侧找不到类型。

修法（`Reactor.UwpLayout.ps1` 新增 `Repair-UwpXamlTypeRegistration`）：

1. 扫布局根 `*.dll`，缺 `<名>/<名>.xr.xml` 的才继续（绝大多数布局不缺，先筛后扫）。
2. 在 NuGet 缓存里按 `<包根>/<id>/<版本>/lib/uap10.0.*/` 建索引 —— 层级是三层，
   `-Recurse -Depth 2 -Filter lib` 才能到。**不能按包 id 猜目录**：包 id 是
   `communitytoolkit.uwp.controls.settingscontrols`，程序集名是
   `CommunityToolkit.WinUI.Controls.SettingsControls`，两者不一致。
3. 按程序集名匹配后拷到 `<布局>/<名>/<名>.xr.xml`。

两个坑：索引键**不能用 `BaseName`**（只剥最后一层扩展名，`X.xr.xml` → `X.xr`，实测
返回 0 条）；也**不能放在 MSBuild 里做** —— `@(Refs->'%(Directory)..\..\lib\uap10.0.*\…')`
这类变换不会展开通配，会得到字面量路径并 `MSB3030` 失败（实测）。

#### 三、`dotnet publish` 在本仓不是布局，别往里塞 PRI

样例 csproj 照官方写了 `PublishAot=True`（:32，官方同款）。于是 `dotnet publish`
出来的是 39.8 MB 原生单 exe，托管程序集全在 exe 里，盘上只剩 4 个 native dll，
连 `.deps.json` 都没有。这种目录注册必撞 0xc000027b。

处理：`_ReactorUwpLayoutEnabled` 之上再加一道 `_ReactorPublishIsLayout`（要求
publish 目录有 `<AssemblyName>.deps.json` 且非 AOT），不满足就**跳过并中继提示**，
不产半截布局。

顺带修掉 publish 路径上的一个真实缺陷：页面 XBF 的 `<Content>` 项是在 Pass2 里加的，
晚于 `AssignTargetPaths`，拿不到 `TargetPath` → 进不了 `ContentWithTargetPath` →
publish 的待拷清单里没有它们。build 能对是因为 Pass2 末尾自己 `Copy` 到 `$(TargetDir)`。
`_ReactorPublishXamlBridgePayload` 从 `$(TargetDir)` 回拷补上（实测 publish PRI 48 → 50）。

#### 四、本轮读数（全部是删掉 `win-x64` 后从零重建）

| | 模板 | 画廊 |
|---|---|---|
| `dotnet build` | 0 错误 | 0 错误 |
| PRI | **51 条 / 45,120 B**（png 8 / xbf 8 / xml 1） | 118 条 / 11,624 B（无 toolkit，故无 xr.xml，符合预期） |
| `.xr.xml` | 1 个，进 PRI | 0（未引用 toolkit） |
| 运行 | `THEME[Default] count=2228`、`NAMED[BodyTextBlockStyle] top=True`、`META TYPE[NavigationView] resolved=True`，进程 Responding | 崩溃事件 0，`activate->window=4033ms`，包状态 Ok |

`Files/Reactor/App.xbf` 仍只有 `EmbeddedData` 一个候选，I.5 的双来源结论不变。

#### 仍未解决

- ~~每次 `dotnet build` 都会重写 `resources.pri`~~ —— **已解决（2026-11-29 晚）**。
  判据不再看"有没有更新的文件"，而是看输入集合 + 内容指纹（`len:sha256`，清单存
  布局根 `pri-inputs.json`），mtime 只当嫌疑人；XAML 桥把 `.xbf` 重写一遍但字节不变
  时不再触发重扫。实测连续两次构建 `resources.pri` mtime 不动、产物哈希不变。
  同时修掉 CLI 每轮重写导出 `.xaml`（改成内容不变不落盘 + 按名册删陈旧页）。
  细节见 `ADAPTATION-LOG.md`「2026-11-29 晚 · 增量判据改成内容指纹」。
- **新暴露的大头**：无改动构建 62s 里 56s 是四趟 XAML 桥（Pass1 22s / Pass2 34s）无条件
  重跑。官方 `MarkupCompilePass1/Pass2` 有 `Inputs/Outputs`。补这件事的前置条件
  （`.xaml` mtime 稳定）本轮已具备，具体障碍见上条日志文末。
- `XAMLREADER[MUX_BUTTON_DEFAULT] FAIL hr=0x802B000A` 是探针自身的已知限制
  （`XamlReader` 解析 `using:Microsoft.UI.Xaml.Controls` 需要类型在 XAML 命名空间里
  注册），不是本轮回归。

## 2026-11-29 开发工具对齐（J 节）：`Reactor.Devtools` 移植

**起点**：H 节记的"契约在、实现缺，且失败是静默的"——`ReactorDevtoolsBootstrap.Current` 永远
null，`Factories.DevtoolsMenu()` 静默返回 `Empty()`，调用成功、界面什么都没有、无诊断。

**取证**：拉官方冻结基线 `68892293142959bb51a36cdd497ed6d28f08c08d` 的 `src/Reactor.Devtools`
全量文件树（GitHub trees API，4664 个 blob），该目录 38 个 blob / 35 个 `.cs` / 9,596 行。

### J.1 依赖面（编译前先分类）

| 官方用法 | UWP 对应 | 判定 |
|---|---|---|
| `Microsoft.UI.Xaml` / `.Controls` / `.Media` / `.Automation` / `.Automation.Peers` / `.Automation.Provider` | `Windows.UI.Xaml.*` 同名 | 机械映射，与阶段2④同源 |
| `Microsoft.UI.Dispatching.DispatcherQueue` | `Windows.System.DispatcherQueue`（本仓 `ReactorApp.cs:835` 已在用） | 机械映射 |
| `Microsoft.UI.Colors` | `Windows.UI.Colors` | 机械映射 |
| `Window.DispatcherQueue`（WinUI 3 属性） | 无对应属性 | **要适配**：13 个调用点 |
| `Window.Title`（WinUI 3 属性） | `ApplicationView.Title` | **要适配**：3 个调用点 |
| `Microsoft.UI.Reactor.Docking` | 本仓 `Reactor.Advanced` 的 docking，命名空间同名 | 直接用 |
| `System.Drawing.Common`（GDI+ 截图） | UWP AppContainer 下未验 | **风险项** |
| `AppWindow` | — | 仅出现在注释里，无代码依赖 |

`WindowRegistry` 官方原版就同时持有 `Window` 与 `ReactorWindow` 反向引用，本仓
`ReactorWindow.NativeWindow` 正好对上，**无需改造**——这是官方为宿主差异预留的缝。

### J.2 移植结果

- 26 个官方文件 + 1 个新增 `UwpWindowCompat.cs`（补 `DispatcherQueue` / `Title` 两处）。
- 编译：**85 错误 → 28 → 1 → 0**（三次迭代，全部是命名空间与那两个成员）。
- 产出 `Microsoft.UI.Reactor.Devtools.dll` 909,824 B。
- 逻辑零改动：除命名空间与 `UwpWindowCompat` 调用外，未改任何判断、未删任何功能。

### J.3 顺带修掉的一个本仓独有缺口：构建期开关拿不到

`Reactor.DevtoolsSupport` 的 MSBuild 逻辑原本只存在于 `Reactor.targets` 本体，而本体只经
NuGet `buildTransitive\` 分发——**只有 PackageReference 消费方拿得到**。根
`Directory.Build.targets` 刻意只 Import 了 `Reactor.TypeAliases.targets` 一个小文件。

后果（修前实测）：本仓样例（ProjectReference）Debug 构建的
`UwpTemplateReactor.runtimeconfig.json` 里**根本没有这个键**，于是 `--devtools app` 一律落到
`EmitDevtoolsNotAvailableMessage`；而官方样例同配置下是有的。

修法：把这段抽成 `src/Reactor/build/Reactor.Devtools.targets`，由 `Reactor.targets` 与根
`Directory.Build.targets` 各 Import 一次（`_ReactorDevtoolsTargetsLoaded` 幂等）。修后
模板与画廊的源码输出 `runtimeconfig.json` 均为 `"Reactor.DevtoolsSupport": true`。

### J.4 实测读数（从零重建）

删 `bin` + `obj` + `ReactorXaml` 后重建模板：

| 项 | 值 |
|---|---|
| 构建 | **0 错误 / 82.3 s** |
| `resources.pri` | 45,320 B（与上轮逐字节同值，未受 devtools 影响） |
| resfiles | 63 / 2 / 5 |
| `.xr.xml` | 1 |
| `Reactor.DevtoolsSupport` | `true` |
| `Microsoft.UI.Reactor.Devtools.dll` | 909,824 B，已进布局 |
| `--devtools list` | 输出 `AppShell` / `HandbuiltRoot` / `HomeComponent` / `SettingsComponent` / `TextOnlyRoot` |
| 版本一致性门 | 生效：版本不匹配时打印两边版本并拒绝启动 |

### J.5 未验证项与原因

`--devtools app` / `run` / `screenshot` 的 UI 端到端**没验**，原因不是实现有问题，是**入口缺失**：

- 官方链路是 `mur devtools run`（`Reactor.Cli`）用 `IApplicationActivationManager`
  带参数拉起应用。本仓**没移植 `Reactor.Cli`**（66 文件）。
- 纯 UWP 应用不能直接跑 exe：缺包身份，`Windows.UI.Xaml.dll` 里 `0xC0000409` 立刻 fail-fast
  （事件日志 `Faulting package full name` 为空即为证据）。
- `Invoke-CommandInDesktopPackage` 对纯 UWP 应用不适用：崩在 `twinapi.appcore.dll`。
- 用 `shell:AppsFolder\<AUMID>` 能正常启动（进程存活），但**无法带参数**。

因此 `System.Drawing.Common`（GDI+）在 UWP AppContainer 下能否走通、MCP HTTP server 能否
收发、`EmbedNative` 是否可用，都还没实测。

### J.6 结论

**开发工具此前完全没对齐，现在对齐到"实现可用、入口缺失"。**

> **被 K 节修正**：下面的"下一步"判断是错的。`ActivateApplication` 那层不必从 `Reactor.Cli`
> 移植（一个 40 行的外部调用方就够），真正挡住的是**分发时机**——devtools 在 `Main` 里分发，
> 而 UWP 的激活参数到 `OnLaunched` 才到。K 节已把这段时差补上并实测通过（`list` / `tree` /
> `app` 可用），同时发现 `run` / `screenshot` 在 UWP 上是结构性不可达（会二次
> `Application.Start` 而崩），改为显式拒绝。

- 对齐的部分：源码、编译、加载、组件发现、版本门、构建期开关。
- 没对齐的部分：`Reactor.Cli` 的 Devtools 入口（8 文件：`DevtoolsSupervisor` /
  `DevtoolsVerbs` / `EndpointDiscovery` / `LockfileReader` / `McpCliClient` / `PortOwnership` /
  `SessionCommands` + 宿主），以及它解锁的 UI/MCP 端到端。
- **下一步若要继续**：~~移植那 8 个文件里的 `ActivateApplication` 调用即可带参数拉起 UWP 应用，
  这是打通 UI/MCP 的唯一缺口；届时 `System.Drawing` 与 MCP 收发会一次性验明。~~
  见 K 节。

## 2026-11-30 开发工具对齐（K 节）：让激活参数真正抵达 devtools

**J.6 的"下一步只需移植 8 个文件里的 `ActivateApplication` 调用"被实测推翻。** 那一层
本来就不必移植——`IApplicationActivationManager` 是个 COM 接口，一个 40 行的外部调用方
就能拉起应用并传参（本轮用的临时夹具即是）。真正挡住的是**分发时机**，不是入口工具。

### K.1 结构原因：分发点在 `Main`，参数在 `OnLaunched`

- `ReactorApp.Run<TRoot>`（`ReactorApp.cs:537`）第一行就调 `TryRunDevtools`，
  而 `Run` 是从生成的入口在 `Application.Start` **之前**执行的。
- 官方宿主是桌面进程：`Process.Start(exe, args)` 把参数放进命令行，`Main` 里读一次就够。
- UWP 没有这条路径：应用先要包身份才能初始化 XAML（否则 `0xC0000409` fail-fast），
  带身份的启动只能走 `IApplicationActivationManager.ActivateApplication(aumid, arguments, …)`，
  它的 `arguments` **不进命令行**，只进 `LaunchActivatedEventArgs.Arguments`，到达时刻是
  `OnLaunched` —— 晚于 `Main`。

修前实测（`ActivateApplication` 传 `--devtools list <out>`，`hr=0x00000000`）：进程起来、
照常建窗，`<out>` 未生成。即"激活参数进了进程，但在分发点之后"。

### K.2 改法：把分发推迟一次，而不是改读哪个变量

`TryRunDevtools` 现在做两件事：把当次 `Run` 的窗口参数绑成一个闭包存进
`_pendingDevtoolsDispatch`，再按命令行立刻试一次（对 UWP 永远不命中，保留给测试座与桌面式直启）。
`StartPrimaryUi` 拿到激活参数后调 `TryDispatchPendingDevtoolsFromActivation` 补分发一次。
判据是"**解析出子命令了吗**"而不是"命令行是不是空"——UWP 被打包激活器拉起时命令行常带
`-ServerName:` 之类协议开关，非空却不含应用参数；反过来若优先看激活参数，跳转列表/托盘那种
携带深链 URI 的激活可能被误判成 devtools 调用。

### K.3 两个子命令必须拒绝：`run` / `screenshot`

它们的实现各自 `RunOnSta(() => { … Application.Start(…) })`（`DevtoolsHost.cs:137`、`:169` 起）。
在 `Main` 里跑时那是本进程的第一次启动；延迟分发点在运行中的应用内部，同一进程
`Application.Start` 第二次会以 stowed exception 崩掉。

实测（未加保护时，`--devtools screenshot --out …`）：`ActivateApplication` 返回
`0x80040904`，应用侧 `0xc000027b` / `Windows.UI.Xaml.dll` / `MoAppCrash`。崩的是应用，
调用方只看到一个无意义的 HRESULT —— 比"没反应"更难查。

现在显式拒绝并向 stderr 说明原因，`ExitCode=2`，不再崩溃。修后同一命令：
`hr=0x00000000`、进程干净退出、事件日志无 `0xc000027b`。

**要让这两个子命令在 UWP 上真正可用，需要的不是移植 CLI，而是给框架加一个"在运行中的应用里
换根/取窗口"的入口**：`run <component>` 等价于把 `ReactorApp.Options.RootFactory` 换成该组件
再走常规建窗（Path 2 用的就是 `opts.RootFactory`）；`screenshot` 等价于对已有窗口做
`ScreenshotCapture`。两者都卡在同一个地方：`ReactorApp.Options` 是 `internal`，
`Reactor.Devtools` 是独立程序集，需要一个公开钩子。这是契约设计，不该顺手加。

### K.4 实测读数（从零重建，删 `bin` + `obj` + `ReactorXaml`）

| 项 | 值 |
|---|---|
| 构建 | **0 错误 / 73.8 s** |
| `resources.pri` | 45,320 B（与上轮逐字节同值） |
| resfiles | 63 / 2 / 5 |
| `.xr.xml` | 1 |
| `Microsoft.UI.Reactor.Devtools.dll` | 已进布局 |

激活参数三态（同一构建、每次先杀进程，单实例应用会吸附到已运行实例）：

| 激活参数 | 结果 | 判定 |
|---|---|---|
| `--devtools list <out>` | 进程退出，`out` 得 5 个组件名 | 分发命中，一次性动作走通 |
| `--devtools tree` | 进程退出 | 分发命中，返回值分支通用（非 `list` 特例） |
| `--devtools app` | 进程继续存活 | 走"置开关、继续建常规界面"那一支 |
| （空） | 进程继续存活 | 普通启动未受影响 |
| `reactor://home` | 进程继续存活 | 深链激活未被误判成 devtools |
| `--devtools screenshot --out …` | 进程退出、`ExitCode=2`、无崩溃事件 | 显式拒绝生效 |

### K.5 仍未对齐

- `run` / `screenshot` 的 UWP 语义（见 K.3 末段），需要公开钩子。
- MCP 的 HTTP/stdio 往返、`EmbedNative`：没有 `run` 就没有宿主窗口，仍未验。
- `System.Drawing.Common`（GDI+）：截图路径现在压根走不到，"能否在 AppContainer 下工作"
  这个问题被 K.3 挡在后面，仍无答案。
- 单实例吸附：应用已在运行时，再 `--devtools list` 不会重跑 `OnLaunched`，分发不会发生
  （实测：第二次激活拿到的是同一个 pid）。官方桌面宿主每次 `Process.Start` 都是新进程，
  不受影响。UWP 侧若要支持，得在激活参数里做"已运行实例"路由。
