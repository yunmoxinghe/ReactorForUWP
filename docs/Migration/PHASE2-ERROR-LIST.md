# PHASE2-ERROR-LIST — UWP 形态全量错误清单（首轮）

> 日期：2026-11-02。形态：`net10.0-windows10.0.26100.0` + `UseUwp` + Microsoft.UI.Xaml 2.8.7（WinUI 2 投影），对齐本仓 `Reactor.uwp` 既有形态（用户拍板"现代 .NET 系列"）。
> 数据文件：`compile/uwp-errors-Reactor.csv`（2247 条去重错误）、`compile/uwp-build-Reactor.Advanced.log`（全量原始日志）。

## 总览（如实读数）

| 项 | 值 |
|---|---|
| restore | 9/9 项目成功（Microsoft.UI.Xaml 2.8.7、Win2D.uwp 1.28.3 正常解析） |
| 编译 | Reactor 失败：编译器报告 **2449 错误 / 75 警告**；去重后 **2247 个唯一 (文件,行,错误码) 位置** |
| Reactor.Advanced | 未轮到编译（依赖 Reactor，其错误清单要等 Reactor 编过后才能采集） |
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

## 下一步（等用户指令）

1. 逐条修复从 ④ 开始：按探针证据，推荐"全局 using（已落地）+ 全项目改名 + WinUI 2 控件例外清单"。例外清单的维护形式（别名 vs 全限定保留）待拍板。
2. Reactor 编过后采集 Reactor.Advanced 的错误清单（含 Win2D 差异）。
