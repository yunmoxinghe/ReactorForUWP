# UWP/WinUI 2 与官方 Reactor/WinUI 3 差异审计

审计日期：2026-11-20
范围：`ReactorForUWP` 当前树、迁移台账、已有构建/运行记录，以及本地只读官方仓库。此报告是源码/历史记录审计，不将历史结果冒充本轮重测。

## 结论摘要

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
