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

   > **进度指针（2026-10，W3.2）：这一条已经清账。** 16 个名字全在元素面上了，
   > 另加官方那两条 internal 的带转场通道（`OnSelectedTagChangedWithTransition` /
   > `OnSettingsSelectedWithTransition`）与 22 条 fluent + `WithNavigation`。
   > 逐条落点见 `docs/parity/api-gap.md` §24.1，成员面名单（官方 33 属性 + 我们 36、
   > 多的那 3 条不算对齐）见 §24.2；本机验不了的那几档见 §24.12。

3. **四个类型/签名不一致**，每一条都是破坏性改动，还没动：`OnItemInvoked`
   我们是 `Action<int>?`（官方 `Action<string?>`）、`PaneDisplayMode` 我们用自建
   `NavPaneDisplayMode` 且默认 `Left`（官方用平台枚举且默认 `Auto`）、`Header`
   我们是 `string?`（官方 `Element?`）、记录构造子我们把 `Content` 排在 `MenuItems`
   前（官方相反）。前两条已经用**并存重载**顶住了调用点迁移
   （`Factories.New.cs` 的 `NavigationView(NavigationViewItemData[], Element?)`），
   位置参数那一条顶不住，只能翻形参顺序。

   > **进度指针（2026-10，W3.2）：四条全翻正了。** `OnItemInvoked` 是
   > `Action<string?>`（身份，设置项报 `SettingsTag`），下标那档另开一条
   > `OnItemInvokedIndex`；`PaneDisplayMode` / `IsBackButtonVisible` 等四个枚举
   > **删掉自建镜像、改用平台类型**，默认值现读 2.8.7 winmd 的
   > `[MUXPropertyDefaultValue]` 订成 `Auto`；`Header` 是 `Element?`，字符串只在
   > 工厂里经 `Factories.HeaderText` 这一处转换；构造子形参顺序改成
   > `(MenuItems, Content)`，测试壳与两个打包示例的调用点跟着 retyped。
   > 代价在 `docs/parity/api-gap.md` §24.11：四个示例文件被跟着 retyped，**全部是"删掉自建枚举
   > 镜像"逼出来的**（`NavPaneDisplayMode` / `NavBackButtonVisible` 换成平台枚举，
   > Gallery 的 `NavigationViewBasic.cs` / `ListsPage.cs` / `SampleShell.cs` 加 `Template/MainPage.cs`），
   > 加上 `NavigationViewBasic.cs` 里那段"面板开合刻意非受控"的说明改写成"有回执通道了、
   > 本页仍刻意不管"。而 `Template/MainPage.cs` 按**已发布的 alpha.11** 编译必报 2 条 `CS1503`
   > （`:260` 参数 3、`:266` 参数 7）——包里还是镜像枚举，示例已经换成平台枚举，
   > 所以**这一族的调用点 retyped 与下一个包发布是耦合的**；引工作树库编译则 0 警告 0 错误。
   > 隔离编译配方本轮补的三条（`-p:Platform=x64`、换引用必须 `rm -rf obj bin` 再离线 restore、
   > 整行替换路径）也在 §24.11。

> 这一族的形状判据钉在**第二十六道**（`tests/Reactor.Core.Tests/EchoContractTests.cs`）：
> 控件 `Tag` 只许写 `NavIdentity.Key(`、落点只有一处 `NavIdentity.Resolve(`、
> 回声判定只有一处 `SelectionEcho.Consume(`（放行之后各条出口共用同一次判定）、
> 出口记号一个不许少——W3.2 之后是**六个**：下标通道、设置项那一发的 `null` 上报、
> 身份的两条通道（公开那条用 `is { }` 记号把优先序也钉住）、设置项的两条通道，
> 序号不许取自顶层 `MenuItems`（`MenuItems.IndexOf` / `MenuItems[` 一律报警，
> 反查恒为 -1 的那种失真就是这么漏掉的）；八种坏法各有合成样本自证它不聋，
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

读数（2026-10-17，本批快照）：本批 **13 个文件归一化后逐行相同、0 行实质差异**；全仓库带移植头的
文件一路是 33 个里 25 同 / 36 个里 28 同 / 40 个里 30 同（§A8，含 1 个按「摘录」核对的窗口）/
**50 个里 40 同、10 个有实质差异、0 个定位不到**（§A9：Yoga 那 10 份全落在"同"里，一批没新增欠账）。
那 10 个差异文件都在 `Core` / `Hooks` / `Input`，逐个核到头注释后分成两类：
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

> **【第四批复核，2026-10-17】** 探针改成**按官方 sample 项目分组编译**之后（由来见 §A9 那条"方法体被吞"），
> 这一族 CS0305 的读数**归零**——"跨项目全局 using 泄漏"这个定性被口径变更本身证实了一次。
> 同项目内部的泄漏仍然可能存在，所以那条读数纪律不作废，只是适用范围从"全语料"缩到"单组"。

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
下一批按实测仍排 `.Layout`（这一节真值 5449 行，不是账上的 10898，见 §A9 的尺子修正）与属性注解族（`PropertyCategoryAttribute` 18 点）。

### A9. 第四批：原样搬官方 Yoga 引擎，并第一次拿到**外部行为预言**（顺带查出三处尺子在说谎） 【事实·仓库内可自证】

**搬了什么**：`src/Reactor/Yoga/` 里 10 个纯 BCL 文件（官方 4,471 行，落进 `Reactor.uwp/Yoga/` 后 4,573 行）
，命名空间照旧 `Microsoft.UI.Reactor.Layout`。逐文件核对用 `diff --strip-trailing-cr`（**必须带这个开关**：
官方那 10 份是 CRLF、我们仓库是 LF，不带就会报"整份文件全不一样"，人肉对拷时容易被这个假象骗一次）：
每份只有两处插入——8 行移植头 + 2 行 `using`（`System` / `System.Collections.Generic`，我们工程不开
`ImplicitUsings`，这是唯一能让它编过的改动），**正文一行没动、没删、没重排**（10 × 10 = 100 行，
另 2 行是插入 `using` 时补的空行）。`port_diff.sh` 因此从 40 比涨到 **50 比 / 40 同 / 10 差异 / 0 定位不到**，
新增的 10 条核对全部落在"同"里。〔**这行的"0 定位不到"后来被 `e53cb86` 打破过，本批修脚本时翻出来的**——
现行读数 **52 比 / 40 同 / 12 差异 / 0 定位不到（退出码 0）**，来龙去脉见 §A13 末。〕

**唯一没搬的是 `FlexPanel.cs`（官方 978 行）**：它不是纯 BCL——`public partial class FlexPanel : Panel`，
持三处平台面：`Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent`（第 292 行，UWP 换成
`Windows.UI.Xaml.Media.VisualTreeHelper` 就有）、`el is Microsoft.UI.Xaml.Controls.ScrollView`（第 951–952 行，
**UWP 根本没有 `ScrollView` 这个控件**，WinUI 2 只有 `ScrollViewer`，官方那句双判得降级成单判）、
`Unloaded += OnUnloaded`（第 66 行）。这三处留给逐条平台核对（口径同 §A7 那张"实测出来的适配表"：
先让官方那句原样编一次、看 CS 编号，再决定怎么写），不在这里顺手改——
**顺手改就会丢掉"官方原样"这条性质，而它正是下面那 632 条外部预言的前提。**

**第一次拿到外部行为预言**：此前所有绿都是自己写的断言，只能证明"我们跟自己一致"。
这一批把官方 `tests/Reactor.Tests/` 的 Yoga 测试原样跑在我们搬过来的代码上：
27 份文件（26 份 `YogaGenerated/*.cs` + `YogaEdgeCaseTests.cs`，共 34,900 行）、678 个 `[Fact]`，
其中 46 个是官方自己标的 `Skip = "Skipped in upstream Yoga (GTEST_SKIP)"`。
`YogaGenerated/` 那批是官方从 Meta 上游 yoga 的 C++ 测试逐条生成的，**期望值不经我们手**。

| 落地用的三个文件 | 干什么 | 为什么是这个写法 |
|---|---|---|
| `tests/Reactor.Core.Tests/XunitShim.cs`（213 行） | 声明 `[Fact]` / `[Fact(Skip=…)]` / `Assert.*` 那一小圈 | 只声明、不引包：无头面"零 NuGet 依赖"这条性质不能为一套测试破掉 |
| `tests/Reactor.Core.Tests/YogaOracleTests.cs`（159 行） | 反射跑：按**命名空间前缀**认宿主类，逐个 `[Fact]` 方法 invoke | 不写死类名——官方往 `YogaGenerated/` 加文件时这里不用改；官方标 Skip 的按跳过处理，不算通过也不算失败 |
| `tests/Reactor.Core.Tests/OfficialCorpusUsings.cs`（16 行） | 两条 `global using`（`System`、`System.Collections.Generic`） | 语料是 `Compile Include` 官方克隆的文件、不是拷进来；官方 test 工程开着 `ImplicitUsings` 而我们关着，缺的 using **只能由本工程补**——写进官方文件就变成"我们改过预言"，那这批绿就不值钱了 |

链进无头面的是 `Reactor.uwp/Yoga/*.cs`（`Compile Include` + `Link`），**不是官方那 10 份**：
测的必须是我们要交付的那份代码；而 `YogaNode` / `YogaConfig` 是 `internal`，只有"同一程序集"这条路能看到它们
（与 Data 分节、Core 数据族用的是同一套做法）。

实测读数：`dotnet run --project tests/Reactor.Core.Tests` → 发现 `[Fact]` **678** 个（下限写死 600，
官方加测试时照常绿）、执行 **632** 条全过、**46** 条随官方跳过、宿主类 **27** 个。
Yoga 这一节 **635 项**（632 条官方预言 + 3 条哨兵），无头套件 1086 → **1722**（+636），失败 0；
库 Release 0 警告 0 错误。

**这一批真正的产出是三处尺子在说谎**（比"搬了 4,471 行"值钱）：

1. **`section_anatomy.sh` 的「官方行数」整列是 2× 真值。** `wc -l a.cs b.cs …` 除了每文件行数还会多打一行
   `total`，脚本把这行也当一个文件加进去了 → 24 个分节**全部**翻倍。修法是把 `$2 ~ /total/` 那行滤掉再求和。
   本节主角 `.Layout`：**10,898 → 5,449**。这条不是难看数字的问题：第五把尺子就是拿行数分"点"与"面"的，
   翻倍会把"该搬 5,449 行的一块"说成"10,898 行的大工程"，排期口径跟着错。账本里引用过这列的地方已全部更正
   （`docs/parity/api-gap.md` §11 的修正块 + §15）。
2. **探针之前对整个方法体层是瞎的。** Roslyn 在同一次编译里只要见到一个打在类型声明上的未解析名字
   （基类 / 接口列表上的 CS0246、CS0234），就**跳过整批方法体的绑定**：CS0103 / CS1061 / CS0117 / CS7036 /
   CS0144 / CS0411 / CS8130 / CS1955 一条都不报。最小复现（做在探针工程里，跑完就删）：加一句
   `sealed class Base14 : NoSuchBase;`，另一个干净文件里 `FlexColumn(NoSuchSymbolAtAll())` 的两条 CS0103
   立刻消失；删掉那句，两条立刻回来。354 个文件挤一个编译单元时，这一族系统性隐身。
   修法：按官方 sample 的项目目录**分组编译**（34 组、每组一次；入口文件按 CS8802 规则**每组**各留一个——
   旧口径全语料只留一个，那 25 个入口文件根本没进过编译，所以旧读数的分母只有 329），并加**吞报审计**
   （声明级码与 body 级码分族计数，报"自身带声明级错误、因此自己的方法体读不到"的文件数；
   声明级 >0 而 body 级 =0 时向 stderr 报警）。
3. **同一条卡点会被记到错误的桶里。** 分桶判据问的第一句是"官方 `src/<项目>` 里声明过这个 name 没有"，
   而声明集合只抽**类型名与命名空间**。后果：官方 `Factories.FlexColumn` 是
   `public static FlexElement FlexColumn(params Element?[])`（`src/Reactor/Elements/Dsl.cs:688`），
   语料响的是 CS0103，类型集合里查不到 → `FlexColumn` / `FlexRow` / `SubHeading` / `UseWindowSize` 这一族
   一路掉进 external（"示例引的第三方包"），队列于是会说"这事不归我们"。
   第一版修法（把成员名无条件并进同一个集合）**更坏**：`Button` 既是官方工厂方法名、也是语料里 CS0246
   报的那个名字（要的是改 `using`，不是补类型），无条件并就把 `Button` / `Brush` / `Grid` / `ListBox` /
   `TextBlock` / `TextBox` / `TreeNode` 全记成了"补 API"。最终口径是**两套集合 + 一道闸门**：
   类型名与命名空间对任何码型都采纳；成员名只在这个名字确实由**成员级诊断**（CS0103 / CS1061 / CS0117 / CS1501）
   报出来时才用。B→C 实测挪动了 10 个名字、36 个点：`FlexColumn`(1)、`FlexRow`(1)、`ScrollView`(5)、
   `SubHeading`(12)、`UseWindow`(1)、`UseWindowPosition`(1)、`UseWindowSize`(1) 从 external 进来（22 点），
   `Caption`(7)、`Heading`(6)、`TitleBar`(1) 从 writestyle 进来（14 点），合计 +36 ⇒ real 93→129；
   名字 +10 ⇒ 33→43。**等式两边都对得上，这条判据改动才算数。**

**探针口径的三段读数**（三段都在同一棵树上跑过；口径不同，中间不能当"进度"读）：

| 读数 | A：一次编译、只抽类型名（旧） | B：分组编译、只抽类型名 | C：分组编译 + 成员名闸门（现行） |
|---|---|---|---|
| 语料文件（真编进去） | 329 | **354** | **354** |
| 编译零错误的文件 | 178 | **207** | **207** |
| 只卡形状码 ⇒ **搬得动** | —（旧口径没分） | 3 ⇒ **210**（59%） | 3 ⇒ **210**（59%） |
| 去重错误 / 独立卡点 | 637 / 566 | **679 / 607** | **679 / 607** |
| 声明级 / body 级错误 | 637 / **0**（637 条**全是**声明级：方法体一条都没被绑定过） | 622 / **51** | 622 / **51** |
| 自身吞掉方法体的文件 | — | **144**（body 层读数是下界） | **144** |
| real 桶 | 115 点 / 19 名 | 93 点 / 33 名 | **129 点 / 43 名** |
| writestyle / external | 165 / 64 | 188 / 90 | **174 / 68** |

A→B 那格 real 从 115 掉到 93 要拆开读，不能当"缺口变少"：**掉的 50 点是
`Microsoft.UI.Reactor.Layout` 这一整根独木桥**（Yoga 落地后 `.Layout` 命名空间立住了，官方那 50 个调用点
不再响 CS0234），B 里新增的 28 点来自 15 个此前根本读不到的 body 层名字。核过等式：
19 − 1 + 15 = 33 个名字、115 − 50 + 28 = 93 点，且 18 个同名条目的点数一个都没变。
**"零错误 207"与"搬得动 210"是两个数**：探针工程刻意是 `Library`（不打包、不运行），带顶层语句的官方入口
必然响 CS8805、样本里的指针必然响 CS0227，这些是探针形状问题不是 API 缺失——单列成"只卡形状码"，
既不能并进缺口也不能并进绿灯（两边都实测错过，见 `migration-blockers.md` 边界 7）。

**"没编"与"全绿"长得一模一样，这条也被实测了一次**：我在探针 csproj 的 XML 注释里写了开关名
`--split`，注释不许含连续两个减号 → MSB4025 整个工程加载失败 → 探针平静地报"354 个文件，零错误"。
现在工程里有一条 `<Message Importance="high" Text="PROBE-COMPILE-COUNT @(ProbeFile-&gt;Count())" />`，
脚本按组核对它等于该组清单行数（不等就 `exit 1`），并对日志里任何 `error MSB` 直接判致命、不出读数。
两条配套实测细节：`Importance=high` 在 `-v:q` 下会被一起吞掉（要 `-v:m`）；
计数必须用 `@(ProbeFile)` 而不是 `@(Compile)`（SDK 的 GenerateAssemblyInfo 也往 Compile 里塞一个 obj 下的
`AssemblyInfo.cs`，按 Compile 数永远多 1）。

**没做什么，为什么**：① `FlexPanel.cs` 与 `FlexElement` / `FlexAttached` / `.Flex` 修饰符这一族**本批不做**——
官方的 flex 元素层**不是整层生成**——这一句在本批收尾时又核了一遍，口径要改准：
`src/Reactor/Core/Element.cs:4577` 的 `public partial record FlexElement(Element[] Children) : Element`
是**手写**的（9 个 init 属性 + `ApplyFlexChildAttached` + 一句 `private static partial Customize(...)` 的手写实现都在源码里），
只有三个 attribute（`[GenerateReactorDescriptor(typeof(Layout.FlexPanel))]` / `[WrapPanelChildren(PerChild = "ApplyFlexChildAttached")]` /
`[WrapManual("FlexPadding")]`）展开出来的 descriptor 是 `Reactor.Wrappers.Generator`（2,787 行，**源码也在仓库里**）产的。
我们没有那套 generator，所以这一层能做到的是**除 descriptor 展开以外逐行相同**（手写的声明与 attached 逻辑原样搬，
descriptor 用我们自己的手写链替），而不是整层"只能码面对齐"；
把它摆进同名命名空间会变成空壳，探针转绿而行为分叉，正是这份文档要防的那种"读数变好但更不可信"。
② `Command`（6 点）与 `IReactorKeyed`（6 点）继续不做，理由同 §A8。
③ 属性注解族（`PropertyCategoryAttribute` 18 + `PropertyDescriptionAttribute` 8 +
`PropertyDisplayNameAttribute` 5 + `PropertyOrderAttribute` 4 + `PropertyReadOnlyAttribute` 3 +
`PropertyHiddenAttribute` 1 = **39 点 / 6 个名字**）现在**是被 `dfb1364` 只贴声明关掉的**——
探针读数没了，但那是假闭环**：`Reactor.uwp/Core/PropertyAttributes.cs` 自己的注释就写着
"UWP 侧没有 PropertyGrid 消费方……运行时不生效"，而官方读这些特性的唯一一处是运行时反射
（`src/Reactor/Controls/PropertyGrid/ReflectionTypeMetadataProvider.cs`，为 PropertyGrid 服务），
我们仓里没有 PropertyGrid / `TypeRegistry`。⇒ 已按 §C5 记账，不再当"补上了"。
④ 顺带更正一条口径混用（2026-10-18）：这一节原来写"下一批按实测排：`.Layout` 的 flex 元素层与
`FlexPanel`（real 里 `ScrollView` 5 点、`AspectRatioBasis` 2 点、`SubHeading` / `Caption` /
`Heading` 这 25 点文本工厂是它顺带顶出来的）"——**这五个名字在 real 桶里一次都没出现**
（`docs/parity/migration-blockers.md` 全文 grep 为 0），那组数字来自另一把尺子
`docs/parity/api-gap.md:759-763`。两把尺子读数互借是这个文档的老毛病，见 §E。
**§A9 当时**的 real 队列就是那张 21 名的表（⚠ **不是现行数**——此后 `Panel` / `Symbol` /
`UserControl` 三个名字被查出是错桶（它们是写法层，别名表已覆盖，见 §A13 与 api-gap §18.5），
`RichTextParagraph` 由 §A14 关闭，`Header`重载 / `Icon` / `ImageElement.AccessibilityHidden`
由本节 §A15 关闭，`BorderElement.RequestedTheme` / `StackElement.RequestedTheme` /
`StackElement.WithContextFlyout` / `TextBlockElement.LiveRegion` 由 §A16 关闭；
现行是 **33 点 / 22 名**（有效队列扣掉改判出局的 `Page` = 30 点 / 21 名），
全列见 `docs/parity/compatibility-roadmap.md` §0
与 `docs/parity/api-gap.md` §19.1 / §20.1，本段只留作"当时看到的是什么样"）：
`Page` 3、`Reconciler` 2、`RichTextParagraph` 2、`WindowSpec` 2，
其余 1 名的 `Animations` / `CommandHost` / `Header (重载)` / `MenuItems` / `MenuFlyoutItemBase` /
`ValidationRuleDsl` / `ValidationVisualizerDsl` / `Diagnostics` / `Panel` / `RenderEachTime` /
`WithContextFlyout` / `WithNavigation`×2 / `UseReducedMotion` / `UseWindow` / `UseWindowPosition` /
`UseWindowSize`。FlexPanel（#15）不在这条队列上，它卡的是真机验证，不是探针读数。

---

### A10. `.Set(Action<TControl>)` 逃生阀族：语法、执行、批量消音三层一起落地 【事实·仓库内可自证】

**这一族在官方那儿是三件事，不是一件**：一条 fluent 重载、一个 reconcile 末端的执行点、
一层"用户写的属性不该回调出去"的消音作用域。只搬第一条就会得到"方法有了、不生效"的半截货，
所以三层一起做完、一起钉。

**官方口径**（逐条可核对，括号里是行号）：

1. **语法**：`src/Reactor/Elements/ElementExtensions.cs` 里 **87** 个 `Set` 目标（现读口径：
   `grep -oE "\bSet(<[A-Za-z]+>)?\(this [A-Za-z0-9_.]+Element\b" …` 先吃 `<T>`、再剥 `Core.` 这类限定、
   最后 `sort -u`；拿 `grep -c "Set<"` 数出来的是错的）。设计意图写在 `:2325`
   （*"full IntelliSense and compile-time type checking for every property"*），
   每个元素记录自带一只槽（`internal Action<WinUI.Button>[] Setters { get; init; } = [];`，
   全仓 **85** 处声明），重载体是 `el with { Setters = [.. el.Setters, configure] }`——**追加**。
2. **执行**：`Reconciler.ApplySetters<T>`（`Reconciler.cs:3114`）在**挂载与更新两条路**各调一次
   （`V1Protocol/Descriptor/DescriptorHandler.cs:135` 与 `:185`；全仓 44 个调用点），
   长度 0 早退、**没有 catch**（回调抛出就原样外传）。
3. **消音**：`ApplySetters` 整套罩在 `ChangeEchoSuppressor.EchoSuppressScopeDepth` 的 try/finally 里
   （注释 `:86-88` §8.2：引擎无法预判用户 `.Set(...)` 会写哪几个带值的 DP，所以这里**不消耗** token）。
4. **相等性**：`Element.SettersEqual`（`Core/Element.cs:1218`，**53** 个记录的 `Equals` 里都调它）
   把 `Setters` 算进元素相等比较。这条不是整洁——官方 `Reconciler.Update.cs:103` 有一条
   "结构相同就整个跳过、连 property 都不碰"的快路，**而那条跳过臂里不调 `ApplySetters`**；
   非空的两个 setter 数组一律判不等，带 `.Set` 的元素因此进不了跳过臂。

**我们的适配**（`Reactor.uwp/Elements/ElementSetExtensions.cs` 给 **76** 条，头注释逐条记了不给的那 **24** 条为什么；
§A10 落地那批是 75 / 25，`Core.IconElement` 那条由本节 §A15 从"给不了"转成"给了"。
核对命令：`grep -c "^    public static .* Set(this" Reactor.uwp/Elements/ElementSetExtensions.cs`
——**别用不带行首锚点的 `grep -c "Set(this"`**，那个文件头注释里有一条示例代码，会多数 1 条）：

| 官方 | 我们 | 差在哪、为什么可以差 |
|---|---|---|
| 每个记录一只 `Action<WinUI.Xxx>[] Setters` | `ElementModifiers` 里一只 `Action<object>[]? Setters` 槽 | 我们所有修饰符共用这一个包，包里放不下 60 种控件类型；于是**在重载那一层就地擦除**（`c => configure((Button)c)`），调用点的 IntelliSense 与编译期类型检查不受影响 |
| `Reconciler.ApplySetters<T>` 在 descriptor / 各 handler 里 44 处 | `SetterApplier.ApplySilently(native, modifiers.Setters)` 一处，落在 `ApplyModifiers` 末尾 | 我们本来就只有一条"应用修饰符"的路（`BuildCore` 与 `PatchCore` 都汇到它），执行点因此只需要一个 |
| `EchoSuppressScopeDepth` 挂在控件的 state 上，一次罩住它所有带值的 DP | 新增 `EchoGuard.SilenceAll(control)`：按弱引用登记表遍历该控件在**全部 29 只守卫表**上的闸门（表名 13 种，按 handler 类各持一只），一次开 N 只窗、一个把手统一关 | 这把 §C2 那条"粒度差"在 `.Set` 这条路上抹平了：框架自己的写入仍用单表 `Silence`，用户 `.Set` 要罩的是"我不知道会碰哪张表"，那就广播 |
| `Setters` 进 `ShallowEquals`（因为有跳过臂） | 我们**没有**跳过臂，`PatchCore` 无条件走到 `ApplyModifiers` | 净效果相同：`.Set` 每次更新都重跑。逐属性的挡写仍在（`PropWriter` 那 2 处 `Equals(read(), typed)`），所以"不跳过"不等于"每帧全写一遍 DP" |

**可自证**（`dotnet run --project tests/Reactor.Core.Tests -c Release`，本轮 **1810** 项全绿）：

- **反查而不是点名**（`SetContractTests` Lock A）：现读 `ElementHandlerRegistry` 的
  `Register<XElement, XHandler>` 配上 `XHandler : Base<XElement, XControl>` 的实参，
  逐条比 `Set` 重载的 `Action<…>`。注册表加元素而这里漏一条 → 红；
  **类型配错也红**——而类型配错编译器一个字都不会说（擦除把我们侧的映射错误藏起来了）。
  当前读数：能定出真实控件的元素 **75** 个，重载 **75** 条，缺 0、多 0、错 0。
- **官方名单是现读核的，不是抄的**：快照 **87** 条 + 本机官方 clone 逐条重算（现读 87，取不到时报"跳过＝不通过"）。
  这一条查出一个真错：第一版快照抄成 **79**，漏了 `Core.IconElement`（带限定接收者）与
  `ItemsViewElement<T>` / `Templated*Element<T>` / `Lazy{H,V}StackElement<T>`（泛型接收者）共 8 条。
  **为什么漏 8 条比多 8 条阴**：快照少几，"官方 − 我们实际覆盖 = 登记表"这个差集照样自洽、红不了——
  判据的输入本身错了，判据越严越像安全。这条坑记进 `SetContractTests.OfficialSetTargets` 的注释。
- **行为层**（`SetterApplier` 与 `EchoGuard` 都不碰 XAML，无头面直接 link 进来跑）：
  null 与零长度都早退且不挪闸门；按追加顺序、同一只控件；异常原样外传且**窗照样关**
  （窗留着不关＝这只控件之后每次真实输入都被判成回声，症状是"点了没反应"）；
  `SilenceAll` 一次罩住**两张不同的表**；嵌套后外层仍有效；关窗后无登记的读值不再被吞。
- **覆盖面与复用（防的是两头）**：执行点在 `BuildCore` + `PatchCore` 各一次；
  没有任何一处拿整个元素的相等性当 patch 闸门；`CanPatch` 只看记录类型
  ——**把 patch 变成重建才会闪**（焦点、动画、滚动位置一起丢），而 `CanPatch` 里只要混进一个
  `Equals`，`.Set` 恰好就是那个每帧都不等的字段；24 份声明元素记录的文件里没有手写 `Equals`
  （手写一条，生成的比较就不再覆盖 `Setters`，将来补跳过臂时 `.Set` 会正好被漏掉）。
  这 4 条各配一处**真源码变异**（插一条相等闸门 / 抹掉挂载路径执行点 / 给记录手写 Equals /
  把 `prev.Length + 1` 改成 `prev.Length`），变异后逐字节还原，git status 亦确认无残留。
- **消音层进了既有契约**：`SilenceAll` 与 `SilenceScope` 的存窗形状被 `EchoContractTests`
  第十五、十八道认下，真源码变异读数从"19 处 using + 7 处 finally"涨到
  **"19 + 7 + 1 处广播窗 using + 1 处存窗收尾"**，每处都必须多报违约。

**探针读数（同口径 `--full`，354 份语料 / 34 次编译）**：real **27 点 / 22 名 → 26 点 / 21 名**。
**这 1 点不是净减，是挪桶**：原先卡住的 `ButtonElement.Set`（CS1061）消失了，同一条语句里紧跟着的
`Microsoft.UI.Xaml.HorizontalAlignment`（CS0234，写法层）现在才报得出来——
CS1061 4→3、CS0234 270→271、writestyle 176→177，而**去重错误 561 条 / 独立卡点 532 个一字没动**。
说全：语料里其余 `.Set` 调用点大概率还没被读到，因为 **136 个文件的方法体仍被自己的声明级错误吞着**
（§A9 那台吞报审计），这一族对读数的真实贡献要等那些类型补上才量得出。

**没做什么，为什么**：① 官方 87 条里 **25** 条给不了，逐条理由写在
`Elements/ElementSetExtensions.cs` 头注释（`FlexElement` 等 `FlexPanel` 落地即任务 #15；
`ScrollView` / `TitleBar` UWP 无此控件；4 类浮出路径 `ApplyModifiers` 到不了；
16 条元素记录本身还不存在；2 条我们换了记录名）。这条名单由判据兜着：
一旦某元素有了 handler 却没给 `Set`，"有 handler 却不给＝漏，不是选择"当场报。
② 官方另有 3 条 `Set` 在 `src/Reactor.Advanced/Win2D/` 里，属 Win2D 互通包，
我们整个 `Reactor.Advanced` 都不搬（354 份语料只有 1 份碰 Win2D），没算进 87。
③ **官方 `TabViewElement.Set` 的参数类型是 `TabView`，我们给的是 `Grid`**——
UWP 没有原生 `TabView`，我们的 handler 挂自组 `Grid`。这是**真实的平台偏离**，
迁移过去动到 `TabView` 独有成员会编译不过，不是静默失真；写在头注释里而不是藏进名单。
④ `.Set` 回调**每次更新都会重跑**（官方原话 "idempotent property sets" 就是这个假设）：
回调体里写非幂等的动作（`Children.Add`、`+=` 订阅）会叠加。官方没护，我们也不假装有护，
这条按 §C5 的规矩明说：**没做防护，是选择与官方一致，不是漏**。
⑤ **真机上"用户的 `.Set` 生效且不发回调"还没有设备证据**：无头面能证明 `SetterApplier` 与
`SilenceAll` 的语义，证明不了某只 UWP 控件被写完属性后确实不回声——
那要 Gallery 里一页 `.Set` 实验（打包示例禁止原地 CLI 构建，只能在 VS 里跑）。

---

### A11. 源码取证改判：本仓文档里 9 条"没开源 / 证不了"断言被推翻 【事实·本机现读】

用户提的要求是"先核验『没开源的部分是真的没开源吗』"。逐条重测后的账：
**官方 Reactor 那侧没有任何闭源部分**；XAML 内核这一侧，我们文档里写着"拿不到源码"的
断言 **9 条是假的**，只有 4 处是真闭合。逐条依据写在 `docs/winui2-source-notes.md §0′`
（含文件行号），这里只记结论与它为什么会错。

**先纠正问法里的一个前提**：`microsoft-ui-reactor` 全仓 **0 个二进制**，
`src/Reactor.Wrappers.Generator/` 是 11 个 `.cs`、合计 2,787 行（`WrapperGenerator.cs` 一个文件 1,873 行）
的**源码生成器**。所以"我们没搬官方那套 wrapper 生成器"是**取舍**，写成"拿不到"就是把选择伪装成天花板。

**9 条被推翻的断言，按我们因此少知道的程度排**（都在 2026-10-18 现读复核）：

| 原断言 | 现读结论 | 等级 |
|---|---|---|
| `CItemCollection` 的载体归属"证不了也伪不了"，弱引用 pin 是防御性推断 | **能证**：owner 是弱引用（`Inc/collectionbase.h:118`），`ItemCollection.cpp:52/:69/:172-178` 现读；`Handlers.Template.cs` 那句"不需要 Loaded 兜底"也从推断升为源码确证 | 源码确证 |
| `RadioButton.GroupName` 的兄弟联动"只能靠文档" | 会改到兄弟：`Unregister(旧) → Register(新) → UpdateRadioButtonGroup()`，末尾对同 parent、非自己、已勾选的兄弟调 `put_IsChecked`（`RadioButton_Partial.cpp:71-144-168` 与 `:473`） | 源码确证 |
| 同值 DP 写入会不会再跑一遍"不知道" | 不会：DP 层先算 `propertyChangedValue = (oldValue != args.m_value)`，只有 true 才 `NotifyPropertyChanged`（`PropertySystem.cpp:2653`、`:1621-1623`）。**这直接给 `PropWriter` 的"值相等就不写"发了源码级通行证** | 源码确证 |
| `Selector` 的行为"未开源" | `dxaml/lib/Selector_Partial.cpp` **4,694 行**在本地对象库；换 `ItemsSource` 先清选择态（`:403/:418/:547/:1000`，且 `Selector_Partial.h:633` 承诺属性顺序无关） | 源码确证 |
| `ListViewBase.OnSelectionModeChanged` "没取到" | 函数体就在 `ListViewBase_Partial_Selection.cpp:51`（`:68/:78/:86/:58/:89` 一并现读） | 源码确证 |
| `RangeBase` 的 coercion "文档级" | `RangeBase.cpp:50/:77/:95/:117` + `RangeBase_Partial.cpp OnValueChangedImpl`：Slider 的 min/max/value 钳位链升到**源码级** | 源码确证 |
| `RangeBase.g.cpp` 一类 WinRT 壳"找不到" | `dxaml/lib/winrtgeneratedclasses/` 磁盘上 **778 份** `.g.cpp` | 源码确证 |
| "本地没有 WinUI 源码副本" | 本机有 `microsoft-ui-xaml` clone，且 `dxaml/xcp` 这一支可以当我们实际跑的那套内核的证据：`tools/winui2-ref/dxaml/ItemsControl/ItemsControl.cpp` 与 `dxaml/xcp/core/core/elements/ItemsControl.cpp` 去 CR 后 `diff` 输出 **0 行**，另有 `onecoreuap.lib`、`NTDDI_VERSION=0x0A000007`（RS5 17763）、`DirectUI::` 命名空间、`Xaml.NTLegacy.props` 自承 "lifted" 四道旁证 | 源码确证 |
| "这批 404 说明文件真的不存在" | 404 全是**照 WinUI 2 的 `dev/X/X.cpp` 猜 WinUI 3 路径**猜出来的：实现体叫 `X_Partial.cpp`、壳叫 `X.g.cpp`、属性逻辑常在 `core/core/elements/X.cpp`。命名约定不知道 ≠ 源码不存在 | 方法性错误 |

**为什么这批错账能存活这么久**：clone 是 `--filter=blob:none` 的 partial clone + sparse-cone
（`git sparse-checkout list` 只有 7 个锥），`git ls-tree` 能列出路径 ≠ 本地有内容。
锥外的 `controls/dev/**`（5,500 个 tracked 文件）要按需回源，一次一个 blob，**不能当离线仓库目录目录地读**；
而 `dxaml/xcp/components/**` 与 `dxaml/test/**` 的 blob 实测已在本地对象库，`git cat-file blob HEAD:<path>` 无网络直读。
我自己在复核过程中也把这条踩过一次（先说 `controls/` 离线可读，随后被自己的 `cat-file` 反证推翻）。

**真闭合的只有这四处，别再写进"待复核"队列**：

- `Microsoft.UI.Xaml.Internal.dll`——官方 `GettingStarted.md:196-197` 原话 *"which will not be OSS"*。
- XAML 编译器——`GettingStarted.md:192-193` *"not yet fully shared and therefore isn't buildable. The build uses a prebuilt version instead"*。
- OS 内部 feature gate——`WI_IS_FEATURE_PRESENT(Feature_*)` 在已检出树里覆盖 88 个文件、8 个 gate，
  宏与 `Feature_*` 本仓无定义，且 `dxaml/use-public-sdk.props:7` 强制注入 `XAML_USE_PUBLIC_SDK`。
  ⇒ 同一份源码，OS 产物与 OSS 产物可以不同；读到的分支若落在某个 `Feature_*` 里，仍要按具体行为另证。
- 文本引擎那一跳——`core/native/text/Controls/TextBoxBase.cpp:3707` 是 `LoadLibraryExWAbs(L"WinUIEdit.dll")`
  （UWP 那支对应 `msftedit.dll`），仓内无实现。**唯一因此还开不了的盒**是
  `MaxLength` 改小会不会截断已有文本：可见的最后一步是内核为缩容写的代码
  （`TextBoxBase.cpp:3682-3698`、`PasswordBoxBase.cpp:656-659/:678-681/:739-742/:938-944`），
  再往下的 `OnTxPropertyBitsChange(TXTBIT_MAX_LENGTH)` 就进了闭源 DLL。
  【本轮二次改正】这里原写"官方测试把这条断言做成了 `TextBoxkeyInput.cpp:420-421` 的
  `if (false) // a known issue`，算间接证据"——**读岔了**：那个 `if (false)` 断的是"程序化设
  `TextServicesManager.TextRanges` 后 caret 没落位"，跟 MaxLength 无关；测试里也没有一条
  跑过"已有长文本 + 改小上限"。所以这条**连间接证据都没有**，按"闭源残差、未证实"记账
  （`winui2-source-notes.md §0′.1` 第 4 行与静默窗表 ④ 同步改了）。
  要钉死只需真机上 30 秒一测（改小 `MaxLength` 看文本是否截断），不必反编译原生 DLL——
  反汇编拿到的是机器码语义，还得再映射回托管可观察行为，成本远高于收益。

**这一轮的产出首先是账，然后是代码**：`Handlers.Template.cs`、`Handlers.Controls.cs`、`Handlers.Basic.cs`、
`Handlers.Input.cs` 里 8 处注释的依据从"文档级 / 防御性推断"改成带行号的源码引用，
`winui2-source-notes.md` 就地修 8 处，并新增 §0′/§0′.1。
被推翻的断言里，有一部分我们的实现本来就写在正确的那一边（`WeakTable` 载体 pin、跳过冗余 DP 写入、
换 `ItemsSource` 先清选择态）——那几处改判只是把"猜对了"变成"有出处"。
但另有两处"做不到"是**假的**，改判之后当场补成了代码，记在下面 §A12：
文本斜坡十条工厂与无障碍那族（`HeadingLevel` / `Landmark` / `AutomationProperties.*`）。

---

### A12. 文本斜坡工厂 + 无障碍三条臂：把"UWP 做不到"那句改判成代码 【原文 + 源码确证】

上一节查出来的两条假天花板，这一节落地。**官方的斜坡工厂分两条路做，我们此前两条都没做**：

**官方口径**（逐条现读，括号里是行号）：

1. **字面量那条路**（`src/Reactor/Elements/Dsl.cs:79-120`）：
   `Heading` = `FontSize = 28` + `Weight = new FontWeight(700)` + `Modifiers.HeadingLevel = Level1`；
   `SubHeading` = `20` / `600` / `Level2`；`Caption` = `FontSize = 12`。
   **这三条不碰任何样式键** —— 所以"UWP 没有 WinUI 3 的 Typography 资源键"这句借口对它们根本不成立。
2. **样式键那条路**（`src/Reactor/Elements/Factories.NamedStyles.cs:41-70`）：
   `Title` / `Subtitle` / `Body` / `BodyStrong` / `BodyLarge` / `TitleLarge` / `Display`
   各自 `.ApplyStyle("XxxTextBlockStyle")`。我们早有等价的 `StyleKey` 通路
   （`StyleSheet.Resolve` 先查自定义表、再落到 `Application.Current.Resources`），
   但工厂没用它——写的是 `=> new(content);`，**名字-only**。
3. **无障碍三条臂是不同的三件事**：`AutomationProperties.Level`（通用层级整数，
   官方 `AccessibilityModifiers.Level`，`Core/Element.cs:2527`）、
   `AutomationProperties.HeadingLevel`（landmark 标题级别，`Core/Element.cs:2274`）、
   `AutomationProperties.LandmarkType`（`Core/Element.cs:2507-2508`，fluent `.Landmark(...)`
   在 `Elements/ElementExtensions.cs:3091`）。设了其中一条不会让另外两条生效——
   我们旧注释把 `Level` 写成"层级"就完事，读者会以为它等于标题级别。
4. **应用端的形状是双臂**（`Core/Reconciler.cs:4512-4515` 与 `:4820-4850`）：
   有值且与**上一轮**不同才写，上一轮有、这一轮没有就 `ClearValue(property)`；
   而"上一轮"在更新路径上是 `modifiers ?? new ElementModifiers()`
   （`Reconciler.Update.cs:267`）——**官方把"没有修饰符"规范化成空包，就是为了让清臂开得火**。

**我们因此改了什么**（全部编译通过、无头面 1831 项全绿）：

| 改的 | 内容 |
|---|---|
| `Elements/Factories.cs` | 十条斜坡工厂按官方取值/样式键逐条落地：`Heading` 28/700/Level1、`SubHeading` 20/600/Level2、`Caption` 12、其余七条 `ApplyStyle("XxxTextBlockStyle")` |
| `Core/Element.cs` | `ElementModifiers` 加 `HeadingLevel`（名字不加 `Automation` 前缀，好让 `new ElementModifiers { HeadingLevel = … }` 原样迁移）与 `AutomationLandmarkType` 两槽，各进 `Merge`；`AutomationLevel` 的注释补上"它不是标题级别"的区分 |
| `Elements/ElementExtensions.Input.cs` | 补 `.HeadingLevel<T>(AutomationHeadingLevel level)` 与 `.Landmark<T>(AutomationLandmarkType type)` 两条 fluent，名字与参数名照官方 `ElementExtensions.cs:2937` / `:3091` |
| `Internal/Reconciler.cs` | 新增 `ApplyHeadingAndLandmark`（写 + `ClearValue` 双臂），**调用点放在 `modifiers is null` 早退之前**，对齐官方那台 `?? new()` 的规范化 |
| `Internal/InputApplier.cs` | `ApplyAutomation` 改收上一轮 modifiers，那一族十条属性（HelpText / FullDescription / ItemStatus / ItemType / AcceleratorKey + Level / PositionInSet / SizeOfSet / LiveSetting / AccessibilityView）从"只写不清"改成官方双臂（`TextArm` / `StructArm` 各五条） |

**"UWP 到底有没有这两个 API"不是靠猜**：用 `System.Reflection.Metadata` 直接读本机
Windows SDK 的 `Windows.Foundation.UniversalApiContract/19.0.0.0`（10.0.26100）元数据，
`Windows.UI.Xaml.Automation.AutomationProperties` 导出 `HeadingLevelProperty` /
`GetHeadingLevel` / `SetHeadingLevel` / `LandmarkTypeProperty` / `GetLandmarkType` / `SetLandmarkType`，
枚举 `Windows.UI.Xaml.Automation.Peers.AutomationHeadingLevel` = None + Level1–9、
`AutomationLandmarkType` = None / Custom / Form / Main / Navigation / Search。**结构天花板那句撤回**。

**样式键的存在性也取了证**（离线）：把 NuGet 缓存里 `Microsoft.UI.Xaml 2.8.7` 的
`tools/AppX/x64/Release/Microsoft.UI.Xaml.2.8.appx` 解出 `resources.pri`（10.6 MB）按 UTF-16 扫——
`Base` / `Caption` / `Body` / `BodyStrong` / `Subtitle` / `Title` / `TitleLarge` / `Display`
八个 `XxxTextBlockStyle` **在**（`ButtonStyle` 作对照也在），
而 **`BodyLargeTextBlockStyle` 与 `HeaderTextBlockStyle` 不在**。
所以 `BodyLarge` 除样式键外多兜一条 `.FontSize(18)`（官方 XML 文档写的就是"18px regular body text"），
`NamedStyles.cs` 的 `.Header()` 那条则属于"键在本机这份资源包里查不到"，别当已生效。

**新哨兵**：`tests/Reactor.Core.Tests/TypeRampTests.cs`（21 项）。三件事值得单说：
① 期望值**现读官方克隆**（`Dsl.cs` / `Factories.NamedStyles.cs` / `ElementExtensions.cs` /
`Reconciler.cs` / `Reconciler.Update.cs`），取不到就判红，不静默跳过；
② **反查"声明了槽却没接线"**：从 `ElementModifiers` 的无障碍段现读槽名，逐个查消费端有没有写或清的落点。
这条本身被变异验过——塞一条没人消费的 `AutomationFakeWiredProbe` 当场报出该槽名，还原后逐字节一致；
写它时第一版正则把 `int?` 写成 `int`，于是 `AutomationLevel` 那三条**整族漏网**，
是这次变异把它逼出来的（判据自己有洞的时候，绿只说明洞在起作用）；
③ 十条工厂不许复发裸 `new(content)`（正则反查，不是点名）。
`api_gap.sh --lists` 重生成后账也对上了：`HeadingLevel` 从真缺口名单（`gap/b_true.txt`）消失，
`gap/our_mod.txt` 多了 `HeadingLevel` / `Landmark`。

**没做到、明说**：① 真机证据还没有——"读屏真的按标题跳转""样式键在 `Application.Current.Resources`
里确实命中"这两条只能设备验（打包示例禁止原地 CLI 构建）；② `BodyLarge` 只兜住了字号，
行高等其余斜坡属性没有；③ 官方把一批无障碍键放在 lazy 的 `AccessibilityModifiers` 子记录里
（`Core/Element.cs:2495+`），我们平铺在 `ElementModifiers` 上——**存储形状差，行为对齐**，
同 `Setters` 那次是同一个取舍；④ ~~官方 `AccessibilityModifiers` 里的
`LabeledBy` / `DescribedByRefs` / `FlowsToRefs` / `FlowsFromRefs` / `TabFocusNavigation` /
`IsRequiredForForm` 六条我们没有，那是另一族（引用解析要在可视树里按 AutomationId 找目标），
本轮没动，记在 §C5~~ ——**这句写下去的第二天就被自己推翻了**，见下面 §A13：
这六条既不缺源码也不缺平台 API，缺的只是搬。

### A13. 引用边一族落地：把 §A12 第④条那句"我们没有"补成代码 【原文 + 源码确证】

**触发方式与 A11/A12 同一种**：那句"六条我们没有"当时给的隐含理由是"引用解析要在可视树里
按 AutomationId 找目标"——听起来像 UWP 做不到的事。现读两条都把它推回去了：
官方那套机械**全开源、就在核心包里**（86 行的 `ReferenceEdge.cs` + `Reconciler.cs` 里一百来行），
而 UWP 面上这六个属性**一个不缺**。所以它从来不是天花板，是没搬。

**官方口径（逐条现读）**

1. **六条槽**：`src/Reactor/Core/Element.cs` 的 `AccessibilityModifiers`（`:2499` 起）——
   `IsRequiredForForm`（`:2514`）、`LabeledBy`（`:2532`，字符串＝AutomationId）、
   `LabeledByRef`（`:2535`）、`DescribedByRefs`（`:2538`）、`FlowsToRefs`（`:2541`）、
   `FlowsFromRefs`（`:2544`）、`TabFocusNavigation`（`:2547`）；`Merge` 逐条带过（`:2557-2568`）。
2. **六条 fluent 的形状**：`Elements/ElementExtensions.cs`——`.Required()`（`:3114`）、
   `.LabeledBy(string)`（`:3151`）与 `.LabeledBy(ElementRef)` 重载（`:3157`）、
   `.DescribedBy(params ElementRef[])`（`:3162`）、`.FlowsTo(...)`（`:3167`）、
   `.FlowsFrom(...)`（`:3172`）、`.TabNavigation(KeyboardNavigationMode)`（`:3182`）。
3. **引用边机械**：`Core/V1Protocol/ReferenceEdge.cs`（86 行整文件：`ReferenceEdgeBag` /
   `ReferenceEdge` / `ReferenceListEdge` / `ReferenceSlots` 九号槽位）+
   `Core/Reconciler.cs:1418-1512`（`GetOrCreate*` / `WireReferenceEdge` / `WireReferenceListEdge`）、
   `:4633-4661`（`ApplyModifierReferenceEdges`，四个 a11y 槽在这里挂上）、
   `:4704-4749`（两条入口，判据"两边都空才不管"）。
   **CR-002**（`:1514-1548` `TeardownReferenceEdges`）：卸载时既退订又清目标属性／清目标列表——
   `edge.Apply?.Invoke(ctrl, null)` 与 `edge.Clear?.Invoke(ctrl)` 两件事一起做，
   否则被宿主拿着的控件会把上一世的关系留给读屏。
4. **`LabeledBy` 字符串臂**：`Core/Reconciler.cs:4853-4900`。mount 时 `XamlRoot` 还是 null，
   解析只能等 `Loaded`；那个一次性处理器活得比创建它这一轮渲染长，所以先把请求发布到
   `ReactorState.PendingLabeledBy`（`:506-517`，**issue #986** 原文），处理器进来先跟它核对一次，
   不一致就空转——盲写会顶掉"撤销臂"，把过期标签永远钉在控件上。
   搜索侧 `FindByAutomationId`（`:4904-4930`）从 `XamlRoot.Content` 往下走可视树比 `AutomationId`。

**UWP 面可得性（离线取证，正对照在同批里）**：本机 SDK 元数据
`Windows.Foundation.UniversalApiContract 19.0.0.0`（10.0.26100）里
`Windows.UI.Xaml.Automation.AutomationProperties` 导出 `LabeledByProperty` / `DescribedByProperty` /
`FlowsToProperty` / `FlowsFromProperty` / `IsRequiredForFormProperty`，`Windows.UI.Xaml.UIElement`
导出 `TabFocusNavigation` 与 `TabFocusNavigationProperty`，枚举
`Windows.UI.Xaml.Input.KeyboardNavigationMode` 在。**属性类型**又用与本库同 TFM 配置的
编译探针逼编译器打出来：三个列表属性都是 `IList<Windows.UI.Xaml.DependencyObject>`
（与官方 `getDestination` 要的形状逐字相同）、`GetLabeledBy` 是 `Windows.UI.Xaml.UIElement`、
`IsRequiredForForm` 是 `bool`；正对照是同一次扫描里已知存在的 `HelpText` / `Level` / `FullDescription`，
所以那三个"IList"不是扫不出来而是真的对上了。

**我们改了什么**

| 文件 | 改动 |
|---|---|
| `Core/Element.cs` | `ElementModifiers` 平铺七条槽（`IsRequiredForForm` / `LabeledBy` / `LabeledByRef` / 三条 `*Refs` / `TabFocusNavigation`），名字保持官方裸名，`Merge` 七条全带 |
| `Elements/ElementExtensions.Input.cs` | 六条官方名 fluent：`.Required(bool = true)` / `.LabeledBy(string)` / `.LabeledBy(ElementRef)` / `.DescribedBy(params ElementRef[])` / `.FlowsTo(...)` / `.FlowsFrom(...)` / `.TabNavigation(mode)`。`.Required()` 无参写法与官方逐字一致（我们多给一个可选 bool，不改调用点形状） |
| `Core/V1Protocol/ReferenceEdge.cs` | 从"只摘 `ReferenceDirtySet`"改成**整文件搬运**：补上 `ReferenceEdgeBag` / `ReferenceEdge` / `ReferenceListEdge` / `ReferenceSlots`，槽号与官方逐条相同（XYFocus 五条与 `ToolTipPlacementTarget` 一起带进来，槽位先占着）。文件头部那段"我们的库里还没有那一族，搬过来就是死码"的自述就地改掉，并写下 winmd + 编译探针两条出处 |
| `Internal/Reconciler.cs` | 引用边机械：`GetOrCreateEdgeBag` / `WireReferenceEdge` / `WireReferenceListEdge` / `TeardownReferenceEdges` + 两条入口；`ApplyModifierReferenceEdges` 挂四个 `*Ref` 槽；`ApplyLabeledBy` 搬字符串臂（含 `PendingLabels` 载体与 `fe.Loaded` 自退订核对）；`FindByAutomationId` / `WalkForAutomationId` 原样；四个调用全部排在 `modifiers is null` 早退之前 |
| `Internal/Reconciler.cs`（卸载侧） | `UnmountNode` 在组件分支 return 之前先 `TeardownReferenceEdges` + 作废延迟请求。官方那两个收口点（控件回池 `:1277`、`DetachReactorState` `:916`）我们没有等价物，这里是等价收口 |
| `Internal/InputApplier.cs` | `ApplyAutomation` 从 5 文本臂 + 5 值臂扩成 5 + 7：`IsRequiredForForm`（附加属性）与 `TabFocusNavigation`（`UIElement` 实例属性，DP 是 `UIElement.TabFocusNavigationProperty`）各开双臂，判据同前（与上一轮比，不是与控件现值比） |

**没锁住的东西一律补了哨兵**：新增 `tests/Reactor.Core.Tests/AccessibilityRefTests.cs`
（27 项），① 官方七槽与 `Merge`、六条 fluent 签名、三条 `*Refs` 复数槽、机械三函数、
CR-002 两行、`PendingLabeledBy` 四行、九个槽号、官方自己那五条 AppTest 预言名——**全部现读官方克隆，
取不到就判红**；② 我们侧断七槽 + 七 Merge + 六 fluent + 双臂 + 退订计数
（`edge.Cell.CurrentChanged -= edge.Handler;` 必须 3 处、订阅 2 处）+ 引用去重 + 作废点 4 处 +
早退次序 + 卸载次序（**这条第一次就写错了**：`native is Border wrapper` 在挂载路径上也有一份，
全文件 `IndexOf` 先撞上它，改成从 `UnmountNode` 起点往后找）；③ 反向对照：七条槽每条都必须在
消费端有落点，名字按词边界匹配——不然 `LabeledBy` 会被 `LabeledByRef` 顺带判成"已接线"。
变异复测三刀（删一条 `Merge` 的 `FlowsFromRefs` 行、把 `ModifierRef_DescribedBy` 改成 `200_999`、
删掉 `existing.CurrentChanged -= edge.Handler;`）全部当场变红，
第三刀还被仓里那条**早就存在**的"订阅点幂等认领"哨兵一起抓出来了（它报的是
"1 处没人认领：Internal/Reconciler.cs 的 CurrentChanged"）；改完逐字节还原（`cmp` 三个文件全过）。

Release 编译 0 警告 0 错误，无头面 **1858 项全绿**（前值 1831，本组 +27）。

**顺带把第六把尺子（`port_diff.sh`，口径见 `docs/parity/api-gap.md` §12）的一处盲区也修了，并因此翻出一笔旧谎账**：
本批把 `Core/V1Protocol/ReferenceEdge.cs` 从"节选一个类型"改成整文件搬运，于是删掉了移植头里
那行 `摘录：internal static class ReferenceDirtySet`（留着它，`port_diff.sh` 就只截那 34 行比，
其余四个类型排除在核对之外）。删掉后核对升级为全文：**归一化后两边各 84 行，diff 输出 0 行**，
`port_diff.sh Core/V1Protocol/ReferenceEdge.cs` 报"逐行相同"，摘录变异自证改由全文模式接管。
顺手复核这条时，把全仓那一趟也重跑了，读数是 **52 比 / 40 同 / 12 实质差异 / 0 定位不到**，
而 §A9 与 `docs/parity/api-gap.md` §0 一路写的是"50 比 / 40 同 / 10 差异 / **0 定位不到**"——
**那句写下去的当天是真的**（`df8ebae`，10-17 读的数），但 `e53cb86`（命令图标改用
`IconData` / `KeyboardAcceleratorData` 那笔）把它变成了假的：那笔给 `Core/IconData.cs` 写的移植头
把路径和行号写成 `src/Reactor/Core/Element.cs:2843-2851（图标数据族）`，而当时脚本只认"纯路径"
和"摘录"两种形状，于是该文件一直落在"定位不到"桶里 ⇒
**脚本退出码 2 从那笔起一直响到本批**（中间 19 笔提交，没人重跑它；§A7 立"摘录"约定就是为了
不让这个警报常鸣，这是它的另一半没做）。
现在脚本认第三种写法 `路径:起-止`，并给这条模式配了**正对照**（区间归一化后必须含 ≥2 条声明，
否则报"这段核对在比空气"并 `exit 1`）与**变异自证**（往 `IconData.cs` 追加假声明必须让 diff 变化）：
`✓ 变异自证：区间核对（src/Reactor/Core/Element.cs:2843-2851，7 条声明）对追加的假声明有反应`。
`IconData.cs` 那一条从"定位不到"变成"有实质差异"，差异现读只有三类：我们补的 `///` 文档注释、
`global::System.Uri` 简写成 `Uri`、`KeyboardAcceleratorData` 换行成多行。把那三类归一化掉之后
两边**去掉空白逐字符相同（485 字符）**，所以那个文件头部"逻辑零改动"那句现在有机核支撑，
出处也写进了它的移植头。全仓退出码回到 0。

**做不到、明说（这一族的三条真残差）**：① **运行期证据为零**——"关系真的进了 UIA 树""卸载后
订阅数归零""`XamlRoot.Content` 在 UWP 桌面宿主里确实能走通"这三条只能设备验。官方自己也是拿
AppTest 验的，那五条预言名（`Accessibility_DescribedBy_List_CommitOrder` / `_StableRerender` /
`_TargetUnmountDropsOne` / `_ReferrerUnmountDropsSubscriptions` / `_SurvivesReferrerRecreation`）
已按名字抄进本仓哨兵，可直接当复刻清单；② **在属性返回的那个列表上原地 Clear/Add 是否真的持久**
是没有源码可查的一跳：官方读回 `GetDescribedBy(input)` 断 `list.Count == 2`，说明 WinUI 3 里
`Get*` 返回的是活列表；UWP 那一支的内核实现能不能同形，`dxaml/xcp` 里查不到（`AutomationProperties`
在 UWP 属 `Windows.UI.Xaml`，不在开源的 WinUI 3 仓里），所以这条是**平台黑盒残差**，
只能靠真机那条 `_CommitOrder` 判；③ 官方 `ElementModifiers` 上还有**五条同族引用槽没搬**
（`XYFocusUpRef` / `Down` / `Left` / `Right`（`Core/Element.cs:2280+`）与
`ToolTipPlacementTargetRef`（`:2144`））——机械这次已经就位，槽号也占好了，
补它们只剩"加五条槽 + 五条 fluent + 五次 `WireModifierScalarReference`"，记进 §C5 队列首位。


---

### A14. 富文本一族按官方模型重塑：七条裸记录 + 真渲染 + 增量保选区 【原文 + 源码确证】

**这一条关的是 §C5 里那句"要么按官方重塑元素并重写 rich-text reconcile，要么承认双模型并存"。**
旧形状是 `RichTextBlockElement(IReadOnlyList<Element?> Blocks)` +
`RichParagraphElement` / `RichRunElement` 两个 **Element**——而官方明说段与行内片段
**不是 `UIElement`**，是流文档对象（`Block` / `Inline`），所以官方把它们做成**裸记录树**，
由 `Reconciler` 增量消费。两边模型不同，官方迁过来的
`new RichTextParagraph([...])`、`Run("x") with { IsBold = true }` 在我们这边装不进去
——探针 real 桶里那 2 个点就是这个形状差，不是缺一个名字。
本批按官方重塑，旧的两个 Element 类型连同 `Blocks` 一起退场（**不留"挂着但不渲染"的别名**，
那是 §C5 明令禁止的半截占位）。

**官方口径（逐条现读本机克隆）**

1. **记录树**：`Core/Element.cs` 的 `:2966`（`RichTextBlockElement(string Text)`，
   上面挂着 `:2964` 的 `[GenerateReactorDescriptor(typeof(WinUI.RichTextBlock), ClearValueOnUnset = true)]`
   与两条 `WrapManual("Text")` / `WrapManual("Paragraphs")`）、`:3015`（`RichTextParagraph(RichTextInline[] Inlines)`）、
   `:3035`（`abstract record RichTextInline`，十条文字外观挂在这层）、`:3049`（`RichTextRun`）、
   `:3072`（`RichTextHyperlink(string Text, Uri NavigateUri)`）、`:3086`（`RichTextLineBreak`）、
   `:3121`（`RichTextInlineUIContainer`，`Child` = Route A / `Factory` = Route B，issue #480）。
   合计 **60 个 `init` 属性 + 5 个构造函数参数**。
2. **工厂八条**：`Elements/Dsl.cs:130` / `:1886` / `:1891` / `:1893` / `:1895` / `:1904`（issue #479
   的点击模式，`ArgumentNullException.ThrowIfNull` + `about:blank` 哨兵 URI）/ `:1924` / `:1935`。
3. **fluent 六十九条**：`Elements/ElementExtensions.cs:828-1047` 四档接收者
   （容器 24 含 `Set`、段 19、`Run` 12、`Hyperlink` 14）。
   **容器那一档没有 `TextWrapping`，也没有 `IsTextSelectionEnabled`**——同名 fluent 属于
   `TextBlockElement`，不是一回事（本批据此删掉两条自造的，见下）。
4. **结构化相等五条 + 一条 Equals 臂**：`Core/Element.cs:1066` / `:1081` / `:1095` / `:1113` /
   `:1125`，加 `:711` 的 `ParagraphsEqual(ra.Paragraphs, rb.Paragraphs)`。
   官方为什么要手写这一族，`Core/Element.cs` 那段注释给了理由：记录自动生成的 `Equals`
   **按引用比数组**，而每轮渲染都重分配 `RichTextParagraph[]` ⇒ 永远判"变了" ⇒ 整篇重建 ⇒
   **用户正在框选的文本没了**。
5. **渲染**：`Core/Reconciler.Update.cs` 的 `MountInline:363` / `MountInlineUIContainer:415`
   （`:448` 的 `ReactorInlineUIRouteA` 附加 DP 就是 Route A 的标记）/ `MountParagraph:491` /
   `RebuildRichTextBlocks:505`（**先卸 Route A 内联再 `Blocks.Clear()`**，否则 WinUI 静默丢引用、
   Reactor 状态泄漏）/ `UpdateRichTextBlocks:541` / `TryIncrementalUpdateRichTextBlocks:572`
   （**先预检整棵树能就地改，再动手**，避免"跑了一半发现要重建"的子级抖动）/
   `CanUpdateInlineInPlace:672` / `CanUpdateInlineUIContainerInPlace:689` / `UpdateRunInPlace:736` /
   `UpdateHyperlinkInPlace:783` / `ApplyParagraphProperties:850` / `ApplyParagraphTextProperties:877` /
   `ApplyInlineTextProperties:926` / `Effective{FontWeight,FontStyle,TextDecorations}:982-988`
   （显式值优先于 `IsBold` / `IsItalic` / `IsStrikethrough` 速记，所以 `Run` 那一档传
   `includeFontShape: false`）/ `s_hyperlinkClickActions:1059`。

**UWP 面的投影事实（这一族的"能不能做"全部由编译器回答，不由记忆回答）**

| 事实 | 怎么拿到的 | 后果 |
|---|---|---|
| `Windows.UI.Text.TextDecorations` 在 UWP 投影里是**值类型** | 六条 CS0266 | 走 `UpdateNullable` 而不是官方的 `UpdateReference`；那个原语因此没有调用方，删掉 |
| `Control.FontWeight/FontStyle/FontStretchProperty` 与 `TextElement.*Property` **是两个不同的 DP** | 读代码时自查（编译器不报） | `native.FontWeight = …` 写的是 Control 那一支，`ClearValue` 却点名 `TextElement.*` ⇒ **静默清错属性**。已改为点名 Control 的 |
| UWP `RichTextBlock` **没有 `Text` 属性** | CS1061 一类 | 纯文本模式自己合成 `Paragraph` + `Run`（官方 `:522-526` 同一做法） |
| `Hyperlink.Click` 是 `TypedEventHandler<Hyperlink, HyperlinkClickEventArgs>` | CS0029 ×2 | 跳板委托的类型按编译器说的写，别按 WinUI 3 的记忆 |
| `IsTextSelectionEnabled` 是**不可空 `bool`** | CS0411 | 这一条不能用泛型差值原语，改成显式 `if (prev.X != next.X)` |
| 块/段/行内三档的排版与文字旋钮，UWP 面**一个都不缺**（`TextIndent` / `TextLineBounds` / `TextReadingOrder` / `OpticalMarginAlignment` / `SelectionHighlightColor` / `Language` / `FlowDirection` / `UnderlineStyle` / `IsTabStop` / `TabIndex` 全部有 DP） | 编译通过 | **这一族没有"平台做不到"的残差**，所以 §C5 里不给它记平台缺项 |

**改了哪些文件**

| 文件 | 改动 |
|---|---|
| `Elements/Elements.Text.cs` | 旧的两个 Element 类型 + `Blocks` 退场，换成官方七条裸记录（65 个成员逐条同名同型同可空性）；`Text` 从 `string?` **收窄成 `string`**，与官方 `:2966` 一致——宽松那一版是单向兼容（这边能传 null，官方那边吃 CS8604），而"双向都能原样搬"正是这一族存在的理由 |
| `Elements/Factories.Text.cs` | 官方八条工厂 + 本库自有四条（`CodeBlock` / `Paragraph(double, …)` / `Run(text, …)` / `LineBreak()`）；`MonoFontFamily` 常量渲染端与工厂共用 |
| `Elements/ElementExtensions.RichText.cs` | 官方 fluent 69 条逐条对应（23/19/12/14 + `Set` 在 `ElementSetExtensions.cs:123`）；**删掉自造的 `TextWrapping` / `IsTextSelectionEnabled` 两条容器档修饰符** |
| `Internal/RichTextCompare.cs` | 新增：官方五条比较函数 + `:711` 那一臂的对应物，`BrushesEqual`（`Color`+`Opacity`）与 `FontFamiliesEqual`（`Source`） |
| `Internal/Handlers.Text.cs` | 重写：挂载档 `Apply*` / 更新档 `Update*InPlace` / 增量主路径 `TryIncrementalUpdate`（预检在前、变更在后）/ Route A 经 `Reconciler.UpdateChildControl` 与 `UnmountChildControl` / Route B 只在**委托身份**变了才重算 |
| `samples/Reactor.Gallery/Gallery/SampleCodePresenter.cs`、`Gallery/Samples/RichTextBasic.cs` | 跟着新模型改；示例**故意只用官方语法**（`Paragraph(Run("…") with { IsBold = true })`、`.TextIndent(24.0)`），这样"示例能编"就顺带证明官方写法能编 |

**没锁住的东西一律补了哨兵**：新增 `tests/Reactor.Core.Tests/RichTextFamilyTests.cs`（6 项）——
判据是"**记录上声明的每一个旋钮，渲染侧的挂载档与更新档、相等判定侧的比较档三头都必须认它**"，
窗口按方法名切（不是整文件 `Contains`，否则"只在 Mount 出现过"会被当成两头都认），
外加两刀变异反向对照（从 `UpdateBlockProperties` 抹掉 `TextIndent` 那一笔、
从 `ParagraphPropertiesEqual` 抹掉 `CharacterSpacing` 的比较），两刀都当场变红，
改完逐字节还原。

**写哨兵时自己踩的三个坑（都已修，记下来给下一批）**：① 方法头正则原先只列
`private|internal|protected`，而比较那一半是 `public static` ⇒ **六张比较窗口全取空**，
"漏了 6 个"报的是判据瞎了；② 表达式体成员（`EffectiveFontWeight(…) => run.FontWeight ?? …`）
被 `IndexOf('{')` 当成"正文从下一个方法开始" ⇒ 粗体/斜体/删除线在两头都读不到，
变异点也找不着；③ 名字互为后缀（`CanUpdateInlineUiContainerInPlace` 包着
`UpdateInlineUiContainerInPlace`）⇒ 后者的窗口取成前者的正文，`Factory` 凭空消失，
报出一条假旋钮。第三条的形状与 §A13 那条"全文件 `IndexOf` 先撞上挂载路径那份"同源：**按名字定位
一律要加左边界**。

**尺子与读数**：库 Debug x64 编译 **0 警告 0 错误**；无头套件 **1864 项全绿**（前值 1858，本批 +6）；
打包示例走**隔离编译**（复制到 `%TEMP%\reactor-parity-build`、`ProjectReference` 换成框架工程绝对路径、
清掉 `bin`/`obj` 重编）**0 警告 0 错误**——这一步是手工 bash 做的（本机没有真 Python，
`tools/parity/build_probe.py` 跑不了），且**没有原地构建过 `samples/Reactor.Gallery`**
（那会毁掉 VS 的 MSIX 布局）。**这条配方在 W3 那批补了两条硬约束**（`-p:Platform=x64` 必须给，
否则 `MSB3779：Microsoft.VCLibs 14.0 不支持 Any CPU`；换过 `ProjectReference` 之后必须
`rm -rf obj bin` 再离线 `dotnet restore`，否则旧包还在绑、报错形状与真失败一模一样），
见 `docs/parity/api-gap.md` §24.11；探针 `--full` **那一批的读数**是 real 42 点 / 29 名
（本族关掉 `RichTextParagraph` 那 2 点），口径与作废账写在 `docs/parity/api-gap.md` §18。
**这两个数已经不是现行值**——现行读数以 `docs/parity/compatibility-roadmap.md` §0 为准
（W3 之后 real 32 点 / 27 名，重跑表在 §24.3），本节只留作历史批次存档。

**做不到、明说（这一族的四条残差，全部登记进 §C5）**：① `Reconciler.RichTextScrollAnchor.cs`
整份 557 行没搬（#487 缓解 + #717 的 `MinHeight` 钉住）——**这是本族最大的行为差**，
不是平台做不到，是没排上；② 官方"重渲染高亮"开关（`HighlightReconcileChanges`）没有，
`MarkModified` 是空实现；③ 行内链接的回调表与官方不同机制（附加属性 + 闭包，不是
`sender` 查表），语义同、实现不同，理由与取证在 §18.3；④ **运行期证据为零**——
"选区在增量更新后真的还在""Route A 内联的 Slider 拖动状态跨渲染活下来""`Blocks.Clear()`
之后钩子与池化后代没有泄漏""改小 `MaxLength` 之类的文本引擎行为"这些只有真机能判，
无头面引不到 `Windows.UI.Xaml`，造不出 `RichTextBlock`。
真机验收清单在 `RichTextBasic` 页与画廊的代码块页（框选一段文本 → 改一次状态 → 看选区是否被冲掉）。


---

### A15. P1 快赢一族：`Header(string)` 六条 + 独立图标元素 + `AccessibilityHidden` 简写 【原文 + 源码确证】

这一族补的全是"**名字早就对了，差的是签名或形状**"那一档：探针 real 桶从 **42 点 / 29 名**
走到 **38 点 / 26 名**（逐档实测与口径见 `docs/parity/api-gap.md` §19.1）。
三件事各自都不大，但**每一件事都现场抓到一条我们自己写下的错话**——所以这一节的重点
不在"补了几个 API"，在"三条平台断言被现读推翻、并留下取证命令"。

**官方口径（逐条现读本机克隆）**

1. **`Header(string)` 只有六条**：`src/Reactor/Elements/ElementExtensions.cs` 的 `:1463`(TextBox) /
   `:1503`(ComboBox) / `:1535`(Slider) / `:1560`(ToggleSwitch) / `:1606`(PasswordBox) /
   `:1620`(AutoSuggestBox)，形状一律 `el with { Header = header }`，参数是**非空 `string`**。
   复核：`grep -nE "Header\(this " $O/Elements/ElementExtensions.cs` ⇒ 恰好这六个接收者。
2. **独立图标**：`Core/Element.cs:2858` 的 `public partial record IconElement(IconData Data) : Element`，
   `Data` 那半边是判别联合（`:2845-2850`，六条 `IconData` / `SymbolIconData` / `FontIconData` /
   `BitmapIconData` / `PathIconData` / `ImageIconData`）；record 上挂
   `Core/Element.Icon.cs` 的 `[GenerateReactorDescriptor(typeof(WinUI.IconElement))]` +
   `[WrapPolymorphic(nameof(ResolveIcon), Reconcile = nameof(PatchIcon))]`；
   解析器 `Core/V1Protocol/IconResolver.cs`：`ResolveIcon(IconData, string)` `:51`，
   **Symbol 臂带 `?? new WinUI.SymbolIcon(Symbol.Placeholder)`（`:57`）**，`ResolveIconString` `:73`
   （`:69-72` 的注释说明它同时接符号名与**裸字形串**），`ResolveIconSource(string?)` `:89`，
   `ResolveIconSource(IconData)` `:107`（**这一臂没有 Placeholder 兜底**），
   `CreateFontIcon` `:133`、`CreatePathIcon` `:154`、`ParseSymbol` `:166`
   （现读 `src/` 全仓**零调用方**，别把它当行为依据）。
   工厂三条 `Elements/Dsl.cs:1956/1959/1962`（`Icon(IconData)` / `Icon(Symbol)` / `Icon(string)`）；
   另有 `:1940-1952` 五条**数据**工厂（见下面第①条残差）；`.Set` 那条是 `ElementExtensions.cs:2581`。
3. **`AccessibilityHidden` 只是简写**：`ElementExtensions.cs:3102-3107`，
   本体是 `ModifyA11y(el, new AccessibilityModifiers { AccessibilityView = …Raw })`；
   官方 `Core/Element.cs` 里**没有** `AccessibilityHidden` 这个成员——**它不是新槽**，
   所以"`.AccessibilityView(Raw)` 与 `.AccessibilityHidden()` 必须同行为"是结构上的必然，
   不需要另写一份状态。官方注释里的示例就是 `Icon(decorativeGlyph).AccessibilityHidden()`，
   真实调用点 `samples/a11y-showcase/App.cs:42`。

**我们这边的落地**

| 文件 | 改动 |
|---|---|
| `Elements/ElementExtensions.Header.cs`（新） | 官方六条 `Header(string)`，逐条带官方行号；与库自有的**零参** `Header<T>()`（`NamedStyles.cs:58`，挂 `HeaderTextBlockStyle`）按元数共存 |
| `Core/IconElement.cs`（新） | `public record IconElement(IconData Data) : Element;` + 形状对照头注（**不是移植头**，理由同 §A14 的 18.4：官方那半截由生成器发，逐行比必然满屏差异） |
| `Elements/Factories.Template.cs` | 官方三条 `Icon(IconData)` / `Icon(Symbol)` / `Icon(string)`（`Dsl.cs:1956/1959/1962`）；**四个老工厂一字未动**，分歧记账见第①条残差 |
| `Internal/Handlers.Icons.cs` | 新增 `IconResolver`（五族 × 控件/IconSource 两侧 + `PatchIcon`）与 `IconElementHandler`；`IconElements.From` / `IconSources.From` 各加一条 `case Microsoft.UI.Reactor.Core.IconElement standalone:`（图标槽两侧都认识新记录）；`ParsePathGeometry` 取代三处 `Geometry.Parse` |
| `Internal/ElementHandler.cs` | `IElementHandler.CanReuse` + `protected virtual CanReuse(...) => true`；注册表加 `Register<Microsoft.UI.Reactor.Core.IconElement, IconElementHandler>();` |
| `Internal/Reconciler.cs` | `CanPatch` 长出**第三条臂**（问 handler）；`BuildIcon` 的返回类型限定成 `WuControls.IconElement?` |
| `Elements/ElementSetExtensions.cs` | 官方 `:2581` 那条 `Set(this Core.IconElement, Action<WuControls.IconElement>)`；头注数字跟着动（75→76 条、25→24 条给不了、62→63 同名） |
| `Internal/Handlers.{Menus,Template}.cs` | 与平台图标基类同名的那一侧一律 `WuControls.` 限定 |
| `Elements/ElementExtensions.Input.cs:268` | `AccessibilityHidden<T>` = `AutomationAccessibilityView(el, AccessibilityView.Raw)` 的简写，**不开新槽** |

**机制差（图标这一件绕不过去）**：官方那条 record 靠生成器发
`IDecoratorElementHandler<IconElement>` + Pattern-A 静态注册；我们没有那台生成器，
所以"数据 → 具体控件"与"同族就地改"两半都手写。真门槛是**换族必须重建**：
官方用 `PatchIcon` 的 `default: return false` 表达（`Element.Icon.cs`），
而我们的 `TryUpdate` 返回 false 会被 `PatchCore` 当异常抛——
⇒ 复用判定必须**发生在 patch 之前**，于是给 `IElementHandler` 加了第三条臂 `CanReuse`（默认 `true`）。
这条臂有一条硬纪律：**只许比载荷的运行类型，不许比整元素 `Equals`**——
后者会把 `.Set` 每帧新建的委托数组也算成"变了"，于是 patch 退成逐帧重建，
焦点、动画、滚动位置一起没（`SetContractTests` 与 `IconFamilyTests` 各钉一半）。

**UWP 面的投影事实（这一族的"能不能做"全部由现场取证回答；本批改判了自己文档里的三条）**

| 事实 | 取证命令 | 后果 |
|---|---|---|
| `Windows.UI.Xaml.Media.Geometry` **没有 `Parse`** | 编译当场 CS0117 ×3；`ilspycmd` 读 `UnionMetadata\10.0.26100.0\Windows.winmd` 的静态成员表：只有 `Empty` / `StandardFlatteningTolerance` / `TransformProperty` | 本仓原先那句"UWP 有 `Geometry.Parse`、本机探针实测可编"是**错的**，就地作废。又因为 `Geometry` 是 `[Composable] + [WebHostHidden]` 且无内容属性，**也不能**像官方那样拿 `<Geometry …/>` 当 `XamlReader.Load` 的根 ⇒ 改成装一只 `Path` 读它的 `Data`（机制不同、语义相同）。刻意**不缓存**：UWP 的 `Geometry` 不能 freeze，共享实例会把 `Transform` 泄漏给下一个消费者 |
| 平台 `Windows.UI.Xaml.Controls.IconElement` 派生自 **`FrameworkElement`**，**不是 `Control`** | `ilspycmd -t Windows.UI.Xaml.Controls.IconElement …Windows.winmd` ⇒ `public class IconElement : FrameworkElement, IIconElement` | 三处注释先前写"派生自 `Control`（实测）"——**比编译器实际告诉我们的多说了半截**。结论不受影响（`FrameworkElement` 本身就是 `UIElement`，满足 `where TControl : UIElement`），同批改判 |
| UWP 与 WinUI 3 的 `Symbol` 表**逐名逐值相同**（各 **197** 条） | 两份本机元数据对拍：`ilspycmd -t Windows.UI.Xaml.Controls.Symbol`(UnionMetadata 10.0.26100) 与 `ilspycmd -t Microsoft.UI.Xaml.Controls.Symbol`(本机 WinAppSDK 1.8 的 `Microsoft.WinUI.dll`)，`name = value` 排序后 `diff` **零差异** | 推翻本仓那句"官方 `Symbol` 表比 UWP 大，官方独有符号名要靠字形兜底"。那条兜底按官方注释是给**裸字形串**用的。<b>观感差仍然存在但成因换了</b>：同一码位在 WinUI 3 由 Segoe Fluent Icons 画、在 UWP 由 MDL2 画——名与值都对得上，形状不一定一样，**这条只能真机判** |
| `SymbolThemeFontFamily` 这个键在 WinUI 2 里的**值**，本机没有可读的定义 | `grep -rn "x:Key=\"SymbolThemeFontFamily\"" tools/` ⇒ 空（`tools/winui2-ref` 只有四处 `{ThemeResource …}` 的**用法**） | 官方兜底是两支 `"Segoe Fluent Icons, Segoe MDL2 Assets"`（`IconResolver.cs:19`），我们只兜 MDL2 一支；复合族名在 UWP 的 `new FontFamily(string)` 里按不按 fallback 列表解析**拿不到运行期证据** ⇒ 记为真机项，不写成事实 |
| `Microsoft.UI.Xaml.Controls.ImageIcon.Source` 的声明类型是 `Windows.UI.Xaml.Media.ImageSource` | 编译通过（塞 `BitmapImage` 是向上转） | 不需要像官方那样换类型 |

**同名这件事（CS0104）**：新增的 `Microsoft.UI.Reactor.Core.IconElement` 与平台图标基类撞名。
官方同一件事的写法是 `WinUI.IconElement`（平台）/ `Core.IconElement`（自己），
我们沿用仓里既有的别名 `WuControls = Windows.UI.Xaml.Controls`，五个文件各自加了限定与一段说明。
**编译器不提醒写反的方向**：只 import 一侧的文件里裸写 `IconElement` 完全合法，
所以这一族由哨兵盯着——"同时 import 两个命名空间的文件里，代码（注释与字符串剥掉之后）
零裸写 `IconElement`"，配"限定出现 ≥10 次"的正对照（防止判据在空集合上自娱自乐）
和"把一处限定名退回裸名必须转红"的变异自证。

**`Header` 的两件同名事**：零参 `.Header()` 换的是**页眉样式**（本库自有，官方没有这条具名样式），
带参 `.Header("用户名")` 设的是**标签**（官方六条）。C# 按元数决议，互不打断；
参数刻意用非空 `string` 与官方逐字一致——一加 `= null` 就凭空造出"零参那条也能接"的歧义路径，
上面那件命名分歧会从"读代码要小心"升级成真的编译错误。

**没锁住的一律补了哨兵**（`dotnet run --project tests/Reactor.Core.Tests -c Debug`，
本批 **1919 项全绿**；§A16 之后现行 **1947**）：
`HeaderFluentTests`（15 项：接收者集合现读官方、取不到判红；逐条反查"记录声明了 + handler 真写进控件"两头；
改名与注释两刀变异对照）、`IconFamilyTests`（28 项：记录形状、三条工厂的
`type => arg : ret` 集合与官方对拍 + 三类入口正对照、五族分派齐全 + 删族变异、
**Symbol 臂兜底两侧不对称对齐**（官方 `:57` 有 / `:110` 没有，我们恰好一样）+ 抹掉兜底的变异、
接线（注册 / `TControl` / Mount 走 `ResolveIcon` / Update 走 `PatchIcon` /
`CanReuse` 只比运行类型且没有 `Equals(` / 图标槽两侧 / `CanPatch` 里有 `CanReuse(` 这一臂）、
CS0104 纪律 + 退回裸名的变异）、`TypeRampTests` +3（官方那条是简写不是新槽、我们落回 `Raw` 那一臂、
没有另开槽也没有第二处写入点）、`SetContractTests` +4（限定名反查、短名塌缩不撞、
官方 87 条里我们没覆盖的那批 == 24 条名单、这 24 条确实都还没有挂载身份）。

**尺子与读数**：库 Debug x64 **0 警告 0 错误**；无头 **1919 全绿**——本批四组共
15 + 28 + 3 + 4 = **50** 项，§A14 那批记录的是 1864，**中间那 5 项不是本批的**
（本批之前那笔 a11y/#38 复核哨兵补的，本节没有逐名去追）；
`port_diff.sh` 复跑 **52 比 / 40 同 / 12 实质差异 / 0 定位不到，退出码 0**（本批没有逐行搬运的文件）；
探针四档 **42/29 → 41/28 → 41/28（同一格换名）→ 38/26**，
吞报在名字层也成立那件事写在 `docs/parity/api-gap.md` §19.2，`Page` 改判出局写在 §19.1。
**补完第②条残差里那条"空符号名兜底"（官方 `:57` 那半截）之后又重跑了一次 `--full`（退出码 0）：
读数一字未动**——这条不是推理，是那一次复测的数（`Icon` 那三种写法探针语料里本来就能编过，
少的那半截只在运行期发作，正是 §19.6 说的"形状与行为这两本账不互通"）。

**做不到、明说（三条残差，全部进 §C5）**：

① **图标模型分歧**（要拍板，不是补漏）：官方 `Dsl.cs:1940-1952` 那五条同名工厂返回的是
**`IconData`**，我们这五条返回**元素记录**；官方还有七处
`public IconData? IconElement { get; init; }` 槽属性（`Element.cs:2738/2823/2831/2835/2839/2867/2874`），
槽名就叫 `IconElement`，我们的同名槽位一律是 `Element?`、**本库里没有一个叫 `IconElement` 的属性**。
后果是 `Icon(FontIcon("…"))` 这类写法从"名字都没有"改口成 **CS1503**（本批实测 30→31），
而 CS1503 是形状码、不进探针的名字表 ⇒ **这笔账不体现在点/名里**，只能在图标模型那一批单独结。
本轮**只增不动**（新增三条工厂与一条记录，四个老工厂一字未改）。

② **运行期证据为零**：`ParsePathGeometry` 那只临时 `Path` 的解析结果是否与官方 `<Geometry>` 版同形、
`SymbolThemeFontFamily` 在真机上到底取到哪一支字体（以及只兜 MDL2 会不会缺字）、
空符号名的 `SymbolIcon(Placeholder)` 观感、换族那一帧是否真的重建——
无头面引不到 `Windows.UI.Xaml`，四条都造不出控件，**只能用户在 VS 里跑**。

③ **`Mount` 物化不出控件时我们抛**（→ 可见的"构建失败"占位块 + 日志），
官方那条 null 路径由生成器处置，源码看不到 ⇒ 这一处的下游行为属已知盲区（同 §A13 的生成器盲区一条）。

---

### A16. 名字层三条别名：`RequestedTheme` / `LiveRegion` / `WithContextFlyout`（槽早就有，缺的只是名字） 【原文 + 源码确证】

**官方口径（现读 `src/Reactor/Elements/ElementExtensions.cs` + `Core/Element.cs`）**：

| 官方那条 | 官方函数体写到哪条槽 | 槽的声明 |
|---|---|---|
| `:171` `RequestedTheme<T>(this T el, ElementTheme theme)` | `ModifyLayout(el, new LayoutModifiers { RequestedTheme = theme })` | `Element.cs:2417` `public ElementTheme? RequestedTheme { get; init; }` |
| `:3122` `LiveRegion<T>(this T el, …AutomationLiveSetting mode = …Polite)` | `ModifyA11y(el, new AccessibilityModifiers { LiveSetting = mode })` | `Element.cs:2517` `public Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting? LiveSetting { get; init; }` |
| `:588` `WithContextFlyout<T>(this T el, Element contextFlyout)` | `Modify(el, new ElementModifiers { ContextFlyout = contextFlyout })` | `Element.cs:2146` `public Element? ContextFlyout { get; init; }` |

**我们这边三条槽早就有、也早就接线**，缺的只是公开名——探针响的是 CS1061
报出的"类型.成员"串（`BorderElement.RequestedTheme` 2 点、`StackElement.RequestedTheme` 1 点、
`StackElement.WithContextFlyout` 1 点、`TextBlockElement.LiveRegion` 1 点）。落地方式是**转发**，
不开第二个字段、不写第二处实现：

| 我们的文件 | 新增公开名 | 转发到（既有那条） | 我们的槽 | 消费点（现读） |
|---|---|---|---|---|
| `Elements/NamedStyles.cs` | `RequestedTheme<T>` | `Theme<T>` | `ElementModifiers.RequestedTheme` | `Reconciler.cs:2123-2125` `WriteIfChanged(… framework.RequestedTheme …)` |
| `Elements/ElementExtensions.Input.cs` | `LiveRegion<T>`（默认 `Polite`） | `AutomationLiveSetting<T>` | `…AutomationLiveSetting` | `InputApplier.cs:429` |
| `Elements/ElementExtensions.Input.cs` | `WithContextFlyout<T>` | `ContextMenu<T>` | `…ContextMenu` | `InputApplier.cs:135` `if (mods.ContextMenu is { } menu)` |

**这一族的假闭环风险单独立一组哨兵**（`FluentAliasTests`，28 项，已登记 csproj + `Program`）：
名字层只问"有没有这个名字"，于是"同名但转发到另一份实现"与"给官方名单开一条槽"两种做法都能打绿。
这组判的是三条链——官方那头写到哪个槽（外部预言，现读）→ 我们这条必须是转发 →
那条槽在 `Elements/` 里**只有一个写入点**且在 `Internal/` **真被读走**；
外加两种变异自证（把别名改名、把转发改成"自己再写一份"）与一条空气对照（注释里的别名不算数）。
`LiveRegion` 还钉默认值：缺 `Polite` 的话官方那句 `.LiveRegion()` 会 CS7036。

**撞到的一条 CS0119（值得记住，不是笔误）**：`AutomationLiveSetting.Polite` 作默认值时报
"是一个方法，这在给定的上下文中无效"——在 `ElementExtensions` 的类作用域里，
`AutomationLiveSetting` 先绑到**同名的那条扩展方法**，把枚举类型名挡住了。
参数类型与默认值都改成全限定名才编得过。官方那条签名同样是全限定写的（`Microsoft.UI.Xaml.Automation.Peers.…`），
多半被同一件事绊过：**官方原文里"写全名"的地方往往就是坑**。

**一处已知分歧没动**：官方右键浮出层的修饰符字段叫 `ContextFlyout`、我们的叫 `ContextMenu`
（两边类型都是 `Element?`）。本批只对齐调用面，改槽名连带动到 `InputApplier` /
`FlyoutContent` / 既有哨兵 / 我们自己已发布的 `.ContextMenu(...)` 写法，留作单独一批；
这条分歧由 `FluentAliasTests.DeviationPin` 钉着，哪天对上而判据没跟着改它会红（已同步进 §C5）。

**尺子与读数**（两把尺子这次同向，但等式不等，别互借）：探针 real **38/26 → 33 点 / 22 名**
（CS1061 15→10、去重错误 496→491、独立卡点 467→462、分桶覆盖 417→412），
其中 `RequestedTheme` 一名卡两点；`api_gap.sh` 修饰符 **401 / 127 → 130 / 85 → 88 / 316 → 313**，
其余四面一字未动 ⇒ 五面名义缺口 **414 → 411**，正好等于这三条别名。
**"编译零错误的文件"仍是 214**：这 5 点所在文件各自还有别的卡点，点数下降 ≠ 文件转绿。
库 Debug **0 警告 0 错误**，无头 **1947 项全绿**，`port_diff.sh` 退出码 0（本批无逐行搬运的文件），
`run_probe.sh --full` 退出码 0。全表与逐名对号见 `docs/parity/api-gap.md` §20.1。

**做不到、明说**：本批三条都是**转发到既有实现**，既有那条本来就有的真机行为没有新增，
所以本批**没有新增运行期风险，也没有新增运行期证据**——`.RequestedTheme(Dark)` 的子树继承、
`.LiveRegion()` 的读屏播报、`.WithContextFlyout(MenuFlyout(…))` 的右键弹出，仍然只有用户在 VS 里跑得出来。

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

### B5. `SettingsCard` 的 `IsClickEnabled`：官方不推导，我们推导 【事实·第八把尺子这一批新增】

**官方的形状**：官方**没有库层的 SettingsCard 工厂**——`src/` 里 `SettingsCard` 只出现在
`Reactor.Wrappers.Abstractions/WrapperAttributes.cs`（1 处）与
`Reactor.Wrappers.Generator/WrapperGenerator.cs`（4 处），`Reactor.xml` 与
`reactor.api.txt` 各 0 处。也就是说它是**由生成器从 Toolkit 控件的依赖属性直接包出来的**，
`isClickEnabled` 保持控件自己的默认 `false`。所以官方示例里两个是一起写的
（`samples/apps/wct-controls/Program.cs`）：

```csharp
SettingsCard(header: "About", description: …, isClickEnabled: true, onClick: () => setClicks(clicks + 1))
```

**在官方那一侧，只写 `onClick` 不写 `isClickEnabled: true`，卡片点了没反应**——
不是 bug，是"直包装"这个词的定义。

**我们的偏离**：`SettingsCardElement.IsClickEnabled` 是 `bool?`，`null`（默认）时由
`OnClick` 推：**给了点击回调就算要点**（`Internal/Handlers.Template.cs` 的
`ResolveClickEnabled`，挂载与更新两条路共用同一个出处，`CallShapeTests` 按"裸写一次都不许有"守着）。

**为什么值得偏离**：Toolkit 的 `IsClickEnabled=false` 让这张卡片在 UIA 里退化成
不可交互的分组——这不是理论，`UwpApp/LabPages.cs:602-606` 那段取证注释就是踩过之后写下的。
"能点、但辅助技术看不见它是个按钮"比"多写一个参数"严重。

**代价，必须如实记账**：从我们这里往官方方向迁移调用点，
`SettingsCard(header: "About", onClick: f)` **两边都编得过，到官方那一侧静默失灵**。
这是本条偏离唯一的、也是真实的代价。反向（官方→我们）没有这个问题，
我们收 `isClickEnabled` 这个具名参数（本批补的，参数名与默认值都按官方示例对齐）。
显式写 `isClickEnabled: false` 可以逐点取消这层推导。

---

### B6. `Expander` 的回执通道与受控开关：我们用 DP 监视 + 回调存在性当闸门 【事实·第八把尺子这一批新增】

**官方的形状**（`src/Reactor/Core/V1Protocol/Handlers/ExpanderHandler.cs:36-40, 50-51`）：
官方在 WinUI 3 上跑，订阅的是 `Expanding` / `Collapsed` 两个事件作为回执通道；
受控下发用 `ReactorBinding.WriteSuppressed` 抑制回声，写回判据是
`if (newEl.IsExpanded.HasValue && exp.IsExpanded != newEl.IsExpanded.Value)` ——
即：**有声明值且控件当前值不等于声明值时才写**。

**我们的偏离一：回执通道不用事件，改用依赖属性监视。**
不是"比官方聪明"，是本地证据不够：官方跑在 WinUI 3 上，那两个事件确实会抛；
我们跑在 WinUI 2 上，而 `tools/winui2-ref/dev` 里**没有 Expander 源码**
（只有 Breadcrumb / ItemsRepeater / NavigationView / RadioButtons），无法确认它在
"框架写入"与"用户点击"两条路径上分别抛不抛。相邻的 Toolkit `SettingsExpander` 就有过这种前科——
它的 `Expanded` / `Collapsed` 声明了却**没有任何一处 .Invoke**
（`tools/ctk-ref/SettingsExpander.Events.cs:12、17`），订阅了永远收不到，于是"点了没反应"
（见 `docs/winui2-source-notes.md` §13.1）。
`RegisterPropertyChangedCallback` 不依赖这种猜测：**依赖属性的有效值一变就通知**，
这是 UWP `DependencyObject` 自己的语义，不需要读控件源码。

**我们的偏离二：受控与否的开关不是 `Optional<bool>`，而是"有没有给展开回调"。**
官方的 `isExpanded` 是 `Optional<bool>`，不传就是 `Unset` → 永不写回；
我们的 `ExpanderElement.IsExpanded` 是 `bool`（默认 `false`），没有 `Unset` 可表达。
换成 `Optional<bool>` 是破坏性改动（读它的代码要跟着改），另账待批。
所以这里的等价物是：**给了 `onIsExpandedChanged` → 受控（按官方判据写回）；
没给 → `defaultValue`（只在声明值自己变了时才写）**。
工厂签名把回调放在第五位（官方在第四位），因为第四个位置被我们独有的 `headerIcon` 占了——
换成官方那个次序会破坏现有按位置传 `headerIcon` 的调用点，而具名写法两边都成立。

**代价，必须如实记账**：只给回调不给 `isExpanded`（它于是恒为 `false`）会被判成受控，
用户一点开、下一轮重渲染就合上：这不是 bug，是受控语义本身，但它是这次改动新出现的坑，
已在工厂 XML 注释里写明。真正的无痛方案是把 `bool` 换成 `Optional<bool>`，
那会把"不给 isExpanded = Unset = 从不写回"这条官方语义原样搬过来，同时消除上述脚雷；
这个破坏性改动已列入 `docs/parity/api-gap.md` 的调用形状一节待批清单。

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
2. **作用域的粒度不同——这条欠账已在 `.Set` 那条路上还掉（§A10，2026-10-18）**。
   官方的 scope 挂在**控件**的那份 state 上，一次罩住这个控件所有带值的 DP；我们的窗挂在
   **每张守卫表**上（`ValueEcho` / `TextEcho` / `CheckEcho` …），
   一个批里若同时写了两张表管的属性，就得开两个嵌套窗。
   **框架自己的写入仍是这种单表窗**（那 19 处 `using (Xxx.Silence(control))` 一处没动，
   它们的表名是明确的，嵌套两三个是诚实的成本）；
   而"事先不知道用户会碰哪张表"这一句**本来就是 `.Set` 的情形**，
   所以新增 `EchoGuard.SilenceAll(control)`：按弱引用登记表遍历该控件在所有表上的闸门，
   一次开 N 只窗、由一个把手统一关（`SetterApplier.ApplySilently` 就是它的唯一调用方）。
   表的结构没动，也不必动。

> 一键复核（原文与我们的三条特征，各自一条命令）：
> ```bash
> grep -n "counter remains\|EchoSuppressScopeDepth\|cleared unconditionally" \
>   /d/fluentapps/repos/test/microsoft-ui-reactor/src/Reactor/Core/ChangeEchoSuppressor.cs
> grep -n "_silenced\|Silenced++\|public SilentWindow Silence" Reactor.uwp/Internal/EchoGuard.cs
> grep -rn "using (.*\.Silence(" --include=*.cs Reactor.uwp/Internal | grep -vc "///"   # 当前 19
> grep -n "SilenceAll\|SilenceScope\|Instances" Reactor.uwp/Internal/EchoGuard.cs        # §A10 的广播窗
> grep -n "ApplySilently\|SilenceAll" Reactor.uwp/Internal/SetterApplier.cs Reactor.uwp/Internal/Reconciler.cs
> ```
> 注意最后一条：`Reconciler.cs` 里**不该**出现 `EchoGuard` 这个词——
> 开闸/跑回调/关闸整套收在 `SetterApplier.ApplySilently` 里。
> 这不是洁癖：`EchoContractTests` 第十一道认"类体里出现过 `EchoGuard` ＝这个类持有回声表"，
> 而 `Reconciler` 订阅的是 TextBox 文本选区，一旦被那句话点名，就得为它逐件答复六件套判据。
> 当时的两个选项（放宽启发式 / 给一个不该进 census 的类登记 6 条豁免）都会让判据变钝，
> 所以选的是把 token 挪到它该待的地方。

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

### C5. 迁移探针 real 桶里"做不到就明说没修"的条目（2026-10 复核）

探针 `tools/migration/run_probe.sh --full` 的 **real 桶**是排期队列。本轮把能纯数据/纯 BCL
移植的都补齐（见发布说明），**剩下这几类是有意不补**，逐条说明依据，避免下轮重复排查：

- **Window 宿主层**（`WindowSpec` / `UseWindow`·`UseWindowPosition`·`UseWindowSize`·`UseReducedMotion` 钩子）：
  依赖 WinUI 3 的 `Microsoft.UI.Windowing.AppWindow` + Win32 消息泵 + `ReactorWindow`，
  UWP 没有等价主机。**值语义那层已经补全**（`Core/WindowEnums.cs` 的 11 个枚举 + `AspectRatioBasis`），
  规格类型与窗口钩子本体不补——补了也没有能驱动它的主机。
- **Diagnostics**（`ReactorSourceMap` 等）：官方靠**编译期 Interceptors** 把 `CallSite` 落到元素上，
  运行时 `Enabled` 只是那道闸门。我们没有 interceptors 基础设施，只补一个空 `Enabled` 开关＝自欺，故不补。
- **Reconciler**：官方暴露 `Reconciler` + 泛型 `RegisterType<TElement,TControl>(mount,update)`；
  我们是 `ElementHandlerRegistry` 按 handler 类注册的设计。要"对齐"得把内部 Reconciler 翻成 public 泛型注册表，
  属结构差，不是补一个名字能解决的（也不该为了探针绿去把内部类型 public 化）。
- **`Page`（假阳性，非缺口）**：官方 `Page<TItem,TCursor>` 是数据分页 record，我们**已有**
  （`Core/InfiniteResource.cs:36`），`Page<string,string>` 调用点本来就编得过。探针把 XAML 基类
  `class PageA : Page`（arity 剥离后）误并进来了。曾误建 `Core/Page.cs` 造成 `CS0104` 二义，已删。
  **这不是缺口，别再当队列项处理。**
- **Flex 修饰符**（`TextBlockElement.Flex` / `StackElement.Flex`）：**调用点语法层已落（#16）**——
  `FlexAttached` 记录 + `ElementModifiers.Flex` 槽 + `FlexExtensions.Flex<T>(grow, shrink, basis,
  minWidth, minHeight, alignSelf, position, left, top, right, bottom)`（照搬官方 11 个具名参数与
  grow/shrink/minWidth/minHeight 那 4 条非负/有限校验）+ `Flex(...)` / `Flex(FlexDirection, ...)`
  工厂，官方 `.Flex(...)` 写法能原样编过并把值存进 `Modifiers.Flex`；钉在 `FlexShapeTests`。
  **但真正消费这些值的是官方 978 行 `FlexPanel.cs`**——一个用移植过来的 Yoga 引擎（见 A9）做
  Measure/Arrange 的自定义 `Panel`。它在 UWP 的适配 + 真机验证是**独立任务 #15**（platform-adapt：
  `XamlRoot.RasterizationScale` 这类 WinUI3-only 调用要换、宿主 `Panel` 要接进我们的 handler 注册表）。
  所以这一条是"**语法层已闭环、行为层待宿主**"，不是"布局已经生效"——探针关的是那 3 个调用点，
  不等于 flex 已经能排版。
- **`RichTextParagraph`：已关（§A14，2026-10-19）**。官方 rich text 那棵裸记录树
  （`RichTextParagraph` / `RichTextInline` / `RichTextRun` … + `RichTextBlockElement.Paragraphs`）
  现在在我们库里是**同形状 + 真渲染 + 增量更新**，旧的"rich text 全用 Element 子树"那套
  连同 `Blocks` 一起退场，没有留"挂着但不渲染"的别名。探针 real 桶里那 2 个点随之消失
  （42 点 / 29 名，口径见 `docs/parity/api-gap.md` §18.5）。
  这一族**没有任何"平台做不到"的记项**：块/段/行内三档的排版与文字旋钮，UWP 面一个不缺
  （编译器逐条给的答案，见 §A14 的投影事实表）。
- **富文本的滚动锚定整族没搬（本族队列首位，也是本轮最大的行为残差）**：官方
  `Core/Reconciler.RichTextScrollAnchor.cs` **557 行**——issue #487 的缓解（改内联段里的
  `Run.Text` 会让文本引擎重测、`ScrollViewer` 把偏移夹到变小过的 `ScrollableHeight`，
  于是"一碰内联控件滚动位置就跳回顶部"）+ #717 的根因修复
  （`PinExtentAcrossInlineUiMutation`：变更后把块的 `MinHeight` 钉在塌陷前的高度几帧）。
  它用的三样东西 UWP 面上都有对应物（`DispatcherQueue`、附加属性、`MinHeight`），
  **所以"没搬"是排期，不是做不到**——但它五个机制全靠逐帧时序，无头面一条都验不了，
  搬的那天要先有真机页面能复现"跳回顶部"。同一族的官方留痕开关
  （`ReactorFeatureFlags.HighlightReconcileChanges`，`Reconciler.cs:281-301` +
  `Reconciler.Update.cs:254`/`:1127`）我们也没有，`MarkModified` 因此是空实现——
  这两个是同一件事的两半（一个诊断、一个修复），一起排。
- **富文本行内链接的回调表与官方不同机制**：官方 `s_hyperlinkClickActions`
  （`Reconciler.Update.cs:1059`）+ 静态处理器 + `TryGetValue(sender)`（`:1065`），
  我们改成附加属性存槽 + 每控件闭包（`Handlers.Text.cs` 的 `ClickSlot`）。
  **语义照搬（订阅一次、之后只换委托），机制故意不同**——拿 `sender` 查引用相等的表
  在 RCW 换包装时会静默失灵，本仓真机犯过，`DetachedContractTests.SenderIdentity` 扫全目录拦它。
  这条差异要留在文档里，是因为它**看起来像"我们没照官方搬"**，实际是官方那半截在我们的平台上是错的。
- **属性注解七特性＝假闭环（40 个调用点被"编得过"骗过去了）** 【本机现读，2026-10-18】
  `dfb1364` 那笔把 `PropertyCategory` / `PropertyDescription` / `PropertyDisplayName` /
  `PropertyHidden` / `PropertyOrder` / `PropertyReadOnly` / `ReactorSourceTransparent`
  七个特性**只写成声明**（`Core/PropertyAttributes.cs`，55 行），提交说明自己就写了
  "UWP 侧没有 PropertyGrid 消费方，补声明让调用点能编过……运行时不生效"。
  于是探针的 real 桶里那 40 个点（18 + 8 + 5 + 4 + 3 + 1 + 1）**全部消失**——
  但消失的原因是"编得过"，不是"有行为"。现读三条：
  ① 我们库里 `GetCustomAttribute` **一处都没有**（`rg -c` 空），七条特性除了自身声明文件外零引用；
  ② 官方那一份消费方在 `src/Reactor/Controls/PropertyGrid/ReflectionTypeMetadataProvider.cs`
  （`:243` Hidden、`:267-271` Category/Description/DisplayName/ReadOnly/Order 逐条读），
  `Reactor.Advanced/Controls/DataGrid/ColumnFactories.cs:67` 还读 Hidden；
  `ReactorSourceTransparent` 那份更特殊，消费方是**编译期**生成器
  （`src/Reactor.SourceMap.Generator/SourceMapInterceptorGenerator.cs:50`），
  我们没有 interceptors 基础设施（上面 Diagnostics 那条已记）；
  ③ 消费方要的那个"落点"其实已经在我们库里——`Data/FieldDescriptor.cs` 带着
  `Category` / `Description` / `DisplayName` / `IsReadOnly` / `Order` 五个字段，
  **缺的只是"特性 → FieldDescriptor"那一座反射桥**，而桥的宿主（PropertyGrid / DataGrid 列工厂）
  我们整个没搬。
  所以这一条不是"补一个 API 就绿"，是**补了声明不等于补了行为**：要真做，得先决定
  搬不搬 PropertyGrid 那一族控件（官方 `src/Reactor/Controls/PropertyGrid/` 九个文件）；
  在搬之前，`docs/parity/api-gap.md` §15.3 那句"真缺口前五含 PropertyCategoryAttribute 18 点"
  已经就地标注成假闭环，不许再当进度引用。发布说明那边（`release-notes/alpha.14.md`）同步披露。
- **引用边一族还剩五条同族槽**（`XYFocusUpRef` / `XYFocusDownRef` / `XYFocusLeftRef` /
  `XYFocusRightRef` / `ToolTipPlacementTargetRef`）【官方 `Core/Element.cs:2280+` 与 `:2144`】：
  §A13 这次把机械（`WireReferenceEdge` / `WireReferenceListEdge` / `TeardownReferenceEdges`）
  和九个槽号一起搬进来了，`ReferenceSlots` 里这五个号先占着；补它们只剩"加五条槽 +
  五条 `Merge` + 五条官方名 fluent + 五次 `WireModifierScalarReference`"，
  **是本族队列首位而不是天花板**。没在这轮做完是纯排期，不是做不到。
- **引用边一族的运行期证据是空的**：六条新落地的成员，无头面只能断形状与双臂；
  "关系进没进 UIA 树""卸载后订阅数归零"要设备跑，官方自己也是拿 AppTest 验的
  （五条预言名已抄进 `AccessibilityRefTests` 当复刻清单）。另有一条**平台黑盒残差**：
  我们照官方在 `AutomationProperties.GetDescribedBy(...)` 返回的列表上原地 `Clear()`/`Add()`，
  WinUI 3 里官方断言这样读得回来，UWP 那一支的 `AutomationProperties` 不在开源仓内，
  **返回的是活列表还是一次性默认值查不到源码**。真机第一条该验的就是它——
  如果读回是空的，这一族三条列表成员得改成"整表写回 DP"。
- **图标模型分歧（§A15 ①，本批只增不动，等拍板）**：官方 `Elements/Dsl.cs:1940-1952` 的
  `SymbolIcon` / `FontIcon` / `BitmapIcon` / `PathIcon` / `ImageIcon` 五条工厂返回的是
  **`IconData`**（图标**数据**），我们这五条同名工厂返回的是**元素记录**（`FontIconElement` 那一族）；
  官方另有七处 `public IconData? IconElement { get; init; }` 槽属性
  （`Core/Element.cs:2738/2823/2831/2835/2839/2867/2874`），**槽名就叫 `IconElement`**，
  我们的同名槽位一律是 `Element?`，本库里没有任何一个叫 `IconElement` 的属性。
  后果：`Icon(FontIcon("…"))` 从"名字都没有"改口成 **CS1503**（本批实测 CS1503 30→31）。
  **这笔账不在探针的点/名里**（CS1503 是形状码，`run_probe.sh` 只从 CS1501 收名字，见 api-gap §19.6），
  所以别拿"real 少了 4 点"当图标已经对齐。两条出路：把五个老工厂改成返回数据（一次性打散所有图标槽调用点，
  本库自有用法要跟着改），或在 `IconData` 与元素记录之间补一层**显式**转换。
  **不许用继承垫片糊**（`stash@{0}` 那份被否掉的 WIP 正是这个形状）。
- **图标一族的运行期证据是空的（§A15 ②，四条，全部只能真机判）**：
  ① `ParsePathGeometry` 用"装一只 `Path` 读它的 `Data`"替代官方 `<Geometry>` 装载——
  机制不同、语义是否相同，只有渲染出来才能判（含畸形路径串的异常路径：两边都该抛，
  但抛之后那块"构建失败"占位块的观感要眼看）；
  ② `SymbolThemeFontFamily` 在 UWP 真机上到底取到哪一支字体——本机读不到这个键的**定义**
  （`tools/winui2-ref` 只有用法），我们兜底只兜 `Segoe MDL2 Assets` 一支而官方兜两支，
  复合族名在 UWP 的 `new FontFamily(string)` 里按不按 fallback 解析**没有运行期证据**；
  ③ 同一个 `Symbol` 码位在 WinUI 3 由 Segoe Fluent Icons 画、在 UWP 由 MDL2 画——
  名与值本机实测逐条相同（各 197 条、diff 零差异），**形状不一定一样**；
  ④ 空符号名走 `SymbolIcon(Placeholder)`（本批按官方 `IconResolver.cs:57` 补齐那条臂）
  与"换族（`FontIconData` → `SymbolIconData`）那一帧真的重建控件"两条，都得真机看。
  无头面引不到 `Windows.UI.Xaml`，这四条造不出控件；**探针编得过不等于这四条成立**。
- **`IconElementHandler.Mount` 物化不出控件时抛**，官方那条 null 路径由 `[WrapPolymorphic]`
  生成器处置、源码不在仓里 ⇒ 这一处下游行为属**生成器盲区**（与 §A13 记的那条同源），
  不是我们比官方多做了什么，是看不见官方做了什么。

- **右键浮出层的槽名仍与官方不同（§A16 留下一条，只对齐了调用面）**：官方修饰符字段叫
  `ContextFlyout`（`Core/Element.cs:2146`，`Element?`），我们的叫 `ContextMenu`
  （`Core/Element.cs:208`，同样 `Element?`）。公开名 `.WithContextFlyout(...)` 本批已补，
  它是转发到 `.ContextMenu(...)` 的别名，所以**行为已对齐、名字层差一个字段**。
  改槽名要连带动到 `InputApplier.cs:135`、`FlyoutContent`、既有哨兵，以及我们自己
  已发布的 `.ContextMenu(...)` 写法——那是单独一批的活，不是本批漏做。
  这条分歧现在由 `FluentAliasTests.DeviationPin` 钉着：哪天两边对上而判据没跟着改，它会红。

- **`Resources` 一族（探针队列里最大的 8 点）整套没做，而且门槛不在这条 fluent 上**：
  官方 `ElementExtensions.cs:1428` 的 `Resources<T>` 只是入口，本体是
  `Elements/ResourceBuilder.cs` 全文 88 行（`ResourceOverrides` 记录 + 五条 `Set` 重载）+
  记录级 `ResourceOverrides` 槽（`Core/Element.cs:316`，实存 `ElementExtras`）+
  `Reconciler.cs:5603` / `:5627` 的 `ApplyResourceOverrides`（往 `fe.Resources[key]` 注入、
  `ThemeRef` 那半边按当前主题现解）+ `Core/Element.cs:1479` 起的 `ResourceOverridesEqual`
  （issue #675：浅相等会跳过重注入）+ `ChildDiffHints.cs:119` 与 `ChildReconciler.cs:199/769`
  （带 `ThemeRefs` 的子树不许走快路径）。**门槛是这四件配套，不是 `ThemeRef`**——
  `ThemeRef` 本库早就有（`Core/Theme.cs:35` 那条 `readonly record struct`，含 `Resolve` /
  `s_resolutionCache` / `InvalidateResolutionCache`，失效点在 `ReactorHost.cs:105`，
  fluent 侧 `Background` / `BorderBrush` / `WithBorder` / `Foreground` 四条已在用它），
  所以官方那条 `Set(string, ThemeRef)` **没有前置成本**；确实没有的是 `ResourceBuilder` +
  `ResourceOverrides` + `ApplyResourceOverrides` + `ResourceOverridesEqual`（grep 零命中）。
  （`ThemeBindings` 也没有，但那是官方 `Controls/Validation/ErrorStyling.cs:139-146` 那一族，
  属 Validation 批次，不是这一族的前置。）
  **这一条我先前写反了**：§20.5 最初那句"本库全仓 grep `ThemeRef` 与 `ThemeBindings` 零命中"
  是用 `record ThemeRef` 这个模式搜的，而本库那行是 `public readonly record struct ThemeRef`——
  `struct` 卡在中间，整条漏掉，结论因此整个反过来。**教训与 §19.4 那三句"实测"同一类**：
  "零命中"这种断言必须能指回一条当下可重跑的命令，而命令本身要先确认被搜的写法真存在。
  所以这一族**整套做**，"只做 `Literals`、把 `ThemeRef` 记残差"那条岔路作废（它建在同一个假前提上）；
  **只补 fluent 名字不做注入按本仓库规矩算假闭环**（坑 13：只贴声明抹掉点），
  所以本批不做，排期与代价写在 `docs/parity/compatibility-roadmap.md`。

- **三把尺子的退出码没人听**（本批实测翻出来的口径债，不是做不到，是**漏了**）：
  `port_diff.sh` 靠 `exit 2` 表示"有移植头定位不到官方文件"，`api_gap.sh` 与 `run_probe.sh`
  也各自只在被手动跑的时候才出声。`e53cb86` 把 `Core/IconData.cs` 的移植头写成
  `文件：…Element.cs:2843-2851（…）` 之后，脚本解析不出路径 ⇒ **退出码 2 连响 18 笔提交**，
  而文档里"0 个定位不到"这句话一直没人复核（它写的时候是真的）。本批把区间写法做成了一等公民
  并配了正对照与变异自证（细节见 `docs/parity/api-gap.md` §17），**但"每次跑全套时顺带把这三把尺子
  各跑一遍、把退出码并进红/绿"这件事仍然没做**——它该落在无头套件的入口或一个 `tools/check.sh` 上，
  目前既没有实现也没有登记为任务。**只要退出码仍然只有"人想起来跑"这一条路径，
  这一类谎账就还会再来一次。**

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
| A 已对齐 | 9（Core 形状、写入三档、回调取值、回声抑制的存在、NavigationView 的选中身份、`Data` 分节整族原样搬、`Core` 数据族整族原样搬、`ElementRef`/`.Hooks` 族原样搬、`Yoga` 引擎整族原样搬） | 稳定；**但 A6、A7、A8、A9 都有边界**：A6 那 13 个文件里 2 个只编不跑（渲染侧）；A7 的 `InfiniteResource<T>` 对外只有**编译面**，驱动它的那个 hook 还没搬，92 条断言是靠测试台架替 hook 跑的；A8 的四件事（挂载写槽 / 卸载清零 / 换绑清旧 / DEBUG 类型断言）**运行时行为一条都没测过**——无头面引不到 `Windows.UI.Xaml` 也造不出 `FrameworkElement`，只能源码级哨兵 + 真机验；A9 的"对齐"只到**算法层**——632 条官方测试预言钉住的是 Yoga 算出来的坐标，而把它画到屏幕上的 `FlexPanel.cs`（978 行平台文件）与 `FlexColumn` / `.Flex` 那一层元素工厂**还没落地**，所以"引擎逐行相同且被官方预言验过"不等于"flex 布局在 UWP 上已经能跑"。**四条都别把"逐行相同"读成"行为全验过"** |
| B 有意偏离 | 4（多两道闸、排队纠正、补发、ReadyGate） | **有取舍依据，不要盲目"对齐回去"** |
| C 欠账 | 4（虚拟化路径那一处 `Loaded` 没退订、回声作用域的粒度与清臂方向、受控选中五张表额外层覆盖不齐、面包屑病因未明） | 可排期；**C1、C2、C3 三条的原表述都在本轮复核中被推翻并改写，动手前先读条首的 ⚠** |
| D 天花板 | 1（WinUI 3 vs UWP+WinUI 2 双层） | 不可消除 |

> ⚠ 上面这张表的**条数是写下那天的**（A 9 / B 4 / C 4 / D 1）。此后 A 一路写到
> **§A15**、§C5 里也添了若干条，本节**没有逐批重算**——
> 想引用"总共多少条已对齐/多少欠账"之前，先 `grep -c "^### A" ^grep -c "^### C"` 数一遍，
> 别拿这张旧表当现行数（这条本身就是 §E 规矩 5 说的"落点要跟着改判走"）。

**B 类是"我们主动选的"，C 类是"我们欠的"。** 这两件事的处理方式完全不同：
动 B 之前要重新论证那个取舍；动 C 只需要排期。混在一起会做出错误的决定。

### F.1 这份文档本身有多可信（横向切片）

上面四类是按**性质**切的，下面按**可信度**再切一刀——两个维度正交，
别用"条数不少"推出"内容可靠"：

| 可信度 | 条数 | 条目 |
|---|---|---|
| 【原文】 | 8 | A1、A4、A5、B1、B2、B4、C2、C4 |
| 【事实·自证】 | 6 | C1、C3、A6、A7、A8、A9（都附复核命令；A6/A7/A8/A9 的"出处"是 `port_diff.sh`、无头套件与官方测试语料本身，不是某篇官方文档） |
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

