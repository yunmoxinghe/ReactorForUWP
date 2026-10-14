# Reactor.Uwp 0.1.0-alpha.10

**主题：把官方 `microsoft-ui-reactor` 的导航族与诊断族整块搬进来 —— 但这一版它们还不切页。**

这一版是"移植版"：栈、句柄、缓存、过渡引擎、ETW provider、主题解析缓存全部落到位，
`NavigationHostElement` 也已经有了，但**协调器还不认识它** —— 页面切换在这一版仍然走
`Frame`（XAML 那条旧路）。接线在下一版（alpha.11），拆开是为了让"移植"和"改变行为"
这两件事分别可查。包内符号对得上这个说法：
`NavigationHostLifecycle` / `NavigationHostNode` / `ThemeRef` 在 alpha.10 的 dll 里**搜不到**，
alpha.11 才有（`unzip -j` 取出 `lib/net10.0-windows10.0.26100/Reactor.uwp.dll` 后 `grep -c`）。

---

## 1. 依据在哪：官方源码是本地副本，不是转述

`docs/official-parity.md` 里大量条目只能标【转述】，因为手上没有原文。这一版起不用了：

```
/d/fluentapps/repos/test/microsoft-ui-reactor          ← 官方仓库本地副本
  src/Reactor/Core/V1Protocol/NavigationHostLifecycle.cs
  src/Reactor/Core/ChangeEchoSuppressor.cs
  src/Reactor/Core/Diagnostics/…
```

每个移植文件头都有一张**适配清单**（相对官方的全部差异，逐条写为什么必须改），
不是"参考了官方"这种没法核对的话。以 `Core/Navigation/NavigationHostLifecycle.cs:9-31`
为例，它列了 8 处：命名空间落点、`WinUI.Grid` → `Windows.UI.Xaml.Controls.Grid`、
`Mount/UpdateChild/UnmountChild` 三个签名的改法（本框架卸载必须带元素才能递归，
官方靠"元素标签打在控件上"所以不用传）、`ElementPool.MarkCompositorTainted`
→ `CompositorTaint.Mark`、错误边界（issue #1291）不移植的理由、`requestRerender`
的获取方式、`Update` 的"丢失跟踪"分支在两边都是不可达防御代码、
以及缓存淘汰回调因此拿到整个 `CachedPage` 而不是 `UIElement`。

## 2. 这一版落了什么

| 文件 | 做什么 | 官方对应物 | 接线状态 |
|---|---|---|---|
| `Core/Navigation/NavigationStack.cs` | 纯数据回退栈：`Push` / `Pop` / 取消后原样不动 | `Core/V1Protocol` 同族 | 句柄在用 |
| `Core/Navigation/NavigationHandle.cs` | 公开 API（`Navigate` / `GoBack` / `CanGoBack` / 快照），跨线程 marshal | `UseNavigation` 给的句柄 | `Component.cs:67/96` |
| `Core/Navigation/NavigationCache.cs` | 页面 LRU 缓存 | 同名 | 元素侧在用 |
| `Core/Navigation/TransitionEngine.cs`（928 行） | 合成层过渡：按 `NavigationMode` 选方向、`CompositionScopedBatch` 收尾 | 同名 | 元素侧在用 |
| `Core/Navigation/NavigationTransition.cs` / `NavigationState.cs` / `NavigationContext.cs` | 过渡参数、路由快照、`Provide`/`UseContext` 槽位 | 同名 | 在用 |
| `Core/Navigation/DeepLinkMap.cs` | 路由 ↔ URI 双向映射（含 TASK-054 溢出转 `FormatException` 防 DoS、TASK-055 URI 规范化） | 同名 | **零引用**，见 §3 |
| `Core/Diagnostics/ReactorEventSource.cs` | ETW provider `Microsoft-UI-Reactor` | 同名 | 在用 |
| `Core/Diagnostics/DiagnosticLog.cs` / `LogCategory.cs` | Release 也看得见的结构化日志（与既有 `ReactorLog` **并存**，是第二套） | 同名 | 在用 |
| `Core/Theme.cs` | 主题解析 + 官方 issue #660 的解析缓存 | 同名 | 在用 |
| `Core/ResourceLookup.cs` | 带类型检查的资源字典查找 | 同名 | 仅 `Theme` 用 |
| `Core/CompositorTaint.cs` | 官方 `_compositorTainted` 语义的标记 | `ElementPool.MarkCompositorTainted` | 保留标记，**没有作用对象**（本框架不池化，见 `CompositorTaint.cs:20-28`） |
| `Core/UIThreadMarshal.cs` | marshal-or-throw 的公共实现 | 同名 | 仅 `NavigationHandle` 用，见 §3 |
| `Core/UiSettingsCapabilities.cs` | 动画/透明度能力探针 | 同名 | **零引用**，见 §3 |

PII 纪律照官方 `src/Reactor/Core/Diagnostics/ReactorEventSource.cs` 抄下来，两条各有各的编号：

- `RenderError`（`ReactorEventSource.cs:242-256`，官方 **TASK-064**）：`Message` 模板里
  留着 `{message}` 槽位，但实参**恒写 `string.Empty`** —— 因为 `ex.Message` 会带绝对路径、
  环境变量、查询串和半个表单值，而 ETW 会话是**同 UID 任何 `dotnet-trace` 消费者**都能听的。
  异常类型名足够定位到类；要更细的诊断走应用自己的日志管线（落盘、带自己的 ACL）。
- `SwallowedError` / `HResultFailed`（`:258-280`，官方 **Spec 044 §6.1**）：载荷里**根本没有**
  message 字段，只有 category / op / 异常类型名 / HRESULT。

> provider 名同样是官方的：`[EventSource(Name = "Microsoft-UI-Reactor")]`（`:45`），
> 不是新起一个 —— 官方的 `tracelogging` 采集脚本与文档都按这个名字找。

## 3. 没接线的部分（写清楚，别让"文件在"被读成"功能有"）

`grep` 实测，不是估的：

| 项 | 实测 |
|---|---|
| `DeepLinkMap` | 除自身与测试外**零引用**，没有任何宿主调用它。深链解析有测试、没有产品路径 |
| `UiSettingsCapabilities` | **零引用**：`TransitionEngine` 直读 `UISettings.AnimationsEnabled`，没走探针。文件头自己也写了"本框架没有订阅方" |
| `ReactorDiagnostics` / `ComponentNames` / `HResults` | 仅自身文件引用，**没有生产者也没有调用点** |
| `NavigationDiagnostics` 的 9 个事件 | 只有 `OnNavigationCompleted`(2 处) 与 `OnNavigationCancelled`(1 处) 被调；`OnNavigationRequested` / `OnCacheHit` / `OnCacheMiss` / `OnCacheEviction` / `OnTransitionStarted` / `OnTransitionCompleted` / `OnDeepLinkResolved` **全部 0 调用方** |
| `UIThreadMarshal` 的类注释 | 声称"RenderContext 的 hook-setter marshal 与 NavigationHandle 都汇流到这里" —— `RenderContext.cs` 里**根本没有** `UIThreadMarshal` / `TryEnqueue` 的引用。属过度声明，注释已与实际不符 |

这些在 `EchoContractTests` 的"死事件表 / 惰性集合表"里是**登记过的**（登记 = 有人认领它为什么可以不调），
不是漏网的。但登记不等于功能存在：本版对外**不宣称**深链、能力探针、缓存/过渡诊断事件可用。

## 4. 这一版的行为变更（三条，都不是纯增量）

| 变更 | 之前 | 现在 | 依据 |
|---|---|---|---|
| `ParallaxView.Vertical/HorizontalSourceOffsetKind` 默认 | `Absolute` | **`Relative`** | WinUI 官方 idl 的 `MUX_DEFAULT_VALUE` 是 `Relative`，且 `ParallaxView` 在 `Generic.xaml` 里**连默认 Style 都没有**，所以不会被样式盖掉（`Elements.Views.cs:201-214`） |
| `NavigationView.IsBackButtonVisible` | `bool` 二值 | 三值 `NavBackButtonVisible`（含 `Auto`），`Handlers.Controls.cs:1954/2022/2326` 全量映射 | 对齐 WinUI 2 的 `NavigationViewBackButtonVisible` 枚举 |
| `Frame` 的"说是返回但没栈可退" | **退化成 `Navigate` 去模拟返回**，并补放一次返回音 | 按官方 `Pop` 语义**空转 + Warn**；`PlayGoBackSound` / `fallbackBackSound` / `SlideFromLeft` 覆盖一并删除 | 两套栈没同步时"模拟返回"会把回退栈多压一条；官方 `Pop` 在空栈上就是什么都不做。方向判定改由句柄承担（见 `alpha.11`） |

同处新增：`Frame` 每次挂载/更新回报 `OnNavigated(FrameNavState)`；`Frame.Navigate` 包一层
`TryNavigate` **全量 try/catch 就地降级**。后者是**有意偏离官方**——注释写了理由：
UWP 的 `NavigationFailedEventArgs` 是空壳，官方那套"标 Handled"在 UWP 侧没有对应物。

> 影响面：本仓库两个示例与测试壳在这一版之后都已不再用 `Frame`（迁移在 alpha.11），
> 所以这三条对仓库内代码没有存量影响；对包外使用者前两条是行为变更，`ParallaxView`
> 那条尤其明显（同样的 `VerticalShift` 数值，错开量的含义变了）。

## 5. 判别力：哪些是"改对了但验不出来"

`TransitionEngine` 的 reduced-motion 分支在仿真与真机上都**不具备判别力**，官方注释原话：

> *"the real setting is machine state, so a fixture cannot rely on it being either value"*

本框架照此留了一条测试缝（`OverrideAnimationsEnabled`），单测走的是缝而不是真设置。
所以"关了动画不再卡住旧页"这条**没有真机取证**，守它的是这条分支的单元测试与
官方同一处形状；如果哪天要宣称真机验过，得先补一次性改系统设置的取证步骤。

## 6. 本版状态

- 框架编译：`dotnet build Reactor.uwp/Reactor.uwp.csproj -c Release` → **0 警告 0 错误**
- 官方素材照搬与条目缩略图映射见 `docs/parity/winui3-gallery.md` §5.8

**测试数不在这里记**：alpha.10 与 alpha.11 是同一段未提交工作打出的两个包，
逐版的用例数没法从提交历史还原（`git log` 到 alpha.9 为止，之后是空的），
硬拆只会写出猜的数字。当前树的实测数（**763 通过 / 0 失败**，导航三件套 +155）
与它对应的复核命令都记在 `alpha.11.md` §6。

> 本版**不含**真机验证：导航接线在 alpha.11，那一版才谈得上"跑起来切页"。
