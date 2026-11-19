# UWP/WinUI 2 与官方 Reactor/WinUI 3 差异审计

审计日期：2026-11-20
范围：`ReactorForUWP` 当前树、迁移台账、已有构建/运行记录，以及本地只读官方仓库。此报告是源码/历史记录审计，不将历史结果冒充本轮重测。

## 结论摘要

**消费方保持纯代码入口、不手写 `App.xaml` 是可行且当前已有实现的目标；“库内根 XAML 已按官方机制实际加载”则尚未实现/证明。** 当前工程用 Framework MSBuild 生成并打包 `ReactorApplication.xbf`，但 `ReactorApplication` 构造函数不调用生成的 `InitializeComponent()`，应用实际依赖 dispatcher 队列上的 C# 资源引导。构造期调用当前 `Page/Nested` 生成器入口已有失败记录。因此，“XBF 存在/已打包/应用冷启动成功”不能表述为“根 XAML 已加载”。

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
| 根 XAML 与 Application 初始化 | Framework MSBuild 编译和 XBF 打包有 2026-11-19 记录；冷启动走队列引导；`Page/Nested` 构造期 `LoadComponent` 有失败记录。 | 不改消费者入口即可保留纯代码启动。真正由 UWP `ApplicationDefinition` 自动物化资源仍需隔离原型，不能把现有 `Page` 项直接改型。 |
| Resources、主题、样式 | 运行时先装 WinUI 2 `XamlControlsResources`，再合入自包含主题覆盖和补充样式；不需要消费者 `App.xaml`。 | 常用 Default/Light 路径已有代码及历史探针；高对比度、缺失资源键、直接 `ThemeRef` 路径与专用 Acrylic/Reveal 资源仍未全测。UWP 默认模板是 WinUI 2，不是 WinUI 3 模板。 |
| 控件类型身份/API | 简单 C# 类型名已有 buildTransitive aliases 指向平台原生 UWP 类型；WinUI 2 专属控件映射到 MUX；WinUI 3 独有控件以 shim 近似。 | sealed 类型、DependencyProperty 所有者、`Style.TargetType`、视觉树、XAML metadata 和 Automation 身份不是同一 runtime class，alias/facade 不能伪造。`ItemsView`、`TitleBar` 等 shim 不承诺原生身份。 |
| 渲染、布局、输入、动画 | Reactor 的 Element→Descriptor/handler→Reconciler mount/update 架构保留；`ScrollViewElement`/`ItemsView` 走经典 `ScrollViewer`。 | WinUI 2 ScrollView/ScrollPresenter 有 loose 与 MSIX 首次布局崩溃的历史实测，经典控件规避它但丢失部分 AnchorRatio/现代滚动语义。WrapPanel、Composition 动画、高对比度等尚有未验证区域。 |
| 生命周期、Dispatcher、多视图 | 单视图纯代码入口在历史探针中可启动；UWP 多视图用不同 `CoreApplicationView` 与 dispatcher。 | `RenderContext` 后台 hook state 仍固定回主视图 dispatcher（B-002），视图线程注册缺注销（B-003）；这是库内适配问题，不要求消费者改根入口。 |
| WinRT XAML metadata/CsWinRT/AOT | 生成的本地 XAML metadata provider 包含 ReactorApplication、XamlControlsResources 等，并链到 WinUI 2 provider；曾未接入运行链。 | 已在本轮恢复 provider 查找及静态保活声明；需验证当前 Framework MSBuild 编译与运行、第三方 provider/AOT。纯代码 `new` 控件与 XAML 按名发现/激活是不同能力；仅有 schema stub 不够激活自定义控件。 |
| Generator、XBF、NuGet 消费链 | 官方形态的 XAML 生成、包内 XBF 和 buildTransitive 目标有构建/包记录。 | `[ReactorXaml]` 生成多个 Page 在 Pass2 遇到 WMC9999（B-025）；这是可选生成链，不等同核心纯 C# 启动。干净 PackageReference 消费端到端验证尚缺。 |
| TFM、SDK、官方与本地边界 | 官方本地参考为 WinAppSDK/WinUI 3；本地工程为 UWP/WinUI 2（`UseUwp`、不同 TFM/SDK、`Reactor.Uwp` 包身份）。 | TFM/包/投影/Window/Dispatcher/资源替换是迁移边界，不能直接复制 WinAppSDK 依赖，也不能将近似 shim 说成等价。冻结基线与可用只读克隆/上游当前 main 不同，源码对照需标记版本限制。 |

## 根 XAML 的证据边界

- 官方 `src/Reactor/Hosting/ReactorApplication.xaml` 声明 `Application.Resources` 中的 `XamlControlsResources`，官方 `ReactorApp` 构造路径调用 `InitializeComponent()`。
- 本地 `src/Reactor/Reactor.csproj` 恢复了 `ReactorApplication.xaml` 的 Framework XAML 编译与 XBF 包装，且将 XBF 复制进包/消费输出的记录存在。
- 当前本地生成文件把此 XAML 编成 `Page/Nested`，生成 `InitializeComponent()` 内调用 `Application.LoadComponent(...)`；本地 ReactorApplication 构造函数不调用它，仍队列引导 `BootstrapWinUi2Resources`。
- `docs/Migration/ADAPTATION-LOG.md` 的 P3 记录了构造期调用该生成入口导致 XAML stowed exception（`0xC000027B`）及资源访问 `0x8000FFFF`，随后已回退。现有 P2 启动/页面显示记录证明的是 C# 引导路径，不证明该 XBF 被实际加载。
- `notes/reference/app-xaml-entry-reverse.md` 已记录 UWP `ApplicationDefinition` 会使用与 Page 不同的生成模板（无 `LoadComponent` 的 `InitializeComponent`、可能生成 `Main`）。但“由 NuGet 在消费者项目注入 ApplicationDefinition”涉及 Application 类型归属、PRI/XBF 资源索引、入口重复/顶级语句冲突，尚无端到端证明。

**决定：** 不把 Page/Nested `InitializeComponent()` 接回构造函数；不要求消费者根代码修改；不直接向消费项目注入 ApplicationDefinition。下一步只在隔离最小原型中验证真正 ApplicationDefinition 路径及其包/入口语义。未通过前保持已运行的程序化引导。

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
