# 与官方 Microsoft.UI.Reactor 的对齐状况

> **这份文档是「分层自包含」的——自包含的边界 = 可信度的边界，不是全篇一律。**
>
> - **【原文】级条目**：两侧摘录都抄进来了，**可以只读这一份**，不必再翻源码。
> - **【转述】/【推论】级条目**：**故意不自包含**。它们只给结论和行号，
>   正文里带 🚧 阻断块——读到那儿请**先去官方仓库复核**，别把这份文档当判据。
>
> 为什么不一视同仁地全做成自包含：**自包含会终止怀疑。**
> 索引式逼你跳源码，你还在验证；自包含让人读完就信，怀疑就停了。
> 所以这份文档只把"读完可以不再怀疑"这个待遇给**可独立验证**的内容。
>
> ⚠ 这条规矩不是理论推演，是本轮写这份文档时**实测**出来的：
> 全篇揪出的 4 处不准，**100% 落在【转述】/【推论】/元数据断言上**；
> 【原文】级 6 条**零修订**。给转述穿上自包含的外衣，等于把"我记的/我推的"
> 提升成"文档说的"——那 4 处不准正是这么来的。

---

## 0. 先分清两个「官方」

这是最容易糊掉的一层，也是读这份文档的前提。仓库里实际上有**两个**对标对象：

| | 是什么 | 在仓库里的凭据 |
|---|---|---|
| **官方 Reactor** | `Microsoft.UI.Reactor`，WinUI 3 的声明式 UI 框架。我们要对标的是它的 **API 形状与事件闸门架构** | **有本地副本**：`D:\fluentapps\repos\test\microsoft-ui-reactor`（`src` 195,033 行 C#，另有 `docs/specs/` 60+ 篇编号规范）。**注意**：本文档早期条目的【转述】标记是在**没有副本**时打的，那时"复核"意味着去网上找；现在一条 `grep` 就能升成【原文】——见 §F.1 |
| **官方 WinUI 2 / XAML** | 我们**跑在它上面**的底层控件行为（`RadioButtons.cpp` 等） | 有本地副本：`tools/winui2-ref/`（`dev/` + `dxaml/`）。笔记见 `docs/winui2-source-notes.md`（1758 行）。另有 **WinUI 3 引擎**源码 `D:\fluentapps\repos\test\microsoft-ui-xaml`（`dxaml/` 1,053,248 行 C++），仅用于查证差异来源，**不可用于编译目标**，理由见 §D.1 |

**本台账管"行为差"**；**API 形状差**（工厂/修饰符/钩子/主题/元素类型各差多少符号名）
另有机械口径，见 `docs/parity/api-gap.md`（`bash tools/parity/api_gap.sh --lists` 重生成）。
反向那半也有一把尺子：**我们自己声明了却没人读的属性**（`bash tools/parity/inert_props.sh`，
结论在 `docs/parity/api-gap.md` §8：**546 项 init 属性里真空隙 0 项**）。
曾经那 1 项是 `NavigationViewItemData.Tag`，本批随 §A5 的 tag 寻址落地一起修掉了——
所以这一版的 0 不是尺子证明的，是"台账里最后一条 `gap:` 改判成 `wired:` 且指到了三行落点"。
这一类是本台账少数"能机械判定、不靠手感"的行为欠账，因为它的形状就是"设了没反应"。
两份不要混着读：那边说"缺 346 个修饰符"不代表行为不一致，这边说"C2 欠账"也不代表名字对不上。

还有第三条轴，跟上面两条都不同：把**官方自己写的示例**原样编到我们的库上
（`bash tools/migration/run_probe.sh --full`，读数 `docs/parity/migration-blockers.md`），
以及证明**搬过来的每一族与官方逐行相同**（`bash tools/migration/port_diff.sh`，见 §A6、§A7）。
这两条不是"对齐度"，是**排期队列 + 搬运质量**——前者回答"搬一段真代码会卡在哪"，
后者回答"这一族的码面还是不是官方的那一份"。它们都不替代本台账：码面一致不等于行为一致
（`FieldDescriptor` 那两个文件编得过、无头跑不了就是现成的例子；`InfiniteResource<T>` 有编译面但
驱动它的 hook 还没搬，见 §A7）。探针侧还有一条读数纪律：**零错误文件数会被语料污染**——
官方 4 处 `global using Microsoft.UI.Reactor.Core;` 在"整个语料编成一个编译单元"里会跨项目泄漏，
把 3 个文件的错误从 CS0246 变成 CS0305，看着像新缺口，实际不是（§A7 末尾有对照实验）。

**两者的关系是正交的**，不要混着谈：

- "我们的闸门比官方多两道" → 对的是**官方 Reactor**。
- "`ReadyGate` 对齐 `m_blockSelecting`" → 对的是**WinUI 2 平台**，而官方 Reactor 跑在 WinUI 3 上，**根本没有这个烦恼**。

### 0.1 素材可信度分级（务必看）

这些可信度标**是在没有官方副本时打的**，当时的成本差是"去网上考古 vs 直接读"，
所以【转述】【推论】才会在表里留着。**这个前提已经不成立了**（见 §0 表：本地有完整 `src`），
所以下面这些标现在读作**"欠复核"**而不是"无法复核"——**这个标本身就是这份文档的一部分**，
别把它当装饰——把转述当原文用，是本仓库栽过跟头的那一类事。

| 标 | 含义 | 怎么用 | 正文里的样子 |
|---|---|---|---|
| **【原文】** | 注释里**逐字抄录**了官方源码片段 | 可直接引为判据；只读本条即可 | 两侧摘录齐全，无阻断 |
| **【转述】** | 只有结论，没有官方原文，来自前人注释 | 结论可用，**改它之前先自己去官方仓库复核一遍** | 🚧 阻断块 |
| **【推论】** | 从上面两类推出来的，官方没直接说过 | 仅供参考，**不能当判据** | 🚧🚧 双阻断块 |
| **【事实·自证】** | 不涉及官方，全仓库内可 grep 验证 | 附验证命令，一键可验 | 代码块给出命令 |

**等级标在标题上，但阻断块在正文里。** 只看标题等级会漏掉警告——
真正读到结论的那一刻必须看见它，所以低可信度条目的正文里都插了 🚧。

---

## A. 已对齐

### A1. 回调出去的值取「控件当前值」，不是事件参数里的下标 【原文】

**官方**（`src/Reactor/Core/Element.cs`，`ComboBoxElement`，逐字抄录在 `SelectionGate.cs:97-102`）：

```csharp
var cb = (WinUI.ComboBox)s!;
if (!Reconciler.TryGetReactorState(cb, out var state)) return;
if (ChangeEchoSuppressor.ShouldSuppressEcho(state, cb.SelectedIndex)) return;
(state.Element as ComboBoxElement)?.OnSelectedIndexChanged?.Invoke(cb.SelectedIndex);
```

注意末行传的是 `cb.SelectedIndex` —— **回读控件**，不是事件参数。`RadioButtons` 走
`ControlledPropEntry.StaticTrampoline`（`PropEntry.cs:277`），形状相同。

**为什么这条要紧**（`SelectionGate.cs:108-112`）：因为回读的是控件真值，
同一手势的两发回调（WinUI 2 的 RadioButtons 一次点击抛两发）会回调**同一个值**，
`setState` 同值不重渲染，**幂等无害**。官方靠这个把"多發事件"这件事消化掉，
不需要额外的去重闸。

**我们**：三个 `Dispatch`（ComboBox / RadioButtons / 其余）里 `value` 取的都是
`control.SelectedIndex`。**已对齐。**

### A2. 属性写入的三档绑定语义 【转述·详尽】

> 🚧 **【转述】——这一条不自包含，别只信它。**
> 三档的**字面语义**来自前人注释（写得详尽，但没抄官方原文），
> "挂载期无条件写 == 官方 `OneWay`"这句同源。
> **要动 A2，先去官方仓库把 `PropEntry.cs` / `ControlDescriptor` 拉下来对一遍。**

**官方**（`src/Reactor/Core/V1Protocol/Descriptor/PropEntry.cs` + `ControlDescriptor`）
不是靠"每个 handler 记得写 if"，而是靠**绑定声明**决定写入行为（摘录自 `PropWriter.cs:15-20`）：

| 档 | 语义 |
|---|---|
| `OneWay` | mount 写；update 时**值变了才写** |
| `OneWayConditional` | 带"该不该写"谓词；`Optional.Unset` → `ClearValue(dp)`，让控件回到原生默认 |
| `Initial` / `InitialOnly` | 只在 mount 写一次，之后值归控件自己（种子值属性） |

**我们**：手写 handler 架构，没有代码生成器，所以把这三档做成 `PropWriter` 的静态方法，
每个 handler 的 `Update` 一律走这里（`PropWriter.cs:22-23`）。

挂载期那条额外规则（`PropWriter.cs:45-47`）也**明确对齐**官方 `OneWay`：
**挂载期一律无条件写**，因为控件刚 new 出来时读到的是依赖属性默认值，默认样式要等
`ApplyTemplate` 才生效；此时若走 diff，"声明值恰好等于默认值"会被判成没变化而跳过，
样式一应用就把声明值无声吞掉。实测踩到过：`HyperlinkButton.Padding(0)` 想盖掉默认样式的
`11,5,11,6`，结果 new 出来的 Padding 本来就是 `0,0,0,0` → 跳过 → 样式值生效，白写。

> 上面两段里要**拆开看**：`HyperlinkButton.Padding(0)` 那段是**实测踩到的**，属【事实】；
> 三档的**字面语义**才是【转述】。别因为实测段可信就顺带信了语义段。

### A3. Core 层 API 形状 【转述·逐项一行】

> 🚧 **【转述】——而且是全篇最危险的一条，因为它看起来最完整。**
> 下面 13 项排得整整齐齐、每行都带行号，很容易被当成"已核实的对齐清单"。
> **实际上它一项官方原文都没有**，全部来自形如"对齐官方 `Microsoft.UI.Reactor.Core.Ref<T>`"
> 的一行式注释——**给出的是"前人认为自己对齐了"，不是"对齐了"**。
>
> 它由 ~13 条独立断言组成，**一条错不影响另一条**，所以别用"抽查了两条是对的"
> 推断整表。要动其中任何一项，去官方仓库单独核那一项。

仓库里这类注释很多，形如"对齐官方 `Microsoft.UI.Reactor.Core.Ref<T>`"。**它们只有一行结论，
没有官方原文对照**，所以整体按【转述】处理——想动其中任何一条，先去官方仓库复核。

| 我们的 | 官方对应 | 出处 |
|---|---|---|
| `Ref<T>` | `Core.Ref<T>` | `Core/Context.cs:7` |
| `Context<T>` | `Context<T>` | `Core/Context.cs:24` |
| `ContextExtensions.Provide` | 同名 | `Core/ContextExtensions.cs:7` |
| `ContextScope`（值栈） | 同名 | `Core/ContextScope.cs:7` |
| `RenderContext.BeginRender(ctx, scope)` | 同名 | `Core/RenderContext.cs:19` |
| `RenderBatcher.MaxRerenderReentrancy = 50` | 同名常量 | `Core/RenderBatcher.cs:41` |
| `EmptyElement` 哨兵 | `EmptyElement` | `Elements/Elements.cs:43` |
| `StackElement`（不是 `StackPanelElement`） | 同名 | `Elements/Elements.cs:33` |
| `BorderElement` / `GridElement` / `GridAttached` | 同名 | `Elements/Elements.New.cs:12-30` |
| `ElementExtensions`（含 `Merge`） | 同名，非 sealed | `Elements/ElementExtensions.cs:15`、`Core/Element.cs:39` |
| `VStack("标题", Button("确定"))` 语法糖 | 同名 | `Core/Element.cs:29` |
| 文本节点参数名 `Content`（不是 `Text`） | 同名 | `Elements/Elements.cs:11` |
| `ScrollViewer` 参数名 `Child` | 同名 | `Elements/Elements.cs:173` |

### A4. 回声抑制的**存在**本身 【原文】

官方 `ExpanderElement` 的注释直接写着 `IsExpanded` 是
**"counter-echo HandCodedControlled over Expanding + Collapsed event"**
（`EchoGuard.cs:12-15`）。即：框架写入前先登记"我期望回读到的值"，控件随后发出的事件
若回读出该值，就判定为自己写的回声——既不回调用户，也不回写控件。

我们的 `EchoGuard` 用法（`EchoGuard.cs:23-29`，逐字）：

```csharp
// 写入前：
if (oldValue != newValue) { Echo.Expect(control, newValue); control.Prop = newValue; }
// 事件里：
if (Echo.Consume(control, control.Prop)) return;   // 是回声，不回调
callback(control.Prop);
```

> ⚠ 注意"**counter-echo**"这个词：官方**自己也是计数器式起步的**。
> 所以下面 C2 那条欠账，不是"我们发明了落后的做法"，而是**官方后来迁走了、我们没跟上**。
> 这个区别很重要，它决定了迁移的风险评估方式。

### A5. NavigationView 的选中身份 = 作者的 Tag 【原文·本轮已改】

官方那条链有四个读数点，本轮对着 `src/Reactor/Core/Element.NavigationView.cs` 逐字核过：

| 官方在做什么 | 官方出处 | 我们现在的对应 |
|---|---|---|
| 控件项的 `Tag` 写的是**身份**：`data.Tag ?? data.Content` | `:406`（`CreateNavItem`） | `Handlers.Controls.cs:2466` `Tag = NavIdentity.Key(data.Tag, data.Content)` |
| 受控值按身份反查；**作者项排在哨兵之前**；查不到就落到 `null`（清空） | `:288-293` + `:420-433`（`FindItemByTag`） | `NavIdentity.Resolve`（`Internal/NavIdentity.cs`），读点 `:2314` |
| 事件侧回读 `args.IsSettingsSelected ? SettingsTag : (args.SelectedItem as NavigationViewItem)?.Tag as string` | `:25-27` | `:2630` `NavIdentity.ReportKey(isSettings, item?.Tag as string)` |
| 选中设置项 → tag 通道报 **`null`**，"选中了设置项"这层意思另走 `OnSettingsSelected` | `:216-226`（`DispatchSelectionChanged`） | `:2643-2644` `SelectionTag?.Invoke(key)` + `Settings?.Invoke()` |

**改之前我们这一族是错的**，而且错在两处相互锁死的形状：控件 `Tag` 里写的是 **int 下标**
（作者给的 `Tag` 被整条覆盖，全仓库对 `data.Tag` 零读取——就是
`docs/parity/api-gap.md` §8 数出来的那条真空隙），事件侧再从 `Tag` 里读那个 int
（`item.Tag is int`）。第二个后果当时没人记过：**选中设置项那一发永远没有回执**——
设置项有容器、但容器上没有我们写的 int，于是它被判据零当"取消选中"吞掉，
`ItemInvoked` 的 `-1` 成了唯一看得见设置项的地方。判据零现在放行它
（`args.IsSettingsSelected || item.Tag is string`）。

两处**刻意没跟官方**，都是为了既有的下标通道不改代码就能跑：

1. **`SelectedIndex` / `OnSelectedIndexChanged` 保留**，与官方的 tag 通道并存，
   优先级定成 **tag 赢**——下标通道的默认值是 `0`，反过来定会把"只写了 tag"的作者
   用一个自己没打算用的默认值盖掉。代价：只用 tag 通道表达不了"什么都不选"。
2. **下标通道不报设置项**（`-1` 不发）。官方没这一问（它只有一条通道）；我们要是把 `-1`
   发给 `OnSelectedIndexChanged`，既有 app 收到的是一个它区分不了的**新的** `-1`
   ——那一条早就被"取消选中"占用了。一个整数压不下两种状态，这正是官方另开
   `OnSettingsSelected` 的理由；我们照它分两条通道，而不是把 `-1` 一值两用。
   同一个坑在写入侧也补了一处：设置项的 `MenuItems` 下标反查也是 `-1`，
   `SelectionPolicy.ShouldApply` 会把它当成"值已经对了"，于是选中设置项后再也清不掉。

**寻址族的覆盖面（本轮补齐）**：官方的 `FindItemByTag` 走的是一条**跨两族的前序深度优先**
序列——先整棵 `MenuItems`（父项、然后它的子项），再整棵 `FooterMenuItems`，
并且只匹配 `NavigationViewItem`（`Element.NavigationView.cs:420-433` + `SeedMenuItems :301-303`）。
我们原来只平铺查顶层，等于把官方的三层语义压成一层。现在 `NavigationViewItemData`
有了 `Children` 与 `IsHeader`（官方 `Element.cs:2736/2737`）、`NavigationViewElement` 有了
`FooterMenuItems`（`:5065`），handler 侧由唯一一处遍历
（`Handlers.Controls.cs` 的 `Selectables` / `CollectSelectables`）产出这条序列，
**tag 通道与下标通道数的是同一条**：分区标题不进序列，所以 `SelectedIndex = 1`
指的是第二个**可选中项**，不是第二个集合元素。
菜单平铺时这条序列恰好等于旧的顶层下标——这是刻意选的落点，既有 app 一行不改。

**还比官方少三处**，都不在这一族的判据里，分开记：

1. **重建而非复用容器**。官方 `ReconcileMenuItems`（`:312-355`）先比 `StructureMatches`
   走原地更新，不匹配时再按 tag 复用容器；我们只有整表重建。
   可见后果是展开状态与动画归零，不是选中错乱——所以算欠账不算错位。
2. **官方那套 `NavigationViewElement` 成员面还缺 16 个名字**
   （机械比出来的：官方记录体是 `Element.cs:4966-5106`，共 34 个成员，我们同名 18 个。
   缺的是 `PaneHeader` / `PaneFooter` / `PaneCustomContent` / `ContentOverlay` /
   `IsPaneVisible` / `OpenPaneLength` / `CompactPaneLength` / `IsTitleBarAutoPaddingEnabled` /
   `SelectionFollowsFocus` / `OverflowLabelMode` / `ShoulderNavigationEnabled` /
   `AutoSuggestBox` / `OnPaneOpenChanged` / `OnDisplayModeChanged` /
   `OnItemExpanding` / `OnItemCollapsed`。
   第一版这份清单写成"19 个"，多出来的 `Subtitle` / `IsBackButtonEnabled` /
   `OnPaneToggleRequested` **是官方 `TitleBarElement` 的成员**——抽名字那段窗口
   按固定行尾切，越过了记录的收尾 `}` 伸进下一个记录。已按边界重跑订正。）。
   其中 `OnItemExpanding` / `OnItemCollapsed` 是子项那层的回调，
   与本轮的 `Children` 直接相关，排在下一批。
3. **四个类型/签名不一致**，每一条都是破坏性改动，还没动：`OnItemInvoked`
   我们是 `Action<int>?`（官方 `Action<string?>`）、`PaneDisplayMode` 我们用自建
   `NavPaneDisplayMode` 且默认 `Left`（官方用平台枚举且默认 `Auto`）、`Header`
   我们是 `string?`（官方 `Element?`）、记录构造子我们把 `Content` 排在 `MenuItems`
   前（官方相反）。前两条已经用**并存重载**顶住了调用点迁移
   （`Factories.New.cs` 的 `NavigationView(NavigationViewItemData[], Element?)`），
   位置参数那一条顶不住，只能翻形参顺序。

> 这一族的形状判据钉在**第二十六道**（`tests/Reactor.Core.Tests/EchoContractTests.cs`）：
> 控件 `Tag` 只许写 `NavIdentity.Key(`、落点只有一处 `NavIdentity.Resolve(`、
> 回声判定只有一处 `SelectionEcho.Consume(`（放行之后三个出口共用同一次判定）、
> 三个出口一处不许少、序号不许取自顶层 `MenuItems`（`MenuItems.IndexOf` / `MenuItems[` 一律报警，
> 反查恒为 -1 的那种失真就是这么漏掉的）；六种坏法各有合成样本自证它不聋，
> 每条坏法只许响一次。
> 身份换算本身另有 `NavIdentityTests`（纯函数，能穷举，不需要 UWP 运行时）——
> 跨族顺序、子项紧随父项、标题不进序列这三条都在那里钉死。

### A6. `Data` 分节：整族原样搬 + 行为钉死 【事实·仓库内可自证】

这一条与 A1–A5 不同类：那几条是"一个行为的两侧对照"，这一条是**一整族（13 文件 / 1169 行）
照官方逐文件搬过来**。它对齐的不是某个控件的手感，而是"官方那套数据源 API 在 UWP 工程里
能不能原样声明、原样跑"。

```
bash tools/migration/port_diff.sh Data/RowKey.cs Data/IDataSource.cs …   # 逐个比官方
bash tools/migration/port_diff.sh                                        # 全仓库扫
```

读数（2026-10-17，本批快照）：本批 **13 个文件归一化后逐行相同、0 行实质差异**；全仓库 33 个带移植头的
文件里 25 个相同、8 个有实质差异（下一批 §A7 之后是 36 个里 28 个相同、仍 8 个有差异——多的 3 个也逐行相同，
一批没新增欠账）。那 8 个都在 `Core`，逐个核到头注释后分成两类：
7 个是**平台适配**（改动条数不多、头里逐条写明，`--show` 能一条对一条看到），
1 个不是——`Core/Navigation/NavigationHostLifecycle.cs` **整族重写**：官方 280 行里只有 191 行
能与我们逐行对上，38 个差异块、我们独有 142 行。它的头原来写的是"仅做最小适配"，
这句话是错的（骨架不同的原因是本框架 handler 的 `Mount` 是 void、重渲染入口要自己合成、
递归卸载要"控件+元素"配对），已改成"按官方同名类的语义重写"并把 8 条差异列成**语义清单**。
这条核对带变异自证——脚本往一个真实移植文件尾部追加一个假类型，必须立刻报成差异，
否则"零差异"这个读数可能是归一化把真改动一起掉了。

归一化只掉三类允许的差异：移植头与行注释（`///` XML 文档**留下比**，它是契约）、
`using` 行（官方开 ImplicitUsings 我们没开）、空行与行尾空白。除此之外任何一行不同都算实质差异。

搬完之后钉住的官方行为（`DataSectionTests`，115 条，无头套件 816 → **931** 项）。
四条是官方**反直觉**但刻意不改的：字段名写错不抛、那条筛选被**静默丢掉**
（`src/Reactor/Data/Providers/ListDataSource.cs` 的 `ApplyFilter` 里那句 `return items`）；
`Between` 少给一端 → 右值 `null` → `Compare` 对 `null` 返 0 → **两个条件都成立，等于不筛**；
`TotalCount` 在排序之前记，所以它是"筛选后的总数"，与排序/分页无关；
失败块照样算一次加载完成（`BlockLoaded` 会响）且**留在缓存里**，不会每次访问都重试源。
我们**不"顺手改成抛异常"**——那会让同一份示例在两边拿到不同结果，正是"无缝互迁移"要防的。

第五条坑不在官方码面而在 .NET：`ApplySort` 反射取值（`prop.GetValue` 返回 `object`），
`OrderBy/ThenBy` 于是走 `Comparer<object>.Default`，字符串按**当前区域性**比而不是 Ordinal。
本机实测（zh-CN）`CompareOrdinal("小满","alice") = +23470`，`CurrentCulture` 比出 `−1`——次序相反。
所以多键那条断言不写死谁在前，改成钉"结果必须跟着区域性走、且不跟 Ordinal 走"，
并用一对 ASCII（`Bob`/`alice`）当打平键：这个相反关系在任何 ICU 区域性下都成立，
而哪天有人把键改成 Ordinal 或不装箱，它会红。

**这一族的边界，说在前面**：`FieldDescriptor.cs` 与 `GridAttributes.cs` 只编、不跑——
`Editor`/`CellRenderer` 返回 `Core.Element`，那类型引用 `Windows.UI.Xaml.*`，进不了无头工程；
`PinPosition` 官方声明在 `FieldDescriptor.cs` 末尾、`ColumnPinAttribute` 又引用它，三个一起留下。
所以"13 个文件行为都验过"是**过头的说法**：能无头跑的是 11 个，渲染侧那 2 个要等
`.Controls` 编辑器族落地才测得到。同理 `DataRequest.Select` 官方**只声明、没人读**——
`DataRequest.cs:24` 有它，而整个官方 `src/` 里除了 LINQ 的 `.Select(` 没有一处读这个属性
（`grep -rn "Select" src/Reactor/Data` 只命中声明那行）。我们照它不读，并用一条断言把这个"不读"
钉住（传了投影字段、回来的还是整个对象），而不是悄悄替它实现一个语义；
`ServerSelect` 这一档能力位内存源不承诺——headtrax 那个 GraphQL 源才是真用它的人。

### A7. `Core` 数据族：第二批整族原样搬 + 类型系统那两条硬事实 【事实·仓库内可自证】

与 A6 同类（照官方逐文件搬，不比手感），这一批是官方 `src/Reactor/Core/` 里的
`AsyncValue.cs`（93 行）、`Callbacks.cs`（84 行）、`InfiniteResource.cs`（473 行）——
`Page<TItem,TCursor>` / `LoadState` / `InfiniteResourceOptions` / `AsyncValue<T>` / `Callbacks<T>` /
`InfiniteResource<TItem>` 全在这一族里。`bash tools/migration/port_diff.sh Core/AsyncValue.cs
Core/Callbacks.cs Core/InfiniteResource.cs` → **3/3 逐行相同、0 实质差异**；
全仓库那一条同时从 33/25/8 变成 **36/28/8/0**（多的 3 个全在同一路）。

**探针侧的账**：真缺口从 136 个调用点 / 25 个名字降到 **125 / 21**（关掉的是 `Page` `Callbacks`
`LoadState` `AsyncValue`），但**编译零错误的文件只从 171 涨到 173**。转绿的是
`apps/demo-script-tool/App/Components/DemoPromptPanel.cs` 与 `StepsPanel.cs`，两个都只卡
`Callbacks<T>`。A6 那条"顺序能估、产量估不了"在这儿被实测了第二次，而且这批连自己的分母都改了：
"同时缺两个以上名字"的文件从 67 涨到 **70**。

**行为侧的账**：无头套件 931 → **1023** 项（+92，来自 `CoreDataFamilyTests`）。三条官方反直觉照原样钉住：
同一页交付两次 → `EstimatedRemaining` 越算越小（7 变 4，真实只加载 3 条）；
`MaxLoadedPages` 把**在途页也算进名额**、淘汰又只清 LRU 节点不动未加载的槽 → `cap=1` 时
被淘汰的**反而是刚交付的页 0**，`Items` 还按在途最远端铺到 6 格全空；
`ClearAllPages` **不清 `TotalCount`** → 复位后不是一片空，而是按旧总数铺出的空列表。

两条坑不在官方码面而在 .NET，都会决定这批的结论能不能信：

1. **无约束 `TItem?` 不是 `Nullable<T>`。** 占位约定是"取不到返回 `default`"，而 `TItem` 没有约束，
   所以 `TItem=int` 时 `ItemAt` 的返回类型就是 `int`、空位取到 `0`、`is null` 恒假——
   台架若用值类型，整套分页断言会**集体空转 yet 全绿**。改成 `string` 才测得到真行为，
   并把这条事实钉成断言（反射问 `ItemAt` 的 `ReturnType == typeof(int)`）。
2. **abstract record 有两个构造子。** 源码里那个 `private protected` 无参的是层级闭包用的，
   另一个是编译器为 `with` 生成的 `protected` 拷贝构造子。断言按参数个数取、不按按下标取，
   将来编译器多生成一个只会让那条 Check 红，不会静默换个对象去检查。

**这批查出一条不是缺口的缺口**：搬完 `Page<,>` 之后，探针里 3 个文件的错误从 CS0246 变成
**CS0305**（`Using the generic type 'Page<TItem, TCursor>' requires 2 type arguments`）。
根因不在我们的库：官方语料有 **4 处 `global using Microsoft.UI.Reactor.Core;`**
（`apps/chat/App/Program.cs`、`apps/chat/Chat.UI/GlobalUsings.cs`、`apps/demo-script-tool/App/Program.cs`、
`apps/widget-creator/Program.cs`），而探针把 329 个文件编成**一个编译单元**，全局 using 于是跨项目泄漏；
UWP 面上又没有 `Microsoft.UI.Xaml.Controls.Page`（WinUI 3 的类型；UWP 侧是 `Windows.UI.Xaml.Controls.Page`），
**arity-0 候选一个都没有**，裸 `Page` 就退绑到我们的 arity-2 那个上。两条对照实验把它定性：
单文件跑 `run_probe.sh TransitionComparison.Xaml/PageA.xaml.cs` 复现的是 **CS0246**（真缺的是那个类型本身）；
而库里 `Internal/Handlers.Template.cs` 那 5 处裸 `Page` 与我们的 `Page<,>` 同命名空间引用却**不报 CS0104 歧义**——
C# 的名称查找按 arity 分辨，库工程里有 arity-0 候选可用。**所以 CS0305 是语料形状的合力，不是第 22 个真缺口**；
它给探针加了一条读数纪律：**零错误文件数会被 global using 污染，读数要连错误码一起看**。

**这一族的边界，说在前面**：`InfiniteResource<TItem>` 的构造子与全部驱动口
（`BindCallbacks` / `MarkPageInFlight` / `ApplyPageResult` / `ApplyPageError` / `GetCursor` /
`ClearAllPages` / `ClearInflightSlot`）都是 `internal`，官方由 `UseInfiniteResource` 这个 hook 调，
**hook 那一节还没搬**——所以对 app 而言这一族现在只有 `Page` / `LoadState` / `AsyncValue` /
`Callbacks` / `InfiniteResourceOptions` 的**编译面**。上面那 92 条断言能跑，是因为无头工程把源码
`Link` 进来、与测试同程序集，**等于用测试台架替了那个还没搬的 hook**；
"1023 全绿"不能读成"UWP 上分页已经能用"。探针那侧同样证实这批没让任何 `.Hooks` 文件转绿。

### A8. `ElementRef` / `.Hooks` 族：第三批原样搬 + 「命名空间形状差」第一次被实测能关掉 【事实·仓库内可自证】

A7 结尾把 `.Hooks` 排成下一刀，理由写在 §A7 最后一段。这一批搬的是官方四个文件、加一条接线：

| 我们的文件 | 官方对应 | `port_diff` 结论 |
|---|---|---|
| `Reactor.uwp/Input/FocusManager.cs` | `src/Reactor/Input/FocusManager.cs` | 3 行实质差异（下表） |
| `Reactor.uwp/Hooks/UseElementRef.cs` | `src/Reactor/Hooks/UseElementRef.cs` | **归一化后逐行相同** |
| `Reactor.uwp/Hooks/UseElementFocus.cs` | `src/Reactor/Hooks/UseElementFocus.cs` | 2 行实质差异（调度器类型） |
| `Reactor.uwp/Core/V1Protocol/ReferenceEdge.cs` | 同名文件的 `ReferenceDirtySet` 一节 | **摘录逐行相同**（窗口 34 行） |

外加三处接线：`Core/Element.cs` 的 `ElementModifiers.Ref` 槽（官方原文那句
`public Microsoft.UI.Reactor.Input.ElementRef? Ref { get; init; }`）与 `Merge` 里
`Ref = other.Ref ?? Ref,`；`Elements/ElementExtensions.Input.cs` 的**两个** `.Ref` 重载；
`Internal/Reconciler.cs` 的 `ApplyElementRef` / `AssertTypedRefMatch` / `CleanupRefOnUnmount`
与 `Build`/`Patch` 首尾的提交批。

**三处平台适配全部是编译器实测出来的，不是猜的**（口径：先让官方那句原样编一次，看 CS 编号）：

| 官方那句 | 在 UWP 上的实测 | 我们的写法 |
|---|---|---|
| `return fe.Focus(state);` | **CS1061** —— `Windows.UI.Xaml.FrameworkElement` 没有 `Focus(FocusState)`，持焦资格只给 `Control` | `if (fe is Control ctrl) return ctrl.Focus(state); return false;`（降级是**显式**的，不是留个编不过的调用） |
| `Microsoft.UI.Dispatching.DispatcherQueue` | **CS0234** —— 这个命名空间在我们能引用的面上不存在 | `Windows.System.DispatcherQueue`（同 API 形状，`GetForCurrentThread` / `TryEnqueue`） |
| `Microsoft.UI.Xaml.Input.FocusManager.TryFocusAsync(fe, state)` | 只需换命名空间：UWP 的 `TryFocusAsync` 返回 `IAsyncOperation<FocusMovementResult>`，**一样带 `.Succeeded`** | 官方的 `await` + `result.Succeeded` **一字未改** |

**探针侧的账**（前后两次读数都存在同一套中间产物里，逐文件对得上）：

| 读数 | 原 | 现 |
|---|---|---|
| 真缺口调用点 / 名字 | 125 / 21 | **115 / 19**（关掉 `Microsoft.UI.Reactor.Hooks` 7 点、`Microsoft.UI.Reactor.Input` 3 点） |
| 编译零错误的文件 | 173 | **178** |
| CS0234 / CS0246 | 317 / 320 | **307 / 320** |
| 去重错误 / 独立卡点 | 647 / 576 | **637 / 566** |
| 一个名字卡住的文件（真缺口独占） | 26 | **24** |

CS0246 一条没掉、掉的 10 条全是 CS0234 —— 这正是"这批补的是**归属差**不是**能力差**"的形状：
`Microsoft.UI.Reactor.Hooks` 从来不是"我们没有那两个钩子的逻辑"，而是"我们的钩子全住在 `.Core`，
于是官方那一句 `using` 在我们这里编不出来"。**A6/A7 反复说的"排期要看探针别看名字差集"，
这一次是反过来被验证**：名字差集看不见的东西，探针把它记成了 3 个文件 7 个调用点。

转绿的 5 个文件（`dirty.txt` 两次阅读做集合差，无一个文件由绿变脏）：
`ReactorGallery/ControlPages/Fundamentals/ElementRefsPage.cs`、
`ReactorGallery/ControlPages/Fundamentals/PointerInputPage.cs`、
`ReactorGallery/ControlPages/DialogsAndFlyouts/TeachingTipPage.cs`、
`Reactor.TestApp/Demos/InputGesturesDemo.cs`、`Reactor.TestApp/Demos/ReferenceGraphDemo.cs`。
另外 2 个用了同一句 `using` 的文件照旧红，且红在别处：`AsyncValueSamplesDemo.cs` 卡在
`Microsoft.UI.Reactor.Layout`（真缺口 50 点那一根独木桥），`GalleryControls.cs` 卡在
`FrameworkElement`（写法层，改 `using` 就有）——**"7 个用了 Hooks 的文件里 5 个转绿"这句要连着这两条读**，
不能让 7 变成 5 就以为剩下 2 个还缺钩子。

**行为侧**：无头套件 1023 → **1086**（+63，新增 `ElementRefContractTests`），库 Debug/Release 均 0 警告 0 错误。
`ReferenceDirtySet` 的批边界挂在 `Build` 与 `Patch` 首尾，**出口在 `finally` 里**：写在 `try` 末尾的话，
一次 patch 抛异常就把深度计数漏在那儿，从此 `SetCurrent` 只入队不播——表现为"焦点偶尔失灵，日志里什么都没有"。
卸载侧那条"只在槽还指着这个控件时才清"是官方 CR-001 的判据，不是保险：
update 换控件时新槽已经接好，之后才卸载旧控件，无条件清会把刚接好的 ref 一起清成 `null`。

**这一族的边界，明说**：`ElementRef` 的载荷是 `FrameworkElement`，无头工程的编译面里**没有** `Windows.UI.Xaml`
（引它要 Contracts 包，会破坏"零 NuGet 依赖"），而且 XAML 类型在非 UWP 进程里**造不出实例**——
所以挂载写槽、卸载清零、换绑清旧、DEBUG 类型断言这四件事**只能做源码级哨兵，运行时行为没测过**。
真机由用户在 VS 里跑那三个转绿的页面（ElementRefsPage / PointerInputPage / TeachingTipPage）验证。
`AssertTypedRefMatch` 之外的另一条假设也钉在那里等证伪：官方比的是 `IsSameNativeElement(current, control)`，
我们改成 `ReferenceEquals`，依据是"UWP 的投影对同一个原生对象返回同一个托管包装"——
**真机若打出 DEBUG 断言，就是这条假设不成立，得把官方的辅助函数也搬过来**。

**这批查出的两个方法病，都改到了工具与哨兵上**（比"补了 4 个名字"值钱）：

1. **次序哨兵必须在方法体内比下标。** 第一版直接在整份 `Reconciler.cs` 上比
   `ApplyElementRef(...)` 与那句 null 早退的下标，然后真把调用挪到早退之后重跑，**1081 项全部照绿**——
   两个 needle 都先命中了方法上方的 `<param>` 文档，下标先后由注释排版决定，跟代码怎么走无关。
   现在判据一律先 `MethodBody()`（签名之后到同缩进那个 `}` 之前）再比下标，
   并新增第 9 节**变异自证**：8 条判据各喂一个对应的改坏（挪顺序 / 删一条 / 丢判据 / 把 `finally` 掏空），
   要求"原源码判绿 + 改坏判红"，缺一即红。变异只做在内存里。
2. **变异不许落磁盘。** 上一批在磁盘上改完忘了还原，`Internal/Handlers.Controls.cs` 的
   `SelectionEcho.Consume(control→sender)` 留在工作区，直到下次跑套件冒出两条**与本批毫无相干**的
   SelectionEcho 失败才被发现（那两条其实是哨兵正常工作）。现在还原靠 `git diff` 逐文件核对，
   本批收工前该文件与 HEAD 完全一致。
3. **`port_diff.sh` 学会了「摘录」。** 只搬官方一个文件里的某一节时（`ReferenceEdge.cs` 里
   `ReferenceDirtySet` 之外那四个类型属于我们还没有的引用边修饰符族），移植头写第二行
   `//   摘录：<声明片段>`，核对就缩到那一段。没有这条约定时它报的是"定位不到官方文件"，
   而那会让尺子的 `exit 2` 变成常鸣的假警报；有了它，读数从"39 比 / 29 同 / 10 差异 / 1 定位不到"
   变成 **40 比（1 个按摘录）/ 30 同 / 10 差异 / 0 定位不到**，并且摘录核对自带一条变异自证
   （往窗口里插一行必须报差异，窗口行数 <10 直接判"截断了，不可信"）。

**没做什么，为什么**：`Command`（4 点）与 `IReactorKeyed`（4 点）这两个真缺口排在前面但**本批不做**——
前者要官方的 `RenderContext.UseCommand` 防抖钩子，后者要 `Dsl.AutoKey` 与 `WithKey<T,TKey>` 重载，
只把类型摆进同名命名空间是**空壳**：探针会转绿，行为却与官方分叉，而这正是这份文档要防的那种"读数变好但更不可信"。
下一批按实测仍排 `.Layout`（50 点 / 10898 行，等用户拍板）与属性注解族（`PropertyCategoryAttribute` 18 点）。

---

## B. 有意偏离（我们比官方**多**东西）

### B1. 事件闸门：官方 2 道，我们 4 道 【原文】

**官方只有两道**（`SelectionGate.cs:104-105`，紧接 A1 那段原文之后）：

> `RadioButtons` 走 `ControlledPropEntry.StaticTrampoline`（`PropEntry.cs:277`），
> 形状相同：**控件没挂上 → 返回；回声 → 吞；其余一律回调。**
> 没有"取消选中"这道，也没有"未就绪"这道。

**我们有四道**（`SelectionGate.cs:12-37`，枚举 `SelectionVerdict`）：

| 档 | 判据 | 这一发的作者是谁 |
|---|---|---|
| 判据零 `CancelTransient` | 事件参数 `AddedItems` 全为 null | `RadioButtons.cpp:431` 的 `OnChildUnchecked`，不是用户 |
| 判据一 `NotReady` | 控件还没进过可视树 | 对面 `m_blockSelecting` 仍是 true（`RadioButtons.h:91`），全是内部中间态 |
| 判据二 `Rebuilding` | items 正在整批替换 | `RadioButtons.cpp:518` 的 `UpdateItemsSource`，不是用户 |
| 判据三 `Echo` | 值等于我们刚写进去的那个 | 本次受控下发 |

### B2. 为什么多这两道：因为我们多一件事——**排队纠正** 【原文】

这一条是全部偏离的**根**，务必一起读。`SelectionGate.cs:114-119`：

> **我们多出来的两道，对应的是我们比官方多的那一件事：排队纠正。**
> 官方没有"纠正"这个动作，收敛完全靠下一轮渲染
> （`PropEntry.Update`：`current == nv` 就不写，否则 arm 后裸写）。
> 我们有 `ShouldRestoreAfterSuppress`，于是"取消选中"必须被拦住，
> 否则纠正会对着一次真实手势的中间态动手。

以及 `SelectionGate.cs:167-171` 补的代价对比：

> 官方版**没有这一道**：……代价是"点已选中项把控件打到 -1"这类情形
> 只能等下一次 state 变化才拉回，**state 不变就一直停着**；
> 我们不愿接受那个窗口，所以有这一道。

**所以这不是"我们多虑了"，是一个明确的取舍**：我们用"多两道闸 + 排队纠正"
换掉了"中间态可能永久停留"这个窗口。

### B3. 补发（deferred）机制 【推论】

未就绪期间被吞掉、但值不是受控目标的那一发，记下来等进树补发（本轮 alpha.8 的核心，
INV13/14/15，见 `docs/release-notes/alpha.8.md` §3–§4）。

> 🚧🚧 **【推论】——不是判据，别拿它去跟人争，也别拿它当修改依据。**
> 官方既然没有"未就绪"这道闸（B1 有原文），它自然也不需要一个"未就绪期间记下来的补发"。
> 但我没有官方源码直接说"官方没有补发"，**这是从 B1 推出来的**。
>
> 更要紧的是把两件事拆开：**补发机制本身是我们自己的设计**（有 alpha.8 的 19 条 contract
> 守着，是我们**主动选的**，见 B 类性质说明）；**"官方不做这件事"这半句才是推论**。
> 别因为推论那半句不可靠，就顺带否掉设计这半句——也别反过来。

### B4. `ReadyGate`：对齐的是 **WinUI 2 平台**，不是官方 Reactor 【原文·本地有副本】

这是 0 节那张表里最容易认错的一条。它对齐的**不是**官方 Reactor —— 官方 Reactor 跑在
WinUI 3 上，压根没有 `m_blockSelecting` 这回事。

**WinUI 2 源码**（`release/2.8`，本地副本 `tools/winui2-ref/`，摘录自 `ReadyGate.cs:11-17`）：

```
dev/RadioButtons/RadioButtons.h:91       bool m_blockSelecting{ true };
dev/RadioButtons/RadioButtons.cpp:358    if (!m_blockSelecting && !m_currentlySelecting && m_selectedIndex != index)
dev/RadioButtons/RadioButtons.cpp:118-138 OnRepeaterLoaded() 里才 m_blockSelecting = false，
                                          紧跟一次 UpdateSelectedIndex()/UpdateSelectedItem() 做自愈
```

**这段源码说了什么**（`ReadyGate.cs:20-24`）：RadioButtons 内部用 `ItemsRepeater` 渲染每一项。
在 repeater 触发 `Loaded` **之前**，控件拒不接受任何选中——`Select()` 第一行就被挡回来。
写给它的 `SelectedIndex` 会存进依赖属性，但内部选中态此刻还没真的生效。

**托管侧怎么对齐**（`ReadyGate.cs:26-28`）：那个私有 bool 看不见，但有一个等价的可观测量——
**控件自己的 `Loaded`**。控件 Loaded 时它的模板子树（含内部 repeater）已经就位，
WinUI 自己也正是在这一刻解禁。

**为什么这条比"过滤 -1"强**（`ReadyGate.cs:31-39`）：以前的实现是"看见 -1 就丢"，那是在猜。
翻了源码才知道 -1 只是中间态的**一种**，它的来源有三处（cpp:310-317 元素回收 / cpp:516-518
`UpdateItemsSource` 无条件先 `Select(-1)` / cpp:421-435 子项 Unchecked）；
反过来**真实用户操作也可能产生 -1**（清空选择）。按值过滤两头都会错，
**按"控件是否已就绪"过滤才是源码给的那个判据**。

---

## C. 欠账（想对齐但没做）

### C1. 订阅挂在 `Loaded` 上（6 处订阅 / 7 处退订）【事实·仓库内可自证】

> ⚠ **本条原来的结论"退订路径根本不存在"是错的，错在取证命令搜错了事件名。**
> 台账当时跑的是 `grep "Unloaded +="` → 0 命中，就当成"只进不退"。
> 但这个仓库的退订**一律走 `Loaded -=`**（订阅要的就是那一次 `Loaded`，
> 拿到就把自己的 handler 摘掉），`Unloaded` 从来不在方案里。
> **这正是本文件 §E 规矩 6 写的那个陷阱**：得数是 0 的时候先问是不是搜错了名字。
> 规矩写下来了，第一条违反它的就是我自己这条。

**逐站点配对情况**（行号会漂，复核请跑下面的命令，不要对行号）：

| 订阅点 | 退订点 | 状态 |
|---|---|---|
| `Internal/ReadyGate.cs` `control.Loaded += Handler` | 同文件 3 处 `Loaded -=`（handler 自摘 / `Settle` / `Forget`） | ✅ 成对 |
| `Internal/InputApplier.cs` `framework.Loaded += once` | 同文件 `framework.Loaded -= once` | ✅ 成对 |
| `Internal/Handlers.Overlays.cs`（两处） | 同文件两处 `control.Loaded -= loaded` | ✅ 成对 |
| `Internal/Handlers.Views.cs` | 同文件 `control.Loaded -= loaded` | ✅ 成对 |
| `Internal/Handlers.Virtual.cs` `scroll.Loaded += (_, _) => Refresh(scroll)` | **无** | ⚠ 唯一一处，见下 |

**一键复核**（正向、反向都要跑；只跑正向会把"别人替他退的"漏掉）：

```bash
cd /d/fluentapps/repos/test/ReactorForUWP
grep -rn "Loaded += " --include=*.cs Reactor.uwp/    # 当前 6
grep -rn "Loaded -= " --include=*.cs Reactor.uwp/    # 当前 7
grep -rn "Unloaded" --include=*.cs Reactor.uwp/      # 当前 0 —— 这不是欠账，是方案
```

**`Handlers.Virtual.cs` 那一处为什么现在不发作**：它在 `Mount` 里，而 `Mount` 每次
`new ScrollViewer`（Canvas 兜底路径），控件不池化、不复用，所以"重新挂载会挂第二遍"
这条最常见的失效模式在这里够不着；闭包捕获的是 `scroll` 自己，构成一个自引用环，
回收时整体一起走，`Unmount` 已经把 `States[control]` 摘掉。

**它成立的前提是"这个 ScrollViewer 永远是一次性的"** —— 将来若给虚拟化列表加
控件池 / 复用（官方 `microsoft-ui-reactor` 就有这套：`src/Reactor/Core/ElementPool.cs`
与 `PoolPolicy.cs`），这一处会立刻变成"一次滚动触发 N 次 `Refresh`"。
**所以它是排期项，不是免责项。**

**仍未对齐官方的是做法本身**，不是退订：官方完全不用 `Loaded`/`Unloaded` 管订阅，
它是**订阅一次 + 静态 trampoline + attached DP 存状态**（`docs/release-notes/alpha.8.md` §9）【转述】。
我们用 `Loaded` 是为了等模板套好（判据一的那一发就是这么来的），
这条差异属于 §D 的结构性选择，不在"补一行退订"就能收敛的范围里。


### C2. `EchoGuard` 与官方的差不在"计数器 vs 值比对"，而在少了"批量消音作用域" 【原文·本地有副本】

> ✅ **本条的前提已被原文推翻**（2026-10-15 复核）。原文现在本地可读，不必再靠转述：
> `D:\fluentapps\repos\test\microsoft-ui-reactor\src\Reactor\Core\ChangeEchoSuppressor.cs`（181 行）。
> 旧标题"官方已迁到值比对"是**错的**，错在把"加了一层"读成"换掉了"。

**官方**（逐条可核对，括号里是行号）：

1. 这个类型的自我描述仍是 **counter**（`:6` *"Per-control 'suppress next change event' **counter**"*），
   值比对臂是**后加的一层**，注释原话（`:106`）：
   *"the counter remains the mechanism everywhere else"* ——
   臂只用于 *"migrated single-value, exact-comparable, synchronous controlled round-trips"*。
   **不存在一个"迁移完成态"要我们追。**
2. 一共**三种**机制并存：计数器 `EchoSuppressCount`（`BeginSuppress` `:57` /
   `ShouldSuppress` `:68`，一发事件消耗一个 token）；**setter 作用域**
   `EchoSuppressScopeDepth`（`:89`，包 `ApplySetters`，**不消耗** token，因为引擎无法预判
   用户 `.Set(...)` 会写哪几个带值的 DP，见 `:86-88` §8.2）；值比对臂
   `PendingEchoMatch`（`ArmExpectedEcho` `:108`，是 `Func<object?, bool>` 谓词而不是"存的期望值"）。
3. **优先级与 strand 的处置写死了**（`:155-172`）：作用域/计数器**赢在臂之前**；
   它们触发时把还挂着的臂**无条件清掉**——注释给的正当理由是"这条臂属于同步回声控件，
   它自己的回声要么已经消费掉了、要么这是一发永不回声的空写，没有未来要漏；
   留着它，将来一发**读数恰好相等**的真实事件就会被吞"。
   这正是我们 §风险面（`alpha.8.md` §9）担心的那件事，官方选择的答案是"宁可清臂，不许 strand"。
4. 存储是 **attached DP（`ReactorAttached.StateProperty`）而不是 CWT**（`:41-47`），
   理由就是本仓库 alpha.9 打的那一类：WinRT 会把同一个原生 `DependencyObject` 交成
   **两个托管 RCW**（官方 issues #86 / #114），CWT 按 RCW 键存 token，
   事件那一侧跑在另一个包装上就查不到。
5. 延迟回声（deferred）的控件**不用**这条臂：`ControlledPropEntry` 自己带
   per-payload 的臂与 drain-on-match 语义（`:165-166` 注释）——与我们 B3 那条"补发"同族。

**我们**：`Expect` / `Consume`（`EchoGuard.cs:64` / `:149`）已经是**值比对 + 1 秒窗口**
（`:54` `WindowMs = 1000`，超窗作废，宁可多回调不可丢事件），比"纯计数器"离官方更远的那一半已经补齐。
第 4 条的 RCW 坑在 alpha.9 之后**按构造不成立**：两端都用订阅时捕获的 `control`
（实测 `Handlers.Basic.cs:127` 的 `Expect(control, …)` 与 `:143` 的 `Consume(control, …)`
是同一个局部变量），不再经 `sender` 查表。

> ⚠ **本条原来"真正剩下的欠账只有一条：没有批量消音作用域"这句话也是错的。**
> `EchoGuard.Silence`（`EchoGuard.cs:100`）**就是**官方第 2 条那个 setter 作用域，
> 而且三条特征都对得上：

| 官方 `EchoSuppressScopeDepth` | 我们的 `Silence` / `SilentWindow` |
|---|---|
| 深度计数，嵌套进出各加减 | `_silenced[control] + 1`（`:102`）/ `EndSilence` 减到 0 才 `Remove`（`:121-133`） |
| **不消耗** token | `Consume` 的窗内分支只 `return true`，不碰 `_pending`（`:151-153`） |
| 作用域**赢在臂之前** | 同一条顺序：先查 `_silenced`，再查 `_pending`（`Consume` 的两行先后） |
| 有计数可查 | `EchoStats.Silenced`（`:154` 自增，`:257` 定义，诊断串 `sealed=… silenced=…`） |

现用的地方有 **19 处**（`using (ValueEcho.Silence(control))` 这种形状，
`Handlers.Basic.cs` / `Handlers.Buttons.cs` / `Handlers.Controls.cs` / `Handlers.DateTime.cs` …；
下面那条命令的原始命中是 20，多出来的 1 处在 `EchoGuard.cs:87` 的用法示例**注释**里，
数的时候把它剔掉——数字对不上就先看命中的是哪一行，别直接抄 `wc -l`），
用途和官方那条注释讲的一样：写入侧**事先不知道会回读出什么值**（区间夹取、整批换 items），
一次 `Expect` 装不下两发。

**所以这条欠账要重新表述，剩下的差异只有两处，而且都不对称**：

1. **臂的处置方向相反。** 官方是"作用域/计数器触发 → **无条件清掉**还挂着的臂"
   （`:155-172`，宁可清臂不许 strand）；我们**保留登记**，等下一次事件或 TTL。
   但**这条差异在我们的链路里够不着官方担心的那个场景**，因为我们的每个 `Expect`
   站点后面都跟着同表的 `CancelIfUnconsumed`（契约里那条 `EveryRegistrationIsAnswered`
   就是守这一对的：登记之后 25 行内必须撤销；全仓库两个数现在都是 **30**），
   写完没回声就当场撤销登记——臂压根活不到"将来一发读数恰好相等的真实事件"。
   `Silence` 罩住的窗内更压根不会去查 `_pending`。
2. **作用域的粒度不同。** 官方的 scope 挂在**控件**的那份 state 上，一次罩住这个控件
   所有带值的 DP；我们的窗挂在**每张守卫表**上（`ValueEcho` / `TextEcho` / `CheckEcho` …），
   一个批里若同时写了两张表管的属性，就得开两个嵌套窗。形状不同，语义等价，
   **不必为此改表的结构**——真要合并，代价是所有 handler 的登记/摘除配对都要重写。

> 一键复核（原文与我们的三条特征，各自一条命令）：
> ```bash
> grep -n "counter remains\|EchoSuppressScopeDepth\|cleared unconditionally" \
>   /d/fluentapps/repos/test/microsoft-ui-reactor/src/Reactor/Core/ChangeEchoSuppressor.cs
> grep -n "_silenced\|Silenced++\|public SilentWindow Silence" Reactor.uwp/Internal/EchoGuard.cs
> grep -rn "using (.*\.Silence(" --include=*.cs Reactor.uwp/Internal | grep -vc "///"   # 当前 19
> ```

### C3. 同一个判据被手写三遍（**本轮已改**）；剩下的不齐是"额外层的覆盖度" 【事实·仓库内可自证】

> ⚠ **本条前两次都写偏了。**
> 第一版写成"NavigationView 不吞未就绪、另两个吞"——**方向对但太粗**，
> 而且取证时去 `Handlers.Shell.cs` 里 grep，那里压根没有 NavigationView，
> 拿到"0 处引用"差点当成结论（§E 规矩 6 的第一次翻车就是这里）。
> 第二版改成"事件侧只有回声一道、写入侧却用了 `ReadyGate`"——**这句到本轮为止也不成立了**：
> 事件侧两个 trampoline 各手写了一条 `Rebuilding` + `IsReady` 的链，
> 台账没抄下来，所以看代码的人会以为没有。真相见下。

**本轮改的是什么**：`NavigationView` 的 `SelectionChanged` / `ItemInvoked` 两个 trampoline
原来**各手写一遍**四道判据里的两道（重建中、未就绪），比 ComboBox / RadioButtons 少了
`Reason` 归因、少了 `ReadyStats.Suppressed` 计数，也没接 `ShouldRestoreAfterSuppress`。
现在两处都改成调同一个纯函数 `SelectionGate.Decide(...)` → `SelectionGate.Suppress(verdict)`
→ 记日志 + `return`。**判错的概率本来就不高，代价在演进时三份会各自漂**——
这正是 §B 那类"我们比官方多的东西"最容易烂掉的地方。

**现在的全景（六件套在 `Reactor.uwp/Internal/` 里的落点数）**：

| 判据 | 落点数 | 说明 |
|---|---|---|
| `SelectionGate.Decide(` | **8** | 事件侧"该不该放行"的唯一出处 |
| `SelectionGate.Suppress(` | **8** | 与上一行一一对上（8 处闸门块） |
| `SelectionGate.Reason(` | **8** | 每一处吞掉都有归因，不再有"吞了不知道为什么" |
| `SelectionGate.ShouldExpectEcho(` | 7 | 写入侧登记回声期望 |
| `SelectionGate.ShouldRestoreAfterSuppress(` | 6 | **吞掉后排除纠正** —— NavigationView 两处没有 |
| `ShouldDeferNotReady(` / `ShouldFlushDeferred(` | 2 / 2 | **未就绪补发** —— 只有 ComboBox / RadioButtons |

**一键复核**（正向 + 反向 + 计数三个方向都要跑）：

```bash
cd /d/fluentapps/repos/test/ReactorForUWP
# 判据落点数（应得 8 / 8 / 8 / 7 / 6 / 2 / 2）
grep -rhoP "SelectionGate\.\w+(?=\()" --include=*.cs Reactor.uwp/Internal/ | sort | uniq -c
# 反向：手写链有没有长回来（必须为空）
grep -rn "if (!ReadyGate.IsReady(" --include=*.cs Reactor.uwp/Internal/
# 正向：NavigationView 的闸门到底在哪（不在 Handlers.Shell.cs）
grep -n "class NavigationViewHandler" Reactor.uwp/Internal/Handlers.Controls.cs
grep -c "NavigationView" Reactor.uwp/Internal/Handlers.Shell.cs   # 当前 0
```

> **这条的教训仍然是方法论级的**：得数是 0 的时候，先问"我是不是搜错地方了"，
> 再问"结论是不是成立"。同一轮里我又踩了一次第二次——复核 emoji 时用 `bash grep`
> 返回空，一度以为编辑没生效，实际是 Git Bash 对 emoji 匹配失效（见 §E 规矩 6）。

**契约上锁**：新增 **第二十五道**（`EchoContractTests.GateJudgedFromOneSource`），
三条形状判据：① 分支行里不许出现 `ReadyGate.IsReady(` / `Rebuilding.TryGetValue(`
（只能当实参）；② 每个 `Decide` 调用必须看得见那两问——真查询，或**写明了的**具名豁免
`isReady: true`（`Handlers.Selectors.cs` 用这条：泛型 `Selector` 没有模板闸门，
"未就绪"在那儿不是可问的问题；把位置实参悄悄换成裸 `true` 就是摘掉这一问，报）；
③ 每个 `if (SelectionGate.Suppress(v))` 上方 25 行内必须有 `v = SelectionGate.Decide(`，
且按文件"判据数 == 闸门块数"配对。
变异自证：8 处站点 × 4 个方向（就绪格换 `true`、重建格换 `false`、闸门行换成手写 `if`、
`Decide` 换成手拼枚举）**全部必须多报违约**，而第二十道（只问闸门退没退）**全程无反应**——
这两条的分工就是"拦没拦"与"依据谁判"。

**真正还没对齐的部分**（本轮没动，因为动它要先有真机证据）：
`NavigationView` 的闸门**没有排队纠正**（`ShouldRestoreAfterSuppress` 那一层），
也**没有未就绪补发**（`ShouldDeferNotReady` / `ShouldFlushDeferred` 那一层）。
这两层是我们比官方多的（官方靠下一轮渲染收敛，`PropEntry.Update`；见 `SelectionGate.cs`
里那两段"官方没有这一道"的注释），所以缺它们**不等于偏离官方**，
而是**我们自家五张受控选中表之间的覆盖度不齐**。会不会因此在 NavigationView 上
复现"点已选中项后停在无选中"那一类症状，**未取证**——它需要真机
（VS 里 Ctrl+Shift+B 跑示例，看切页与回退栈手感），控制台契约测碰不到 `Windows.UI.Xaml`。

> 排查提示：想找 NavigationView 的闸门逻辑，去 `Handlers.Controls.cs`（不是
> `Handlers.Shell.cs`）。`Handlers.Shell.cs` 与 NavigationView 无关。

### C4. 面包屑「整条不见」——独立问题，不在本族 【原文·已排除一个方向】

用户报过两次（最早 alpha.6，本轮"撤掉探针"后又报一次）。
**别当成"设置项修好了就顺带好了"**，两者不在同一条链上。

**已排除的方向**：alpha.6 的"每次下发都换全新数据源引用"修法**按源码是对的，不要再动 `ApplyItems`**。
依据 `tools/winui2-ref/dev/Breadcrumb/BreadcrumbBar.cpp`：

- `UpdateItemsRepeaterItemsSource()`（cpp:142）读的是 `ItemsSource()` **依赖属性**（永远最新值），
  只有"把 feeder 交给 repeater"那一步（cpp:151）要求 repeater 已存在；
- `OnApplyTemplate()` 末行（cpp:73）与 repeater 自己的 `Loaded`（cpp:96 → cpp:163）**都会**
  按当前 `ItemsSource()` 重建。

所以"每次 new 一个载体"这个写法确实让时机变得无关，`Handlers.Template.cs:402` 那句
"这里不需要 Loaded 兜底"经源码核对**站得住**。真机上仍不显示，**病因在别处**。

剩下三个候选（都未验证）：① 条目渲染了但容器尺寸为 0；② `ItemTemplate` 没解析出来
（`TitleTextBlockStyle`）；③ 模板压根没应用。

---

## D. 结构天花板

**官方 Reactor 是 WinUI 3，我们是 UWP + WinUI 2。** 这不只是版本号差异，是**双层**：

- `NavigationView` 来自 WinUI 2（`Microsoft.UI.Xaml.Controls`）
- `Frame` 来自系统 XAML（`Windows.UI.Xaml.Controls`）

所以「与官方对齐」永远隔着一层平台差：**到不了 100%**。
评估任何一条差异时，先问一句"这条差异的平台根源是什么"，再决定要不要追。

### D.1 为什么不能"把 WinUI 3 编一个 UWP 版"来消除这层天花板

这个念头值得写下来，因为它看起来是根治办法、实际是最大的弯路。本地 `microsoft-ui-xaml`（`main`）实测：

- **`dxaml/` 是 1,053,248 行 C++（4,110 个文件）。** 我们要对齐的那些行为
  （回声抑制、闸门、补发）全在官方 Reactor 的 **19.5 万行 C#** 里，
  跟这 100 万行 C++ 没关系——重编引擎换不来任何一条对齐。
- **WinUI 3 的引擎是自带 XAML 引擎 + Win32 宿主。** `DesktopWindowXamlSource` 出现在 34 个文件、
  `HWND` 53 个、`DComposition` 14 个、`CoreMessaging` 5 个。
- **UWP 那条宿主路径在源码层面已经没了。** `microsoft.ui.xaml.coretypes2.idl:836`：
  `CoreWindow` 属性被标 `[deprecated("The CoreWindow property is deprecated and always returns null")]`。
  在 UWP 里控件树根由**系统的 XAML 类型服务器**创建，只能往上叠控件（WinUI 2 干的就是这事），
  不能把根换成另一个引擎。
- **这条路走完的终点就是 WinUI 2。** 把 WinUI 3 引擎重新实现成"宿主在系统 XAML 上"，
  得到的东西正是 `Microsoft.UI.Xaml` 2.x——我们已经跑在上面，且已经对齐到它的 C++ 源码
  （`tools/winui2-ref/` + `docs/winui2-source-notes.md`）。
- 反过来做才成立：想要"零平台差的官方对齐"，代价是**把框架迁到 WinUI 3**（另出一个 TFM），
  而不是把平台迁到框架。但官方 `src` 里 `grep "WinUI2\|WINDOWS_UWP\|#if UWP"` **返回 0 个文件**，
  没有一条条件编译可复用——那条路等于把 9 万行框架重写一遍，且从此维护一个 fork。

**结论：这层天花板只能"认"，不能"编"。** 能做的是把差异逐条定位到"是引擎差还是 API 差"，
前者放弃、后者照抄——§A～§C 干的就是这件事。

---

## E. 维护这份文档的规矩

1. **改任何一条之前，先看它的可信度标。**【转述】和【推论】在动手前必须去官方仓库复核，
   别拿前人（或我）的一句话当判据。**本地已有副本**（见 §0），复核成本从"上网考古"降到
   "一条 `rg` 打在 `microsoft-ui-reactor/src`"，所以上面那些标**没有理由继续留着**——
   读到一条【转述】就等于读到一条待办，顺手升上去。
2. **补录新条目时，必须同时给"官方怎么做"和"我们怎么做"的两侧摘录。**
   只写一句"与官方不同"的条目等于没写——后人还得去考古，这份文档就白做了。
3. **【原文】级的条目，要连官方源码片段一起抄进来。**
   写进本表的【原文】条目共 **7 条**（已数过，按标题级计）：
   A1、A4、B1、B2、B4、C2、C4。它们最值钱，因为**不依赖记忆**。
   <br>⚠ **但别把这个 7 当成"仓库里【原文】素材的总量"**——它只数了**写进本表的**。
   仓库里还有 `Handlers.Template.cs:375-381`（抄 `BreadcrumbBar.cpp:163-175`）、
   `docs/winui2-source-notes.md` 一千多行笔记等更多【原文】素材没被本表收录。
   **7 是本表的覆盖面，不是仓库的素材量。**
4. **什么时候该删一条**：对齐了就移到 A 类并注明版本；官方改了就更新两侧摘录，别只改结论。
5. **能给"一键复核命令"的，优先给命令，其次才是摘录。**
   摘录会**静默漂移**（源码改了，文档悄悄变旧，没人知道）；命令跑一下就知道过没过期。
   所以【事实·自证】类条目一律附命令（C1、C3 已这么做）。
   行号 < 标识符 < 命令，按稳定性排序，复核时挑最稳的那个。
6. **得数为 0 的时候，先怀疑自己搜错了地方——包括"搜错工具"。**
   本轮 C3 栽在前者：在错的文件里 grep 到"0 处引用"，差点当成结论。
   随后又栽在后者：改完文档用 `bash grep "🚧"` 复核，**返回空**，
   一度以为编辑没生效——实际是 Git Bash 对 emoji 的匹配失效，用 ripgrep 一搜全在。
   **同一个"0 不等于没有"的坑，一轮里踩了两次，只是第二次换成了工具层。**
   参见 C3 那条的一键复核块——它特意给了**正、反两个方向**；
   搜非 ASCII 字符时直接用 ripgrep，别用 `grep`。

---

## F. 一句话总账

| 类 | 条数 | 性质 |
|---|---|---|
| A 已对齐 | 8（Core 形状、写入三档、回调取值、回声抑制的存在、NavigationView 的选中身份、`Data` 分节整族原样搬、`Core` 数据族整族原样搬、`ElementRef`/`.Hooks` 族原样搬） | 稳定；**但 A6、A7、A8 都有边界**：A6 那 13 个文件里 2 个只编不跑（渲染侧）；A7 的 `InfiniteResource<T>` 对外只有**编译面**，驱动它的那个 hook 还没搬，92 条断言是靠测试台架替 hook 跑的；A8 的四件事（挂载写槽 / 卸载清零 / 换绑清旧 / DEBUG 类型断言）**运行时行为一条都没测过**——无头面引不到 `Windows.UI.Xaml` 也造不出 `FrameworkElement`，只能源码级哨兵 + 真机验。**三条都别把"逐行相同"读成"行为全验过"** |
| B 有意偏离 | 4（多两道闸、排队纠正、补发、ReadyGate） | **有取舍依据，不要盲目"对齐回去"** |
| C 欠账 | 4（虚拟化路径那一处 `Loaded` 没退订、回声作用域的粒度与清臂方向、受控选中五张表额外层覆盖不齐、面包屑病因未明） | 可排期；**C1、C2、C3 三条的原表述都在本轮复核中被推翻并改写，动手前先读条首的 ⚠** |
| D 天花板 | 1（WinUI 3 vs UWP+WinUI 2 双层） | 不可消除 |

**B 类是"我们主动选的"，C 类是"我们欠的"。** 这两件事的处理方式完全不同：
动 B 之前要重新论证那个取舍；动 C 只需要排期。混在一起会做出错误的决定。

### F.1 这份文档本身有多可信（横向切片）

上面四类是按**性质**切的，下面按**可信度**再切一刀——两个维度正交，
别用"条数不少"推出"内容可靠"：

| 可信度 | 条数 | 条目 |
|---|---|---|
| 【原文】 | 8 | A1、A4、A5、B1、B2、B4、C2、C4 |
| 【事实·自证】 | 5 | C1、C3、A6、A7、A8（都附复核命令；A6/A7/A8 的"出处"就是 `port_diff.sh` 与无头套件，不是某篇官方文档） |
| 【转述】 | 2 | A2、A3 |
| 【推论】 | 1 | B3 |

**可直接当判据的只有前两类（13/16）**，后 3 条读的时候要带着 🚧。
本轮实测：揪出的 4 处不准全在当时的后 4 条所在的区域，前 8 条零修订；
其中 C2 在复核后升到了【原文】（补了 `ChangeEchoSuppressor.cs` 的 `:6`、`:41-47`、
`:89`、`:106`、`:108`、`:155-172` 逐行摘录），剩下的 A2、A3、B3 仍未见过官方原文。

> ⚠ **同一天的后一批复核，把这张表自己的结论也推翻了，要点记在这里**：
> 又被揪出 3 处不准——C1 的"退订路径根本不存在"、C2 的"没有批量消音作用域"、
> C3 的"事件侧只有回声一道"，**三条全在【事实·自证】和【原文】这两类里**，
> 也就是"可信度最高"的那 9 条里（A5 是本批新立的，不进这 9 条）。
> 病因不是素材不可信，是**取证命令本身用错了**：C1 搜 `Unloaded +=` 而退订写的是 `Loaded -=`；
> C2、C3 是**代码变了、文档没跟着变**（`Silence` 和第二十五道之前不存在）。
> 所以这条表的可信度切片只回答"这句话有没有出处"，**不回答"出处现在还在不在"**——
> 后者只有 §E 规矩 5 那种"附一条能跑的命令"能兜住，而命令也得真的跑过才行。
>
> 本批又踩到同一条坑的第三种形态：`docs/parity/api-gap.md` §8 里那句
> "唯一的真空隙就是 **§5 里点过的**那条"，**§5 从头到尾没提过 `Tag`**（它讲 `*Data`/`*Element`）。
> 一句话引用的落点也要跟着改判走——改的时候顺手把 §8 的 8 处行号（`Handlers.Controls.cs` 6 处
> + `Handlers.Shell.cs` 2 处）全 `sed -n 'Np'` 复核了一遍，都对得上。

