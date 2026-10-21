# API 形状差集：还有多少空子，以及"无缝互迁移"能兑现到哪一层

> 生成方式：`bash tools/parity/api_gap.sh --lists`（逐条清单落在 `docs/parity/gap/`），
> 以及反向那把尺子 `bash tools/parity/inert_props.sh`（属性级空隙，见 §8）。
> 基准是**官方自己生成的签名索引** `microsoft-ui-reactor/skills/reactor.api.txt`
> （6,416 行，文件头写明 "Source of truth: Reactor.dll public surface"，
> 用 `mur --regen-api` 重生成）。本文所有数字都是脚本产物，不靠印象。

## 0. 一句话结论

**调用点级别"基本可迁移"，类型引用级别"需要一张别名表"，行为级别"永远差一层平台"。**
按符号名比，六个公开面里已经有两面接近或完全对齐（Theme 36/36、元素类型 71/98），
真正的大口子只有一个：**fluent 修饰符**（官方 401 个名字，我们 109 个）。
而 331 个缺口拆开看，**近三成是我们已经有了、只差一层 fluent 皮**（65 + 24 = 89）。
〔现行复测读数（**§20，名字层三条别名之后**）：修饰符 **401 / 130 / 88 / 缺 313**（三档 63 / 24 / 228）、
钩子 **54 / 16 / 13 / 缺 41**、工厂 **143 / 128 / 112 / 缺 31**、元素 **98 / 100 / 72 / 缺 26**、
主题 0 ⇒ 五面名义缺口合计 **411**。上一档是 §19 那一次（修饰符 401 / 127 / 85 / 缺 316，
合计 414），两次同口径、可以直接减：**缺口 −3 = 修饰符 −3**，其余四面一字未动，
−3 逐名就是那三条别名（`RequestedTheme` / `LiveRegion` / `WithContextFlyout`）。
再上一档是 §16 那一次（修饰符 401 / 109 / 70 / 缺 331，三档 65 / 24 / 244；
工厂 124、元素 101、合计 **433**）——两次都在坑 9 修正之后，**可以直接减**：
缺口 −19 = 修饰符 −15 + 工厂 −3 + 元素 −1。那批能对上限的那三名是
`AccessibilityHidden`（修饰符）、`Icon`（工厂）、`IconElement`（元素），逐名核过；
**其余 16 名落在 §17/§18 之间各批（无障碍全族、文本斜坡工厂、富文本 69 条 fluent）里，
本节没有逐名追溯出处**——只保证两次读数同口径、差数算得回来。
另外注意"**我们**"那一列不是单调涨的：元素面从 101 掉到 100，
因为 §A14 富文本一族让 `RichParagraphElement` / `RichRunElement` 两条旧记录退了场（−2），
本批的 `IconElement` 只补回一条（+1）。**"我们的符号数变大"与"缺口变小"不等价**，别拿前者当进度。
本段与下表原先是**第三批之前**那一次抽数，§14 末与 §15.4 各留过一组中间读数——
**那些都比现在小看的"我们"、高看的"缺口"**：§15.4 之后又发现第一把尺子对我们侧的多行 fluent 声明
整条吞掉（坑 9，§16），修完之后"我们"这一列才第一次接近真值。
**改坑 9 之前的读数与之后的不可直接减**，这条在 `api_gap.sh` 头部与 §16 各钉了一遍。〕

反过来量"我们自己声明了却没人读"的那一半（§8）：**546 个 init 属性里 0 个真空隙**。
曾经唯一的 `NavigationViewItemData.Tag` 在本批修掉了（官方那套 tag 寻址落地），
其余报警项逐条核下来都是口径产物。

排期不看这两把尺子，看探针（§10–§15、§18、§19）：官方 354 个示例文件**分组**编到我们的库上，
**214 个已经零错误**（另有 5 个只卡探针形状码 ⇒ "搬得动" 219 个），真缺口（real 桶）
**38 个调用点 / 26 个名字**（§19.1，`a9bd11c` 桥接修好之后的现行口径；
其中 `Page`(3 点 / 1 名) 经审计段改判为假阳性 ⇒ **有效队列 35 点 / 25 名**）。
〔**下面这组旧读数全部作废，留着是为了记下"为什么会作废"**：原先这里写的是
"零错误 212 / 搬得动 216 / real 26 点 / 21 名"，并带一条同口径轨迹
（alpha.13 **129/43** → `9000af8` **77/46** → `3dc9a3b` **69/44** → `3c26d15` **30/24**
→ `.Set` 批 **27/22** → `971f033` **26/21**）。**那些量的不是 HEAD 的库**：
`a9bd11c` 的桥接别名表被 SDK 的默认 glob 编进了本库，库自身编不过（CS1537×2），
而探针每组用 `-p:BuildProjectReferences=false`（为了快），于是每组吃着**上一份旧 dll**
照样出声、照样把 `migration-blockers.md` 更新一遍。修法与现行账见 §18.5；
**跨这道修正不可减、不可拿来讲"缺口变大"**——中间隔着"库从编不过到编得过"这一步。〕
本批（§A14 富文本一族）在这道修正之后又关掉 **2 点 / 1 名**（`RichTextParagraph`）；
紧接着的 P1 快赢一族（§A15 / §19，`Header` 六条 + 独立图标 + `AccessibilityHidden` 简写）
又关掉 **4 点 / 3 名** ⇒ **38 点 / 26 名**，四档逐名对号见 §19.1；
再一批名字层三条别名（§A16 / §20，`RequestedTheme` / `LiveRegion` / `WithContextFlyout`）
又关掉 **5 点 / 4 名** ⇒ 现行 **33 点 / 22 名**（扣掉改判出局的 `Page` 3 点 / 1 名，
有效队列 **30 点 / 21 名**），逐名对号见 §20.1。
搬过来的每一族现在还有一条命令能证明它与官方逐行相同（`port_diff.sh`，§12/§14/§15/§17：
现行读数 **52 比 / 40 同 / 12 实质差异 / 0 定位不到，退出码 0**；§12 那张表与 §15 里那两组
"50 比 / 40 同 / 10 差异 / 0 定位不到"是**旧快照且当时已经不准**——见 §17）。

## 1. 六个公开面的对齐度

| 面 | 官方 | 我们 | 同名 | 官方独有 | 我们独有 | 读数 |
|---|---|---|---|---|---|---|
| 工厂 Factories | 143 | 108 | 93 | 50 | 15 | 65% 覆盖；缺的多是文本糖与 DSL 概念件（本轮补进 `NavItem` / `NavItemHeader`，见 §9）。〔现行复测 **143 / 128 / 112 / 缺 31**，§19.3——本批 `Icon` 三条工厂关闭其中 1 名〕 |
| 修饰符 Modifiers | **401** | **89** | 55 | **346** | 34 | **最大的口子**，见 §3 三档拆分。〔现行复测 **401 / 127 / 85 / 缺 316**（三档 64 / 24 / 230），§19.3；§16 那一次是 401 / 109 / 70 / 缺 331〕 |
| 钩子 Hooks | 54 | 12 | 9 | 45 | 3 | 第二大口子，且**大部分补不了**，见 §4。"我们独有 3"里只有 `UseEffectInternal` 是真的，另两条（`UsesWinUI…Specification`）是从注释里抽出来的噪声。〔现行复测 **54 / 16 / 13 / 缺 41**，§16〕 |
| 主题 Theme | 36 | 37 | **36** | **0** | 1 | **完全对齐**；我们多的那条是 `Theme.Ref(resourceKey)`（按任意资源键取色的兜底口，`Core/Theme.cs:239`） |
| 元素类型 Element | 98 | 97 | 68 | 30 | 29 | 数量相当、**名字各走各的**，见 §5。〔现行复测 **98 / 100 / 72 / 缺 26**，§19.3——本批 `Core.IconElement` 关闭其中 1 名；"我们"这一列在 §A14 那批**掉过一条**，见 §0 的提醒〕 |
| 公开类型成员（`Public types` 分节） | 4,446 行 | 未测 | — | — | — | 本轮没抽，见 §7 边界 4 |

## 2. 先纠正一处我上一轮说错的

上一轮我说"命名空间 `Reactor.Uwp.*` vs `Microsoft.UI.Reactor.*` 是一条写法差异"。**实测是错的**：

```
53 namespace Microsoft.UI.Reactor;      # 公开面，与官方同名
16 namespace Microsoft.UI.Reactor.Core; # 同上
50 namespace Reactor.Uwp.Internal;      # 只有内部层用本地命名空间
```

也就是说**公开命名空间早就对齐过了**，`using Microsoft.UI.Reactor;` +
`using static Microsoft.UI.Reactor.Factories;` 在我们这边一样能用
（模板工程 `samples/Reactor.Template/MainPage.cs:3` 就是这么写的）。
这条差异不存在，别再排期。

同样已经对齐的还有受控属性的**签名形状**：

```csharp
// 官方 reactor.api.txt:189
TextBox(Optional<string> value = default, Action<string> onChanged = null,
        string placeholderText = null, string header = null) → TextBoxElement

// 我们 Elements/Factories.cs:74
public static TextBoxElement TextBox(
    Optional<string> value = default, Action<string>? onChanged = null,
    string? placeholderText = null, string? header = null, ...)
```

前四个形参**逐字符一致**，`Optional<T>` 也是我们自己的类型
（`Elements/Optional.cs:12`），差异只剩可空注解——那在调用点上不可见。
`CheckBox` 第一条形参同理一致。**所以"写法不一样"这个判断不能整块下，得逐面看。**

## 3. 修饰符缺口（346）拆三档

> 下表是**第一批抽数**（缺 346 / 三档 66 / 23 / 259）；现行同口径读数是 **缺 316 / 三档 64 / 24 / 230**
> （§19.3，坑 9 修完之后连测两次：§16 = 331 / 65 / 24 / 244，本批 = 316 / 64 / 24 / 230）。
> 这张表留着是为了看"缺口是怎么被拆成三档的"，**不是现行数**——引用它请带着这行。

按符号名逐个回查我们的属性表（`{ get;`，370 个）与工厂回调表（`on*`）：

| 档 | 条数 | 含义 | 补法 |
|---|---|---|---|
| 已有同名属性，只缺 fluent | **66** | 概念完全在做，只是我们暴露成 `el.Padding = x` 而官方还有 `el.Padding(x)` | 机械生成一行包装 |
| 已有 `onX` 工厂回调，只缺 fluent | **23** | 事件通了，但没有 `.Click(handler)` 这种后置写法 | 机械生成 |
| 名字在任何一侧都没出现 | **259** | 真缺口 | 逐条定性，见下 |

259 里已知构成：事件族 28（`CheckedStateChanged`/`AddTabButtonClick`/`ItemInvoked`…）、
无障碍族 6（官方叫 `AccessibilityView`/`LabeledBy`/`DescribedBy`，我们叫
`AutomationAccessibilityView`/`LabeledBy`…——**同一个概念两套名字**）、
Tab/WebView/动画族 14（`CanReorderTabs`/`CanDragTabs`/`TearoffTab*`/`CoreWebView2Initialized`/
`ConnectedAnimation`——多为 WinUI 2 没有的能力）、
以及 `Set`（官方在 **87 个元素目标**上暴露 `.Set(Action<TControl> configure)` 兜底口，
**这一档已经补上**：`Elements/ElementSetExtensions.cs` 给 **75** 条，与官方同名 62 条、我们独有 13 条，
剩下 25 条逐条写明"为什么给不了"——见 `docs/official-parity.md` §A10。
（注意 `Elements/ElementExtensions.cs:48` 里那个 `Set` 是私有的改写辅助，不是这一族的公开口，
两者同名不同物，别把它们当成一个。）

> ⚠ 这 259 的定性**只做了名字比对**，还没做"WinUI 2 有没有对应属性"的编译器终审。
> 终审办法见 `docs/parity/winui3-gallery.md` §5.5（`typeof()` 探针，CS0246 才算硬证据），
> 探针脚本 `tools/parity/probe_types.py` 目前是**跑不了的状态**（本机没有真 Python），
> `type-probe.json` 是早先跑出来的旧结果——引用它时要带着这层保留。

## 4. 钩子缺口（45）分三档

| 档 | 条目 | 能不能补 |
|---|---|---|
| 纯框架级，可补 | `UseResource`、`UsePersisted`、`UseFocusTrap`、`UseFocus`、`UseElementFocus`、`UseCommand`、`UseValidationContext`、`UseChildValidationContext`、`UseCollection`、`UseObservable(+Property/Tree)`、`UseMemoCells(+ByIndex/ByKey)`、`UseMutation`、`UseDataSource`、`UseExternalStore`、`UseReducedMotion`、`UseColorScheme`、`UseIntl`、`UseIsActive`、`UseIsCovered`、`UseIsDarkTheme`、`UseAnnounce`、`UseClosingGuard`、`UseBreakpoint` | **能**，与平台无关，是纯 C# 状态机 |
| 依赖 WinUI 3 窗口/系统层 | `UseWindow(+Position/Size/State/AspectRatio/DragMove)`、`UseOpenWindow`、`UseTrayIcon`、`UseDpi`、`UseDisplays`、`UseSystemBackButton`、`UseFilePickerAsync`、`UseFolderPickerAsync`、`UseHighContrast(+Scheme)`、`UseDevtools` | **一半能**：UWP 有 `ApplicationView`/`DisplayInformation`/`FilePicker`，语义不同但要什么很明确；`UseTrayIcon`/`UseOpenWindow` 类桌面专属直接放弃 |
| 官方基建配套 | `UseElementRef<T>`（我们的 `UseRef` 语义不同——按捕获控件建 WeakTable） | 属于 §D 天花板，不是漏做 |

## 5. 元素类型：数量相当、名字各走各的

30 个官方独有、29 个我们独有，**但这不是 30 条欠账**——两边在同一批概念上
选了不同的类型名/不同的返回类型。最典型的一条：

```
官方  AppBarButton(string label, Action onClick = null, string icon = null) → AppBarButtonData
我们  AppBarButton(...)                                                     → AppBarButtonElement
官方  BitmapIcon(Uri source, bool showAsMonochrome = true)                 → BitmapIconData
我们  BitmapIcon(...)                                                      → BitmapIconElement
```

官方对一批"进 `Items` 集合的条目型控件"走 `*Data`（无元素身份，渲染时才具体化），
我们统一走 `*Element`。**这是设计选择差异，不是缺失**，但它是迁移时的真实断点：
`AppBarButtonData[] primaryCommands` 这种签名，用户代码搬过来编译不过。
要"无缝"就得二选一：要么我们也引入 `*Data` 族，要么承认这一类需要改写调用点。

## 6. "无缝互迁移"分三层兑现

| 层 | 能不能无缝 | 靠什么 |
|---|---|---|
| 调用点语法（`Button("x").Padding(8)`、`TextBox(value: s, onChanged: …)`) | **能**，且已经很接近 | 补 §3 前两档（89 条机械 fluent）+ 公开 `.Set()`（**已落 75 条**，官方 87 个目标里剩下的 25 条逐条有理由，见 `official-parity.md` §A10）+ 文本糖工厂 10 条 |
| 类型引用（`VirtualKey`、`IconSource`、`Colors`、`Brush`） | **半能** | 官方是 `Microsoft.UI.Xaml.*`，我们是 `Windows.UI.*` / `Microsoft.UI.Xaml.*` 混用。写一张 `global using` 别名表（约 30 行）能吸收大部分；剩下的正是 WinUI 2 没有的类型（§3 的 Tab/WebView/动画族） |
| 行为（回声、闸门、转场、选中纠正） | **不能**，隔一层引擎 | 见 `docs/official-parity.md` §D/§D.1。B 类四条是我们主动选的，C 类四条才是欠账 |

**所以"绝对对齐、代码无缝互迁"这个目标要改成可执行版本**：
把第一层做到 100%（纯机械，风险低、收益直接），第二层用别名表做到"改 30 行 `using` 就能迁"，
第三层维持现有做法——逐条定性、该放弃的写进账本。
反过来，把 259 条真缺全部补齐是**负收益**：里面有一批在 WinUI 2 上根本没有对应物。

## 7. 这份数字的边界（读之前先看）

1. **只比名字，不比 arity 与参数类型。** `Button(string,Action)` 和 `Button(Command)`
   折成一个 `Button`，所以"同名 91"里混着"名字对了、签名不同"。
2. **官方 dump 是反射产物，我们的是源码抽取**，精度不对称。我们的抽取看不见藏在基类上的
   成员（本轮实测：`ComponentElement` 定义在 `Core/Element.cs`，只扫 `Elements/` 时被
   误报成"官方独有"，脚本已改）。**所以缺口数字偏乐观，不偏悲观。**
3. **泛型实参会污染名字**：`Padding<T>` 不归一化就永远对不上 `Padding`。
   官方侧已剥（`sed -E 's/<[^>]*>//g'`），我们侧靠 `(this ` 锚定。
4. **`Public types` 分节（4,446 行成员）本轮没测**。这是最大的一块未知，
   下一轮要做得先决定"按类型逐个抽成员"还是"只抽元素记录的 init 属性"。
5. 修饰符按**裸名字**去重了：官方 603 条具名修饰器条目 → 401 个不同名字，
   差异全在接收者不同（`AutoSuggestBoxElement.Header` 与 `ComboBoxElement.Header` 算一条）。

## 8. 属性级空隙：546 个 init 属性里，0 个"设了没反应"（曾有的那 1 项已修）

§1 那张表比的是**形状**（官方有的名字我们有没有）。它答不了另一半问题：
**我们自己声明了、却从没读过的属性** —— 作者按字面意思设了、实际上什么都不发生。
这一类才是"行为对齐"的直接欠账，所以另做了一把尺子：

```
bash tools/parity/inert_props.sh          # 约 2 分半
```

口径：以 `Elements/*.cs` 里每个 record 的 init 属性/位置参数为对象（**103 个 record / 546 项**），
在**服务它的那个 handler 的整条继承链区域**里找消费点（`\.属性名`，尾巴是 `=` 的算写、是 `(` 的算调用）。
消费点三类各有一条通道：属性读取、委托调用（`Func`/`Action` 只被调用）、附着属性 `Set/Get`。

**结果（2026-10-16 本日第三次跑；前两次分别在修 `Tag` 之前、与第六批之前，对照见下面两段）：**

| 档 | 数量 | 处置 |
|---|---|---|
| 已接线 | 536 | — |
| 已判成因（报警是口径产物，非空隙） | 10 | 逐条登记在 `tools/parity/inert-props-reviewed.tsv`，成因指到源码行 |
| **真空隙：声明了、框架从不读** | **0** | 曾有的那 1 项见下 |
| 新报警（未判过） | 0 | — |

**这一档从 1 变 0 的过程**（数字对得上才敢写：540 → 543 是第五批新增的 3 个加性属性
`SelectedTag`/`OnSelectedTagChanged`/`OnSettingsSelected`，三者都有消费点，所以
"已接线"同时 +3；12 → 13 是原来那条 gap 改判成"已判成因"里的 `wired:`）。
**第六批之后又动了：543 → 546（新增 `Children`/`IsHeader`/`FooterMenuItems`，都有消费点），
已接线 530 → 536，已判成因 13 → 10。** 那 −3 不是删了台账，是三条**从存疑升成了直接接线**：
`NavigationViewItemData` 原来不在 handler 注册表里（弱归属），它的 `Content`/`Icon`/`Tag`
虽有读数、接收者却没写成这个类型，所以一直落在"已判成因"那一列；第六批的
`SameItemData(NavigationViewItemData? a, …)` 把 `a.Content`/`a.Icon`/`a.Tag`（`:2527-2529`）
写成带类型的读数，尺子就直接认了。台账那三行仍然留着，成因行号已跟着换新。

那条唯一的真空隙（原文在这里写作"§5 里点过的那条"，**是个错的交叉引用**——§5 讲的是
`*Data` / `*Element` 的类型名选择，跟 `Tag` 无关；正确去处是 `docs/official-parity.md` §A5）：
官方用 `data.Tag ?? data.Content` 当选中身份，
而我们把 **int 下标**写进控件的 `Tag`，作者给的 `Tag` 直接被覆盖；
回读处读的是控件侧那个 int，不是 `data.Tag` —— 全仓库对 `data.Tag` 零读取。
**改完了**，落点三处（行号为第六批后重跑实测）：
`Internal/Handlers.Controls.cs:2466` `Tag = NavIdentity.Key(data.Tag, data.Content)` 写入身份、
`:2314` `NavIdentity.Resolve(...)` 按身份合成落点、`:2630` 事件侧 `item?.Tag as string` 回读。
判据与取舍记在 `docs/official-parity.md` §A5，机械护栏是 `EchoContractTests` 第二十六道
（"handler 里除这一处外不许有任何 `Tag =` 写入"）。
台账那一行随之从 `gap:` 改成 `wired:`，成因就指这三行。

**这把尺子的两个已知盲区**（决定了为什么"0 项新报警"不等于"零空隙"）：

1. **作用域只覆盖 `Reactor.uwp/Internal/`。** 导航那一族的接线在
   `Core/Navigation/NavigationHostLifecycle.cs`（`NavigationHostElement` 的
   `Transition`/`CacheMode`/`CacheSize`/`NavigationHandle`/`RouteMap` 全在那儿读），
   所以它们报"归属内 0"是口径产物。要覆盖得把索引扩到 `Core/`，代价是全区扫描变慢。
2. **认不出"没有显式类型名"的接收者。** `var data`、`list[i] is not { } data`
   （`Handlers.Controls.cs:2443`）这类拿不到类型，所以弱归属档只能标"待人工判"。
   `MenuBarItemData.Items/Title` 就是这么误报的，实际读点在 `Handlers.Shell.cs:462/464`。
   （`NavigationViewItemData.Content/Icon` 原来也在这条盲区里，第六批的
   `SameItemData(NavigationViewItemData? a, …)` 给上了类型，已经不算误报。）

方向性：这两个盲区都只会**多报**（把已接线的报成待判），不会漏报；
但"同名成员挡不住"（控件侧 `nav.Tag` 也算 `.Tag` 的读数）是**反方向**的，
它会把真空隙洗成"已接线"。所以 **536 项"已接线"是下界**，
而 0 这个数不是尺子证明出来的——它是"台账里最后一条 `gap:` 被改判成 `wired:`、
且成因能指到源码行"的结果。**这条改判值钱的地方在三行落点，不在那个 0。**

**这一轮从工具上翻掉的三个错**（都记在脚本文件头，别再改回去）：

- 区域切分原来按"下一个 `public`/`internal` 声明行"收尾，把 handler 内部的
  public 成员和嵌套类型（`VirtualizingListHandler.State.Element`）当成边界，
  区域在类体中间断开 → 六个 `VirtualizingListElement.*` 假空隙。现在按**缩进**切。
- 委托属性被"尾巴是 `(` 就不算读取"这条规则整批剔掉 → `NativeElement.Factory`
  明明在 `Handlers.Native.cs:24` 被调用，却报"没接线"。现在读取/调用两条通道取并集。
- 属性抽取器对 `public sealed record X(A a)` + 下一行 `{` 这种"头在本行闭合"的形状
  当场结束区域，导致 **17 个 record 的属性从来没进过清单**（296 项 → 540 项）。
  `FrameNavState.Initial` 那条"确证未接线"就是这个状态机漏子造出来的假属性
  （它是个 `static readonly` 字段，本来就不该算配置属性）。


## 9. 还差多少：把名义缺口按"官方自己的代码用过几次"排序

§1 给的是**名义缺口**（按符号名比）：工厂 50、修饰符 346、钩子 45、元素类型 30，
合计 **471 个名字**〔这一组是第三批之前那一次抽数；现行复测 工厂 50、修饰符 **345**、钩子 **43**、
元素类型 30、主题 0 ⇒ **468**〕。这个数不能直接当排期——它既不区分"真缺"与"归属差"，
也不区分"天天有人用"与"官方自己也几乎不写"。所以补了第三把尺子：

```
bash tools/parity/migrate_priority.sh      # 约 20 秒，只读官方语料
```

语料刻意只用官方的 `samples/` + `tests/`（不含 `docs/`：那是 API 参考，
480 个 cs/md 把每个名字都列一遍，实测带上 docs 之后 346 个修饰符缺口 344 个都"命中"，
排序信息被洗光）。读数：

| 面 | 名义缺口 | 语料命中 | 出现次数 | 前几名 |
|---|---|---|---|---|
| 工厂 | 50 | 50 | 5,121 | `Title` 954、`Flex` 481、`Caption` 335、`FlexColumn` 329、`Icon` 282 |
| 修饰符 | 346 | 339 | 16,573 | `Set` 1188、`Grid` 1156、`Content` 881、`CornerRadius` 636、`Command` 615 |
| 钩子 | 45 | 45 | 1,121 | `UseCommand` 123、`UsePersisted` 109、`UseElementRef` 106、`UseResource` 90 |
| 元素类型 | 30 | 30 | 439 | `FlexElement` 65、`PathElement` 60、`TitleBarElement` 45、`IconElement` 32 |

三件读数之外必须说的话：

1. **工厂那 50 个里有 7 个是归属差不是缺功能**：`Title` / `TitleLarge` /
   `Subtitle` / `Body` / `BodyStrong` / `Caption` / `Heading` —— 官方把它们做成工厂
   （返回 `TextBlockElement`），我们做成修饰符。名字换个地方挂就行，见 §7 边界 2。
2. **修饰符那一列的次数不能当真**：`Set`、`Grid`、`Content` 这种全词命中里混着
   同名不同义（XAML 属性名、局部变量）。它是排序线索，不是工作量。
   真正的分档还是 §3 那三档（67 只差一层 fluent 皮 / 23 只差 `onX` 的皮 / 258 真名不见）。
3. **钩子那 45 个一次不漏地全命中**，而且每个都对应一条运行期能力
   （`UsePersisted` 要存储、`UseFocusTrap` 要焦点、`UseElementRef` 要引用句柄），
   加个空壳等于埋一条"设了没反应"的新空隙。这一族得连着能力一起补，是真正的慢活。

**所以"还差多少"的诚实回答是分层的**：名义 471 个名字；
其中"官方自己的示例代码天天在用"的集中在 `Flex`/`Memo`/`TitleBar`/`Icon` 这几个
DSL 概念件与那 45 个钩子上；已经能原样搬的是 `NavigationView` 这一族
（`NavItem`/`NavItemHeader`/跨族寻址本批落地），它还剩 16 个成员名与 4 处类型/签名差，
记在 `docs/official-parity.md` §A5。

## 10. 第四把尺子：让官方示例真编一次，卡点按"该谁改"分五桶

§9 那张表再准也是**数名字**——同名不同义洗不掉（`Set`、`Grid`、`Content` 那一族）。
第四把尺子不问名字，问编译器：把官方 `samples/` 的文件原样 `Compile Include`
进一个只编译、不打包、不运行的 Library 工程，引用我们的 `Reactor.uwp`，
读 csc 报出来的每一条。

```
bash tools/migration/run_probe.sh --full    # 约 60 秒（大头是编译）；读数写 docs/parity/migration-blockers.md
bash tools/migration/run_probe.sh apps/chat # 也可以只取一个 app / 一个文件
```

**读数（2026-10-17，全量 329 个文件；上一行是"搬 Data 分节之前"的同一把尺子）**：
零错误 **171** 个文件（52%，原 169），去重后 **655** 条错（原 736）、**584** 个独立卡点（原 665）。
五个桶按"这条该谁改"分：

| 桶 | 调用点 | 名字 | 处置 |
|---|---|---|---|
| otherpkg | 203 | 14 | **范围决定**：官方放在核心包之外（`Reactor.Advanced` 的 Charting 154、`Reactor.Wrappers.Abstractions` 的作者向特性 25…） |
| writestyle | 165 | 35 | **改引用**：UWP 元数据面上有（`SolidColorBrush` 45、`RoutedEventArgs` 12、`DependencyObject` 10…） |
| real | **136**（原 217） | **25**（原 37） | **补 API**：官方核心包 `src/Reactor` 声明过、我们编不出来 |
| external | 64 | 44 | 第三方包（`Microsoft.Data.Sqlite`、Copilot SDK、CommunityToolkit.WinUI.*） |
| samples | 11 | 8 | 示例自己声明的类型，语料切片没带全 |

分桶判据全部现场生成，没有白名单：**官方 src 里声明过这个 name 没有**（并记下它在哪个
项目——核心包 `Reactor` 就是我们要对齐的那一个）、**samples 自己声明过没有**、
**UWP 的编译面上有没有这个字符串**（平台 `UnionMetadata/Windows.winmd` +
我们 csproj 里那版 `Microsoft.UI.Xaml` 的 winmd，版本号从 csproj 现读，尺子不会跟着包过期）。

**real 这一档本轮掉了 81 个调用点、关掉 13 个名字**，全是 §11 判为"面小点密"的 `Data` 分节
（那 13 个原样搬过来了，见 §12）：`Microsoft.UI.Reactor.Data` 21、`Microsoft.UI.Reactor.Controls` 31
（这两行是 `using` 那一句，命名空间一存在就整片消掉）、`FieldDescriptor` 5、`RowKey` 5、
`DataRequest` 4、`IDataSource` 4、`DataSourceCapabilities` 3、`IValidator` 3、`DataPage` 2、
`PinPosition` 2、`FilterDescriptor` / `FilterOperator` / `IKeyedDataSource` 各 1。
按错误码看是同一件事：CS0234 367→317、CS0246 361→331，CS0103 那一档直接清零。

剩下 25 个名字的形状没变，只是少了两个头：**三个命名空间**里只剩 `Microsoft.UI.Reactor.Layout` 50
（`.Controls`/`.Data` 那两句本轮消了）+ **PropertyGrid 那套作者向特性**（`PropertyCategory` 18、
`PropertyDescription` 8、`PropertyDisplayName` 5、`PropertyOrder` 4、`PropertyReadOnly` 3、
`PropertyHidden` 1，共 39）+ **Core 的数据族**（`Page` 4、`LoadState` 3、`Callbacks` 3、
`AsyncValue` 1，共 11 —— 这一族是 `DataPageCache` / `DataSourceResourceExtensions` 的前置，
本轮没搬是因为它压在 `QueryCache`、`InfiniteResource`、`IHookDispatcher` 上）+
`Command`(4)、`IReactorKeyed`(4)、`Reconciler`(2)、`RichTextParagraph`(2)、`TreeViewNodeData`(2)。

冒出来一条新的：`Microsoft.UI.Reactor.Controls.Validation.FormFieldDsl` 2。
这不是新缺口，是**旧缺口换了个名字**——`Microsoft.UI.Reactor.Controls` 那句 `using` 消掉之后，
编译器才有机会往里走一层，报出真正的类型名。所以"搬一节会让 real 桶掉多少"这个数
必须连着看新冒出来的行，只看净减量会把进度看成倒退（本轮净减 12 行、81 点）。

调用点数衡量"搬不动的代码量"，但排期真正要问的是"**补哪一处能让整个文件搬过来**"。
探针把卡点按文件聚合（同名同文件只算一次）后，158 个搬不过来的文件里有 **91 个只被一个名字卡住**
（原 89）：其中 otherpkg 48、real **31**（原 30）、写法层 11、第三方 1。
real 那 31 个的分布本身就是队列的头三行：

| 补这一个名字 | 能整文件转绿 |
|---|---|
| `Microsoft.UI.Reactor.Layout` | 20 个文件（原 19） |
| `Page` / `Microsoft.UI.Reactor.Hooks` | 各 3 个文件 |
| `Callbacks` | 2 个文件 |
| `TreeViewNodeData` / `Reconciler` / `Command` | 各 1 个文件 |

同一份聚合还给出反面的量：158 个搬不过来的文件里 **67 个同时缺 2 个以上名字**（原 70），
补单个 API 转不了绿——它们要的不是"某个名字"，是一整块分节。
换句话说：**头三行是点，其余是面**。面那部分不能按名字排，得按分节立项，
这就是 §11 那把尺子。

读之前得知道的五条边界（详细版在 `docs/parity/migration-blockers.md` 末尾）：
"次数"是**卡住的调用点数**不是缺口个数；特性的 `[X]` 简写会让编译器同位置报两条
（`X` 与 `XAttribute`），按"只留长名"归并，不归并时 `GenerateReactorWrapper` 一族虚高到 50；
泛型元数（`IDataSource<>`、`Page<,>`）在计数前剥掉，否则同一条缺口裂成两行、两行还落到不同的桶；
元数据判据是"字符串在 winmd 里出现过"，极短的名字（`Page`、`Panel`）可能被无关同号字符串
判进写法层——那两条本轮已经靠 src 归属优先判对了，但这类名字要人再看一眼。
**第六条（`Core` 数据族那批补上的，见 §13）：`CS0305` 也属于"没有名字可抽"那一族，不进桶。**
它是补上泛型 `Page<,>` 之后从 `CS0246` 变出来的，根因是语料里的 `global using Microsoft.UI.Reactor.Core;`
在一个编译单元里泄漏到了别的项目，而 UWP 面上没有 arity-0 的 `Page` 候选——
**单文件跑同一个文件复现的是 CS0246**。所以"零错误文件数"必须连错误码一起读，别把这种错误当成新缺口。

## 11. 第五把尺子：把"点"与"面"分开——按分节量官方的实现规模

§10 的头三行（`Microsoft.UI.Reactor.Layout` 19 个文件、`Page` 3、`.Hooks` 3）看着像
"补三个名字就行"，但这个数没告诉我们**这一句 `using` 背后是多大一块东西**。所以再立一把：

```
bash tools/migration/section_anatomy.sh      # 约 45 秒，只读官方 src/ 与本仓库
```

语料口径与探针一致（用 `probe.manifest.txt` 那 329 个文件，不是整个 `samples/`）；
词频表一趟生成，之后每个名字只查表，不重扫语料。读数（2026-10-16 本批）：

| 分节 | 官方类 | 语料用到 | 我们已有 | 缺且在用 | 官方行数〔此列整列为 2×，真值见下〕 | 缺的是哪些 |
|---|---|---|---|---|---|---|
| `Layout` | 52 | 5 | 0 | 5 | **10898** | `FlexPanel` `FlexAlign` `FlexDirection` `FlexJustify` `FlexWrap` |
| `Hosting` | 24 | 3 | 1 | 2 | 7864 | `ReactorHostControl` `XamlInterop` |
| `Core` | 140 | 27 | 26 | 17 | **62722** | `ItemsView` `StandardCommand` `IReactorKeyed` `PersistedScope` `QueryCache` … |
| `Controls` | 42 | 4 | 0 | 4 | 6976 | `TypeRegistry` `Editors` `VirtualListRef` `Element` |
| `Hooks` | 25 | 0 | 0 | 0 | 5494 | （语料没用到具体类型，缺的只是 `using` 那一句） |
| `Navigation` | 26 | 2 | **26** | 0 | 4746 | — |
| `Input` | 16 | 4 | 0 | 4 | 2102 | `DragOperations` `ElementRef` `DragData` `PanGesture` |
| `Data` | 16 | 8 | **15**（原 0） | **1**（原 8） | 1410 | `DataSourceResourceExtensions` —— 其余 15 类本轮搬完，见 §12 |
| `Diagnostics` | 6 | 1 | 0 | 1 | 1546 | `ReactorSourceMap` |
| `Animation` | 9 | 3 | 0 | 3 | 1626 | `Easing` `Edge` `AnimationScope` |

**〔2026-10-17 复核：上面这张表的「官方行数」整列是 2× 真值〕** 尺子把 `wc -l a.cs b.cs …` 除了
每文件行数之外多打的那一行 `total` 也当成一个文件加了进去，所以**每个分节都恰好翻倍**（不是某一列错，
是整列错）。修法与验证见 §15。更正后的真值：`Layout` **5449**、`Hosting` 3932、`Core` **31361**、
`Controls` 3488、`Hooks` 2747、`Navigation` 2373、`Input` 1051、`Data` 705、`Diagnostics` 773、
`Animation` 813。这一列是"点还是面"的判据，翻倍没翻掉结论（`Layout` 依然是"面"那一头），
但它把工作量大夸了一倍——当年那句"10898 行的 flexbox 要立项"实际是 5449 行。
同一次复核还把语料清单从 329 个文件改成 **354** 个（旧口径全语料只保留一个入口文件，
那 25 个入口文件根本没进过编译），口径由来见 §15。

这张表改变了排期的单位，给出三条以前看不到的判断：

1. **`Layout` 那 20 个文件是"点"，但这一节是"面"。** 语料只用了 5 个 flex 类型，
   官方实现是 10898 行（账上的数，真值 5449，见上面的修正块；Yoga 引擎 + `FlexPanel`）。
   补一句 `using` 能编，不等于有布局行为——
   这一节要立项搬 flexbox，不能按名字补。这个"点/面"分离本轮被实测了一次：
   搬完 `Data` 之后，零错误文件只从 169 涨到 **171**（+2，那两个字文件叫什么见 §12 表），
   而"只卡 `Layout` 一句 `using`"
   的文件反而从 19 涨到 **20**——涨的原因是有个文件原本还缺第二个名字，那个名字本轮补上了，
   于是它从"缺两个"搬进"只缺 Layout"这一档。Layout 那边一个文件都没转绿。
2. **`Data` 是唯一"面小点密"的一节，本轮按这条判断搬完了**（1410 行、缺 8 个类型、
   语料用量不低：`RowKey` 31、`FilterOperator` 27、`DataSourceCapabilities` 20、`IDataSource` 12）。
   搬完之后的读数是 §10 那组：real 桶 217→136 个调用点、37→25 个名字，这一节 16 类里 15 类有影子。
   **划算这件事被证实了，但"整文件转绿"只有 2 个**——因为用数据源的示例几乎都同时碰
   `.Controls` 的编辑器与 `.Core` 的 `Page`/`AsyncValue`。所以这把尺子的"每行换多少调用点"
   只能排**开工顺序**，不能用来估"补完能搬过来几个文件"。
3. **`Navigation` 一列 26/26 是对前几批的独立复核**：这把尺子与 §1、§9、§10 口径不同，
   却给出同一结论——那一族已经能原样搬。

三条口径限制，读之前必须知道：「已有」按类型**简单名**比，同名不同义（`Panel`、`Grid`）算已有，
是乐观值；「语料用到」是**词频**命中，`Edge`、`Page`、`Element` 这类常见词会把不相干的同名标识符
算进来（`Element` 那 605 次大概率是 DSL 里已经在用的 `Element` 基类，不是官方的
`Controls.Element`——这一条没法自动分辨，是这把尺子的已知失真）；
「官方行数」含注释与 internal，是工作量上限不是净码量。所以这张表只用来分"点/面"与排顺序，
**"能不能编"仍然只认 `run_probe.sh`**。

## 12. 第六把尺子：把「逐文件原样搬」变成一条命令的事实

前五把尺子量的都是"还差多少"，没有一把量**搬过来的那一份是不是官方的那一份**。
这句话以前只写在每个文件的移植头注释里，而它一旦不成立就是静默的：将来对齐官方新版本时，
谁也不知道哪一行被谁动过，"我们的行为与官方不一致"会变成一个查不出来源的锅。所以补了它：

```
bash tools/migration/port_diff.sh                  # 全仓库扫，只报计数与差异文件
bash tools/migration/port_diff.sh Data/RowKey.cs   # 只看某几个（相对 Reactor.uwp/）
bash tools/migration/port_diff.sh --show           # 有差异时把 diff 打出来
```

归一化只掉三类**允许的差异**：① 移植头与行注释（掉 `//`，**留 `///`**——XML 文档就是契约的一部分）；
② `using` 行（官方工程开了 ImplicitUsings，我们没开，搬过来必须手写那几个）；③ 空行与行尾空白。
除这三类之外任何一行不同都算**实质差异**。官方文件的位置从移植头的「文件：」行读，
早期没写那行的按文件名在官方 `src/` 里找唯一同名文件，重名不猜——直接报"定位不到"（退出码 2）。

读数（2026-10-17 本批）：

| 范围 | 比了 | 归一化后逐行相同 | 实质差异 | 定位不到官方文件 |
|---|---|---|---|---|
| 本批（`Data/` + `Controls/Validation/`） | 13 | **13** | **0** | 0 |
| 全仓库带移植头的文件 | 33 | 25 | 8 | 0 |

（"全仓库"那一行是**这批落地时**的快照，下一批之后是 36 / 28 / 8 / 0，见 §13——
差的 3 个文件就是那批新搬的 `Core` 数据族，也全部逐行相同。）

这条核对自己有牙齿：脚本会往一个真实移植文件（现在是 `IValidator.cs`）尾部追加一个假类型，
要求立刻报成差异——否则"零差异"可能是归一化把真改动一起掉了。变异被抓到，读数才算数。

**这批搬进来的东西**：13 个文件、1169 行，全部落在官方同名命名空间里
（`Microsoft.UI.Reactor.Data`：`RowKey` `SortDescriptor` `DataPage` `DataRequest` `FilterDescriptor`
`GridAttributes` `IDataSource` `FieldDescriptor` `DataPageCache`；`…Data.Providers`：
`ListDataSource` `ObservableListDataSource`；`Microsoft.UI.Reactor.Controls.Validation`：
`ValidationMessage` `IValidator`），源头逐个对应官方 `src/Reactor/Data/**` 与
`src/Reactor/Controls/Validation/**`，路径写在各文件头里，就是上面那条命令的输入。

这把尺子上线当天就查出 **7 个文件的移植头不老实**（都是前几批搬的 `Core` 那几族，不是这批），
按严重程度分三级：

1. **少写了改动**（5 个）：`ReactorDiagnostics` 挂着"唯一改动是补 using"，实际那个 `partial`
   在官方全仓库没有第二份、`object` 锁换成了 `Lock`；`UiSettingsCapabilities` 挂着"仅两处"，
   实际 XML 文档里的 SDK 号也从 22621/17763 改成了 26100/19041；`ResourceLookup`、`Theme`、
   `NavigationCache` 各有一到两处类型与 API 形变没写进头。头已全部改成与 `--show` 逐条对得上的实话。
2. **根本不是"适配"而是重写**（1 个）：`Core/Navigation/NavigationHostLifecycle.cs` 的头写着
   "以官方源码为基础，仅按平台差异做最小适配"。实测官方 280 行里只有 **191 行**能与我们逐行对上，
   38 个差异块、我们独有 142 行——骨架是两个不同的东西（本框架 handler 的 `Mount` 是 void、
   重渲染入口要自己合成、递归卸载要"控件+元素"配对）。头已改成"**按官方同名类的语义重写**"，
   并把那 8 条差异列成**语义清单**：这一族将来对齐官方新版本时，要比的是那 8 条语义还在不在，
   **不能比码面**，也不能拿它当 A6 那种"逐行相同"的证据。
3. **许可来源写错**（1 个，最严重）：`Core/Diagnostics/ComponentNames.cs` 顶着
   "移植自 Microsoft UI Reactor / MIT — Copyright (c) Microsoft Corporation" 的牌子，
   而**官方根本没有 `ComponentNames` 这个类型**——它只在诊断调用点直接写 `newEl.GetType().Name`
   （`src/Reactor/Core/Reconciler.cs:2152`）。那个写法在我们这儿会失效（类组件由
   `ComponentElement` / `ComponentElement<TProps>` 承载，取元素类型名会把全 App 的类组件都报成同一个名），
   所以解析逻辑是我们自己写的。头已改成"本文件不是移植"，并写明对齐的是**报告字段的含义**不是代码来源。
   这一条不是文档瑕疵：把我们写的码署成微软的码，是把许可来源标错了。

**行为侧的账**：无头套件 816 → **931** 项（+115，全部来自 `DataSectionTests`）。
搬过来的码面与官方逐行相同，不等于两边跑出的数相同——官方的基线在 WinUI 3 和他们自己的语料那边，
要回答的是"UWP 上搬过来的示例能不能拿到同一页数据"。四条官方**反直觉**行为被钉成断言：
字段名写错不报错，那条筛选被**静默丢掉**（`ApplyFilter` 里那句 `return items`）；
`Between` 只给一端时右值是 `null`，`Compare` 对 `null` 返 0，两个条件都成立 → **等于不筛**；
`TotalCount` 在排序之前记，所以它是"筛选后的总数"，与排序、分页都无关；
失败块照样算一次加载完成（`BlockLoaded` 会响），而且**留在缓存里**，不会每次访问都重试源。

还有一条不是官方的坑，是 .NET 的：`ApplySort` 用反射取值（`prop.GetValue` 返回 `object`），
`OrderBy/ThenBy` 于是走 `Comparer<object>.Default`，字符串按**当前区域性**比而不是 Ordinal。
本机实测（区域性 zh-CN）：`CompareOrdinal("小满","alice") = +23470`，而 `CurrentCulture` 比出 `−1`——
次序是反的。所以多键排序那条断言不写死谁在前，改成写"结果必须跟着区域性走"，
并用一对 ASCII（`Bob`/`alice`）当打平键：`Ordinal` 看码点（大写 B=66 先于小写 a=97），
区域性忽略大小写（a 先于 b），这个相反关系在任何 ICU 区域性下都成立，换机器换语言都不飘，
而哪天有人把键改成 Ordinal 或不装箱，它会红。

这批**没跑到**的两处，明说：`FieldDescriptor.cs` 与 `GridAttributes.cs` 进不了无头工程——
前者的 `Editor`/`CellRenderer` 返回 `Core.Element`，那个类型引用 `Windows.UI.Xaml.*`；
官方把 `PinPosition` 声明在 `FieldDescriptor.cs` 末尾，而 `GridAttributes.cs` 里的
`ColumnPinAttribute` 又引用它，于是三个一起留在库工程里只编译、不跑。
类型搬齐了、码面与官方一致，但它的渲染行为要等 `.Controls` 的编辑器族落地才测得到。

这批之后五把尺子的读数差：

| 尺子 | 原 | 现 | 这一格说明什么 |
|---|---|---|---|
| 探针 real 桶调用点 | 217 | **136** | 少 81 个卡住的调用点 |
| 探针 real 桶名字 | 37 | **25** | 缺口个数少了 12 个 |
| 编译零错误的文件 | 169 | **171** | 只 +2 —— 见下 |
| └ 转绿的是哪两个 | — | headtrax `DataSources/GraphQLDataSource.cs`（298 行）、`Schema/EmployeeSchema.cs`（170 行） | 前者是**真码不是玩具**：一个实现 `IDataSource<Dictionary<string,object?>>` 的 GraphQL 后端，能力位一次给满五档（`ServerSort|ServerFilter|ServerSearch|ServerCount|ServerSelect`，正是我们内存源不承诺的那两档），`GetRowKey` 从字典里取 `id` 转 `RowKey`；后者是 20 多列 `FieldDescriptor` 的表定义，带 `PinPosition`、格式化委托与 `category` |
| 只卡 `Layout` 一句 `using` 的文件 | 19 | **20** | 剥洋葱：某文件原本还缺第二个名字，那名字本轮补上后它从"缺两个"搬进"只缺 Layout"这一档 |
| 第五把尺子 `Data` 行 | 已有 0 / 缺且在用 8 | **已有 15 / 缺且在用 1** | 剩的 1 个是 `DataSourceResourceExtensions`，它要的是 `RenderContext`/`UseInfiniteResource`/`InfiniteResource<T>`/`QueryCache`/`Page<T,C>`/`IHookDispatcher`——**全在 `Core` 数据族与 hooks 面上** |
| 尺子一名义缺口 / 尺子二属性空隙 | 471 / 546→0 真空隙 | **471 / 546→0** | 没动。不是坏事也不是好事：尺子一量的是六个公开面，`Data` 那 16 类落在 §7 边界 4 那块**没量的面**里；新 record 也没加 init 属性。所以这两把尺子对"整节搬完"是无感的——**这正好证明排期得看探针，不能看名字差集** |

"整文件转绿只有 +2"是这批最该记住的数。§11 那条"每行官方实现换多少卡住的调用点"确实把
`Data` 排成了最划算的第一批（81 个调用点 / 1169 行），但它换不来整文件：用数据源的示例
几乎都同时碰 `.Controls` 的编辑器与 `.Core` 的 `Page`/`AsyncValue`。**顺序能估，产量估不了。**

下一批按实测排：① `Core` 数据族（`Page` `LoadState` `AsyncValue` `Callbacks`）——
它是 `DataSourceResourceExtensions` 与 headtrax 那一族的门，也是"卡两个以上名字"那 67 个文件的公约母；
② `Controls.Validation`——`FormFieldDsl` 是这批剥洋葱剥出来的门牌号，官方那一节 3596 行；
③ `Layout`（10898 行〔真值 5449，见 §11 末的修正块〕 flexbox/Yoga）要**立项**而不是按名字补，20 个文件只等这一句 `using`，
要不要搬需要用户拍板；④ `Reactor.Advanced`（Charting/Docking/Markdown，48 个文件只卡一句 `using`）
同样在等一个范围决定。

这条尺子的四个口径限制：比的是**码面**不是运行时（全仓库那 8 处实质差异——7 处平台适配、
1 处整族重写——就是它的产物，要人逐条判，判完的结果写在各文件头里）；
它只扫带移植头的文件，**头本身是输入**——搬了却不写头就漏检，这就是"定位不到"要走退出码 2 的原因；
文件名兜底索引遇到官方 `src/` 里重名会拒绝猜（宁可报出来让人补头）；
`using` 行被归一化掉了，若某处行为依赖官方 ImplicitUsings 带进来的扩展方法而我们手写替换了它，
这条尺子看不见（但编译看得见）。

## 13. 第二批原样搬：`Core` 数据族（`AsyncValue` / `Callbacks` / `InfiniteResource`）

§12 结尾把这一族排成下一刀，理由是它是 `DataSourceResourceExtensions` 与"同时缺两个以上名字"
那 67 个文件的公约母。**搬的是官方 `src/Reactor/Core/` 里那三个文件本身**，不是照着重写：

| 我们的文件 | 官方对应 | 行数 | `port_diff` 结论 |
|---|---|---|---|
| `Reactor.uwp/Core/AsyncValue.cs` | `src/Reactor/Core/AsyncValue.cs` | 93 | 归一化后逐行相同 |
| `Reactor.uwp/Core/Callbacks.cs` | `src/Reactor/Core/Callbacks.cs` | 84 | 归一化后逐行相同 |
| `Reactor.uwp/Core/InfiniteResource.cs` | `src/Reactor/Core/InfiniteResource.cs` | 473 | 归一化后逐行相同 |

`bash tools/migration/port_diff.sh Core/AsyncValue.cs Core/Callbacks.cs Core/InfiniteResource.cs`
→ 比了 3 个，逐行相同 3，实质差异 0，定位不到 0，变异自证通过。
全仓库那一趟同时把上一批的读数顶起来了：**36 个带移植头的文件里 28 个逐行相同、8 个有实质差异、0 个定位不到**
（8 处还是 §12 那 8 处，一批没新增欠账）。
库 Debug 构建 **0 Warning 0 Error**，无头套件 **931 → 1023 项**（+92，全部来自 `CoreDataFamilyTests`）。

### 探针侧：真缺口关掉 4 个名字，但"零错误文件"只 +2

| 读数 | 原 | 现 |
|---|---|---|
| 真缺口调用点 | 136 | **125** |
| 真缺口名字 | 25 | **21**（`Page` `Callbacks` `LoadState` `AsyncValue` 四条关掉） |
| 编译零错误的文件 | 171 | **173** |
| 去重错误 / 独立卡点 | 655 / 584 | **647 / 576** |
| 只被一个名字卡住的文件 | 91 | **86**（其中真缺口独占 31 → **26**） |
| 同时缺两个以上名字的文件 | 67 | **70** |

转绿的两个文件是 `apps/demo-script-tool/App/Components/DemoPromptPanel.cs` 与 `StepsPanel.cs`，
两个都只卡 `Callbacks<T>` 这一个名字（官方注释原话就是"wrapped in `Callbacks{T}` so their identity
never forces a re-render"）。"关掉 11 个调用点却只换来 2 个整文件"这一格，是 §11 那条
"顺序能估、产量估不了"的第二次实测——而且这批改的正是它自己的分母：`缺两个以上名字` 从 67 涨到 70。

名义缺口（471）与属性空隙（546→0 真空隙）两把尺子这批复测**读数不变**，与 §12 同理：
`api_gap.sh` 只比六个公开面的符号名，`AsyncValue`/`Page` 这类数据契约不在那五张清单里；
新搬的都是 `record` 位置参数，不产生 init 属性。**又一次证明排期得看探针，不能看名字差集。**

第五把尺子（`section_anatomy.sh`）这批改的是两行，读的是"面还剩多少"：

| 分节 | 原 | 现 | 剩下的那一个 |
|---|---|---|---|
| `Core` | 已有 26 / 缺且在用 17 | **已有 29 / 缺且在用 15** | 仍是 `StandardCommand`(21) `IReactorKeyed`(11) `ItemsViewLayoutKind`(7) `PersistedScope`(6) `QueryCache`(2) 那一族 |
| `Data` | 已有 15 / 缺且在用 1 | **已有 15 / 缺且在用 1**（没动） | `DataSourceResourceExtensions` —— §12 说它要的是"`Core` 数据族与 hooks 面上的东西"，**这话只对了一半**：`Page`/`InfiniteResource` 这批改上了，它缺的另外三样（`QueryCache`、`IHookDispatcher`、`ctx.UseInfiniteResource<T,string>` 那个 hook 扩展）**一个都没被这批碰到**，`RenderContext` 我们早就有，所以照旧红 |

### 一条**不是缺口**的新错误类别：CS0305，以及它暴露的语料污染

搬完 `Page<TItem, TCursor>` 之后，探针里 3 个文件的错误从 CS0246 变成了 CS0305：

```
ReactorGallery/ControlPages/Navigation/FrameSamplePages.cs(31,57): error CS0305: Using the generic type 'Page<TItem, TCursor>' requires 2 type arguments
TransitionComparison.Xaml/PageA.xaml.cs(5,37): 同上
TransitionComparison.Xaml/PageB.xaml.cs(5,37): 同上
```

站点写的是 `public sealed partial class PageA : Page`，`using` 的是 `Microsoft.UI.Xaml.Controls`。
为什么会绑到我们的泛型 `Page<,>`：**官方语料里有 4 处 `global using Microsoft.UI.Reactor.Core;`**
（`apps/chat/App/Program.cs`、`apps/chat/Chat.UI/GlobalUsings.cs`、`apps/demo-script-tool/App/Program.cs`、
`apps/widget-creator/Program.cs`），而探针把 329 个文件编成**一个编译单元**，
全局 using 于是从一个项目泄漏到别的项目的文件上。UWP 面上没有 `Microsoft.UI.Xaml.Controls.Page`
（那是 WinUI 3 的类型，UWP 侧对应 `Windows.UI.Xaml.Controls.Page`），**arity-0 的候选一个都没有**，
名称查找就退到唯一的 arity-2 候选上，报"要 2 个类型实参"。

三条证据链把它定性成**语料形状的合力，不是我们的第 22 个真缺口**：
单独跑 `bash tools/migration/run_probe.sh TransitionComparison.Xaml/PageA.xaml.cs`（语料只有这一个文件，
全局 using 没了来源）复现的是 **CS0246**——缺的确实是 `Microsoft.UI.Xaml.Controls.Page` 那个类型本身；
库里 `Internal/Handlers.Template.cs` 有 5 处裸用的 `Page` 指的是 XAML 那个类，与我们的 `Page<,>`
同命名空间引用却不报 CS0104 歧义，因为**C# 的名称查找按 arity 分辨**，库工程里有 arity-0 候选可用。
反过来这条给探针加了一条读数纪律：**"零错误文件数"会被 global using 污染，读时要连错误码一起看**——
`CS0305` 这一档现在明确标着"（未归类，看原始 build 日志）"，就是为了让下一次读数的人去找这段而不是补 API。
`run_probe.sh` 的口径限制那一段（§10 末尾）也据此补了一条：CS0305 与 CS0227 / CS0538 / CS8802 同属"无名字可抽"那一族。

### 行为侧：钉住三条官方反直觉，外加一条 .NET 的坑

`tests/Reactor.Core.Tests/CoreDataFamilyTests.cs` 断的是**官方码面在 .NET 上实际怎么跑**，三条照原样钉住、不顺手修：

1. **同一页交付两次，`EstimatedRemaining` 越算越小。** `ApplyPageResult` 里没有"这页算过了"的判断，
   `_loadedItemCount` 每次都累加：`total=10`、一页 3 条，交付两次之后剩余从 7 变成 4，而真实已加载只有 3 条。
2. **`MaxLoadedPages` 把在途页也数进名额，而淘汰循环只清 LRU 节点、不删未加载的槽。**
   `cap=1` 时先 `MarkPageInFlight(0)` + `(1)`，再交付页 0 —— 被淘汰掉的**反而是刚交付的页 0**，
   `Items` 仍按在途页的最远端铺到 6 格且全空。淘汰循环不死循环，靠的是"LRU 链表空了就退出"这条退出条件，
   不是靠逻辑正确。要拿回页 0 必须付一次回源。
3. **`ClearAllPages` 不清 `TotalCount`。** 复位之后 `Items` 不是空的，而是按旧总数铺 9 个空位——
   hook 重取时会先渲染出一片"有高度、没内容"的列表。

还有一条不是官方的坑，是 .NET 的，而且它会决定这套断言有没有意义：
`InfiniteResource<TItem>` 的占位约定是"取不到返回 `default`"，而 `TItem` 在官方声明里是
**无约束类型参数**——C# 的 `TItem?` 对无约束 T 只是"可为默认值"的注解，**不会**把 `int` 变成
`Nullable<int>`。所以台架要是用 `int` 当 `TItem`，在途格子取到的是 `0`，`is null` 恒假，
整套分页断言会集体空转 yet 全绿。改成 `string` 之后才测得到真行为，并把这条事实本身钉成一条断言
（反射问 `ItemAt` 的 `ReturnType == typeof(int)`，值 `== 0`）。官方语料全是引用类型，这条边界本来踩不到。

另外反射量到一条编译器事实，写进注释免得下一个人误判：**abstract record 有两个构造子**——
源码里那个 `private protected` 无参的（层级闭包靠它），加上编译器为 `with` 生成的 `protected` 拷贝构造子。
断言按"参数个数"取而不是按下标取，将来编译器多生成一个只会让那条 Check 红，不会静默换个对象去检查。

### 这批的边界，明说

`InfiniteResource<TItem>` 的构造子与全部驱动口（`BindCallbacks` / `MarkPageInFlight` /
`ApplyPageResult` / `ApplyPageError` / `GetCursor` / `ClearAllPages` / `ClearInflightSlot`）都是 `internal`，
官方由 `UseInfiniteResource` 这个 hook 调用，而 **hook 那一节还没搬**——所以对 app 而言这一族现在仍然只有
`Page` / `LoadState` / `AsyncValue` / `Callbacks` / `InfiniteResourceOptions` 的**编译面**，
`InfiniteResource<T>` 要等 hooks 落地才可用。上面的行为断言能跑，是因为无头工程把源码 `Link` 进来、
与测试同程序集，**等于用测试台架替那个还没搬的 hook**——这句话必须写在结论旁边，
否则"931→1023 全绿"会被读成"分页在 UWP 上已经能用了"。探针那侧同样证实：这一批没让任何
`.Hooks` 的文件转绿，`Microsoft.UI.Reactor.Hooks` 仍是 real 桶里 3 个文件的独木桥。

下一批按实测排：① `.Hooks` 的形状差（`section_anatomy` 报语料只卡一句 `using`，但 3 个文件的独木桥在这里）；
② `Controls.Validation` 的 `FormFieldDsl`（§10 剥出来的门牌号，官方那节 3596 行）；
③ `TreeViewNodeData` / `Reconciler` / `Command` 各 1 个文件——三个都是"点"，适合塞进同一批；
④ `Layout`（10898 行〔真值 5449〕）与 `Reactor.Advanced`（48 文件）仍**在等用户拍板**，不按名字补。

## 14. 第三批原样搬：`ElementRef` / `.Hooks` 族，外加两处**尺子本身**的修正

搬的内容与三处平台适配的实测过程记在 `docs/official-parity.md` §A8，这里只记读数。
四个新文件（`Input/FocusManager.cs`、`Hooks/UseElementRef.cs`、`Hooks/UseElementFocus.cs`、
`Core/V1Protocol/ReferenceEdge.cs`）加一条 `.Ref` 接线（`Core/Element.cs` 的槽位与 `Merge`、
`Elements/ElementExtensions.Input.cs` 的两个重载、`Internal/Reconciler.cs` 的写槽/清槽/提交批）。

### 六把尺子在同一批上的读数

| 尺子 | 原 | 现 | 这一格说明什么 |
|---|---|---|---|
| `run_probe.sh --full` 真缺口 | 125 点 / 21 名 | **115 点 / 19 名** | 关掉的是 `Microsoft.UI.Reactor.Hooks`(7 点) 与 `Microsoft.UI.Reactor.Input`(3 点) |
| 编译零错误的文件 | 173 | **178** | 两次 `dirty.txt` 做集合差：157 → 152 行，**转绿 5 个、没有一个由绿变脏** |
| 错误码分布 | CS0234 317 / CS0246 320 | **CS0234 307 / CS0246 320** | 掉的全是 CS0234 —— 这批补的是**归属差**不是**能力差**（见下） |
| 一个名字卡住的文件（真缺口独占） | 26 | **24** | 少的是那 3 个 Hooks 独木桥（转绿出局），多进来 1 个只卡 `.Layout` 的（20→21） |
| `port_diff.sh` | 36 比 / 28 同 / 8 差异 / 0 定位不到 | **40 比（1 摘录）/ 30 同 / 10 差异 / 0 定位不到** | 新增 4 个文件里 2 个逐行相同；2 个是平台适配，差异行数 2 与 3，**每一行都有编号** |
| `api_gap.sh` 修饰符 | 我们 89 / 同名 55 / 缺口 346（其中"已有同名属性"67 / 真缺 258） | **90 / 56 / 345（"已有同名属性"66 / 真缺 258 不变）** | `Ref` 本批前坐在"已有同名属性只缺 fluent"那一档（`Theme.Ref(resourceKey)` 早就让这个名字进了属性表），加上重载之后整条离开缺口表——**所以真缺一条没减** |
| `api_gap.sh` 钩子 | 我们 12 / 同名 9 / 缺口 45 | **14 / 11 / 43** | ⚠ 这一条**一半是尺子修的**，见下 |
| `inert_props.sh` | 103 记录 / 546 属性 / 0 空隙 | **不变** | 不是"接线被判完好"，是**这条尺子看不见它**：`ELE="$FW/Elements"`，扫的是元素记录的 init 属性，而 `Ref` 挂在 `Core/Element.cs` 的 `ElementModifiers` 上 |
| `section_anatomy.sh` | `Input` 已有 0 / 缺且在用 4；`Hooks` 已有 0 | **`Input` 已有 3 / 缺且在用 3**（`ElementRef` 关掉，剩 `DragData` `DragOperations` `PanGesture`）；`Hooks` 已有 3 / 缺且在用 0 | `.Hooks` 那一节"缺的只是 `using` 那一句"这句 §11 当初的推断，被实测兑现 |

转绿的 5 个文件：`ReactorGallery/ControlPages/Fundamentals/ElementRefsPage.cs`、
`ReactorGallery/ControlPages/Fundamentals/PointerInputPage.cs`、
`ReactorGallery/ControlPages/DialogsAndFlyouts/TeachingTipPage.cs`、
`Reactor.TestApp/Demos/InputGesturesDemo.cs`、`Reactor.TestApp/Demos/ReferenceGraphDemo.cs`。
**为什么只有 5 个而不是 7 个**：官方语料里写 `using Microsoft.UI.Reactor.Hooks;` 的语料内文件有 7 个，
另外 2 个照旧红，且红在别处——`AsyncValueSamplesDemo.cs` 卡在 `Microsoft.UI.Reactor.Layout`（真缺口），
`GalleryControls.cs` 卡在 `FrameworkElement`（写法层，改 `using` 就有）。
所以"补完这一族"不能读成"所有用钩子的示例都能搬"。

### 两处**尺子**的修正（比补的 4 个名字值钱，因为它们决定下一次读数能不能信）

1. **`port_diff.sh` 学会了「摘录」。** `Core/V1Protocol/ReferenceEdge.cs` 只搬官方同一文件里的
   `ReferenceDirtySet` 一节（另外四个类型 `ReferenceEdgeBag` / `ReferenceEdge` / `ReferenceListEdge` /
   `ReferenceSlots` 属于我们还没有的引用边修饰符族，搬过来是死码）。原来的约定下它报的是
   **"定位不到官方文件"**——因为移植头把路径和括号说明写在同一行，`文件：` 抽出来的路径带着
   `（只取…一节）`。这种条目会让脚本 `exit 2` 常鸣，而常鸣的假警报等于没有警报。
   现在移植头写第二行 `//   摘录：<声明片段>`，核对窗口缩到那一段：从含该片段那一行起，
   **到与之同缩进、独占一行的 `}` 止**（只看"是个 `}`"会在第一个方法处截断）。
   两个坑都用变异自证钉住：窗口行数 <10 直接判"截断了，不可信"；往窗口里插一行必须报差异。
   顺序也校验了——**必须先 `norm` 再 `cut_region`**，因为移植头里「摘录：」那行本身就含同一个片段，
   先截后滤会让窗口从注释块开头算起，把命名空间声明那几行当成"我们的改动"报成实质差异
   （第一次跑就是这么红的，实测差异 `1,3d0`）。
2. **`api_gap.sh` 的钩子面写死了扫描目录。** 原来是 `grep -rhoP '\bUse…(?=\()' $FW/Core/`——
   因为过去我们所有钩子都住在 `.Core`。第三批立起了 `Reactor.uwp/Hooks/`，于是这条尺子
   **对这一批纹丝不动**（12/9/45 与上一批一模一样），而探针那边已经转绿 5 个文件。
   修法两步：glob 加上 `Hooks/`，再让正则认泛型尾巴（`UseElementRef<T>(` 里名字后面紧跟的是 `<` 不是 `(`，
   而官方那份反射 dump 把 `<T>` 折掉了，只按 `(?=\()` 抽就会少认 1 个名字）。
   读数因此从 12/9/45 变成 14/11/43。这 2 个"同名"都是本批代码补的（`UseElementFocus` 与
   `UseElementRef`），但**各要一处尺子修正才看得见**——前者卡在目录（`Hooks/` 不在 glob 里），
   后者卡在泛型尾巴（`<T>` 那一段）；不写清这一点，工具改动就会被读成进度。
   脚本的"边界"段据此加了第 4 条：每一面都写死了从哪个目录抽，搬类型不改 glob，读数会假装什么都没发生。

### 这批给排期留下的三条口径

- **CS0246 一条没掉、掉的 10 条全是 CS0234**：这是"命名空间形状差"第一次被实测**能靠补 4 个文件关掉**
  （§11 当初只能推测）。同一条也反过来限制下一批：`.Layout` 那 50 点同样是 CS0234，
  但它背后是 10898 行的 flexbox〔真值 5449，见 §11 末的修正块〕——**CS0234 只说明"缺的是名字的存在"，不说明补它便宜**。
- **次序哨兵要在方法体内比下标。** 本批第一版在整份 `Reconciler.cs` 上比两个 needle 的下标，
  真把 `ApplyElementRef` 挪到 null 早退之后重跑，**1081 项全绿**。根因是两个 needle 都先命中了
  方法上方的 `<param>` 文档：下标先后由注释排版决定。现在判据一律先 `MethodBody()` 再比，
  并新增**变异自证 8 条**（挪顺序 / 删一条 / 丢判据 / 把 `finally` 掏空，各要求"原源码判绿 + 改坏判红"）。
- **变异不要落磁盘。** 上一批在磁盘上做变异、忘了还原，`Internal/Handlers.Controls.cs` 的
  `SelectionEcho.Consume(control→sender)` 留在工作区，直到下一次跑套件冒出两条与本批毫不相干的
  失败才被发现——那两条其实是哨兵正常工作。现在变异全部在内存字符串上做，收工前用 `git diff` 逐文件核对污染。
- **§3 那"三档"不是划分，别加起来。** 本批复算：66（已有同名属性）+ 23（已有 `onX` 回调）+ 258（真缺）
  = 347，而缺口是 345。多的 2 是 `Content` 与 `ItemInvoked`——**它们同时落在前两档**
  （脚本第 106 行那句"真缺要求两边都没出现过"保证第三档与前两档不相交，实测交集确实是 0）。
  §3 当年写的 66/23/259 与产物 `docs/parity/gap/` 里的 67/23/258 也不是同一批的读数——
  **要引用这三档，直接读那四个 `.txt`，别读表格**。

**下一批**（仍按探针实测排，不按名字补）：`.Layout`（50 点、20 个只卡一句 `using` 的文件，
但官方 10898 行〔真值 5449〕—— **这一项已在第四批立项并搬完 Yoga 的 10 个纯 BCL 文件，见 §15**）；属性注解族（`PropertyCategoryAttribute` 18 点、
`PropertyDescriptionAttribute` 8、`PropertyDisplayNameAttribute` 5、`PropertyOrderAttribute` 4、
`PropertyReadOnlyAttribute` 3、`PropertyHiddenAttribute` + `ReactorSourceTransparentAttribute` 各 1
—— **七个名字 40 个点（18+8+5+4+3+1+1），是本批之后最大的一块"点"**，但它们是源码生成/反射用的特性，
先要弄清 UWP 侧有没有对应消费方，不能当"补 7 个 attribute 声明"就完事）；
`Command`(4) 与 `IReactorKeyed`(4) 继续**不做**（理由见 §A8：要 `UseCommand` 防抖钩子与
`Dsl.AutoKey` + `WithKey<T,TKey>`，只摆类型就是空壳）。

## 15. 第四批原样搬：Yoga 引擎落地，外加**三处尺子读数被推翻**

搬的文件、行数、移植纪律与那 632 条官方测试预言记在 `docs/official-parity.md` §A9；
这一节只留**尺子账**——这批被查出说假话的是 §11 那把尺子、§10 那把尺子，以及 §10 的判据本身。

### 15.1 第五把尺子（`section_anatomy.sh`）的行数列整列 2×

`wc -l a.cs b.cs …` 在多于一个文件时会多打一行 `total`，脚本把它也当一个文件加了进去。
24 个分节全部翻倍，一个例外都没有。修法是滤掉 `$2 ~ /total/` 再求和。现行读数（2026-10-17，语料 354 个文件）：

| 分节 | 官方类 | 语料用到 | 我们已有 | 缺且在用 | 官方行数（修正后） | 缺的名字 |
|---|---|---|---|---|---|---|
| `Core` | 140 | 30 | 30 | 17 | **31361** | `StandardCommand`(21) `IReactorKeyed`(14) `PersistedScope`(8) `ItemsViewLayoutKind`(7) `Animations`(6) `AnimationKind`(6) `ColorScheme`(1) … |
| `Hosting` | 24 | 3 | 1 | 2 | 3932 | `ReactorHostControl`(6) `XamlInterop`(4) |
| `Controls` | 42 | 8 | 0 | 8 | 3488 | `Element`(732) `TypeRegistry`(13) `Editors`(3) `MaskEngine`(3) `MaskPreset`(3) `InputFormatter`(2) `VirtualListRef`(1) `FormatResult`(1) |
| `Hooks` | 25 | 1 | **3** | **0** | 2747 | —（第三批的 `ElementRef` / `.Hooks` 族已立住，见 §14） |
| `Navigation` | 26 | 7 | **26** | 0 | 2373 | — |
| `Input` | 16 | 5 | 3 | 3 | 1051 | `DragOperations`(4) `DragData`(1) `PanGesture`(1) |
| `Layout` | 52 | 5 | **49** | **1** | **5449** | `FlexPanel`(9) —— 本批从"缺 5"变成"缺 1"，见下 |
| `Localization` | 15 | 0 | 0 | 0 | 964 | （语料没用到） |
| `Data` | 16 | 9 | 15 | 1 | 705 | `DataSourceResourceExtensions`(1) |
| `Diagnostics` | 6 | 1 | 0 | 1 | 773 | `ReactorSourceMap`(10) |
| `Animation` | 9 | 3 | 0 | 3 | 813 | `Edge`(12) `Easing`(4) `AnimationScope`(1) |
| `Accessibility` | 2 | 0 | 0 | 0 | 191 | （语料没用到） |
| `Elements` | 1 | 0 | 0 | 0 | 88 | （语料没用到） |

`Layout` 那一行的**变化本身**是这批判据的验收：第三批结束时它是"已有 0 / 缺且在用 5 / 10898 行"，
本批搬完 Yoga 的 10 个纯 BCL 文件后是"已有 49 / 缺且在用 1 / 5449 行"——
缺的那一个就是刻意没搬的 `FlexPanel.cs`（平台面，见 §A9）。
行数一半、缺口从 5 降到 1，两件事同批发生，所以这不是"数字变好看了"，是覆盖面真的立住了。

### 15.2 第四把尺子（`run_probe.sh`）之前对整个方法体层是瞎的

坑与最小复现写在 `tools/migration/run_probe.sh` 头部坑 6 与 §A9；这里只留口径与账：
默认口径从"354 个文件挤一次编译"改成**按官方 sample 项目分组编译**（34 组、每组一次，
入口文件按 CS8802 规则每组各留一个，于是清单从 329 行涨到 354 行——旧口径里有 25 个入口文件根本没进过编译），
并新增吞报审计（声明级码 / body 级码分族 + "自身吞掉方法体的文件"计数）。现行读数：

- 语料 **354**，零错误 **207**，只卡形状码 **+3** ⇒ 搬得动 **210**（59%）
- 去重错误 **679**，独立卡点 **607**，分桶覆盖 **588** 个「名字 × 位置」对
- 声明级 **622** 条 ｜ body 级 **51** 条 ｜ 自身吞掉方法体的文件 **144** 个（它们的 body 层读数是**下界**）

`body 级` 那 51 条在旧口径下**一条都不存在**——这就是"缺口被编译器吞掉"的量。

### 15.3 分桶判据自己也是一个缺口：成员名要按诊断码型设闸门

判据第一问问"官方 `src/<项目>` 里声明过这个 name 没有"，原先只抽**类型名与命名空间**。
实测两头都错过（例子、修法与闸门理由都写在 `run_probe.sh` 的 `METHOD_RE` 注释里）：

| 口径 | real | writestyle | otherpkg | external |
|---|---|---|---|---|
| B：分组、只抽类型名 | 93 点 / 33 名 | 188 / 44 | 217 / 18 | 90 / 54 |
| 中间态：成员名无条件并进同一集合 | （`Button`/`Brush`/`Grid`/`ListBox`/`TextBlock`/`TextBox`/`TreeNode` 被错记成"补 API"） | | | |
| **C：两套集合 + 成员级诊断闸门（现行）** | **129 点 / 43 名** | **174 / 41** | **217 / 18** | **68 / 47** |

B→C 挪动的是 10 个名字、36 个点，等式两边核过：从 external 进来 22 点（`SubHeading` 12、`ScrollView` 5、
`FlexColumn` 1、`FlexRow` 1、`UseWindow` 1、`UseWindowPosition` 1、`UseWindowSize` 1），
从 writestyle 进来 14 点（`Caption` 7、`Heading` 6、`TitleBar` 1）；`otherpkg` 一点没动。
现行真缺口前五：`PropertyCategoryAttribute` 18、`SubHeading` 12、`PropertyDescriptionAttribute` 8、
`Caption` 7、`Command` 6 / `Heading` 6 / `IReactorKeyed` 6。
**读这张表时记住 §15.2 那句"下界"**：还有 144 个文件的方法体没被读到，这一族的真实数字只会更大，不会更小。

> **【2026-10-18 追加，别把上面那行"前五"当现行队列】**
> 这一小节记的是**当时那次 B→C 判据实验的对照**，快照不必重测；但那五个名字今天已经不再描述队列了，
> 而原因分三类，混着引用就会把假闭环当成进度：
> · `Heading` / `SubHeading` / `Caption`：**本轮补成真行为**（十条斜坡工厂按官方取值与样式键落地，
>   外加 `HeadingLevel` / `Landmark` 两条槽与双臂，见 `docs/official-parity.md` §A12）。
>   此前它们只是**名字-only 的裸工厂**——名字在清单里早就不缺了，缺的是行为，
>   而这张表只数名字，所以它从来没把这类"有名无实"计进缺口。
> · `PropertyCategoryAttribute` / `PropertyDescriptionAttribute`：**假闭环**（`dfb1364` 只贴了六个
>   特性声明，UWP 侧没有任何消费方，运行时不生效）。账记在 `docs/official-parity.md` §C5，
>   别在这里当"已补"。
> · `ScrollView`：UWP 无此控件，平台天花板（`docs/official-parity.md` §D）。
> 现行队列只看一处：`docs/parity/migration-blockers.md` 的 **real 桶**（`bash tools/migration/run_probe.sh --full` 重生成）。

### 15.4 第一把尺子（`api_gap.sh`）对这批**完全无感**，这不是巧合

复测：工厂 143/108/93（官方独有 50）、修饰符 401/90/56（345，三档 66/23/258）、钩子 54/14/11（43）、
主题 36/37/36（0）、元素类型 98/97/68（30）——与 §14 末尾那组复测读数**一个数都没动**
（§1 那张表是更早一次的账，钩子/修饰符两行已经过期，别拿它当基线）。
原因是 §7 边界 4 写死的那句"每一面都从固定目录抽"：Yoga 带来的公开符号是
`Microsoft.UI.Reactor.Layout` 那族 enum（`FlexDirection` / `FlexAlign` / `FlexJustify` / `FlexWrap` …），
而六个面里没有一个扫 `.Layout` 或 `Reactor.uwp/Yoga/`。
**所以"名义缺口没变"不能读成"这批没补公开面"**：同一批探针里 `Microsoft.UI.Reactor.Layout`
那 50 个调用点整根独木桥塌了（§A9 的 A→B 账）。要量这一族，得先给 `api_gap.sh` 加一面，
这件事目前没有做，也还没进账——写在这里是为了下次别把这把尺子的"没动"读成进度或读成没进度。

---

## 16. 第一把尺子的第九个坑：多行声明**整条吞掉**，而且只吞我们这一侧

本节是 §15.4 那组读数的**现行替换**：§1 的表、§14 末尾的复测、§15.4 第一行那五个数，从今往后都别当基线。

**症状**：抽我们的 fluent 修饰符时按行 grep `Name(...)(this `。我们的写法是官方那种多行签名——

```csharp
public static T DescribedBy<T>(
    this T el,
    params ElementRef[] targets) where T : Element => …
```

参数表一换行，`(` 与 `this` 就不在同一行，**整条声明从清单上消失**。官方那份是反射 dump，不存在这个形状，
于是这个偏差是**单边的**：官方侧一个不漏，我们侧按声明风格漏。缺口因此被单调地**报大**。
§7 边界 3 那句"缺口只会报少不会报多"讲的精度不对称是官方清单相对我们；这条坑是同一处不对称的**另一个方向**，
两者叠加时没人兜底。

**吞掉了多少——三个原因得分开记，混在一起就会把"尺子坏"当成"进度"**。
复现它不必信本段，三条命令就够（`scan_our_modifiers` 就是脚本里那个折行函数，
把它单独套到 `git archive` 出来的 HEAD 源码上即可）：

```bash
git archive HEAD Reactor.uwp/Elements Reactor.uwp/Core | tar -x -C /tmp/head_fw
# 旧口径（单行 grep）与 新口径（先折行再 grep）各扫一遍同一份 HEAD 源码，
# 再与 `git show HEAD:docs/parity/gap/our_mod.txt` 三方对比
```

三方比出来的数：

| 口径 | 名字数 |
|---|---|
| HEAD 签进的 `our_mod.txt` | 90 |
| 旧扫描器扫 HEAD 源码 | 92 |
| 新扫描器扫 HEAD 源码 | 101 |
| 新扫描器扫当前工作区 | **109** |

差的 **19 个名字**分三段，各归各的账：

1. **9 个是这条坑吞的**（旧扫描器在 HEAD 源码上就扫不出来）：
   `Align` ｜ `Canvas` ｜ `Flex` ｜ `Grid` ｜ `KeyboardAccelerator` ｜ `KeyboardAccelerators` ｜
   `Provide` ｜ `Relative` ｜ `WrapSpan`
   ——全是多行签名，代码早就在、尺子看不见。这 9 个里官方侧**有同名**的是 4 个
   （`Canvas` `Flex` `Grid` `Provide`），它们此前一直被错记在"官方独有 331"里；
   剩下 5 个（`Align` `Relative` `WrapSpan` `KeyboardAccelerator` `KeyboardAccelerators`）
   官方侧没有这个名字，只把"我们独有"抬了 5 个。
2. **2 个是清单过期**：`CornerRadius` ｜ `Set`。旧扫描器在 HEAD 源码上就能扫到，但清单里没这两条——
   说明那一批**改了源码没重跑 `--lists` 就提交了**。§7 边界 4 讲的是"换了目录尺子看不见"，
   这条更朴素：**清单是快照，不重跑就是旧的**。以后凡是补了公开面，`--lists` 与源码同批提交。
3. **8 个是本批新写的代码**，不是盲区：`DescribedBy` `FlowsFrom` `FlowsTo` `HeadingLevel`
   `LabeledBy` `Landmark` `Required` `TabNavigation`——前六条即 §A13 落地的引用边一族，
   `HeadingLevel` / `Landmark` 是 §A12 那两条。它们碰巧也是多行签名，所以**如果坑 9 没修，
   这六条落地也不会体现在名义缺口上**——这正是"判据输入错了，判据越严越像安全"的形状。

**修法**：`tools/parity/api_gap.sh` 新增 `scan_our_modifiers()`，用 sed 把 `(` 后的换行与空白折回同一行再抽名，
扫描目录与其余五面一律不动。所以**这条只可能让"我们"这一列变大、"官方独有"变小**，反向不成立；
**改前的读数与改后的读数不能直接减**——脚本里就地写了这句，本节也钉一遍。

**现行读数**（`bash tools/parity/api_gap.sh --lists` 口径，本批，符号名去重）：

| 面 | 官方 | 我们 | 同名 | 官方独有 | 我们独有 |
|---|---|---|---|---|---|
| 工厂 | 143 | 124 | 109 | 34 | 15 |
| 修饰符 | 401 | **109** | **70** | **331** | 39 |
| 钩子 | 54 | 16 | 13 | 41 | 3 |
| 主题 | 36 | 37 | 36 | 0 | 1 |
| 元素类型 | 98 | 101 | 71 | 27 | 30 |

修饰符缺口三档：已有同名属性只缺 fluent **65** ｜ 已有 onX 工厂回调 **24** ｜ 真缺 **244**。
等式自查过：`mod_gap` 减少的 14 条 = 上表 19 个新认名字里官方侧存在的那 14 个；剩下 5 个（`Align`
`KeyboardAccelerator` `KeyboardAccelerators` `Relative` `WrapSpan`）官方侧没有，所以只把"我们独有"
从 34 抬到 39，不碰缺口。**三档之和 65+24+244=333 比 331 多 2**，是老口径就有的重复计数（一个名字
既能对上属性又能对上 onX 回调），不是这次引入的——留在这里免得下次当成新坑去找。

**本批的探针侧：一条没动，如实记账**。引用边那六条落地之后重跑
`bash tools/migration/run_probe.sh --full`，`docs/parity/migration-blockers.md` 的 diff **是空的**：
real 桶仍是 **26 点 / 21 名**。官方 354 份语料里没有一个调用点用过 `LabeledBy` / `DescribedBy` /
`FlowsTo` / `FlowsFrom` / `TabNavigation` / `Required`，所以这一批只兑现了**源码面**的对齐
（§A13），**没兑现队列进度**。两把尺子互借读数是 §10 立的第一条规矩，这里正是它要防的情形：
拿"六条落地"去减队列，或者拿"队列没动"去否认六条落地，两个方向都错。

**下一批已经因为这处修正变了优先级**：`api-gap` 清单里 `XYFocusUp/Down/Left/RightRef` 与
`ToolTipPlacementTargetRef` 五条槽同族、同机械、同开源（§C5 把它记成队列首位）。机械本批已立起来，
这五条现在只剩"照形状再套五个 `WireReferenceEdge`"，不是新工程。

---

## 17. 第六把尺子（`port_diff.sh`）学会了「区间」写法——顺带一条退出码 2 响到本批才被听见

**它管什么**：`Reactor.uwp/` 里每个搬过来的文件顶部都写着"逻辑零改动"，这句话一旦不成立是**静默的**。
`port_diff.sh` 把带移植头的文件与官方对应文件归一化后逐行比（§12 立的口径：丢 `//` 头注释与行注释、
丢 `using`、`diff -w -B`；`///` 文档注释**留比**，因为它是契约的一部分）。
它原来只认两种移植头写法：**纯路径**，或**纯路径 + 一行「摘录：\<声明片段\>」**（§14 那条修正加的，
用来把"只搬一节"从整文件差异里救出来）。

**盲区**：搬**官方大文件里并列的几个声明**时，两种写法都不对——摘录只认"某一个声明"
（从声明行截到同缩进的那个 `}`），七个并列的 record 既不是一个声明、也走不到同缩进的 `}`。
于是 `Core/IconData.cs` 那笔（`e53cb86`）把头写成
`文件：src/Reactor/Core/Element.cs:2843-2851（图标数据 / 键盘快捷键数据层次）`，脚本解析不出路径，
把它落进**"定位不到官方文件"**那一桶——而那一桶的语义是 `exit 2`（§12 末：实质差异不失败，定位不到才失败）。
**后果：脚本的退出码从那笔起一直是 2，中间 18 笔提交（`e53cb86` 之后到 `971f033`）没人重跑它**；
而文档里同时流传着"0 个定位不到"（`df8ebae` 10-17 写的，**写的时候是真的**，`e53cb86` 之后没人复核）。

**修法（本批）**：脚本现在认第三种写法 **`路径:起-止`**，行号后面的括号说明会被正则吃掉。
配套加了两道只属于这条模式的闸门，因为"比一段"比"比一个文件"多了两个只属于它的失败形状：

1. **正对照**：区间归一化后必须含 **≥2 条声明关键字**，否则 `exit 1` 并报"这段核对在比空气"。
   光判非空不够——截到一段注释也是非空。
2. **变异自证**：往我们这一侧追加一条假声明，必须让 diff 发生变化，否则 `exit 1`。
   现读数 `✓ 变异自证：区间核对（src/Reactor/Core/Element.cs:2843-2851，7 条声明）对追加的假声明有反应`。

**现行全仓读数**（`bash tools/migration/port_diff.sh`，本批）：
**比了 52 个文件（0 个按摘录、1 个按行区间）：逐行相同 40，有实质差异 12，定位不到 0，退出码 0**。
对照 §12（33 比 / 25 同 / 8 差异）与 §14（40 比 / 30 同 / 10 差异 / 1 摘录）、§A9（50 比 / 40 同 / 10 差异）：
**这些都是各自批次的快照，跨批不可减**——分母每搬一族就涨，而本批还把 `IconData.cs`
从"定位不到"桶挪进了"有实质差异"桶（所以差异条数 10 → 12 里有 1 条是**桶迁移**，不是新欠账）。

**本批被这条尺子钉住的两处**：

| 文件 | 结论 |
|---|---|
| `Core/V1Protocol/ReferenceEdge.cs` | 移植头那行「摘录：internal static class ReferenceDirtySet」**删掉了**：留着它，核对就只截那 34 行，其余四个类型（`ReferenceEdgeBag` / `ReferenceEdge` / `ReferenceListEdge` / `ReferenceSlots`）不进核对。删掉后升级为全文——归一化后两边各 84 行、**diff 输出 0 行**，本文件"整文件搬运"这句话第一次有机核 |
| `Core/IconData.cs` | 报"有实质差异"。差异现读只有三类：我们补的 `///` 文档注释、`global::System.Uri` 简写成 `Uri`、`KeyboardAcceleratorData` 换行成多行。把这三类归一化掉后两边**去空白逐字符相同（485 字符）**——所以它头部那句"逻辑零改动"现在站得住，出处也写进了移植头 |

**这条坑的通用形态，写下来给下一批**：`port_diff.sh` 的"定位不到"桶是**退出码 2**，
而退出码 2 在这仓里**没有任何 CI 或哨兵在听**——它躺在脚本里响了 19 笔提交，直到本批因为别的事
重跑了一次才被发现。所以"有退出码的检查"要配一个**每次跑全套时顺带跑一条**的入口；
目前没有，也还没进账（记在 `docs/official-parity.md` §C5）。


---

## 18. 富文本一族落地：表面读数的口径，以及**旧库那批读数作废**（2026-10-19）

§A14 记的是行为层（重塑七条 record、真渲染、增量保选区）。这一节只回答两件事：
**六面名义缺口为什么这一批纹丝不动**，以及**为什么从这笔起，桥接修好之前的探针读数一律不能引用**。

### 18.1 本族的形状对照（全部现读官方克隆，不是回忆）

| 面 | 官方 | 我们 | 差集 |
|---|---|---|---|
| record | 7 条（`Core/Element.cs:2966` `RichTextBlockElement`、`:3015` `RichTextParagraph`、`:3035` `abstract RichTextInline`、`:3049` `RichTextRun`、`:3072` `RichTextHyperlink`、`:3086` `RichTextLineBreak`、`:3121` `RichTextInlineUIContainer`），60 个 `init` 属性 + 5 个构造函数参数 | 同 7 条、同名同型同可空性（`Elements/Elements.Text.cs`） | **空** |
| 工厂 | 8 条（`Elements/Dsl.cs:130`、`:1886`、`:1891`、`:1893`、`:1895`、`:1904`、`:1924`、`:1935`） | 8 条全在（`Elements/Factories.Text.cs`） | **空**；本库另有 4 条自有，见 18.2 |
| fluent | 69 条（`Elements/ElementExtensions.cs:828-1047` 的 68 条 + `:2333` 的 `Set`） | 69 条：23 / 19 / 12 / 14 在 `ElementExtensions.RichText.cs`，`Set` 在 `ElementSetExtensions.cs:123` | **空** |
| 结构化相等 | 5 条（`Core/Element.cs:1066` `ParagraphsEqual`、`:1081` `ParagraphEqual`、`:1095` `ParagraphPropertiesEqual`、`:1113` `RichTextInlineTextPropertiesEqual`、`:1125` `RichTextInlineEqual`）+ `:711` 的 `RichTextBlockElement.Equals` 臂 | `Internal/RichTextCompare.cs` 逐条对应（`BlockEquivalent` 接 `:711` 那一臂） | **空** |
| 渲染 | 15 个函数（`Core/Reconciler.Update.cs:363`/`:415`/`:491`/`:505`/`:541`/`:572`/`:672`/`:689`/`:710`/`:736`/`:783`/`:850`/`:877`/`:926`/`:982-988`） | `Internal/Handlers.Text.cs` 逐条对应（挂载档 `Apply*`、更新档 `Update*InPlace`、`Effective*` 三条同口径） | **空**，但有 4 处**实现层差异**，见 18.3 |

核对命令（复核时请照这几条，别凭印象）：

```bash
O=../microsoft-ui-reactor/src/Reactor
# 官方 fluent 四条接收者各几条（应为 24 / 19 / 12 / 14）
for t in RichTextBlockElement RichTextParagraph RichTextRun RichTextHyperlink; do
  printf "%-22s %s\n" "$t" "$(grep -cE "this $t " $O/Elements/ElementExtensions.cs)"; done
# 我们的（RichTextBlockElement 少 1，因为 Set 落在 ElementSetExtensions.cs）
for t in RichTextBlockElement RichTextParagraph RichTextRun RichTextHyperlink; do
  printf "%-22s %s\n" "$t" "$(grep -cE "this $t " Reactor.uwp/Elements/ElementExtensions.RichText.cs)"; done
```

两条名单逐名比对的差集只有一项 `Set`，而它就是那 1 条落在别的文件里的重载——
所以这一族**没有"官方有我们没有"**，也没有"我们多了两条没人登记"：
本批把先前自造的两条（`TextWrapping(this RichTextBlockElement)` /
`IsTextSelectionEnabled(this RichTextBlockElement)`）**删掉了**，
现读官方富文本容器那一档根本没有这两个名字（官方有同名 fluent 的是
`TextBlockElement`，不是一回事）。要改这两条只能走记录初始化器，`CodeBlock` 就是这么写的。

### 18.2 本库自有四条（官方没有，双向迁移时是**单向**的）

| 我们的 | 官方那边会怎样 |
|---|---|
| `CodeBlock(params RichTextParagraph[])`（等宽 + `NoWrap` + 可选中） | 编不过：官方没有"代码块"这个概念 |
| `Paragraph(double textIndent, params RichTextInline[])` | 编不过：官方只有 `Paragraph(params)`（`:1891`） |
| `Run(string, Brush? = null, bool bold = false, bool italic = false)` | **能编**：官方 `Run(string)`（`:1893`）是我们这条的子集，多余三参只是可选 |
| `LineBreak()` | 编不过：官方**没有这条工厂**，作者写 `new RichTextLineBreak()`（官方自己 `Reactor.Advanced/Markdown/MarkdownBuilder.cs:880` 就是这一形状） |

`LineBreak()` 这一条是本批现读推翻的自我描述：`Factories.Text.cs` 的头注原先把它列在
"照搬官方 `Dsl.cs:1886-1935`"里，**那句是错的**——头注已就地改掉并写出出处。
教训与 §17 同形：**"照搬官方"这句话的每一行都要能指回官方文件的具体行号**，
指不回的就是我们自己的，登记成我们自己的。

### 18.3 实现层四处差异（不改公开面，改的是"怎么做到"）

1. **行内链接的回调表**。官方是 `s_hyperlinkClickActions`（`ConcurrentDictionary`，
   `Core/Reconciler.Update.cs:1059`）+ 一个静态处理器，处理器里
   `s_hyperlinkClickActions.TryGetValue(sender, …)`（`:1065`）。语义我们照搬——
   **订阅只发生一次，之后每轮换的是映射不是订阅**；但那半截"拿 `sender` 查表"不能搬：
   WinRT 不保证每次交出同一个 RCW 包装，按引用相等的表就会查不到键，表现是
   "点了没反应，而且从此每次都这样"。这条病在本仓真机犯过，
   `DetachedContractTests.SenderIdentity` 因此扫整个 `Internal/` 目录。
   改成：附加属性 `ReactorHyperlinkClick` 存一个槽（`Action` + 那份跳板委托），
   跳板是**每控件一个闭包**、自己捕获自己的槽，全程不碰 `sender`；
   退回导航模式与整篇重建都真的 `-= 同一份委托`。订阅点因此落进
   `SubscribeOnce` 那份"没有幂等保护、但有人认领"的登记表（理由写在登记条目里）。
2. **`UpdateBrush` 比内容而不是比引用**。官方这一档是 `UpdateReference`
   （引用比较，`Reconciler.Update.cs` 那族原语）。我们改成 `RichTextCompare.BrushesEqual`
   （`Color` + `Opacity`），依据是本库既有的 `PropWriter.SetBrush` 口径：
   `BrushHelper.Parse` / `ThemeResource.Brush` 每轮可能给同色的新实例，
   按引用比就是每轮真写一次、真重绘一次。判据与整族等价判定用同一条，两把尺子不互相矛盾。
3. **`MarkModified` 是空实现**。官方的"重渲染高亮"由
   `ReactorFeatureFlags.HighlightReconcileChanges` 闸门（`Core/Reconciler.cs:281-301`、
   `Reconciler.Update.cs:254`、`:1127`）驱动，我们没有那个开关。留着这一个出口
   是为了让每一条"改过了"的判断都有唯一落点，接调试可视化时只改这里。**登记为未移植**（§C5）。
4. **`Reconciler.RichTextScrollAnchor.cs` 整份 557 行没搬**（issue #487 的缓解 + #717 的
   根因修复 `PinExtentAcrossInlineUiMutation`）。它管的是"改了内联控件所在段里的
   `Run.Text` → 文本引擎重测 → 滚动位置跳到顶部"这一条真机症状。
   **这是本轮最大的行为残差**，不是平台做不到（它用的 `DispatcherQueue` + 附加属性 +
   `MinHeight` 钉住，UWP 面上都各有对应物），是没排上——记进 §C5 队列首位。

### 18.4 为什么这一族**不进** `port_diff.sh` 那 52 个文件的名单

`port_diff.sh` 的入选判据是移植头里有"移植自 Microsoft UI Reactor"（§12）。本族六个文件
**故意没写那种头**：它们不是逐行搬运——官方那半边靠
`[GenerateReactorDescriptor(typeof(WinUI.RichTextBlock), ClearValueOnUnset = true)]`
生成描述符（`Core/Element.cs:2964-2965`）再挂 WinUI 3 类型，我们这半边是手写 handler +
UWP 投影，两边逐行比必然满屏差异。**加那种头等于宣称"逐行相同"，而它不成立**，
那就是一盏假灯（§C5 禁的那类半截占位的尺子版本）。
本族的"与官方一致"目前由三样撑着：① 编译器（哪些旋钮 UWP 面真有，见 §A14 的投影事实表）；
② `RichTextFamilyTests` 的源码级双头哨兵 + 两刀变异反向对照；③ 探针真编官方语料。
**逐行核对此族不适用，别在文档里把它写成"已用 port_diff 证明"**。

### 18.5 桥接别名表编进本库 ⇒ 之前那批探针读数全部作废（本批第一件要做的事）

`a9bd11c`（迁移桥接 P0）给 `Reactor.uwp.csproj` 加了
`MigrationBridge/Usings.cs` 作为 `None` + `Pack` 的内容文件，但**没写 `Compile Remove`**。
本工程没关 `EnableDefaultCompileItems`，SDK 把项目目录下每个 `.cs` 都 glob 进 `Compile`
⇒ 那个桥接文件被编进本库 ⇒ 它的 `global using SelectionChangedEventArgs = …` 与
`Internal/Handlers.Pivot.cs`、`Handlers.Tabs.cs` 各自的同名文件级别名相撞（**CS1537 ×2**）
⇒ **库编不过**。而探针每组用 `-p:BuildProjectReferences=false`（为了快），于是每组都吃着
**上一份旧 dll** 照样编语料、照样出声、照样把 `docs/parity/migration-blockers.md` 更新一遍。
换句话说：`§0` 那句"真缺口 26 点 / 21 名"与"零错误 212 / 搬得动 216"量的不是 HEAD 的库。

修两处（本批第一笔提交）：`<Compile Remove="MigrationBridge\Usings.cs" />`（桥接是给消费方的，
本库不引）+ `run_probe.sh` 预编那道闸门改成**致命**（库自己编不过就 `exit 1`，
不再让旧 dll 冒充读数）。修完之后同口径的第一次读数：
**去重错误 501 / 独立卡点 472 / 零错误 214 / real 44 点 30 名**，
且 `writestyle` 桶从"没有这一档"变成 **92 点 / 34 名**、`external` 从 **160 点 / 81 名**
降到 **68 点 / 47 名**——那 88 点不是新缺口，是旧 dll 里"库根本没有分桶判据要的那个类型"
被错分进了 external。

本族落地后的终态读数（同口径，`bash tools/migration/run_probe.sh --full`）：
**去重错误 499 ｜ 独立卡点 470 ｜ 零错误 214 ｜ 搬得动 219 ｜
otherpkg 219/19 ｜ writestyle 92/34 ｜ external 68/47 ｜ real 42/29**，
真缺口队列里 `RichTextParagraph`（2 点）整条消失，与 501→499、472→470、44→42 三处互相咬合。

**口径纪律**（`project-probe-and-assert-traps` 第 16 条）：
`26 点 / 21 名`（§0 旧文）与 `42 点 / 29 名`（本批）**不是同一把尺子的两次读数**，
不可减、不可拿来讲"缺口变大"——中间隔着"库从编不过到编得过"这一步。
本批先前那次（桥接修完、本族未落地）的 44/30 与本批终态 42/29 同口径，可以减。

---

## 19. P1 快赢一族（`Header` 六条 + 独立图标 + `AccessibilityHidden`）：四档读数、一处平台断言被推翻、一把尺子的限定名盲区（2026-10-19）

实现与行为对照在 `docs/official-parity.md` §A15。这一节只结**账面**：探针四档读数怎么咬合、
第一把尺子为什么"补了六条 fluent 却一个数都没动"、`Geometry.Parse` 那句旧断言怎么改判、
以及 `SetContractTests` 那条把"缺一条就红"跑成"多一条就红"的正则。

### 19.1 探针四档（同口径、同脚本、同 `--full`，逐档实测，没有一档是推出来的）

| 档 | 落地的东西 | 去重错误 / 独立卡点 | real | 队列里动了哪一格 |
|---|---|---|---|---|
| 起点（§18.5 终态） | 富文本一族 | 499 / 470 | **42 点 / 29 名** | — |
| 第二档 | `Header(string)` 六条（`Elements/ElementExtensions.Header.cs`） | 498 / 469 | **41 / 28** | `Header`重载(1) 关闭 |
| 第三档 | `Core.IconElement` + 三条 `Icon(...)` 工厂 + `IconResolver` / `IconElementHandler` | 498 / 469 | **41 / 28**（数没动，**名字换了**） | `Icon`(1) 显形为 `IconElement.AccessibilityHidden`(1) |
| 第四档（§A15 终态；现行已是 §20 的 33 / 22） | `.AccessibilityHidden()` 简写（`ElementExtensions.Input.cs:268`） | **496 / 467** | **38 / 26** | `IconElement.AccessibilityHidden`(1) + `ImageElement.AccessibilityHidden`(2) 一起关闭 |

§A15 那一批的全量读数：`零错误 214 ｜ 搬得动 219 ｜ 脏 140 ｜ otherpkg 219/19 ｜ writestyle 92/34 ｜
external 68/47 ｜ real 38/26`，分桶覆盖 **417** 个「名字 × 位置」对（现行 §A16 之后是
**491 / 462 / 412**、real **33/22**，其余四桶一字未动，见 §20.1）。
逐名对号：起点 29 名 − `Header`重载 − `Icon` − `ImageElement.AccessibilityHidden` = **26 名**；
42 点 − 1 − 1 − 2 = **38 点**。两处独立算式（点数、名数）与两次总差（501→…→496、470→467）互相咬合，
`real` 之外没有别的桶被这批动过——这批补的全是 `src/Reactor` 核心包里的名字，不碰写法层和范围决策。

**`Page`(3 点 / 1 名) 现判出局**：三处卡点全是 `class X : Page`（XAML 页基类，UWP 面上有），
官方那个分页载荷 `Page<TItem,TCursor>` 我们早在 `Core/InfiniteResource.cs` 里搬了。
探针的分桶判据**在计数前剥元数**（边界 2），所以两个名字在 real 桶里是同一个字符串。
⇒ **有效队列 = 35 点 / 25 名**。探针照旧报 38/26、**不改桶**（换桶要重算新旧等式，脚本头注坑 8），
改判信息走探针新增的审计段「real 里与 UWP 面同名」。**排期前先读那张审计表，别拿桶数当队列。**

### 19.2 吞报效应在**名字层**也成立——这是本批唯一"计划收益算少了"的原因

第三档数没动、名字却换了，机制是：官方示例写 `Icon(icon).AccessibilityHidden()`，
一个调用点上挂着两个卡点。改前 `Icon(icon)` 就编不过 ⇒ 整条语句停在声明层，
`.AccessibilityHidden()` 连被报出来的机会都没有；工厂一补，CS0103 消失、CS1061 顶上来，
**同一格的点从 `Icon` 变成 `IconElement.AccessibilityHidden`**。

`Header` 那批算的是 42→40 / 29→27（roadmap 原话），实际到 **38 / 26**——多的那 2 点 / 1 名
是 `ImageElement.AccessibilityHidden`，它在计划里根本没出现，是补图标时顺着官方
`ElementExtensions.cs:3102-3107` 那条简写一起收的。
**坑 13 那条"吞报会让缺口分批显形"（472→…→467 这类）在名字层同样成立，只是形态不同：
点数是"少算了"，名字是"改名了"**——只看桶的总数会以为那一档什么都没发生。

### 19.3 第一把尺子（`api_gap.sh`）本批的两次读数：六条 `Header` 让探针少 1 点，让名义缺口少 **0** 个

现跑（同一份官方 dump，两次分别是工作树与 HEAD 的 `--detach` worktree，跑完即删）：

| 面 | 官方 | 我们（HEAD→工作树） | 同名 | 官方独有 |
|---|---|---|---|---|
| 工厂 | 143 | 127 → **128** | 111 → **112** | 32 → **31**（`Icon`） |
| 修饰符 | 401 | 126 → **127** | 84 → **85** | 317 → **316**（`AccessibilityHidden`；三档 64 / 24 / **231→230**） |
| 元素类型 | 98 | 99 → **100** | 71 → **72** | 27 → **26**（`IconElement`） |
| 钩子 / 主题 | 54 / 36 | 16 / 37（不动） | 13 / 36 | 41 / 0 |

**五面名义缺口合计 414**（316+41+31+26+0）。§0 那句〔现行复测读数 433〕与 §1 表里的两组
〔现行读数〕因此就地更新，出处就是这张表。

`Header(string)` 六条**在这把尺子上一个数都没动**：`Header` 早就是"同名"——我们那条是
`NamedStyles.cs:58` 的**零参** `Header<T>()`（挂 `HeaderTextBlockStyle`，官方没有这条具名样式）。
这把尺子"只比名字，不比参数类型与 arity"（边界 1，`api_gap.sh` 头部原话），
所以"名字对了、签名不同"的缺口它天生看不见，而探针（CS1501）看得见。
**这是本文件开头那句"排期不看这两把尺子，看探针"的最新一例**，不是补充说明。

### 19.4 `Geometry.Parse`：我们文档里那句"本机探针实测可编"是**错的**（当场打回）

`Reactor.uwp/Internal/Handlers.Icons.cs` 早先三处路径图标都写 `Geometry.Parse(...)`，
注释里的依据是"UWP 有 `Geometry.Parse`，本机探针实测可编"。本批第一次真编就 **CS0117**
（`Windows.UI.Xaml.Media.Geometry` 未包含 `Parse`），现场再用 `ilspycmd` 读
`Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd` 静态成员表确认：**只有
`Empty` / `StandardFlatteningTolerance` / `TransformProperty`，没有 `Parse`**；且这个类是
`[Composable] + [WebHostHidden]`、没有内容属性 ⇒ 也不能像官方那样把 `<Geometry …/>` 直接当
`XamlReader.Load` 的根元素。

改法：**装一只 `Path` 读它的 `Data`**（`ParsePathGeometry`，本文件内），
机制不同、语义相同；刻意**不做缓存**（UWP 的 `Geometry` 不能 freeze，共享实例会把
`Transform` 泄漏到下一个消费者）；坏输入照官方**抛**，由 `Reconciler.BuildCore`
降级成可见的"构建失败"占位块 + 日志。

这条错账的成因值得记一句：**它不是"记错了平台事实"，是把"打算这么写"写成了"实测过"**。
文档里凡是带"实测"两个字的技术断言，都要能指回一条**当下还能重跑的取证命令**
（这里给的是 `ilspycmd … Windows.winmd` + CS0117），指不回的就不该带"实测"。
`docs/official-parity.md` §A15 与本节同批把原注释就地改掉，没有留"旧说法仍可能对"的余地。

**同一条路在同一批里又抓到一处（这次是继承关系）**：本批三处注释都写过
"平台 `Windows.UI.Xaml.Controls.IconElement` 派生自 `Control`"。现读同一份 winmd
（`ilspycmd -t Windows.UI.Xaml.Controls.IconElement …Windows.winmd`）给的是
`public class IconElement : FrameworkElement, IIconElement`——**是 `FrameworkElement` 的子类，不是 `Control`**。
结论没受影响（`FrameworkElement` 本身就是 `UIElement`，站得进可视树、满足
`ElementHandler<,>` 的 `where TControl : UIElement`），但那句断言的**细节是编出来的**：
它比编译器实际告诉我们的多说了半截。三处注释已改成带取证命令的写法。

**当天第三处同一形状的错话（这次是"官方比我们多"）**：注释里还写过
"官方 `Symbol` 表比 UWP 大，官方独有的符号名在 UWP 解析不出来、要靠字形兜底"。
两份本机元数据对拍给的是**逐名逐值相同、各 197 条**（`diff` 零差异）：
`ilspycmd -t Windows.UI.Xaml.Controls.Symbol`（UnionMetadata 10.0.26100）
vs `ilspycmd -t Microsoft.UI.Xaml.Controls.Symbol`（本机 WinAppSDK 1.8 的 `Microsoft.WinUI.dll`）。
⇒ 官方写得出的符号名在 UWP **全都解析得出来**；那条字形兜底按官方注释是给**裸字形串**的
（`IconResolver.cs:69-72`）。观感差仍然存在，但成因换成"同码位两支不同字体"，**只能真机判**。
顺带一条同批取证的更正：官方 `ParseSymbol`（`:166`）在 `src/` 全仓**零调用方**，
先前把它当成 `ResolveIconString` 的一环写在注释里，也是没取证的顺嘴。

### 19.5 一把尺子的**限定名盲区**：`SetContractTests` 的接收者正则只吃一段，判据被跑反

`SetContractTests` 的账是"官方 87 条 `Set` 目标 ⊇ 我们写的重载，且每个有 handler 的元素类型都得有挂载身份"，
做法是把注册表侧（`Register<TElement, THandler>`）和重载侧（`Set(this TXxx, …)`）各抽一份名字集合再对差集。
它原来的接收者正则写成 `(?:[A-Za-z0-9_]+\.)?`——**最多一段限定**。
本批新那条重载是 `Set(this Core.IconElement …)`（一段，看得见），
而注册表侧是 `Register<Microsoft.UI.Reactor.Core.IconElement, …>()`（四段，**整条看不见**）。
于是两侧对不上，报出来的却是"**Set 重载不多于注册表 — 多：IconElement**"：
一条本来"缺了就红"的反查判据，因为抽数正则的段数限制，**变成"多了才红"**——
判据方向被悄悄翻反，红的原因和写的理由毫无关系。

修法三处（同一笔提交）：正则改成 `(?:[A-Za-z0-9_]+\.)*`；加一条**正对照**
"带命名空间限定的 `IconElement` 确实进了反查（注册表侧与重载侧都认得它）"，
让"看不见"这件事以后会自己响；再加一条"短名两两不撞"的塌缩冲突检查——
限定名一放开，`Microsoft.UI.Reactor.Core.IconElement` 与 `Windows.UI.Xaml.Controls.IconElement`
会塌成同一个短名，不查这一步就等于用一把会串名的尺子做判定。

**形状与 §16（多行声明整条吞掉）、§A14（方法头正则漏 `public static`）同族**：
抽数正则的边界条件一旦不成立，报出来的**方向**都会反过来。
判据是"少一项就红"的尺子，要先证明它**抽得到**那一项。

### 19.6 图标模型分歧：这笔账**不进**点/名等式，因为 CS1503 不进名字表

P1 补完 `Icon(...)` 之后，官方 `wct-controls` 里那两处 `Icon(FontIcon("\uE701"))`
从 CS0103（名字都没有）改口成 **CS1503**（参数类型对不上）——本批实测 CS1503 **30 → 31**。
它**不会**出现在 real 桶的 26 名里：探针的名字表只从 CS0246 / CS0103 / CS0234（类型与名字层）
和 CS1061 / CS0117 / CS1501（成员层）抽名字，**CS1503 是形状码、不进表**（`run_probe.sh` line 320 收的是 CS1501）。
所以这一族的账只能用错误码那一档（§按错误码分表）看，**不许折成点数引用**。

分歧本体（现读官方克隆）：官方 `Dsl.cs:1940-1952` 的 `SymbolIcon` / `FontIcon` / `BitmapIcon` /
`PathIcon` / `ImageIcon` **五个工厂返回 `IconData`**（图标**数据**），
我们这五个同名工厂返回**元素记录**（`FontIconElement` 那一族）；
官方还把图标数据铺成槽属性、槽名就叫 `IconElement`
（`Core/Element.cs:2738/2823/2831/2835/2839/2867/2874` 七处 `public IconData? IconElement { get; init; }`），
我们的同名槽位一律是 `Element?`，**本库里没有一个叫 `IconElement` 的属性**。
两条出路：把五个老工厂改成返回数据（打散所有图标槽调用点，本库自有用法要跟着改），
或在 `IconData` 与元素记录之间补一层显式转换。**不许用继承垫片糊**
（`stash@{0}` 那份被否掉的 WIP 就是这个形状）。已列进 roadmap §5 的 **F（要你拍板）**，
本轮**只增不动**：新增 `Core.IconElement` + 三条工厂，四个老工厂一字未改。

### 19.7 本批的验证边界（说清楚哪些是静态、哪些没验）

静态面做到了：库 Debug x64 **0 警告 0 错误**；无头套件 **1919 项全绿**
（本批新增 `HeaderFluentTests` 15 项、`IconFamilyTests` 28 项、`TypeRampTests` 三条简写判据、
`SetContractTests` 四条含限定名正对照）；`port_diff.sh` 复跑 **52 比 / 40 同 / 12 实质差异 / 0 定位不到、退出码 0**
（本批没有逐行搬运的文件：`Core/IconElement.cs` 的头注刻意是**形状对照**而非移植头，理由同 §18.4）。

**运行期为零**，且这四条只能真机判：① `ParsePathGeometry` 那只临时 `Path` 的解析结果与
官方 `<Geometry>` 版是否同形（畸形路径串的异常路径也一样是"抛"，但可见症状要眼看）；
② `SymbolThemeFontFamily` 取不到时兜 `Segoe MDL2 Assets` 的观感（官方兜两支、我们兜一支，
而这个键在 WinUI 2 里的**值**本机读不到定义），以及"同一 `Symbol` 码位在 Fluent 字体与 MDL2 里
画出来是否一样"；③ `Icon(...)` 站进 `Button` 内容槽 / `VStack` 子项时的实际渲染与换族重建；
④ 空符号名那条兜底（本批按官方 `IconResolver.cs:57` 补回 `SymbolIcon(Placeholder)`）。
**补完 ④ 之后复跑了一次 `--full`（退出码 0），读数一字未动**（仍 38 点 / 26 名）——
这半截只在运行期发作，探针编不出来，正是本节一直说的"形状与行为两本账不互通"。
无头面引不到 `Windows.UI.Xaml`，造不出控件——**这四条不是待办清单里的一句补充说明，
是本批交付物的已知未完成部分**，已记进 `docs/official-parity.md` §C5。

## 20. 名字层三条别名（`RequestedTheme` / `LiveRegion` / `WithContextFlyout`）：两把尺子这次同向，以及这一族为什么最容易做假闭环（2026-10-19）

### 20.1 读数

| 尺子 | §19 末 | 本批 | 差 |
|---|---|---|---|
| 探针 real | **38 点 / 26 名** | **33 点 / 22 名** | −5 点 / −4 名 |
| 探针 CS1061 | 15 条 | 10 条 | −5 |
| 探针 去重错误 / 独立卡点 / 分桶覆盖 | 496 / 467 / 417 | **491 / 462 / 412** | −5 / −5 / −5 |
| 探针 body 级吞报审计 | 67 | **62** | −5 |
| 探针 **编译零错误的文件** | 214 | **214** | **0** |
| api_gap 修饰符 | 401 / 127 / 85 / 缺 316（三档 64 / 24 / 230） | 401 / **130 / 88 / 313**（三档 63 / 24 / 228） | 缺口 −3 |
| api_gap 其余四面 | 工厂 31、钩子 41、元素 26、主题 0 | **一字未动** | 0 |
| api_gap 五面名义缺口合计 | 414 | **411** | −3 |
| 无头套件 | 1919 全绿 | **1947 全绿**（+`FluentAliasTests` 28） | +28 |
| `port_diff.sh` | 52 / 40 / 12 / 0、退出码 0 | **同**（本批没有逐行搬运的文件） | 0 |

逐名对号（关的就是这四个 cell，`git diff docs/parity/migration-blockers.md` 可核）：

| 点的名字 | 次数 | 这批怎么关的 |
|---|---|---|
| `BorderElement.RequestedTheme` | 2 | 官方 `ElementExtensions.cs:171` 的 `RequestedTheme<T>`，我们只有自家名 `Theme<T>` |
| `StackElement.RequestedTheme` | 1 | 同上 |
| `StackElement.WithContextFlyout` | 1 | 官方 `:588`，我们只有自家名 `ContextMenu<T>` |
| `TextBlockElement.LiveRegion` | 1 | 官方 `:3122`（默认 `Polite`），我们只有 `AutomationLiveSetting<T>`（必须传参） |

两把尺子**这次同向**（探针 −3 名、api_gap −3 名），但等式不等：探针 −5 点是因为
`RequestedTheme` 一个名字卡两个调用点。**别把"同向"当常态**——§19.3 那条"六条 Header
让探针少 1 点、让名义缺口少 0 个"仍然成立，两本账各自独立复测，不许互借。

**"零错误文件数"这一行是本节要留意的地方**：关掉 5 个点、卡点数一路都在降，
转绿文件却一个没多（214 → 214，脏文件 140 → 140）。这 5 点所在的那些文件各自还有别的卡点。
所以点数下降 ≠ 文件转绿，而"补一个名字就整文件转绿"那张表（本轮 **6** 个文件）
量的又是第三种东西。三个口径别混着讲进度。

有效队列：33 点扣掉改判出局的 `Page`（3 点 / 1 名，是 XAML 页基类不是缺口）= **30 点 / 21 名**；
其中 **`Resources` 一族独占 8 点**，见 §20.5。

### 20.2 CS1061 这一族为什么最容易做假闭环

探针报出来的串是"**类型.成员**"（`BorderElement.RequestedTheme`），名字层的 `api_gap.sh`
只问"有没有这个名字"，于是两种**假修**都能打绿：

①加一条同名方法、但转发到**另一份实现**（不是既有那条），界面上一开始是对的，
改一条漏一条；②给官方名**单开一条槽**，名字对了，却凭空多出一个优先级问题
——同时给 `.AccessibilityView(Control)` 和 `.AccessibilityHidden()` 该听谁的，
官方没有这个冲突是因为它没有那个槽（§A15 里 `AccessibilityHidden` 同一条理）。

所以 `FluentAliasTests` 判的是**三条链**，不是"名字在不在"：
官方那头写到哪个槽（现读 `ElementExtensions.cs` 的函数体原文 + `Core/Element.cs:2146/2417/2517`
三条 init 声明）→ 我们这条必须是**转发**到既有那条方法 →
那条槽在 `Elements/` 里**只有一个写入点**、且在 `Internal/` 真被读走
（`modifiers.RequestedTheme` / `mods.AutomationLiveSetting` / `mods.ContextMenu`）。
另加两种变异自证（把别名改名 ⇒ 转发判据必须红；把转发换成"自己再写一份"
⇒ 单写入点判据必须数到第二处）与一条空气对照（注释里写一句别名不算数）。
`LiveRegion` 还多钉一条：默认值必须是 `Polite`，否则官方那句 `.LiveRegion()` 不传参会 CS7036。

### 20.3 撞到的一条 CS0119：类作用域里**同名方法挡住枚举类型**

`LiveRegion` 的默认值原先写 `AutomationLiveSetting.Polite`，编译报
**CS0119「ElementExtensions.AutomationLiveSetting&lt;T&gt;(T, AutomationLiveSetting) 是一个方法，
这在给定的上下文中无效」**——在这个类的作用域里，`AutomationLiveSetting` 这个名字**先绑到
同名的那条扩展方法**，类型名被挡住。修法是把参数类型与默认值都写成全限定名
（`Windows.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite`）。

顺带一条对照：官方那条签名（`Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite`）
**也是全限定写的**，多半被同一件事绊过——这类"官方原文的写法"里藏着坑，
照着抄之前先问它为什么要写全。已把这条记进 `Handlers`/`Input` 那条注释与项目坑清单。

### 20.4 一处已知分歧没动：槽名 `ContextMenu` vs 官方 `ContextFlyout`

本批只对齐**调用面**的名字。官方那个右键浮出层的修饰符字段叫 `ContextFlyout`
（`Core/Element.cs:2146`，类型 `Element?`），我们的叫 `ContextMenu`（`Core/Element.cs:208`，
类型同样是 `Element?`）。改槽名连带动到 `InputApplier`、`FlyoutContent`、既有哨兵，
以及我们**已发布的写法**（`.ContextMenu(...)` 本库自己的语料在用），是单独一批的活。
这条分歧现在由 `FluentAliasTests.DeviationPin` 钉着：哪天槽名两边对上了而判据没跟着改，它会红。

### 20.5 队列里下一件事：`Resources` 一族 8 点，但它带着四件配套

`ButtonElement.Resources` **7 点** + `StackElement.Resources` **1 点**，是现行队列里最大的一块
（其余 20 个名字各卡 1–2 点）。官方本体现读一遍，**它不是一条 fluent，是一族**：

| 出处 | 内容 | 少了会怎样 |
|---|---|---|
| `Elements/ResourceBuilder.cs`（全文 88 行） | `ResourceOverrides` 记录（`Literals` + `ThemeRefs` 两张表）+ 五条 `Set` 重载（`string` / `Brush` / `ThemeRef` / `double` / `CornerRadius`） | fluent 收不了参数 |
| `ElementExtensions.cs:1428` | `Resources<T>(this T el, Action<ResourceBuilder>)`，写的是 **`Element` 记录级**的 `ResourceOverrides`（`Core/Element.cs:316`，实际存 `ElementExtras`） | 名字都没有（CS1061） |
| `Reconciler.cs:5603` / `:5627`（外加 `:5588` 那条 strip） | `ApplyResourceOverrides`：往 `fe.Resources[key]` 注入，`ThemeRef` 那半边按当前主题现解 | 编得过、界面上什么都不变（假旋钮） |
| `Core/Element.cs:1479` 起（issue #675） | `ResourceOverridesEqual`：浅相等会把"只改了一个资源值"判成没变，跳过重注入 | 改了资源不刷新 |
| `ChildDiffHints.cs:119` / `ChildReconciler.cs:199`、`:769` | 带 `ThemeRefs` 的子树**不许走快路径**，否则 #701 / #675 复发 | 主题一切换，子树里留旧值 |

**门槛不在 `ThemeRef`——这一句我写错过一次，当场更正**：上面这行原先写的是"本库全仓 grep
`ThemeRef` 与 `ThemeBindings` **零命中**"，那是**一条判据写坏的 grep 造出来的断言**
（我用的模式是 `record ThemeRef`，而本库那行是 `public readonly record struct ThemeRef`，
`struct` 卡在中间，整条漏掉）。现读重验（`grep -rn "ThemeRef" Reactor.uwp --include=*.cs`）：

- `ThemeRef` **早就在**：`Reactor.uwp/Core/Theme.cs:35` 的 `public readonly record struct ThemeRef(string ResourceKey)`，
  含 `Resolve` / `ResolveForTheme` / `s_resolutionCache` / `InvalidateResolutionCache`（Issue #660 那一套），
  失效点在 `Reactor.uwp/Hosting/ReactorHost.cs:105`；fluent 侧已有四条桥
  （`Elements/ElementExtensions.cs:129/139/155/188`：`Background` / `BorderBrush` / `WithBorder` / `Foreground` 收 `ThemeRef`）。
- **`ThemeBindings` 确实没有**（`grep -rn "ThemeBindings" Reactor.uwp` 零命中；官方那一族在
  `Controls/Validation/ErrorStyling.cs:139-146`，属 Validation 批次，不是 `Resources` 的前置）。
- **`ResourceBuilder` 与 `ResourceOverrides` 确实没有**（grep 零命中）——这才是这一族的门槛。

所以 `Set(string, ThemeRef)` 那条重载**有现成依赖**，这一族真正要搬的是四件：
`ResourceBuilder`（88 行，五条 `Set`）+ 记录级 `ResourceOverrides` 槽 + `ApplyResourceOverrides`
注入 `fe.Resources[key]`（含 `ThemeRefs` 现解）+ `ResourceOverridesEqual` 与两处"不许走快路径"。
**下一批不需要在两种做法之间拍板了**（原先那句"要么连 ThemeRef 一起搬、要么只做 Literals"
是同一个假前提推出来的选项，作废）；要做就整套做，`ThemeRef` 那一半不是成本。
教训按那条老规矩记：**"零命中"这种断言必须能指回一条当下可重跑的命令，而命令本身要先把
被搜的写法确认存在**——模式漏一种写法，结论就整个反过来（同 §19.4 那三句"实测"一类）。

### 20.6 本批的验证边界

静态面：库 Debug **0 警告 0 错误**；无头套件 **1947 项全绿**；`port_diff.sh` 退出码 0；
`run_probe.sh --full` 退出码 0，读数见上表（复测两遍一致）。
**运行期为零**：`.RequestedTheme(ElementTheme.Dark)` 落在 `FrameworkElement.RequestedTheme` 上
的子树继承、`.LiveRegion()` 对读屏的实际播报、`.WithContextFlyout(MenuFlyout(...))` 的物化与
右键弹出——三条都是**转发到既有实现**，既有那条本来就有真机行为，所以本批没有新增运行期风险，
但也**没有新增运行期证据**；要看眼验证的仍然是那三条各自的既有边界。

## 21. 一天加 48 个修饰符名字，名义缺口 −46、**探针一个点都没动**：fluent 这条矿挖到底了（2026-10-20）

本批七笔提交（`bce4b62`→`3eeb66f`）：B 类 34 条（BiDi 布局 / XYFocus / 15 条事件回调 / AccessKey）、
C1 六条（`BorderInlineStart` + 无障碍高级五条）、隧道事件两条、`ContentAlignment` 两条、
官方同名别名九条、`Required()` 一条。全部是无条件可编的公开面追加，没有一条改动既有行为。

### 21.1 两把尺子的读数——这次差到极端，所以必须同表放

| 尺子 | 基线（`4334c0f`，本批第一笔之前） | 本批（`3eeb66f`） | 差 |
|---|---|---|---|
| api_gap 修饰符 | 401 / 131 / 89 / 缺 **312**（三档 63 / 24 / 227） | 401 / **179** / **135** / 缺 **266**（三档 61 / 24 / 183） | 名字 **−46** |
| api_gap 其余四面 | 工厂 31、钩子 41、元素 26、主题 0 | **一字未动** | 0 |
| api_gap 五面名义缺口合计 | 410 | **364** | **−46**（全部来自修饰符那一面） |
| 探针 real | **25 点 / 20 名** | **25 点 / 20 名** | **0 / 0** |
| 探针 去重错误 / 独立卡点 / 分桶覆盖 | 484 / 455 / 404 | **484 / 455 / 404** | **0 / 0 / 0** |
| 探针 body 级吞报 | 55 | **55** | 0 |
| 探针 **编译零错误的文件** | 214 | **214** | **0** |
| 探针 CS1061（缺成员） | 2 | **2** | 0 |
| 探针「补一个名字就整文件转绿」 | 6 | **6** | 0 |
| 无头套件 | 基线未单跑（见下注） | **2043 全绿** | §20.1 记的 1947 到这里是 +96，**跨两批**（`Resources` 那批 + 本批），不当本批的数 |
| `port_diff.sh` | 52 / 40 / 12 / 0、退出码 0 | **54 / 40 / 14 / 0**、退出码 0 | 多的 2 个是本族新登记的 `ResourceBuilder.cs` 与 `ResourceOverridesApplier.cs` |

基线那一列不是抄文档：**在 `4334c0f` 上单独建了一个 worktree，把 `run_probe.sh --full`
与 `api_gap.sh` 各重跑一遍取的**，跑完即 `worktree remove`。
§20.1 末那个"探针 real 33 点 / 22 名"与这里基线的 25/20 差 8 点 / 2 名，那 8 点是
`Resources` 一族（`§20.5` 预告的那一笔）在 `4334c0f` 之前的提交里关掉的——
**分档只分到"本批 vs 本批之前"这一层，再往下不再主张**。

### 21.2 这条是本文件那句老警告的最纯一例：名义 −46，实际 0

§19.3 记的是"六条 `Header` 让探针少 1 点、让名义缺口少 **0** 个"（名义不动、实际动）；
本批是它的**镜像**：名义动 46、实际一动不动，且六个口径（点 / 名 / 去重错误 / 独立卡点 /
零错误文件 / CS1061 / 单名转绿文件）**全部同值**。

机制很直白：api_gap 比的是官方 **程序集公开面**（`reactor.api.txt` 是 `Reactor.dll` 的反射 dump），
探针比的是官方 **354 个示例的实际用法**。本批这 48 个名字里，官方示例一个都没调用过——
`XYFocusUp` / `MarginInlineStart` / `OnPointerWheelChanged` / `PositionInSet` 这一族在
官方 gallery 的桌面语料里不出现，`AccessibilityView` / `SoundMode` / `WithToolTip` 那九条别名
更是"我们本来就有、只差官方名字"，示例里唯一用到这几个名字的调用点早在上一批就跟着
`Resources` 一族一起转绿了（CS1061 从 §20 的 10 条降到基线的 2 条，**不是本批降的**）。

⇒ **两条结论，都往回收**：
① 排期继续按那句老规矩走——看探针，不看这两把名字尺子；
② 更要紧的是：**fluent 修饰符这条矿已经挖到底了**。剩下 266 个"官方独有修饰符"里
探针报不出来的那一大片，补完也不会搬来任何一个官方文件。真正卡住迁移的是那
**25 点 / 20 名**，它们一个 fluent 都不缺，缺的是类型与钩子（见 §21.5）。

### 21.3 本批唯一一条真 bug 是自家的：`ContentAlignment` 声明了、没接线

`49cc42d` 给 `ElementModifiers` 加了 `HorizontalContentAlignment` / `VerticalContentAlignment`
两条槽和 fluent，**`Internal/` 里一个读取点都没有**——设上去界面不动，是个假旋钮。
抓它的正是 `FluentAliasTests` 那条"槽必须在 `Internal/` 被真读走"的反查哨兵：
本批把这两条注册成 Case 的当场红。修在 `3da4b6a`（`ApplyContentAlignment`，
只对 `Control` 生效，非 `Control` 走 `WarnOnce`，与 `ApplyTabOrder` 同族）。

值得单独记一句的是**为什么会漏**：上一批加那两条时它们不在任何 Case 里，
所以"没接线"没人管；这条判据是**同名的别名那一族**带来的，本批一注册就抓到旧账。
**推论：新加槽的当批就该把它进反查表**，不然反查只覆盖登记过的那几条。
（已把七条新 Case 一次注册齐，见 §21.4。）

### 21.4 CS0119 那条遮蔽又响了一次，形态不同：**遮是类级的，拆文件不救**

§20.3 记的是"参数类型与默认值要写全限定名"。本批撞上的是它的加强版：
在 `ElementExtensions.cs` 里新增 `HorizontalAlignment<T>` / `VerticalAlignment<T>` /
`AccessibilityView<T>` 这些**与枚举同名的方法**之后，编译报错的位置不在新方法里，
而在**同一个 `partial` 类的另一个文件**——`Align` 的默认参数值（`HorizontalAlignment.Stretch`）、
`Center` 的方法体、`ElementExtensions.Input.cs:314` 里 `AccessibilityHidden` 那句
`AccessibilityView.Raw`，三处一起 CS0119。

⇒ `partial` 拆文件**不隔离声明空间**。这条已经写进 `ElementExtensions.cs` 那段别名注释里。

顺带一条判据要跟着改的地方：`TypeRampTests` 那条"我们的 `AccessibilityHidden` 落回
`AccessibilityView(Raw)` 那一条臂"的正则原本只认简名，源码为了编过必须写全名，
两者直接打架。做法是给那一处**放开可选的 `Windows.UI.Xaml.Automation.Peers.` 前缀**，
判据本体（必须走 `AutomationAccessibilityView` 那条臂）一个字没松——
放开的是拼法，不是判据，注释里写明了为什么必须放开。

### 21.5 别名一律**转发**，且为此把 `Align` / `Center` 也收了

`FluentAliasTests` 的 `Case` 从六个字段扩到七个（`OurFile` 拆成 `AliasFile` + `TargetFile`，
因为别名与既有那条常常不在同一个文件），Case 从 3 条扩到 10 条；
变异自证改在"别名 + 目标"两块文本的合并串上做，否则跨文件那几条拆不出第二个写入点。
`DeviationPin` 多钉一条已知分歧：官方内容型气泡的槽叫 `RichToolTip`，我们的叫 `ToolTipContent`
（现读 `Core/Element.cs:2128-2129`，官方 `ToolTip`(string) 与 `RichToolTip`(Element) 是两个槽，
我们也是两个：`ToolTip` 与 `ToolTipContent`，等价）。

为了让"一个槽只有一个写入点"这条真成立，本批把既有的 `Align` / `Center` 从
"自己写两个槽"改成串接 `HAlign` / `VAlign`——这两个槽的写入点各降到 1 处。
`WrapGridColumnSpan` / `WrapGridRowSpan` 两条官方名没有可转的既有同名条
（官方拆行/列，我们是一条 `WrapSpan(row, column)`），改成**读回另一半再转 `WrapSpan`**，
写入点仍然只有那一个，且另一半不会被顺手抹回默认值。

### 21.6 队列现在长什么样（本批唯一的"进度"说法）

有效队列 = 25 点扣掉改判出局的 `Page`（3 点 / 1 名，XAML 页基类）= **22 点 / 19 名**。
按形状分三类，**没有一类是 fluent 修饰符**：

| 类别 | 点 | 名字 | 要动的地方 |
|---|---|---|---|
| 钩子（`UseColorScheme` / `UseIsDarkTheme` / `UseReducedMotion` / `UseWindow` / `UseWindowPosition` / `UseWindowSize`） | 6 | 6 | `Hooks/`，六个都是窗口/主题类钩子，UWP 面要靠 `ApplicationView` + `UISettings` 桥 |
| 验证 DSL（`…Validation.ValidationRuleDsl` / `…ValidationVisualizerDsl`）+ `WithErrorStyling` 那一族 | 2 | 2 | 新分节，官方在 `Controls/Validation/` |
| 导航与类型（`NavigationViewElement.WithNavigation` / `TitleBarElement.WithNavigation` / `Reconciler` / `Diagnostics` / `MenuFlyoutItemBase` / `MenuItems` / `Animations` / `CommandHost` / `WindowSpec` / `AccessibilityScanner` / `RenderEachTime`） | 14 | 11 | 类型与既有类的公开面，逐条另账 |

⇒ 下一批应当从**钩子那 6 条**起手：一个名字解一个点、六条同源（窗口/主题），
是本表里唯一"补一小片就能见到点数下降"的入口。修饰符那 266 个名字继续补，
只会让第一把尺子变小——那件事本批已经实测过了。

### 21.7 本批的验证边界

静态面：库 Debug **0 警告 0 错误**；无头套件 **2043 项全绿**；`port_diff.sh` 退出码 0；
`run_probe.sh --full` 退出码 0，读数见 §21.1（基线与 HEAD 各跑一遍，同一口径、同一脚本）。
**运行期为零**：本批新增的公开面里，只有 `ApplyContentAlignment` 是新接线的一条，
它落在 `Control.HorizontalContentAlignment` / `VerticalContentAlignment` 上——
默认样式是否真的消费这两个值，**只能真机看**，与 `§C5` 那一族同一笔账；
其余 47 个名字是转发或既有槽的 fluent 入口，没有新增运行期路径，也就没有新增运行期证据。
探针那 0 变化本身就是本批最需要留的一条：**名义缺口降了 46 个，能搬的文件一个没多**。



## 22. 环境钩子一族：钩子面 −8、探针 real −4 点／−4 名；外加尺子自己造出来的一条假转绿（2026-10-20）

§21.6 说"下一批应当从钩子那 6 条起手"，本批就是那一批。落了 8 条官方名：
`Core/ColorScheme.cs`（零改动搬运）、`Core/RenderContext.Environment.cs`（新增 partial，
色彩／高对比度／减少动效／窗口度量／DPI／断点），`Component.cs` 上对应 10 条 `protected` 转发，
`UiSettingsCapabilities` 拿到它的第一个订阅方。§21.6 那 6 条里**关掉 4 条**，
`UseWindow` / `UseWindowPosition` 两条**故意没做**（理由见 §22.6，不是忘了）。

### 22.1 两把尺子的读数——这次两把同向，但降幅不同，差在哪要写明白

| 尺子 | 基线（`e814575`，= `3eeb66f` 源码 + 一笔纯文档提交） | 本批工作树 | 差 |
|---|---|---|---|
| api_gap 钩子 | 54 / 16 / 13 / 缺 **41** | 54 / 26 / 21 / 缺 **33** | 名字 **−8** |
| api_gap 其余四面 | 工厂 31、修饰符 266、元素 26、主题 0 | **一字未动** | 0 |
| api_gap 五面名义缺口合计 | 364 | **356** | −8（全部来自钩子那一面） |
| 探针 real | **25 点 / 20 名** | **21 点 / 16 名** | **−4 / −4** |
| 探针 去重错误 / 独立卡点 | 484 / 455 | **478 / 449** | −6 / −6 |
| 探针 分桶覆盖 | 404 | **400** | −4 |
| 探针 吞报（声明级 / body 级） | 418 / 55 | **418 / 49** | 0 / −6 |
| 探针 错误码 CS0103 / CS8130 / CS1061 | 15 / 2 / 2 | **11 / 0 / 2** | −4 / **−2（码型消失）** / 0 |
| 探针 **编译零错误的文件** | 214 | **214** | **0** |
| 探针「补一个名字就整文件转绿」/ 真缺口独占文件 | 6 / 6 | **7 / 7** | **+1 / +1** |
| 无头套件 | 2043 全绿（§21.7） | **2132 全绿** | **+89 = 本批一族 87 项 + 第十二道新增 2 项合成样本**（两个数对得上，不是"余数"） |
| `port_diff.sh` | 54 / 40 / 14 / 0 | **55 / 41 / 14 / 0**、退出码 0 | 多的 1 个是本批新登记的 `Core/ColorScheme.cs`，**逐行相同** |

基线的取法**两把不一样，各写各的**：钩子面是在 `e814575` 的源码上（`git archive` 解出来）**用修好后的规则重扫**的——
本批改了 `api_gap.sh` 的钩子那条（§22.2），不重扫就没有同口径的基线；重扫结果与签进的清单**逐行一致**
（16 名），所以 §21 表里那个 41 **没有被注释污染过**，污染只发生在本批新增的那个文件上。
探针那一列**没有另建 worktree 重跑**：`e814575` 是纯文档提交（`git show --stat` 只有 `api-gap.md` +118），
`3eeb66f`→本批之间探针的输入与脚本都没动，所以 HEAD 签进的那份报告就是同口径基线。

**两把尺子的降幅为什么不一样**：本批补的 8 条名字里，官方示例真的调用过的只有 4 条
（`UseColorScheme` / `UseIsDarkTheme` / `UseReducedMotion` / `UseWindowSize`）；
`UseHighContrast` / `UseHighContrastScheme` / `UseDpi` / `UseBreakpoint` 四条示例里没人调，
探针不认。这是 §21.2 那条教训的**同一件事、不同比例**：这次 4/8 命中，上一批 0/48 命中。

**零错误文件为什么不动**：这 4 条钩子所在的 13 个示例文件（`StylingGallery/App.cs`、
`docs/_pipeline/apps/{advanced,styling,theming-tokens,collections,animation}/App.cs`、
`minesweeper`、`animated-list-demo`、`TodoApp/Program.cs`、`window-styles/Program.cs`、
`ReactorGallery/ControlPages/{Collections/ListViewPage,Media/AnimatedIconPage}.cs`）
**每一个都还卡着别的名字**，钩子只是把它们各自卡点里的一条拿掉。
唯一可见的文件级效果是反着出来的：`animated-list-demo/App.cs` 本来卡两条
（`UseReducedMotion` + `Animations`），钩子解掉后它只剩一条 ⇒ **从"多卡点"降到"真缺口独占"那一桶，
6 → 7**。下一批的靶子因此多了一个（见 §22.7）。

**清单文件（`docs/parity/gap/`）这一批才补齐，看数字不受影响**：签进的那份快照停在 `a6c3426`，
`3eeb66f` 那 48 个名字改了源码没重跑 `--lists`（脚本头注早就写明要同批提交，还是漏了一整批）。
本批重跑的逐条变化：`our_mod` 109 → **179**（+70）、`mod_gap` 331 → **266**、`b_true` 244 → **183**、
`b_prop` 65 → 61、`our_fac` 124 → 128（`Icon` / `Hyperlink` / `InlineUI` / `LineBreak`）、
`our_hook` 16 → 26、`our_elem` 101 → 100（掉的是 `RichParagraphElement` / `RichRunElement`——
它们早就退成虚拟元素，只剩注释里提名字）。
**汇总那五个数两边一致**（工厂 31 / 修饰符 266 / 元素 26 / 主题 0），因为 §21 的表读的是当场重扫的汇总，
不是这份快照。⇒ 但这张快照现在**滞后了一整批**这件事本身值得记：
谁拿 `comm` 去比"签进的清单 vs 我这一批"，就会把"没重跑"读成"没进展"——脚本头注那条警告的现行实例。

### 22.2 本批最该留的一条：**尺子把"明说没做的两条钩子"读成了转绿**

`api_gap.sh` 钩子面那条正则一直是裸名字：扫 `Core/` `Hooks/` 的**源码文本**，跟那一行是不是代码无关。
本批 `RenderContext.Environment.cs` 末尾写了一段"没做的两条"，正文形状是
`//  ① UseWindow() → ReactorWindow?` 与 `//  ② UseWindowPosition()`——
于是**两条明确声明没做的钩子进了"我们有"的名单**，钩子缺口读成 **31**（看起来降了 10 条）。
同批的哨兵（`EnvironmentHookTests` 的 `MissingHooksPin`，判的是方法体与声明）报绿，
两边就打架了：**打架的时候错的是尺子，不是代码**。

修法与口径：注释行不算声明。先丢行首为 `//` `///` `/*` `*` 的整行、再剥代码行之后的行尾注释，
**然后**才抽名字。顺序这一条是硬道理——`grep -o` 只打印匹配到的那一段，名字前面那个 `//`
在抽取时就被丢了，之后再过滤等于什么都没做（第一版补丁就栽在这里，改完一跑还是 31）。
规则抽成了 `find_hook_scan`，真扫描与自证**共用同一个函数**，不留第二套扫描器
（§19 那笔"三套扫描器三个读数"的账就是这么来的）。自证三条判据：真声明要在、
行首注释里的名字要不在、行尾注释里的名字要不在——**正向判据也在**，否则"把钩子扫没了"
同样会被读成缺口变小。改完本批读数是 **33**，比旧的 41 真降 **8** 条，与逐条点名的 8 条对得上。

明知没修的残余：字符串字面量里的 `UseX(` 仍会被认成一个钩子。要排除它得写词法分析器，
而五面里其余四面（工厂 / 修饰符 / 主题 / 元素）的正则都**要求出现声明关键字**
（`public static` / `(this ` / `public static ThemeRef`），天然免疫；只有钩子这条是裸名字。
⇒ **钩子面的读数比另外三面弱一档**，引用它之前先看这一条。

同一条坑在无头套件那边也踩过一次，那笔是本批自己撞的：`EchoContractTests` 第十二道
（订阅必须幂等）把本批报了 3 条"没有保护的订阅点"。根因不是代码——是
`EnclosingMethod` 从订阅行往上找方法名时，**先撞上紧邻的局部函数**
（`void handler(…)` / `void OnChanged(…)`），把窗口开在那条局部函数上，
于是配对的 `-=`（在 `UseEffect` 的 cleanup 里）落在窗外。这条判据的口径是"同一方法内配对"，
而局部函数不是那个方法。修法：窗口要**包住订阅行**（`end >= index`），包住不了就继续往上找；
一条都包不住时退回**最近的括号块**而不是整个文件——退到整个文件会让
`Input/FocusManager.cs` 的事件 `add`/`remove` 两个访问器块被合成一个窗口，
跨访问器的 `-=` 就被算成"同窗口内配对"，那条订阅从"需要登记"变成"本来就有保护"，
台账随之判**失效**（实测：2131 通过 / 1 失败，红的正是 staleness 那一条）。
两个方向各钉了一条合成样本：`+=` 在局部函数之后、cleanup 在同法 ⇒ 不报警；
`+=` 在局部函数**里面**、退订在块外 ⇒ 必须报警。

### 22.3 这一族的取证：UWP 面上到底有什么，是**编出来的**不是想出来的

§21 之前我一度按"UWP 没有窗口／主题类 API"排这一族，那是**幻觉**，被两条手段当场证伪：
① 拿 `ilspycmd` 读 `Windows Kits\10\UnionMetadata\10.0.28000.0\Windows.winmd`；
② 真写一个探针工程编一遍。落到的事实（本批代码就建在这几条上）：

- `Windows.UI.Xaml.Window` **存在**：`Current` / `Bounds` / `Content` / `Visible` / `Activate` /
  `SetTitleBar`，事件 `Activated` / `Closed` / `VisibilityChanged` / `SizeChanged`。
- **坑**：`Window.SizeChanged` 的参数是 **`Windows.UI.Core.WindowSizeChangedEventArgs`**（属性是 `.Size`），
  不是 `Windows.UI.Xaml.SizeChangedEventArgs`（那个是 `UIElement.SizeChanged` 的、属性是 `NewSize`/`PreviousSize`）。
  写错就是 CS0234 + CS0123，两行都写在源码注释里了。
- `ApplicationView` 有 `Title` / `VisibleBounds` / `VisibleBoundsChanged` / `IsFullScreen` /
  `TryEnterFullScreenMode` / `TryResizeView` / `SetPreferredMinSize`，但**没有 `Bounds`、没有 `SizeChanged`、
  没有 `ViewModeChanged`、没有窗口位置**——所以 `UseWindowPosition` 在 UWP 上没有可订阅的东西，
  这是**取证结论**，不是推测。
- `DisplayInformation.RawDpiY` 是 `float`（`(uint)` 要显式写）；`UISettings.AnimationsEnabled` /
  `ColorValuesChanged` / `AnimationsEnabledChanged`、`AccessibilitySettings.HighContrast` /
  `HighContrastScheme` / `HighContrastChanged` 全在。
- `user32` 的 `GetDpiForSystem`（官方 `Core/DpiHelpers.cs` 那条 P/Invoke）**在打包应用里不可用** ⇒
  本文件里那个 `SystemDpiSafe()` 直接返回 96，并把"为什么不能 P/Invoke"写在方法上。

### 22.4 算法照搬，平台落点只换了四处

官方那三段（`RenderContext.cs` 1290-1560 / 1877-1954 / 2131-2155 / 2356-2375）的形状、状态机、
订阅与 cleanup 的写法原样搬，只在四处换实现，每处源码里都写了为什么：

1. **高对比度走 `ColorValuesChanged`，不走 `HighContrastChanged`**。UWP 上后者也能用，
   但官方用的是前者；两边跑同一算法，将来对齐官方才有可比性。落点仍读 `AccessibilitySettings` 的两个值。
2. **`UseWindowSize(Window)` 是 1:1 搬运**，唯一改动是命名空间；参数类型的坑见 §22.3。
3. **无参重载的"当前窗口"换成 `Window.Current`**，官方那条走的是
   `ReactorApp.ActiveHost.OwningWindow.NativeWindow`——我们没有那一层（§22.6），
   `Window.Current` 是 UWP 上唯一真存在的全局入口，且它可能为 null / 可能抛，所以包了 `try`。
4. **`UseDpi` 读的是每显示**（`DisplayInformation.GetForCurrentView()`），官方读的是每窗口。
   UWP 一应用一视图，"每窗口 ≡ 每显示"，所以单屏等价；**跨屏拖窗口时两者语义不同，这一条只有多屏真机能验**。
   **落地当时这一条取的是 `RawDpiY`，是错的**——那是面板物理密度；官方那个数是缩放 DPI
   （`ReactorWindow.cs:556` 现读 `GetDpiForWindow`）。真机一轮实测 `rawY=158 / logicalDpi=144 / 150%`，
   于是落点换成 `LogicalDpi` 并加了反向判据钉住，全过程与证据见 **§22.9**。

### 22.5 槽位纪律：官方的 `UseColorScheme` 不占槽，所以我们一条也不能占

官方 `UseColorScheme` / `UseIsDarkTheme` 是**纯读**的，不消耗 hook 槽位。
"顺手给它加个 `UseState` 缓存"看着无害，实际会让官方组件里**之后每一条钩子的槽号 +1**——
轻则 `HookOrderException`，重则状态串到别人的槽上（静默错值，最难查的那种）。
所以这一族分两类，且**两类各钉了一条判据**（`EnvironmentHookTests` 的 `SlotConsumption`，
在方法体里比，不在名字里比）：

- 不占槽：`UseColorScheme` / `UseIsDarkTheme`（方法体里出现 `Use(State|Effect|Ref|Memo|Callback|Reducer)` 就红）；
  `UseBreakpoint` 自己也不加槽，槽全部来自它调用的 `UseWindowSize`。
- 占槽：`UseHighContrastState` / `UseReducedMotionState` / `UseWindowSize` / `UseDpi`
  ——它们要订阅真事件，必须有状态槽和 cleanup，这是官方同族的形状。
- 还有一条**顺序**判据：状态播种（`if (!state.Seeded)`）必须排在 `UseEffect(` **之前**，
  否则首帧拿到的是默认值；变异自证里"把一个 `UseEffect(` 注到播种前面"专门判这条。
- 无窗口时**照样烧同一组槽**（`UseWindowSize()` 的 null 分支里 `_ = UseState((0.0, 0.0)); UseEffect(() => { }, this);`），
  这样"没窗口 → 有窗口"跨过去的那次渲染不会撞上槽类型检查。

### 22.6 没做的两条：`UseWindow` / `UseWindowPosition`——不做 ≠ 没记账

两条都卡在同一个前提上：官方返回的是它自己的窗口包装类型 `ReactorWindow`（`WindowSpec` 那一族），
上面挂着 `Position`、`IsCovered`、`IsActive`、`Displays`、`ClosingGuard` 等一串；
UWP 侧连"窗口位置"都取不到（§22.3 的取证结论）。
**造一个空转的 `ReactorWindow` 就是把 §21.3 那条假旋钮重演一遍**——名字对上了、行为是假的，
比缺口更糟。所以这一批的边界画在这里，并且钉了三条哨兵：官方有这两条、我们没有、
且我们没有偷偷开一个 `ReactorWindow` 类型
（`(class|record)\s+ReactorWindow` 在 `Core/` `Hooks/` 里必须零命中）。
这两条的点与 `WindowSpec`（2 点）是同一批的活：窗口宿主层立起来的时候一起做，
单做钩子只会得到假壳。
**（进度：2026-10-20 W2.1 落地，`UseWindow` 与 `WindowSpec` 一起做完了——
`Hosting/{ReactorWindow,WindowSpec,WindowEvents}.cs` 只声明 UWP 真做得到的那 17 名 / 8 字段 / 1 载荷类，
其余 26 名 / 29 字段 / 3 载荷类一条不声明，`UseWindowPosition` 仍亮红灯。见 §23。
本节有三处要按现读重账：① 上面那句"官方 `ReactorWindow` 上挂着 `IsCovered`、`Displays`、`ClosingGuard`"
把三个**不是 public 成员**的名字当成了成员面——现读官方 `ReactorWindow.cs`：
`IsCovered` 是 `WindowZOrderChangedEventArgs` 上的属性（452 行那条注释指的就是它）、
`ClosingGuard` 是 `private sealed class`（2428 行），`Displays` 全文 0 命中；
官方窗口对象真挂着的是 `Position` / `State` / `TaskbarItem` / `Overlay` / `Progress` 那一层。
哨兵另把 `AddClosingGuard` / `CloseIfUnlock` / `Displays` 三个名字反向钉成"不许当官方成员引用"
（§23.1 第三条判据）——名单只抄注释就会把不存在的缺口钉成已知分歧；
② 那条"`(class|record)\s+ReactorWindow` 在 `Core/` `Hooks/` 里必须零命中"的哨兵已改写为
"窗口宿主层三个文件在位 + `UseWindow()` 的方法体必须是 `ReactorApp.PrimaryWindow` 那次纯读、
不许 `new ReactorWindow`、不许占 hook 槽位"（空壳的形状从"类型不许开"变成"成员面逐条钉"，
账在 `WindowHostTests`）；③ "UWP 侧连窗口位置都取不到"这条取证结论**没变**，
所以 `UseWindowPosition` 是本批唯一没跟着落地的那条钩子。本节保持落地当时的记录。）**

### 22.7 队列现在长什么样

有效队列 = 21 点扣掉改判出局的 `Page`（3 点，XAML 页基类，§21.6 已记）= **18 点 / 15 名**。

| 类别 | 点 | 名字 | 与本批的关系 |
|---|---|---|---|
| 钩子（只剩 `UseWindow` / `UseWindowPosition`） | 2 | 2 | §21.6 那 6 条已关 4 条；剩两条与 `WindowSpec` 同源，**不许单独做**（§22.6） |
| 验证 DSL（`ValidationRuleDsl` / `ValidationVisualizerDsl`） | 2 | 2 | 未动 |
| 导航与类型（`Reconciler` 2、`WindowSpec` 2、`AccessibilityScanner` 2、`MenuFlyoutItemBase`、`MenuItems`、`Animations`、`CommandHost`、`RenderEachTime`、`Diagnostics`、`NavigationViewElement.WithNavigation`、`TitleBarElement.WithNavigation`） | 14 | 11 | 未动；但 `Animations` **本批起进入"独占文件"那一桶**（补它就整文件转绿 `animated-list-demo/App.cs`） |

⇒ 下一批的入口换了：钩子这条矿本批挖完了（剩的两条要连着宿主做），
"补一个名字就整文件转绿"那张表现在有 4 个真靶子——`Reconciler` / `Diagnostics` /
`MenuFlyoutItemBase` / **`Animations`（新）**。任务队列里那笔 P1-b 要加上第四条。

### 22.8 本批的验证边界

静态面：库 Debug/Release 各 **0 警告 0 错误**；无头套件 **2132 项全绿 / 0 失败**
（`EnvironmentHookTests` 一族 **87 项**、9 个分节、含 26 处变异自证，全绿）；`port_diff.sh` 退出码 0，
`Core/ColorScheme.cs` **归一化后逐行相同**；`api_gap.sh` 三条自证全过；`run_probe.sh --full` 退出码 0。

**运行期为零。** 这一族与 §21 那批的区别要说清楚：本批每一条都**读真值、订真事件、状态变了真的请求重渲染**，
代码里没有任何装饰性分支（哨兵判的就是这个）；但**触发它们的全是人手上的动作**——
切系统主题、开高对比度、缩放窗口、拖到另一块屏、开关动画效果。
探针只编译不运行，无头套件读的是源码文本，所以这五种情形**一个都没有实测过**。
`UiSettingsCapabilities` 有了第一个订阅方也是**静态事实**，不是运行期证据。
⇒ 真机账（与 §C5、§A14 同一类）：这一族的五种事件触发 + §22.4 第 4 条那个跨屏 DPI 语义差。
**（进度：这一笔账后来偿了一半——2026-10-20 用新写的 `diag-env-hooks.ps1` 无人值守跑了一轮，
窗口尺寸那两个方向都真验到了，并因此挖出 §22.4 第 4 条那个 DPI 落点写错。见 §22.9。本节保持落地当时的记录。）**


### 22.9 这一族的运行期：自己跑了一轮，挖出一条静态面全绿的错

（2026-10-20。§22.8 保持落地当时的记录不回改，这一节是它欠的那笔账的偿还进度。）

**为什么这一族能没人动手就验一半。** 五种触发情形里，切主题 / 开高对比度 / 跨屏 / 关动画效果要改的是
**系统设置**——那是本机的可用性，脚本不碰，仍然挂真人。但**缩放窗口**这一种不需要动手：
`ApplicationView.TryResizeView` 与 `TryEnterFullScreenMode` 都能从应用内部改视图尺寸，
走的和真人拖边框是**同一个** `Window.SizeChanged`。于是给实验室页加了两条 `LocalState` 开关，
沿用本仓既有的"文件开关"写法（`probe-mode.txt`、`trace-input.txt` 同一族）：

| 文件 | 作用 |
|---|---|
| `env-hooks.ndjson` | 每次渲染落一行十条读数 + 自动驾驶每一步的平台返回值；**页面自己不产 `ReactorRuns` 归档**（那是 `FactoryProbePage` 的），所以 `diag-run.ps1` 在这页会超时，另写了 `diag-env-hooks.ps1` |
| `env-hooks-autopilot.txt` | 存在就依次走 `resize:700x600 → fullscreen → exit_fullscreen → resize:950x550 → resize:1000x700` |

自动驾驶**只用 static + `DispatcherTimer`，不占 hook 槽位**——这一页要和官方组件比槽序，
把 `UseEffect` 塞进来就等于在测试壳里破坏 §22.5 那条纪律。

跑法一条命令：`.\diag-env-hooks.ps1`（内部 `dotnet build -p:Platform=x64 --no-restore` →
同步 `UwpApp.dll` / `UwpApp.exe` / `Reactor.uwp.dll` / `Reactor.Uwp.Native.dll` 到
`Get-AppxPackage.InstallLocation` → 写两个开关 → 冷启动落在第 23 页 → 轮询证据 → 静置 8 秒看有没有自激环 → 关掉应用）。
**这里的原地构建不碰 §22.8 那条红线**：测试壳是松散布局部署，`InstallLocation` 就在 `bin\...\win-x64\AppX`，
构建产物即部署内容，实测构建前后该目录的文件数（212）不变，包状态仍为 Ok；红线说的是打包示例 `samples/Reactor.Gallery`。

**实测读数（本机 1920×1080 / 150%，有效工作区 1280×672）。**

| 时间 | 渲染 | 尺寸 | ≥900 | ≥1400 | DPI | 平台读数 |
|---|---|---|---|---|---|---|
| 03:37 修复前 | 1 | 1280×672 | true | false | **158** | rawY=158.0 logicalDpi=144.0 scale=Scale150Percent |
| 03:38 修复后 | 1 | 1280×672 | true | false | **144** | 同上 |
| 03:38:45.6 | 2 | 700×599.3 | **false** | false | 144 | `try_resize[0]:700x600=True` |
| 03:38:50.2 | 3 | 950×549.3 | **true** | false | 144 | `try_resize[3]:950x550=True` |
| 03:38:51.8 | — | — | — | — | — | `try_fullscreen[1]=False`、`try_resize[4]:1000x700=False` |

由此这五条从"只有源码级次序哨兵"升级为**运行期证据**：

1. 这一族八条钩子在真挂载路径上**全部返回、一条不抛**（含高对比度与减少动效那两条共享 state 的），
   槽位排布没把组件打崩；
2. `Window.SizeChanged` **订阅真的接上了**：两次窗口变化各推进一行读数；
3. **缩小与放大两个方向都验到了**（700 那步和 950 那步——后者宽度是涨上去的），
   `UseBreakpoint(900)` 跟着 false / true 各翻一次；
4. 状态更新真的请求了重渲染（渲染计数 1→2→3 与读数同步），
   且自动驾驶结束后**静置 8 秒零新增行**——没有"钩子自己触发重渲染"的自激环；
5. DPI 那条读到了**和官方同一个口径的数**（见下）。

**挖出来的一错：`UseDpi()` 原来取的是物理面板 dpi，不是缩放 DPI。**
这一条是本轮唯一只有跑起来才看得见的缺陷——编译 0 错、2132 项哨兵全绿、探针照常转绿，
因为 `RawDpiY` 与 `LogicalDpi` 在静态面**完全同形**：同在 `DisplayInformation` 上、同为 `float`、
同为"读一个 dpi"，`BodySide` 那条"体里必须有真落点"的判据两边都认。
现读的对照量具给出 `rawY=158.0 / logicalDpi=144.0 / scale=Scale150Percent`，
外部两条独立口径跟上：注册表 `HKCU\Control Panel\Desktop!LogPixels=144`、
官方 `ReactorWindow.cs:556` 的 `NativeDpi.GetDpiForWindow(hwnd)`（失败兜 96，我们同号）。
**144 才是官方那个数**；158 不在缩放档的任一整数档上，是这块面板的真实像素密度。
带着 158 出去，官方语料里 `dpi > 120` 这类分支会在一台 150% 的机器上走到与官方不同的臂。
落点改成 `LogicalDpi`，并在两处判据上钉住：`Case` 新增 `NotInBody` 反向判据
（体里不许再出现 `RawDpiY`，专治"两个落点同时在、值取自错的那个"），
`DpiSemanticsPin` 另判播种处与官方那份的出处，两处变异自证（换回 `RawDpiY` 必须转红）。
无头套件 **2132 → 2139 项全绿**；`api_gap.sh` 钩子面读数不变（官方独有 33，语义修复不动名字）。

**顺带记下的平台答复（都是现读，不是文档转述）**：
`TryResizeView` 的两次 False 都不是"应用内不能放大"——950×550 就放大了；
被拒的 1000×700 是**高度 700 落不进 672 的工作区**（四轮数据一致指向这条判据，平台没写原因，属推断）。
`TryEnterFullScreenMode()` 在这台桌面机上返回 **False**。
**（进度：这条只测了一轮就写成了平台答复，是 n=1 当规律。同日 W2.1 那轮（07:23）它返回 **True**
——同一台机器、同一个包、同一个入口。现行记录与措辞见 §23.6，本节保持落地当时的读数不回改。）**
`UseBreakpoint(1400)` 的 **true 那一臂本机物理到不了**（工作区宽只有 1280），要换更大的屏或降缩放。

**还欠的账（明说，别把"跑过一轮"读成"验完了"）**：
① 主题切换、高对比度切换、减少动效开关三种情形的**实际翻转**——要动系统设置，仍挂真人；
② `UseDpi` 的 `DpiChanged` 与两条 `ColorValuesChanged` / `AnimationsEnabledChanged` 的**触发**没验过，
验到的只有"订阅在、页面活着、退订写在 cleanup 里"这一层静态形状；
③ **卸载时的退订**没验——需要来回切页，脚本做不到（`-=` 的配对由第十二条契约的窗口判据兜着）；
④ `≥1400` 的 true 臂（上一条已说）；
⑤ 跨屏 DPI 的语义差（§22.4 第 4 条）本机只有一块屏，仍然是纸面推演。


## 23. 窗口宿主层（W2.1）：接上的那一半在平台上真的动了，没接的那一半一条都没声明；外加尺子自己的第二条假转绿（2026-10-20）

§22.6 说那两条钩子和 `WindowSpec` 是**同一批**的活，本批就是那一批。口径是用户 2026-10-20 定的那句：
**「能接 CoreWindow 的接，不能接的就原地保错」**——所以这一批的边界不是"能做多少"，
而是"平台真给了多少"：UWP 面有句柄吗？没有。能改窗口位置吗？不能。能开第二个窗口吗？
`CoreWindow.CreateCurrentView()` 已从本 SDK 投影里删除（现读，本节末列）。
于是官方那 43 个窗口成员里我们只声明 17 个、那 37 个 spec 字段里只留 8 个、
那 4 个事件载荷类里只留 1 个，**其余的一条不声明**——官方调用点照常报错，
而不是编过了却在界面上什么都不动。`UseWindow()` 随之落地，`UseWindowPosition()` 仍然不落，
但这次的理由换了：上一批是"前提没立"，这一批是"落点不存在"（§23.7）。

### 23.1 落了什么——四个新文件 + 五处既有文件，成员面按现读点名，不自造一条

| 文件 | 内容 | 与官方的形状差（现读官方同一处） |
|---|---|---|
| `Hosting/ReactorWindow.cs`（新） | public 面 **17 条**：`Id` `Host` `Spec` `Dpi` `DipScale` `IsVisible` `IsActive` + 五事件 + `Activate` `Close` `SetSize` `Update` `Dispose` | 官方 `ReactorWindow` 是 **43 名 / 44 条声明行**（`Mount` 两个重载占两行）。缺的 26 名里 25 条要么靠句柄与 `AppWindow`，要么靠 UWP 根本没有的窗口入口（`Hide` / `Show` / 可取消的 `Closing`）；`Mount` 是另一回事——我们的挂载在 `ReactorHost` 里（`Root` 交给 `Window.Current.Content`），不需要窗口对象再包一层 |
| `Hosting/WindowSpec.cs`（新） | **8 个字段** + 只与这 8 条有关的四条不变式（含拒非有限值） | 官方 37 个字段。默认值三条与官方**同值**（`Title="Reactor App"` / `Presenter=Overlapped` / `ActivateOnOpen=true`），这条单独判——默认值漂了，官方组件"不写字段"的写法就变味 |
| `Hosting/WindowEvents.cs`（新） | **1 个载荷类** `WindowDipSizeChangedEventArgs`，`Raw` 指向 `Windows.UI.Core.WindowSizeChangedEventArgs` | 官方 4 个载荷类。`Position` / `ZOrder` / `Closing` 那三个没有承载者，不声明 |
| `Hosting/ReactorApp.cs` | `PrimaryWindow`（公开读、无公开写）+ `AttachPrimaryWindow`（`??=`，一进程只可能一个）+ `Run<TRoot>(WindowSpec)` + `ApplyWindowSpec` | 官方 `ReactorApp.Run(WindowSpec, Func<Component>)` 的根是委托；UWP 要实体 `Application` 类型才能被激活，所以留泛型参数 |
| `Hosting/ReactorApplication.cs` | `OnLaunched` 的**顺序**（§23.4）、chrome 延伸、`ActivateOnOpen=false` 那臂如实 `Trace` | 官方由 `ReactorApp` 自己造窗口；我们接的是框架已经建好的那一个 |
| `Hosting/ReactorHost.cs` | `OwningWindow`（public get / internal set 的后指针）+ `Mount()` 与 `eagerFirstRender` | 官方那个后指针是"多窗口 ↔ 当前宿主"的桥；我们恒等 `PrimaryWindow`，**但仍然要真写**：挂上之前组件读到的是 `null`，不是一个假对象 |
| `Core/RenderContext.Environment.cs` + `Core/Component.cs` | `UseWindow()`：一次纯读，**不占 hook 槽位** | 官方 `RenderContext.cs:1928-1929` 的整个体是 `ReactorApp.ActiveHostInternal?.OwningWindow`，同一条纪律（§22.5） |
| `Core/WindowEnums.cs` | 只把"这两个类型仍然缺席"那段说明改成"值语义已对齐、窗口侧尚无消费方" | 十个枚举早就搬齐。**声明枚举 ≠ 声明字段**：官方语料写 `Level = WindowLevel.Floating`，卡的仍是 `Level` 那条 CS0117 |

三条判据口径钉在哨兵里：**我们的每一条都在官方名单里**（17 ⊂ 43、8 ⊂ 37、1 ⊂ 4，自造即红）、
**官方有而我们没声明的正好是钉住的那 26 条**（差集双向比，多一条少一条都红）、
**上一批注释里编出来的三个"官方成员"确实不是官方成员**（`AddClosingGuard` / `CloseIfUnlock` / `Displays` 在官方源码 0 命中）。

### 23.2 三把尺子的读数——这次探针报的是**涨**，等式要一条条列出来

基线 = HEAD（`54e9f1b`，§22.9 落地之后那份签进的报告），本批 = 工作树，同一脚本同一口径各跑一遍。

| 尺子 | 基线 | 本批 | 差 |
|---|---|---|---|
| api_gap 钩子面 | 54 / 26 / 21 / 缺 **33** | 54 / 27 / 22 / 缺 **32** | 名字 **−1**（只有 `UseWindow`） |
| api_gap 其余四面 | 工厂 31 / 修饰符 266 / 元素 26 / 主题 0 | **一字未动** | 0 |
| api_gap 五面名义缺口合计 | 356 | **355** | −1 |
| 探针 real | **21 点 / 16 名** | **34 点 / 29 名** | **+13 / +13（显形，不是回归）** |
| 探针 去重错误 / 独立卡点 | 478 / 449 | **491 / 462** | +13 / +13 |
| 探针 分桶覆盖「名字 × 位置」 | 400 | **413** | +13 |
| 探针 吞报（声明级 / body 级） | 418 / 49 | **416 / 64** | −2 / **+15** |
| 探针 自身带声明级错、body 读不到的文件 | 131 | **130** | −1 |
| 探针 错误码 CS0246 / CS0103 / CS1061 / CS0117 | 144 / 11 / 2 / 0 | **142 / 10 / 7 / 11** | −2 / −1 / +5 / **+11（码型首次出声）** |
| 探针 **编译零错误的文件** | 214 | **214** | **0** |
| 探针「补一个名字就整文件转绿」的真缺口独占文件 | 7 | **7** | **0**（这一格本批被尺子错过一次，见 §23.3） |
| 无头套件 | 2139 全绿 | **2325 全绿 / 0 失败** | **+186** = `WindowHostTests` 一族（含 9 处逐处变异自证） |
| `port_diff.sh` | 55 / 41 / 14 / 0 | **55 / 41 / 14 / 0**、退出码 0 | **0 —— 本批没有一条零改动搬运**，全是换落点的改写 |

**real 为什么涨了 13 条。** 等式两侧都对齐到名字：

```
点：21 −1(UseWindow) −2(WindowSpec 裸名) +11(WindowSpec.*) +5(ReactorWindow.*) = 34
名：16 −1            −1                +10               +5                 = 29
```

这不是缺口变大，是**分辨率变了**（§21.2 那条规律的第三次实例）。`WindowSpec` / `ReactorWindow`
这两个类型整段不存在时，语料响的是 CS0246（"类型都没有"），一条 CS0246 会把同一处**所有成员级缺口吞掉**；
类型补上之后，同一批没做的成员改由 CS0117 / CS1061 逐条出声。码型那一栏是同一件事的另一种写法：
CS0246 −2、CS0103 −1 换成了 CS0117 +11、CS1061 +5，净 +13，与去重错误 / 独立卡点 / 分桶覆盖三个 +13 同号。
⇒ 读"缺口变大"之前先问：**是新的坏消息，还是旧消息终于能被一条条点名了。**

**补了一整层，能整文件搬过来的还是 0 个。** `apps/window-styles/Program.cs` 用了这套面的写法最多，
它现在还卡着 **16 个成员级名字**（§23.3）。零错误文件 214 一格没动，与 §21.7、§22.1 那两次同形：
名义面降 1 条、真搬动的文件 0 个。

### 23.3 本批最该留的一条：**"补一个名字就整文件转绿"那张表系统性看不见成员级诊断**

`--full` 第一次跑出来，真缺口独占文件从 7 变成 8，新晋靶子是 `UseWindowPosition`
（§22.7 那张四靶子表因此要加第五个）。**这条是尺子造的假进度**，取证只两条命令：
`err.txt` 里 `apps/window-styles/Program.cs` 有 **19** 条错，`posname.txt` 里这个文件只有 **1** 行。

根因在名字抽取那一步的分工：CS0246 / CS0103 / CS0234 **带位置**抽（进 `posname.txt`，
按文件聚合吃这份），而 CS0117 / CS1061 / CS1501 / CS7036 只抽**名字**（进 `names_other.txt`，
位置当场丢了）。所以"类型存在、成员缺失"这一族卡点在**文件维度**上是隐形的——
本轮这一族报出来的正是 CS0117 那 **11** 条与 CS1061 那 **5** 条（§23.2 码型那两行），
它们全都在名字计数里、全都不在位置数据里。
为什么偏偏这一批现形：**类型缺失时它们报 CS0246（带位置），类型补上后同一批缺口换成不带位置的码型**
⇒ 补得越多，那张表越假。这与 §22.2 同族但更隐蔽：那次是把"明说没做"读成"做了"，
这次是把"还差 16 条"读成"只差 1 条"——**方向正好相反，危害更大**，因为它直接生产排期靶子。

修法只补"位置"这一维：新增 `posname.member.txt`（四条 sed，每条都留 `文件(行,列)`），
**只喂按文件聚合那一步**，绝不并进 `posname.txt`——并进去会让同一条缺口在 `names_raw.txt`
里出现两遍（posname 一遍、names_other 一遍），分桶那列"调用点数"直接翻倍，新旧读数不可比
（脚本头注坑 8 那句"换判据要把等式列出来核对"就是为这种时刻写的）。
另加一条自证：成员级每一条都必须落到某个文件的卡点里，对不上**致命退出**——
这个失败模式是静默的，文件数照旧、表照旧出声，只是靶子列得越来越假。

修后读数：`apps/window-styles/Program.cs` 从 1 个卡点变 **16 个**，真缺口独占**回到 7**，
`UseWindowPosition` 从靶子表里消失；同时**一个原本根本不在表上的文件显形**——
`NavigationDemo/App.cs`（3 条：`BorderThickness (重载)` + `NavigationViewElement.WithNavigation` +
`TitleBarElement.WithNavigation`，全族都是以前看不见的那一类）。
所有 headline 一格没变（real 34/29、覆盖 413、去重 491、零错误 214）——语义修复不动名字面，本该如此。
⇒ **队列没有新增靶子**：§22.7 那四个（`Reconciler` / `Diagnostics` / `MenuFlyoutItemBase` / `Animations`）照旧。

同批还撞了一条操作坑，写进脚本头注（坑 11）：
`run_probe.sh apps/window-styles` 这种**定点跑会同时覆写** `probe.manifest.txt` 和
`migration-blockers.md`——两个都是进 git 的脚本产物，实测清单从 354 行变成 1 行，
靠 `git checkout --` 才复原。定点查一条语料前先备份，查完必须 `--full` 重跑再交。

### 23.4 运行期抓到的一条**时机**错：第 1 帧的 `UseWindow()` 是 null

静态面全绿、库 0 警告 0 错误、探针照常出声，而修前那轮 `diag-env-hooks.ps1` 的第 1 帧读数是
`UseWindow()=null（ReactorApp.PrimaryWindow 未挂上）`（那一轮的现场文件已被后续运行覆盖，
本轮——07:23——的第 1 帧已经是 `id=win-1`，两条都在 `LocalState\env-hooks.ndjson` 的同一个字段上）。
官方那一帧拿到的**不是** null——现读 `ReactorApp.OpenWindowCore` 的形状是：

```
new ReactorWindow(spec)   ← 构造函数里建宿主、写 _host.OwningWindow = this、
                            快照 DPI、ApplyChrome、订阅事件
→ RegisterWindow → MountAndActivate → _host.Mount(root) → _window.Activate()
```

即"窗口对象先于首帧"。我们这边 `ReactorHost(Component)` 在**构造里**就 `Rerender()`，
于是首帧早于 `AttachPrimaryWindow`。改法两处：宿主加 `internal ReactorHost(Component, bool eagerFirstRender)`
+ `internal void Mount()`（`_mounted` 幂等），`OnLaunched` 走推后那条；
**公开构造仍然构造即渲染**——README 与测试壳那句 `new ReactorHost(root)` 不能变白屏。

**这条为什么被自己的哨兵放过**（值得单列）：改之前那条顺序判据是有的，但它只比
"四个相对事件"的先后，压根没提首帧——所以**形状判对了、方法体判对了，时机仍然能错**。
现在钉成六步 `SequenceOk`（`ApplyWindowSpec` → 建宿主（推后首帧）→ 挂 `Content` → 挂窗口 →
`host.Mount()` → `Activate()`），外加 `Mount` 幂等体与"公开构造仍即时渲染"那两条。
判据失败信息里写清了为什么这个顺序不能换：初始尺寸必须在 `Activate` 之前设，
窗口对象必须在 `host.Root` 挂上之后才包（chrome 要写根 `Frame` 的内边距），
而**首帧必须晚于挂窗口**。

### 23.5 运行期证据：这一批"接上"的判定标准是平台真的动了

`diag-env-hooks.ps1`（测试壳第 23 页 `EnvHooksLabPage`，`LocalState` 两个开关，7 步自动驾驶，
不占 hook 槽位）2026-10-20 07:23 那一轮，本机 1920×1080 / 150%，有效工作区 1280×672。

| 时刻 | 步 | 读数 |
|---|---|---|
| 40.440 | 第 1 帧 | `id=win-1 dpi=144 dipScale=1.50 isActive=false isVisible=false platformVisible=false events size=0 dpi=0 act=0 deact=0` |
| 40.963 | — | `evt=win_activated seq=1`（`Activate()` 之后才有） |
| 42.349 → 43.991 | resize 700×600 | 请求 `try_resize[0]=True`；事件**晚 1.6 秒**才到：`win_size_changed size=700.0x599.3 seq=1` |
| 43.977 | 进全屏 | `try_fullscreen[1]=**True**`；事件 seq 2~4（714.7×606.7 → 1280×720，第 2 帧 44.119 已是全屏值） |
| 45.530 | 退出全屏 | `exit_fullscreen[2]=called`；事件 seq 5~8（1280×720 → 1265.3×712.7 → 回到 700.0×599.3） |
| 47.071 | resize 950×550 | `try_resize[3]=True`，`size=950.0x549.3 seq=9` |
| 48.619 | resize 1000×700 | `try_resize[4]=False` |
| 50.100 | **我们的 `SetSize(800,600)`** | `win_set_size[5]:asked=800x600 platform=950x549.3 sizeEvents=9` |
| 50.111 | — | `win_size_changed size=800.0x599.3 seq=10` |
| 51.717 | **我们的 `Update(spec with {Title})`** | `win_update_title[6]:asked=W2.1 运行期实测 spec=W2.1 运行期实测 platform=W2.1 运行期实测` |
| 53.278 | 收尾 | `autopilot_done steps=7`；共 6 帧、10 次 `SizeChanged`；静置 8 秒新增行数 0 |

（`时刻` 那一列一律取**被记录的那一侧**：请求行给请求时刻，事件行给事件时刻，中间用 `→` 把两条配起来。
第一条 resize 的事件比请求晚 1.6 秒——**本轮只记到"晚"这件事**，为什么晚判不了
（平台把生效推后、还是取证行的时间戳取在处理时刻，两种都能造出这个读数）。它与下面第 3 条同一条纪律：
任何"调用即等于生效"的判据都不能用。）

由此升级成**运行期证据**的七条：

1. 第 1 帧 `UseWindow()` 非 null（§23.4 那条时机错的复测），且 `IsActive` 第 1 帧为 `false`、
    最后一帧为 `true` —— **与官方同形**（官方也是先挂载后 `Activate`），别把这条读成缺陷。
2. `ReactorWindow.SizeChanged` 的订阅真的接上了：10 次推进覆盖平台两次 resize、进出全屏、`SetSize`。
3. **`SetSize` 驱动的是平台**：请求 800×600，事件里回来的正是 `800.0×599.3`。
    同一次调用内读 `Window.Bounds` 却还是上一帧的 `950×549.3` ⇒ **`TryResizeView` 异步生效**，
    任何"调用即等于生效"的判据都是错的。那 0.7 个 DIP 是取整，不是缩放系数——
    150% 的机器如果 `Bounds` 是物理像素，800 会报成 1200。这条把 §22.9 之前只在纸上的
    "`Bounds` 是有效像素（DIP）"变成了实测。
4. **`Update` 驱动的是平台**：`spec.Title` 与 `ApplicationView.Title` 同时变成请求的那串字，
    且**不产生新一帧**（渲染计数没动）。这条也是现读对照过的：官方
    `ReactorWindow.cs:2803-2853` 的 `Update` 只做 `ValidateThrowing` → 相等判定 →
    `ApplyChrome` → backdrop 默认重置 → 必要时对齐宽高比，**不请求重渲染**。我们同形。
5. `Activated` 事件真触发（seq=1），`IsActive` 跟着翻。
6. 窗口面的 `Dpi` 读数 **144** = `DisplayInformation.LogicalDpi`，与 §22.9 那条纠错同号；
    `DipScale=1.50`。哨兵里 `RawDpiY` 是 `NotInBody` 反向判据，窗口这条与钩子那条共用一把尺子。
7. 自动驾驶跑完静置 8 秒**零新增行**——没有"窗口事件 → 重渲染 → 又改窗口"的自激环。

一条**读数可用性**的坦白，外加本节自己写错又被现读纠正的那一条：`IsVisible` 六帧全是 `false`，
而同帧的**控制读数**——直接读平台 `Window.Current.Visible`——也是 `false`，窗口明明在屏上。
所以这不是漏订阅（漏订阅的话两条会不一致），是 UWP 这个信号在本机桌面宿主上本身不还原可见性；
换成每次现读也一样给 false。**别把这条当"窗口在不在屏幕上"的判据用**，已写进
`ReactorWindow.IsVisible` 的 remarks（连同"标志为什么翻回 false 只能由写入者集合推出"这条推断的边界：
可见性事件没有单独记行，`events` 只计 size/dpi/act/deact）。这是"做不到就明说"的另一面——
一条编得过、但值不可信的读数，比缺口更需要标注。

**本节第一版把官方那一侧写错了**，值得单列：它写的是"官方读 `IsWindowVisible(hwnd)`，
一个随问随答的现读，与我们的事件驱动语义不同"。现读官方 `ReactorWindow.cs` 的结论正相反——
`IsVisible`（`:400-403`）也是 `Volatile.Read(ref _isVisibleFlag)`，写它的五处是 `WM_SHOWWINDOW`
（`:1454/1457`）、激活回调无条件置 true（`:1773`）、`Activate`（`:2713`）、`Hide`（`:2727`）、
`Show`（`:2741`）；`IsWindowVisible` 在官方整个 src 里 **0 命中**（全库 grep，现读）。
也就是说**形状我们和官方一致**（同一个自记标志，只是少 `Show`/`Hide` 两个没有落点的写入者），
真正的差异在**信号源**：Win32 的 `WM_SHOWWINDOW` 在显示时会再来一条、激活路径还会无条件把标志拉回 true，
而 UWP 这条在退出全屏之后再没给回 true（标志一直停在 false；事件没记行，这条只能由写入者集合反推）。
这条错的成因与本节 §23.6 那条 n=1 当规律、§23.3 那条尺子假转绿同族：**"官方怎么做"没现读就写进了文档**。
判据仍然成立（哨兵钉的是标志读写形状，`WindowHostTests` 那条 `IsVisible` 判据与这段无关，未受影响），
但记录里凡是"官方是 X"的句子，这一批之后一律要求给出文件行号。

### 23.6 平台答复（都是现读，其中一条推翻了上一节的记录）

- **`TryEnterFullScreenMode()` 不是"这台桌面机上恒 False"**：§22.9 记的那轮（03:38）返回 False，
  本节这轮（07:23）返回 **True**（`evt=try_fullscreen[1]=True`，且进全屏推了 seq 2~4、退出推了 seq 5~8）。
  同一台机器、同一个包、同一个入口。当时把它写成平台答复，是**样本 n=1 写成了规律**。
  同日中间还有一轮也给过 True，但那轮的现场产物已被后续运行覆盖，这里不把它算进证据。
- `TryResizeView(1000×700)` 两轮都 False：不是"应用内不能放大"（950×550 放大了），
  被拒的那次**高度 700 超了 672 的工作区**。平台不给原因，仍属推断。
- `ApplicationView` **没有 `Bounds`**（本轮自己撞过一次 CS1061，§22.3 早就记过）——
  窗口尺寸只能读 `Window.Current.Bounds`，两处别混。
- `CoreWindow.CreateCurrentView()` 在本 SDK 投影里**已删除** ⇒ "一应用一窗口"不是我们的偷懒，
  是平台结构；`AttachPrimaryWindow` 用 `??=`、`PrimaryWindow` 不开公开写口，都是这条的下游。

### 23.7 原地保错的那一半：26 名 / 29 字段 / 3 载荷类，一条都没声明

不声明的理由就是本节开头那句口径，具体后果写明白：这一族里 `Position`、`State`、`TaskbarItem`、
`Progress`、`Overlay`、`SetOpacity`、`BeginDragMove`、`CenterOnScreen`、`SetNoActivate`、
`SetIgnorePointerInput`、`SavePlacement`、`Hide`/`Show`、`Closing`、`StateChanged`、`PositionChanged`、
`ZOrderChanged`、`SetPosition`、`SetAspectRatio`、`SetThumbnailToolbar`/`ClearThumbnailToolbar`、`Mount`、
`Key`/`NativeWindow`/`AppWindow`/`PersistedScope`
这 26 条一旦在本库声明成空转属性，官方调用点立刻从 CS0117/CS1061 变成"编得过、界面上什么都不动"，
而探针还会因此**少报 15 条**——那是 §21.3 那条假旋钮的原样重演。
字段那一侧同构：`Style` `CornerStyle` `Level` `SizeToContent` `ResizeMode` `AspectRatio` `AspectRatioBasis`
`IsMovableByBackground` `IsMinimizable` `IsMaximizable` `ShowInTaskbar` `ShowInSwitcher` `MaxWidth` `MaxHeight`
`StartPosition` `ManualPosition` `TitleBarHeight` `TitleBarTheme` `Backdrop` `Icon` `PersistenceId`
`PersistPlacement` `PersistenceFallback` `Key` `Owner` `Embed` `Opacity` `NoActivate` `IgnorePointerInput`
（37 − 8 = 29）。载荷类少三个（`WindowDipPositionChangedEventArgs` / `WindowZOrderChangedEventArgs` /
`WindowClosingEventArgs`），因为**没有事件源**——UWP 面上没有窗口位置、没有 Z 序、没有可取消的关闭前回调。

**语料里现在看得见的只有 15 条**（`WindowSpec.*` 10 名 / 11 点 + `ReactorWindow.*` 5 名 / 5 点），
另外 43 条（26 + 29 + 3 = 58 条不声明项里没被示例写到的）官方示例没调用过，探针不报。
**不许因此当成做完了**——
"探针不报"与"平台做不到"是两回事，这里的分账靠哨兵那份名单，不靠读数。

哨兵怎么钉"不声明"：`UndeclaredMembersStayAbsent` 扫五个声明处文件里的**声明形状**
（不是文本出现——注释里提这些名字是允许的，§22.2 那条口径同源），
配合 §23.1 那三条双向判据。变异自证 9 处逐处跑：把任一未声明成员写进去、
或把差集改一个名字，都要转红。

### 23.8 本批的验证边界与欠账

静态面：库 Debug 与 Release 各 **0 警告 0 错误**；`UwpApp` x64 **0/0**；无头套件 **2325 项全绿 / 0 失败**；
`port_diff.sh` 退出码 0（55/41/14/0）；`api_gap.sh` 三条自证全过；`run_probe.sh --full` 退出码 0，
新的成员级并入自证 19/19 对上。三条尺子都是当场重跑的，没有互借读数。

运行期：§23.5 那七条是本仓第一批**窗口层**的实测证据（此前所有窗口的账都是纸面）。

没验的，逐条点名——别把"跑过一轮"读成"验完了"：
① `DpiChanged` 的**触发**（本机单屏、不动缩放无从触发，`dpi=0` 就是这个意思）；
② `Deactivated`（脚本没切前台，`deact=0`）；
③ **`Closed` + `Dispose` 的退订**：要关窗或来回切页，脚本做不到（`-=` 配对由第十二条契约的窗口判据兜着，
    那是静态的）；
④ `ExtendsContentIntoTitleBar=false` 那一臂、`ActivateOnOpen=false` 那一臂（后者只验到 `Trace` 写在源码里）；
⑤ `Presenter=CompactOverlay` 那一臂（`IsViewModeSupported` + `TryEnterViewModeAsync` 的真返回值没在运行期读过）；
⑥ 启动期 `PreferredLaunchViewSize` 那条**两轴都给**的臂——测试壳走
    `App : ReactorApplication<TestShellApp>`，spec 保持默认，`Run<TRoot>(WindowSpec)` 这个入口本身**一次都没跑过**；
⑦ `MinWidth` / `MinHeight` 的逐轴差异（只有一轴给值时平台怎么处理，没读）；
⑧ 跨屏 DPI 的语义差（§22.4 第 4 条）：本机一块屏，仍是纸面推演；
⑨ 主题 / 高对比度 / 减少动效三种**翻转**：要改系统设置，那是本机的可用性，脚本不碰，挂真人（§22.9 同账）。

⇒ 窗口宿主层这一批到此为止：**接上的判定标准是平台真的动了**，不是名字对上了；
没接的那一半以"官方代码在这里照常报错"的形式亮着，而不是以文档里的免责声明存在。

---

## 24. 导航栏 / 顶栏 / Frame 与页面三族（W3）：名义 −32 只换探针 −2 点，外加尺子自己的第三条与第四条盲（2026-10-21）

口径还是用户 2026-10-20 那句「能接 CoreWindow 的接，不能接的就原地保错」，加一句本批新立的：
**官方没有的类型（`Microsoft.UI.Xaml.Controls.TitleBar`）不等于官方没有的行为**——顶栏那一族
UWP 上没有承载者，但列序、尺寸、显隐规则在 WinUI 2 自己的 `TitleBar.cpp` 与 themeresources 里
写得清清楚楚，所以这一族按"自建 Grid 复刻官方控件行为"处置，而不是按"平台做不到"原地保错。

这一批三族一起做完，`docs/official-parity.md` 里 W3.2 那两条进度指针承诺的"逐条落点、
哪几档本机验不了、打包示例的代价"全在这一节兑现。

### 24.1 落了什么——新增 11 个库内文件 / 4 个哨兵 / 2 个真机量具

| 文件 | 内容 | 与官方的形状差（现读官方同一处） |
| --- | --- | --- |
| `Elements/ElementExtensions.NavigationView.cs`（新） | 22 条 fluent + `WithNavigation<TRoute>`（`:230`，多行声明） | 官方那 22 条在反射 dump（`reactor.api.txt`）里就是同名扩展方法；`WithNavigation` 官方是 `NavigationViewElement` 与 `TitleBarElement` 各一条重载 |
| `Elements/ElementExtensions.TitleBar.cs`（新） | 10 条 fluent | 同上，名字逐条对过 |
| `Elements/ElementExtensions.Frame.cs`（新） | 3 条：`Navigated`（`:37`）/ `Navigating`（`:45`）/ `NavigationFailed`（`:55`） | 官方 `Element.cs:7575-7593` 订的三个回调；官方语料里 `.Navigating/.Navigated/.NavigationFailed` 各 3/3/4 处 |
| `Hosting/FrameNavigation.cs` + `Hosting/FrameNavigationHost.cs`（新，同一个 `internal static partial class`） | 决策缝（`CanResolvePageType` / `BuildUnresolvableMessage`）与宿主半（`CurrentApplicationResolver` / `TryNavigate`）分两文件 | 官方一份 `Hosting/FrameNavigation.cs` 全 153 行放一起。**切分是为了让决策缝能被无头工程 Link 进来真跑**——我们的裸 `net10.0-windows` 测试工程连 XAML 投影都没有（CS0234 实测），行为面零偏离 |
| `Hosting/XamlInterop.cs`（新） | `XamlPageElement(Type, object?)` / `XamlHostElement` 两个记录 | 官方 `Hosting/XamlInterop.cs` 全 164 行里的那两个记录（`:26-63` / `:65-98`）+ 两个生成器特性（`:24-25` / `:71-72`）；**`Register(reconciler)`（`:110-163`）刻意不出**，理由见 §24.8 |
| `Internal/Handlers.XamlInterop.cs`（新） | 两条互操作 handler（页面导航 + 反向嵌入） | 官方走生成器产出的描述符；我们手写，落点判据（`Mount` 抛 vs `Update` 抛走哪条降级路径）在 remarks 里逐条记真机读数 |
| `Internal/Handlers.TitleBar.cs`（新） | 自建 `Grid` 复刻官方 `TitleBar` 控件 | 官方是 `Microsoft.UI.Xaml.Controls.TitleBar`（MUX 3.x 类型，**UWP 面上不存在**）。列序出处 `TitleBar.xaml`，尺寸出处 `TitleBar_themeresources.xaml:77-99`，显隐规则出处 `TitleBar.cpp` 的 `UpdateBackButton:389` / `UpdatePaneToggleButton:411` / `UpdateHeight:437` / `UpdateTitle:483` / `UpdateSubtitle:542` |
| `Elements/Elements.New.cs` / `Elements.cs` / `Elements.Template.cs` / `Factories*.cs` / `ElementSetExtensions.cs`（改） | 两个记录翻正 + `Frame(Type?, object?)` 重载 + `Set(Action<Grid>)`（`:348`） | 见 §24.2、§24.3 |
| `Internal/NavIdentity.cs` / `Internal/Reconciler.cs`（改） | 身份换算与"占位块不许再走 setter"（`Reconciler.cs:161`） | 后者是真机抓出来的库级 bug，见 §24.10 |
| `UwpApp/FrameNavProbePage.cs` / `FrameInteropLabPage.cs` + `diag-frame-nav.ps1` / `diag-frame-interop.ps1`（新） | 两族真机量具 | 见 §24.10 |
| `tests/Reactor.Core.Tests/{TitleBarFamilyTests,FrameNavigationGuardTests,FrameWiringContractTests,XamlInteropContractTests}.cs`（新，注册在 `Program.cs:87/91/95/98`） | 四族哨兵 | 无头 2325 → **2457**（+132） |

### 24.2 成员面现读订正——官方那两个记录体到底有多少个名字

这一小节的每个数都是本轮用带边界的 extractor 现读的（记录声明行 → 首个顶格 `}`），
不是沿用 `official-parity` 里的旧账。

| 记录 | 官方 | 我们（本批之后） | 差 |
| --- | --- | --- | --- |
| `NavigationViewElement` | `Element.cs:4966-5106`：形参 2（`NavigationViewItemData[] MenuItems`、`Element? Content = null`）+ 属性 **33** | `Elements.New.cs:263-665`：形参 2 + 属性 **36** | **缺 0**；我们多 3 条：`OnItemInvokedIndex`、`SelectedIndex`、`OnSelectedIndexChanged` |
| `TitleBarElement` | `:5117` 起：形参 1（`string Title`）+ 属性 **13** = 14 名 | `Elements.cs:343-367`：12 名**全在形参表里**（属性 0） | 少 2：`AutoRefreshDragRegions`、`SuppressIcon`(+`.NoIcon()`)，两条都是**刻意不声明**，由 `TitleBarFamilyTests` 钉住 |

三条必须一起读的订正：

1. **`official-parity` 那条"官方 34 个成员 / 我们同名 18"的总数不复现**。本轮重跑 extractor
   发现旧那版按固定行尾切的窗口会漏掉数组型成员（`{ get; init; } = []` 那一类），总数虚高；
   但**"缺 16 → 缺 0"这个结论复现**，所以那条欠账是真清掉的，不是账算错了显得清掉。
2. **我们多的那 3 条不是"对齐"**。官方同名的 `SelectedIndex` / `OnSelectedIndexChanged`
   属于 `TabViewElement`（`:5362-5363`），不在导航栏这段记录里；`OnItemInvokedIndex` 是我们
   为了不让"按下标"这条老通道变成破坏性改动而另开的一条。名字比官方多是**超集**，
   不能报成"这一族已 1:1"。
3. **四条破坏性签名全部翻正**：`OnItemInvoked` = `Action<string?>`（报身份，设置项报
   `SettingsTag`）；`PaneDisplayMode` / `IsBackButtonVisible` 等四个枚举**删掉自建镜像、
   改用平台类型**（官方属性类型就是同名平台枚举，镜像枚举数值再一致也换不来"编得过"）；
   `Header` = `Element?`（字符串只在工厂 `Factories.HeaderText` 这一处转换）；记录形参顺序
   改成 `(MenuItems, Content)`。默认值全部现读
   `~/.nuget/packages/microsoft.ui.xaml/2.8.7/lib/uap10.0/Microsoft.UI.Xaml.winmd`
   的 `[MUXPropertyDefaultValue]`：`PaneDisplayMode=Auto`、`IsBackButtonVisible=Auto`、
   `IsPaneOpen=true`、`OpenPaneLength=320.0`、`CompactPaneLength=48.0`、
   `CompactModeThresholdWidth=641.0`、`ExpandedModeThresholdWidth=1008.0`
   ——之前这里默认 `Left`，等于把"设置类 App 的标准形态"当成控件的默认形态。

### 24.3 三把尺子 + 无头套件的读数（**本表是重跑，不是沿用**）

§23 之后源码又动过 9 个文件（`Elements.Template.cs` 04:30、`Factories.Template.cs` 04:34、
`ElementExtensions.Frame.cs` 04:35、`XamlInterop.cs` 05:17、`Handlers.XamlInterop.cs` 05:44 等），
所以三把尺子全部在 06:31–06:41 重跑一遍。重跑结果与 03:52 那次一字不差，这条本身也是证据：
那 9 处改动没有一条动到公开面。

| 尺子 | §23 基线 | 本批（现读） | 差 |
| --- | --- | --- | --- |
| api_gap 工厂面 官方独有 | 31 | **31** | 0 |
| api_gap 修饰符面 官方独有 | 266 | **234** | **−32** |
| api_gap 钩子面 官方独有 | 32（我们 27） | **32**（我们 27） | 0 |
| api_gap 元素面 / 主题面 | 26 / 0 | **26 / 0** | 0（这一格是假的，见 §24.5） |
| api_gap 五面名义缺口合计 | 355 | **323** | **−32** |
| 修饰符缺口三档 | 未单独签到文档 | 只缺 fluent（已有同名成员）**50** / 已有 `onX` 工厂回调 **22** / 真缺 **163** | 只给现值 |
| 探针 real 桶 | 34 点 / 29 名 | **32 点 / 27 名** | **−2 / −2** |
| 探针 去重错误 / 独立卡点 | 491 / 462 | **489 / 460** | −2 / −2 |
| 探针 分桶覆盖「名字 × 位置」 | 413（四桶调用点相加；名字数 §23 未签，本轮按 129 相加） | **411**（名字 **127**） | −2 |
| 探针 吞报（声明级 / body 级） | 416 / 64 | **416 / 62** | 0 / **−2** |
| 探针 CS1061 / CS0117 / CS0246 / CS0234 | 7 / 11 / 142 / 271 | **5 / 11 / 142 / 271** | **−2** / 0 / 0 / 0 |
| 探针 编译零错误的文件 / 真缺口独占文件 | 214 / 7 | **214 / 7** | 0 / 0 |
| 无头套件 | 2325 | **2457 通过 / 0 失败** | +132 |
| `port_diff.sh` | 55 / 41 / 14 / 0 | **55 / 41 / 14 / 0** | 0（新那 11 个文件是**语义搬运**，不是逐行搬运，配对表里 `Hosting/` 一条都没有） |
| 真机 `diag-frame-nav.ps1` | 无（本批新量具） | **11 条红线全 PASS，退出码 0** | — |
| 真机 `diag-frame-interop.ps1` | 无（本批新量具） | **12 条红线全 PASS，退出码 0**（58 行证据 / 6 阶段） | — |

**那 −2 的等式只有一条来源，而且对得上名字。** 基线 7 条 CS1061 的组成是现读的
（`/tmp/probe-full4/err.txt`）：5 条 `ReactorWindow`（`BeginDragMove` / `CenterOnScreen` /
`SetOpacity` / `State` / `TaskbarItem`，W2.1 那一族原地保错，本批一条没动）
+ `NavigationViewElement.WithNavigation` + `TitleBarElement.WithNavigation`。
本批后 5 条一字未动、那 2 条消失（`/tmp/probe_w3final/err.txt` 里已经
没有 `FrameElement` / `NavigationViewElement` / `TitleBarElement` 的任何成员级报错）。
⇒ 去重 −2、卡点 −2、分桶 −2、body 级吞报 −2 **全是同两条诊断**，不是四个独立事件。

**清单过期这一条又被破了一次（坑 9 第二副面孔）。** HEAD 签进的 `docs/parity/gap/our_hook.txt`
是 26 行、缺 `UseWindow`，而 §23 打印的读数是"我们 27 / 缺 32"——说明 W2.1 那批改了源码
没把 `--lists` 的输出同批提交。所以本轮按"HEAD 清单"比出来的五面缺口是 356（不是 §23 的 355），
差的那 1 就是这条过期账。本批已经把清单与源码同批重跑，两边现在一致（323）。

### 24.4 名义 −32 只换探针 −2：32 个名字逐条点名 + 语料命中率

清掉的 32 个名字全部在修饰符面（`comm` HEAD 清单与工作树清单，新增 0 条，自造 0 条）：

```
AlwaysShowHeader AutoSuggestBox BackButtonEnabled BackButtonVisible CompactModeThresholdWidth
CompactPaneLength Content ContentOverlay ExpandedModeThresholdWidth FooterMenuItems HeightOption
Icon IsPaneOpen Navigated Navigating NavigationFailed OpenPaneLength OverflowLabelMode
PaneCustomContent PaneDisplayMode PaneFooter PaneHeader PaneTitle PaneToggleButtonVisible
PaneVisible PreferredTheme RightHeader SelectionFollowsFocus ShoulderNavigation Tall
TitleBarAutoPadding WithNavigation
```

归属：导航族 22 条、顶栏族 10 条、Frame 族 3 条，三条跨族同名（`Content` / `Icon` / `WithNavigation`）
⇒ 唯一名字 32 个。

**为什么探针只动 2 点。** 探针数的是"官方语料的某个调用点编不编得过"，而语料用不用
fluent 形态是另一回事。现读官方 `samples/`（354 个 `.cs`）里 `\.名字\(` 的出现次数：

| 形态 | 名字与次数 |
| --- | --- |
| 以 fluent 被调用（`X(`） | `WithNavigation` **3**、`Navigated` 3、`Navigating` 3、`NavigationFailed` 4 |
| fluent **0 次**，只以属性初始化器 `X =` 出现 | `Content`（字面 87 / 初始化器 21）、`Icon`（62 / 12）、`PaneDisplayMode`（5 / 5）、`PaneTitle`（3 / 3）、`IsPaneOpen`（4 / 2）、`PreferredTheme`（1 / 1）、`AutoSuggestBox`（16 / 0）、`RightHeader`（7 / 0） |
| 两个形态都 0 次 | 其余 20 个名字（`OverflowLabelMode` / `ShoulderNavigation` / `ContentOverlay` / `SelectionFollowsFocus` / `CompactPaneLength` / `OpenPaneLength` / `HeightOption` / `Tall` / `FooterMenuItems` / `PaneHeader` / `PaneFooter` / `PaneCustomContent` / `PaneVisible` / `PaneToggleButtonVisible` / `BackButtonEnabled` / `BackButtonVisible` / `AlwaysShowHeader` / `TitleBarAutoPadding` / `CompactModeThresholdWidth` / `ExpandedModeThresholdWidth`） |

⇒ **只有 `WithNavigation` 那 2 点在探针的分辨率里**（其余 30 条语料根本不那么写）。
属性初始化器那一族卡的码本来也不是 CS1061，而是 CS0117/CS1503——本批 CS0117 一条没动，
因为那 8 个名字里没有一个的初始化器位置落在"补了它就从报错变不报错"的文件上。
两把尺子量的仍是两件事（§21 那条老结论的第三次复现），差别是这次差值大到值得单独记账。

反向嵌入一族另有一条：**`XamlPageElement` 在语料里字面出现 0 次，`XamlHostElement` 出现 1 次且是注释**
⇒ W3.3 这一整族对探针的贡献结构上是 0，无论做多少。这类"官方还没用到"的族只能由哨兵 + 真机量具验收，
以后读到"探针没动"别把它读成回归。

### 24.5 尺子的第三条盲：元素面对 `Hosting/` 两个方向都看不见

本批新增了 `XamlPageElement` / `XamlHostElement` 两个**元素类型**，元素面读数 26 → 26 一字未动。
原因不是清单过期：`api_gap.sh` 的元素面只扫 `Elements/*.cs` 与 `Core/*.cs`，官方侧同样只扫它自己的
`Element.cs` 那一族，**两侧的 `Hosting/` 都不在 glob 里**。这是"边界 4（每一面都写死从哪个目录抽）"
的第二例——第一批踩的是 `Hooks/` 目录（补了钩子、名义缺口纹丝不动），这次是 `Hosting/`，
而且比那次更糟：**两侧对称失明**，所以连"官方独有"这个数都不会变，看着像"这一族官方也没有"。
本批的选择是不改尺子（改一侧就得不改另一侧，否则缺口会假降），把这一族**明确排除在名义尺子之外**，
验收只认 §24.6 的三臂对照与 §24.10 的真机红线。

### 24.6 尺子的第四条盲：链式调用上游一崩，整条链的成员缺口集体隐身

这一条是本轮为"Frame 的 3 条 fluent 补了、探针一个点没动"找到的机理，**结论比原来那条
"吞报"更硬**：不是那一组文件被别的声明级错吞了才算瞎，即便把语料缩到只剩两个文件、
方法体全绑定了，链式调用的上游一崩，下游三条成员缺口仍然一条不报。

三臂对照（同一份探针工程，只换 `ProjectReference`；库副本 `git archive HEAD` 建 HEAD 那份，
"工作树−fluent"那份是工作树整份拷贝后删掉 `ElementExtensions.Frame.cs`）：

| 臂 | 库 | 语料清单 | 错误数 | 与 Frame 族有关的那几条 |
| --- | --- | --- | --- | --- |
| A | HEAD（= §22.9 那次提交，早于 W2.1 与 W3） | `FrameNavigationPage.cs` + `FrameSamplePages.cs` | 2 | 一条 body 级都没有 |
| A′ | HEAD | 上面 + `SamplePageHost.cs` | 1 | 一条 body 级都没有 |
| A″ | HEAD | `FrameNavigationPage.cs` + `SamplePageHost.cs`（**去掉带 CS0246 的那个文件**） | **11** | `Frame(target)` 的 **CS1503**@64，`.Navigating/.Navigated/.NavigationFailed` **一条不报** |
| C | 工作树 − `ElementExtensions.Frame.cs` | 同 A″ | 11 | CS1503 没了（`Frame(Type?, object?))` 已补）；**`FrameElement.Navigating` CS1061@65 冒出来一条**，`.Navigated` / `.NavigationFailed` 仍不报 |
| B | 工作树（本批） | 同 A″ | **10** | 两条都没了 |

四条结论，按可信度排：

1. **声明级吞报的正反对照拿到了**（A/A′ vs A″）：同一组语料，只把带 CS0246
   （`class FrameSampleCodeOnlyPage : Page`，基类列表上的未解析名）那一个文件撤掉，
   body 层错误从 **0 条变 9 条**。§23.2 那个"吞报审计"从此有了对照样本，不再只是单侧计数。
2. **链式调用的级联抑制是新的、独立的第二条盲**（A″ vs C）：A″ 里 `Frame(target)` 实参绑不上
   ⇒ 接收者类型是错误类型 ⇒ 挂在它后面的三个扩展方法**一条都不检查**。所以"HEAD 那臂 11 条错里
   0 条与 Frame 有关"**不能读成"Frame 族不缺"**，只能读成"探针在这一族上结构性失明"。
3. **一条链上三个缺口只算 1 点**（C 臂）：三个 fluent 全缺，也只报 `.Navigating` 一条，
   `.Navigated` / `.NavigationFailed` 被同一个机制吞掉。⇒ "一个名字对应一个调用点"这条换算
   在 fluent 链上**天然不成立**。以后按探针点数估 fluent 一族的工作量会系统性低估。
4. **本批这 4 个名字（1 条工厂重载 + 3 条 fluent）在这个臂上确实值 1 点**（11 → 10），
   而全量语料上它是 **0 点**——因为 `ReactorGallery` 那一组里 `FrameSamplePages.cs` 的 CS0246
   始终在（那条要等官方那个纯代码 `Page` 子类可解析才消，而"让纯代码页可解析"我们和官方
   都**决定不做**，见 §24.7）。两条读数不矛盾，是两个粒度。

复现配方（`%TEMP%\framecheck`，三条坑都是本轮现踩的）：

```bash
git archive HEAD Reactor.uwp | tar -x -C /tmp/headlib        # HEAD 库
tar -cf - -C "$ROOT" --exclude=bin --exclude=obj Reactor.uwp | tar -x -C /tmp/nofluent
rm /tmp/nofluent/Reactor.uwp/Elements/ElementExtensions.Frame.cs
# 探针工程复刻一份，ProjectReference 与 MigrationBridge/Usings.cs 两处一起指过去
# 探针工程复刻一份（Probe.csproj 拷到 %TEMP%\framecheck），把 ProjectReference 与
# MigrationBridge/Usings.cs 那**两行整行**换成目标库副本的路径（正斜杠；别用带反斜杠的
# awk/sed 正则，会报 \R 转义警告并把路径改坏）
rm -rf obj bin && dotnet restore --source /c/Users/gold/.nuget/packages   # 换引用**必须**重跑
dotnet build -c Release --no-restore -t:Rebuild -v:m \
  -p:OfficialRoot="D:/fluentapps/repos/test/microsoft-ui-reactor/samples" \
  -p:ProbeManifest="<清单的 Windows 绝对路径>"
```

- 换引用后 `dotnet restore` 会说"所有项目均是最新的"而**没重算 assets**——必须 `rm -rf obj bin`
  再 restore，否则绑的还是旧包，报错形状与真失败一模一样（§24.11 那条 Template 的 CS1503 同源）。
- 只改 `-p:ProbeManifest` 不触发重编，必须 `-t:Rebuild`，否则给出"0 错误"的假绿灯。
- 清单里写的文件不存在时探针工程会直接 `Error`，这条是好的（"没编"与"全绿"同形那坑的兜底）。
- MSBuild 会把每条诊断打两遍，按 `uniq -c` 读数时记得除二。
- 中间产物：`/tmp/framecheck/arms/{headlib,nofluent,working}.decisive`、
  `/tmp/framecheck/arms/headlib.{one,two,three}`；本轮全部落盘（第 16 条坑"变异不落盘"）。

### 24.7 Frame / 页面族的平台事实（F1–F9）

编号与 `Hosting/FrameNavigation.cs` 的类注释一致，每条都能指到一次现读：

| 编号 | 事实 | 证据 |
| --- | --- | --- |
| F1 | `Frame.Navigate(纯代码 Page)` **进程终结在 0xc0000005**：托管异常抓不到、`NavigationFailed` 不响、崩在 `Navigating` 已响之后 | `frame-nav-probe.ndjson`，故障模块 `coreclr.dll`、偏移两次一致（0x3596cf） |
| F2 | 投影类型自带 `WinRT.WindowsRuntimeTypeAttribute`，应用里声明的 `Page` 子类不带；**但 `IsDefined(…, inherit: true)` 在纯代码子类上照样是 false**（特性自己声明了 `Inherited = false`，ilspycmd 现读 `WinRT.Runtime.dll` 10.0.26100.57） | 无头哨兵 `FrameNavigationGuardTests` + 真机 R3/R4 两列 |
| F3 | 我们的 `UwpApp.App` 实现了 `IXamlMetadataProvider`，而 `GetXamlType(typeof(Page))` 返回 **null**，`GetXamlType(MUX NavigationView)` 返回非 null | 真机 R1c；所以判据①必须排在判据②前面 |
| F4 | `Frame.Navigate` 有 `(Type)` / `(Type, Object)` / `(Type, Object, NavigationTransitionInfo)` **三个**重载 | 真机 `api_shape` 行 |
| F5 | `Navigating` 的 `Cancel` 可写（`NavigatingCancelEventArgs = Cancel/w, …`） | 同上 |
| F6 | 能解析但不是 `Page`（`Border`）：`Navigating` 先响，随后一发 `NullReferenceException 0x80004003` **直接从 `Navigate` 里抛出**，`NavigationFailed` 不响 | 真机；⇒ 那条宽捕获在 UWP 不是"合理"，是唯一能把失败变成可诊断信息的路 |
| F7 | `Navigate(typeof(Page), null)` 之后从 `Navigated` 读到的 `Parameter` 仍是 `null` | 真机 `evt` 行 |
| **F8** | UWP 的 `Frame` **没有 `NavigationStarting` 事件**：真机读到的事件名单是 `Navigated, Navigating, NavigationFailed, NavigationStopped, …`，编译期那条 CS1061 是同一件事的第二份证据。官方订的三条正好全在，所以这一族能同形 | `frame-nav-probe.ndjson` 的 `api_shape` 行 + `UwpApp/FrameNavProbePage.cs:217` |
| **F9** | **只写 `Frame.SourcePageType` 依赖属性不产生导航**：写之前 `backStack=2 canGoBack=true`，赋值返回正常，写之后仍 `backStack=2`，**事件一行都没多**（seq 28 → 30 → 31） | `frame-nav-probe.ndjson`；红线 R7 |

F9 直接决定形状：官方把 `SourcePageType` 做成 **mount-only**（`Element.cs:7487-7493`，
导航写在 `AfterChildrenMount` 里，因为属性赋值发生在事件订阅之前），我们照搬；
官方画廊重新导航靠 `.WithKey($"frame-{navTick}")` 换键重挂（`FrameNavigationPage.cs:61-68`），
不是靠再写一次 DP。

### 24.8 `XamlInterop.Register` 为什么不出——两层理由，都是现读的

官方那份 `Hosting/XamlInterop.cs` 里除了两个记录，还有 `XamlInterop.Register(reconciler)`
（`:110-163`，把反向嵌入的工厂注册进协调器）。我们没有声明它，原因不是"没排上"：

1. **形参类型接不上**。官方形参是 public 的 `Reactor`；我们那侧是
   `internal sealed class Reconciler`（`Internal/Reconciler.cs:29`），
   于是一个 public 静态方法的公开签名里出现 internal 类型 = **CS0059**，编译期就拒绝。
2. **调用点那侧也没有口子**。官方三处调用点写成
   `configure: host => XamlInterop.Register(host.Reactor)`
   （`ReactorGallery/Program.cs:25`、`ReactorCharting.Gallery/Program.cs:19`、
   `GallerySelfTestRunner.cs:40`，另 `monaco-editor/App.cs:41` 注释里也这么用），
   而我们的 `ReactorApp.Run<TRoot>` **没有 `configure:` 形参**
   （`Hosting/ReactorApp.cs:56-59`、`:76-77`）。要接就得先加这个入口——**记进 §24.11 的没修清单**。

替代方案是存在的（handler 里认得这两个记录类型即可分发），本批就是这么做的，
所以 `XamlHostElement` 的反向嵌入在真机上是**跑通的**（§24.10 R8/R10/R12），
只是走的路不是官方那条扩展点。这条差异要在别人想"照官方代码接 Register"之前说清，
否则他会先撞 CS0059。

### 24.9 顶栏族：UWP 没有承载者，所以尺寸与显隐规则逐条抄官方控件

`Microsoft.UI.Xaml.Controls.TitleBar` 是 MUX 3.x 的类型，UWP 面（含 2.8.7）没有它。
这一族按"复刻行为"处置，每一处常数都有出处：

- 列序：官方 `TitleBar.xaml`；
- 尺寸：`TitleBar_themeresources.xaml:77-99` —— 紧凑高 **32**、展开高 **48**、
  最小拖拽区宽 **48**，按钮宽 40 + `Margin 2` + `FontSize 16`，图标 16×16 + `Margin 0,0,16,0`，
  标题 `Margin 0,0,8,0` 用 `CaptionTextBlockStyle`，副标题 `Margin 0,0,16,0`；
- 字形：返回 `\uE72B`、汉堡 `\uE700`；
- 显隐规则：`TitleBar.cpp` 的 `UpdateTitle:483` / `UpdateSubtitle:542` /
  `UpdateBackButton:389` / `UpdatePaneToggleButton:411` / `UpdateHeight:437`
  —— **三个内容槽全空 = 32，任一有内容 = 48**；
- 拖拽区做成 `Canvas.SetZIndex(strip, -1)` 的最底层兄弟 `Border`，而不是叠在内容上，
  否则会把标题整块吃掉。

接不上的一部分：`HeightOption` 只接一半——`CoreApplicationViewTitleBar.Height` 是只读，
写它 CS0200（实测），所以 `Tall` 那档只能表达成"我们自己那 48/32 的选择"，改不动系统的标题栏高度。
`PreferredTheme` 的落点是近似的：走 `ReactorApplication.ApplyCaptionColors(bool dark)`
（`:394`）+ `CaptionIsDark`，多顶栏共存时"最后声明者赢、它走了下一个接手"这套簿记照
官方 `ReactorWindow.cs:2030-2062` 搬。`Set(...)` 的形参类型跟着换成 `Action<Grid>`
（`Elements/ElementSetExtensions.cs:348`），因为承载者就不是同一个类型。

**这一族的运行期账没平**：拖拽区能不能拖、返回/汉堡按钮点击的"手感"与命中区，要真人用手验，
脚本读不到（§24.12）。静态面与挂载面是绿的，运行期只验到"挂得对、宽度按规则换了"。

### 24.10 两族真机取证

`diag-frame-nav.ps1`（闸门 + F1–F9，11 条红线，本轮重跑，日志 `%TEMP%\diag-nav-final.txt`）：

```
闸门本体在真机可问 / R1a 投影基类 Page 放行 / R1b 纯代码子类拒绝 / R1c 解析器那臂是活代码
R2 无回调那发按预期致命（F1）  R3 inherit:true 同样查不到  R4 手动扫链与 IsDefined 两列不同值
R5 每次导航到同一 Page 都响一次  R6 死的那一发是 NoParameterlessCtorPage
R7 赋 SourcePageType 不产生导航（F9）  R8 全程 NavigationFailed 一行没有
```

`diag-frame-interop.ps1`（三条路 + 四臂拒绝，12 条红线，本轮重跑，日志 `%TEMP%\diag-interop-final.txt`；
`frame-interop.ndjson` 58 行 / 6 阶段）：

| 红线 | 判据 | 现读 |
| --- | --- | --- |
| R1 | 跑完整轮且进程活着（三发"解析不了"全拦在 `Navigate` 之前） | PASS |
| R2 | `Frame(纯代码页)` + 给了回调 → 拒绝进回调 | `refused.callback=1` |
| R3 | 没给回调那发降级成**可见占位块** | 末帧 `placeholders=2` |
| R4 | Frame 名单：命名三只 + 宿主根一只 + 未命名恰好一只 | 判据从"数总数"改过来的（宿主根 = `ReactorHost.Root`，`Window.Current.Content`） |
| R5 | 内容那条路导航成功且有事件 | `content.navigated=3 content.navigating=3` |
| R6 | `SourcePageType` 那条路把页挂上 | `pagetype.navigated=1` |
| R7 | 换 `TypeKey` 触发重建 | `Factory=host-slider:2` |
| R8 | 每轮都跑 Updater | `Updater=host-slider:6` |
| R9 | 换内容文案**不换控件实例** | `frame-content:同实例x6` |
| R10 | 换 `Parameter` 触发**再导航** | 未命名那只 `back` 走到 1（读数分布 `back=0`×27 / `1`×2 / `2`×1 / `3`×1） |
| R11 | `probe_done` 汇总里 `frame-content` 记同实例 | PASS |
| R12 | 重导航后页面实例**真的**换了，且没被托管壳回收骗出来 | `sameRef=True`×23 / `False`×7，未命名那只读到 False |

三条"量具自己歪过"的账，都改在量具上、不改在结论上：

1. **R10 头一版是空转**：`pageParameter` 在页面上算出来了却没交进 `XamlPageElement`，
   于是"库没重导航"这个结论根本无从谈起。参数交进去之后这一族才第一次被真跑过。
2. **树里是 5 只 Frame 不是 4 只**：`ReactorHost.Root` 本身就是 `public Frame`，
   任何扫树都会多一只。判据因此从"数总数"改成"按名单数"。
3. **`Frame.Content` 的实例号会骗人**：阶段 3 里 ①②⑤ 三只的 Page 实例号一起变了，
   而库的 trace 那一刻一次导航都没调。根因是 CsWinRT 投影壳——`Content` 声明是 `object`，
   没人强引用就可能被回收，再取就是另一个壳、另一个号。所以现在把读到的内容强引用存住，
   并加 `sameRef` / `equals` 两列，两个都 false 才算真换了页（R12 就是钉这一列的）。
   **"控件复用还是重建"这一族要证的正是实例，拿一个可回收的号当身份，判据就是假的。**

顺带一条库级 bug，是这一族真机跑出来的：占位块（构建失败降级的 `Border`）也会被走 setter，
于是对着一只 `Border` cast `Frame` 直接炸。修在 `Internal/Reconciler.cs:161`
（`if (!IsBuildFailure(native))`，判定函数在 `:995`），R3 那条红线就是它现在的凭证——
④ 那发拒绝的 `.Set` 在身份表里一次都没出现，说明修复生效。

### 24.11 明说没修 / 做不到

- **`ErrorBoundaryElement` 没有**（官方 `Element.cs:1553`，实现在
  `Reconciler.Mount.cs:796-820` 的 `_errorBoundaryNodes` 那一套）。**代价是实打实的**：
  我们的 `Build` 宽捕获比官方宽——**任何**构建异常都降级成占位块，而官方只在有边界的地方兜住。
  官方语料里 `ErrorBoundary` 出现 0 次，所以这条不显形，但行为差是真的。
- **`XamlInterop.Register` 不声明**，因而官方那三处 `configure:` 调用点搬过来编不过
  （两层理由见 §24.8）。要接先给 `ReactorApp.Run<TRoot>` 加 `configure:` 入口。
- **回退栈会随 `Parameter` 变化增长，且没有清栈口子**（阶段 4 起一路 0→1→2→3）。
  官方同样没有 `ClearBackStack` 那一档，所以这条算**同源限制**不算欠账，但别把它读成"我们独有"。
- **顶栏那一族的运行期手感未验**：拖拽区、返回键、汉堡键的点击与命中区要真人（§24.12）。
- **菜单族仍是整表重建**，没有官方 `ReconcileMenuItems` 那套"先比结构、再按 tag 复用容器"
  （官方 `:312-355`）；可见后果是展开状态与动画归零，`official-parity` 第 1 条欠账原样留着。
- **CS1501 / CS0308 各 1 条未动**（本轮前后都是 1）。
- **W2.1 那 5 条 `ReactorWindow` 的 CS1061 与 `WindowSpec` 那 26 名一条没动**，
  窗口面仍是"能接 CoreWindow 的接，不能接的原地保错"。
- **打包示例的代价要说透**：本批跟着 retyped **四个**示例文件，全部是"删掉自建枚举镜像"逼出来的
  （`NavPaneDisplayMode` / `NavBackButtonVisible` → 平台枚举）：
  `samples/Reactor.Gallery/Gallery/Samples/NavigationViewBasic.cs`、`Pages/ListsPage.cs`、
  `SampleShell.cs`、`samples/Reactor.Template/MainPage.cs`；另加 `NavigationViewBasic.cs`
  里那段"面板开合刻意非受控"的说明改写成"有回执通道了、本页仍刻意不管"。
  **形参顺序那条翻转对仓库内一个调用点都没影响**，这一点是现读的：全仓 6 处 `NavigationView(`
  里，`TestShell.cs:117`、`SampleShell.cs:171`、`MainPage.cs:253`、`ListsPage.cs:105`、
  `NavigationViewBasic.cs:55`、`BlankTemplateApp.cs:260` 全走具名实参，
  `ElementGallery.cs:317` 走的是 `(Element? content, params NavigationViewItemData[])`
  那一头（`Factories.New.cs:210`），位置参数根本没被用到——所以破坏性只对外面的消费方生效。
  `Template/MainPage.cs` 按**已发布的 alpha.11** 编译时必报 2 条 `CS1503`
  （`:260` 参数 3、`:266` 参数 7）——包里还是镜像枚举，示例已经换成平台枚举，
  所以**这一族的调用点 retyped 与下一个包发布是耦合的**。引本工程库（工作树）编译
  则 **0 警告 0 错误**，Gallery 同样 0W/0E。这不是没验，是这条改动本身把"示例"与"发包"耦合起来了。

隔离编译配方本轮补的三条（`docs/official-parity.md:1007` 那句得跟着改）：

1. **必须 `-p:Platform=x64`**，否则 `error MSB3779：Microsoft.VCLibs, Version=14.0 不支持 Any CPU`；
2. **换 `ProjectReference` 之后必须 `rm -rf obj bin` 再离线 `dotnet restore --source /c/Users/gold/.nuget/packages`**，
   否则旧包还在绑，报错形状与真失败一模一样；
3. 整行替换路径，别用带反斜杠的 `awk`/`sed` 正则（`\R` 转义会把路径改坏）。
   两条红线照旧：`-p:AppxPackageSigningEnabled=False -p:GenerateTemporaryStoreCertificate=False -p:AppxBundle=Never`，
   全程 `--no-restore`，**不原地构建 `samples/`**。

### 24.12 验证边界——哪些只能真人做

① 顶栏拖拽区与两个按钮的手感（要真的拖、真的点）；② 主题 / 高对比度 / 减少动效三种翻转
（要改系统设置，那是本机的可用性，脚本不碰，§22.9 同账）；③ 多屏与逐轴 DPI（本机一块屏）；
④ `NavigationView` 面板的轻扫关闭与宽度自适应换形态（要拖窗口边界，脚本能改尺寸但读不到动画观感）；
⑤ 打包示例的真机运行——本批只做到隔离编译 0W/0E，没在设备上跑过 Gallery/Template。

⇒ 这一批的判据链是：**名字对上（api_gap）→ 调用点编得过（探针）→ 形状与顺序钉住（无头哨兵 2457）
→ 平台真的动了（两台真机量具 11 + 12 条红线）**。四档里缺任何一档都不许说"对齐了"；
本批这四档齐的那几族是导航族、Frame/页面族，顶栏族缺第四档的手感那一半，
反向嵌入族则名义尺子根本看不见（§24.5），它的凭证只有真机那三条红线。

---

## 25. 命令宿主一族（`CommandHost`）：四档齐全（2026-10-21 三档 / 2026-10-22 第四档），外加两条库级契约当场把新代码拦下

口径还是那句「能接 CoreWindow 的接，不能接的就原地保错」。这一族判下来**全程能接**：
UWP 面上 `UIElement.KeyboardAccelerators`、`KeyboardAccelerator.Invoked`、
`FocusManager.GetFocusedElement()`（无门槛）与 `(XamlRoot)` 重载（`18362`）、
`UIElement.KeyboardAcceleratorPlacementMode`（`17134`）、`VisualTreeHelper.GetParent`
一条不缺（全部现读投影 `Microsoft.Windows.UI.Xaml.dll`，SDK ref `10.0.26100.57`）。
所以按"逐条对齐官方行为"做，没有一条原地保错。

### 25.1 落了什么

| 文件 | 内容 | 与官方的形状差（现读官方同一处） |
| --- | --- | --- |
| `Elements/Elements.Menus.cs`（改） | `public sealed record CommandHostElement(Command[] Commands, Element Child) : Element;`（`:281`） | 官方 `Core/Element.cs:2882` 逐字同形，唯一偏离是 **`sealed`**（本库元素记录一律 sealed；只影响"能不能派生"，不影响任何调用点形状） |
| `Elements/Factories.Menus.cs`（改） | `CommandHost(Command[] commands, Element child)`（`:222`） | 官方 `Elements/Dsl.cs:1248` 同序同名（官方那两条形参写作 `Core.Command[]` / `Core.Element`，哨兵比对时剥前缀）。**不加 `params` 重载**：官方调用点是集合表达式 `CommandHost([save, undo, redo], …)`（`samples/CommandingDemo/App.cs:249`） |
| `Internal/Handlers.Commanding.cs`（新） | `CommandHostHandler : ElementHandler<CommandHostElement, Grid>`：宿主 `Grid` + 一棵子树 + 把快捷键圈在子树里 | 官方是 `IDecoratorElementHandler`（`Core/V1Protocol/Handlers/CompositeHandlers.cs:22-35`）+ `CompositeLifecycle.cs:13-22`。本框架里"给一棵子树套一层真控件"只有 handler 做得到，落点同形 |
| `Internal/ElementHandler.cs`（改） | `Register<CommandHostElement, CommandHostHandler>()`（`:365`） | 注册之前 `CommandHost(...)` 是"编得过、一渲染就 `NotSupportedException`"的空壳 |
| `tests/Reactor.Core.Tests/CommandHostContractTests.cs`（新，注册在 `Program.cs:103`） | 39 项：声明面 4 + **官方侧自校准 5** + 接线面 21 + 变异自证 9 | 无头 2457 → **2496** |
| `docs/parity/gap/our_elem.txt` / `our_fac.txt`（改） | 各进一个名字（`CommandHostElement` / `CommandHost`） | 与源码同批提交（坑 22：清单没同批 ⇒ `HEAD` 基线是假的） |

### 25.2 接线面对应的九条，逐条有官方行号

| 我们的写法 | 官方出处 | 这条在防什么 |
| --- | --- | --- |
| 宿主 `new Grid()`，子树走 `BuildChildren` / `PatchPanelChildren`，并报 `ChildrenOf` + `PanelOf` | `CompositeLifecycle.cs:13-22` | 自己往 `Children` 塞原生控件 = 绕过钩子、事件与递归卸载 |
| `KeyboardAcceleratorPlacementMode.Hidden` **只在 `wanted.Count > 0` 时写** | `:959-960` | 无条件写 → 命令清空后宿主还压着提示串；完全不写 → 悬停子级任何控件都闪宿主的 `Ctrl+O` |
| `command.Accelerator is not null` 才进清单 | `:964` 那句 `continue` | 给没快捷键的命令各建一条空 `Key` 的快捷键 |
| 原生 `KeyboardAccelerator` 只写 `Key` + `Modifiers` | `:966-969` | 写进 `IsEnabled` 就把"禁用时咽掉事件"改成了"禁用时不响应" |
| 委托里【判作用域 → `e.Handled = true` → 才看 `IsEnabled`】 | `:976-984` | 次序错一头，要么越界咽事件、要么禁用命令不咽 |
| 焦点取不到 = "不在" | `:977` | 焦点丢失时宿主里每条快捷键都能打 |
| 沿视觉树上溯，`ReferenceEquals` 先比（宿主自己算在内） | `:991-999` | 漏"焦点就是宿主"那一支会把合法触发判成越界 |
| `Unmount` 里逐条 `-= 同一份` 委托再摘表 | 官方 clear-and-re-add 的代价由框架自己吃，我们没有那张表 | 不解绑、不摘表 = 旧委托钉在旧快捷键上 |
| 定义逐条相同 → 复用原生对象、**只换槽里的 `Command`** | 官方无此优化（每轮重建） | 与 `InputApplier` 同一机制；委托读槽不读捕获的局部变量，否则"第一轮有效、之后没反应" |

三条**刻意偏离**，全部写在 `CommandHostElement` 的 remarks 里并由哨兵钉住：

1. **不照抄官方 `:974-975`（拿不到 `XamlRoot` 就 `return`）**。UWP 的根视觉树不保证有
   `XamlRoot`（那是 `18362` 才有的属性），照抄那一支 = 快捷键在真机上静默全灭。
   这里改成"有根读根、无根退窗口级读数"，两条读数都在，并有一条变异判据专门防有人
   "修成和官方逐字一样"。**这条偏离守的是本库现读出来的平台事实，不是偏好。**
2. **不用平台的 `KeyboardAccelerator.ScopeOwner`**（投影里无版本门槛、基线就有）。它能让框架
   自己判作用域，但那条路上不会有人置 `Handled = false`，官方用注释专门写下来的
   "越界时让链上别处继续处理"这半截语义就没了。两平台行为差异只能真机量（见 §25.6.1 步 3/7：
   实测"不咽"在 UWP 上确实放行给链上下一位，所以这一条偏离是有据的，不是猜的）。
3. 记录 `sealed`（官方不是）。

### 25.3 哨兵这次多了一层"判据先在官方文本上跑一遍"

`CommandHostContractTests` 第二节是**自校准**：次序、条件写 `Hidden`、`continue` 三条判据
各拿官方原文（`CompositeLifecycle.cs:950-999` 那一段）跑一遍，判据在官方文本上给出
`true` 才允许拿它来量我们。少这一步，"我们的写法过判据"只证明判据和我的代码互相迁就，
不证明它量的是官方。

这一步当场就逼出了一个实现细节：官方那句 `if (commands.Length > 0)` 后头**没有花括号**
（`Hidden` 写在裸单语句 `if` 里），而我们的写在块里。第一版判据按"往前找最近的 `if (`
且在 40 字符内"实现，在我们的块体上直接读不过（块首 `{` 到赋值那一行已经 51 字符）；
换成"先找语句起点，起点到这一行之间有 `if (` 就算条件写；否则起点必须是块首，
再回头看这个块挂在哪个控制语句上"两支都认，才在两侧同时成立。
**没有官方侧那五步，这条会被我改成"只认我们自己的形状"然后报绿。**

### 25.4 三把尺子 + 无头的读数（全部本轮重跑）

| 尺子 | §24 基线 | 本批 | 差 |
| --- | --- | --- | --- |
| api_gap 工厂面 官方独有 | 31 | **30** | −1（`CommandHost`） |
| api_gap 元素面 官方独有 | 26 | **25** | −1（`CommandHostElement`） |
| api_gap 修饰符 / 钩子 / 主题 | 234 / 32 / 0 | **234 / 32 / 0** | 0（这一族没有 fluent） |
| api_gap 五面名义缺口合计 | 323 | **321** | **−2** |
| 探针 real 桶 | 32 点 / 27 名 | **31 点 / 26 名** | **−1 / −1**（`CommandHost` 出列） |
| 探针：零错误文件 / 可搬动 / 脏文件 | 214 / 219 / 140 | **214 / 219 / 140** | 0（`CommandingDemo/App.cs` 还压着 `MenuItems`） |
| 探针：去重错误 / 独立卡点 | 489 / 460 | **488 / 459** | −1 / −1，与 real 桶同一笔 |
| 无头套件 | 2457 | **2499** | +42（一族新哨兵 39 + 第四档逼出来的第廿七道 3，见 §25.6） |
| `port_diff` | 55 / 41 / 14 / 0 | **55 / 41 / 14 / 0** | 0（`Handlers.Commanding.cs` 是语义搬运，配对表里没有它） |

等式两边各 −1 且**互不借账**：api_gap 那 −2 是两个**名字**进了我们的声明清单，
探针那 −1 是 `CommandingDemo/App.cs:249` 那**一个调用点**从 CS0103 转成编得过。
名义面一次补两个名（记录 + 工厂），调用点只有一个 ⇒ 差值本该是 −2 对 −1，实测就是这个数。

### 25.5 两条库级契约当场把新代码拦下——这是"契约有电"的证据，不是插曲

新写的 handler 一次过库编译（Debug/Release 各 0 警告 0 错误）、过探针，却在无头面被
两条**早已存在**的契约打回两处。两处都是真漏，都不是判据太严：

1. `EchoContractTests` 第十二道「没有幂等保护的订阅点必须有人认领」报
   `Internal/Handlers.Commanding.cs` 的 `Invoked` 没人认领。核对之后**代码是对的**
   （`Invoked +=` 只在 `Attach` 里，而进 `Attach` 之前必先 `ClearAccelerators` → 逐条
   `DetachEntry` 真解绑，订的是刚 new 出来的那一只；复用分支根本不进 `Attach`），
   但它跨了方法（`+=` 在 `Attach`、`-=` 在 `DetachEntry`），两种幂等口径都按
   "同一个方法体内"找配对 ⇒ 必须走登记。登记已写进 `SubscribeOnce`，理由与
   `Handlers.Text.cs` 的 `ClickSlot` 那笔同形。
2. `SetContractTests`「每个注册过的元素都有一条 Set」报缺 `CommandHostElement`。
   现读官方：`ElementExtensions.cs` 里 `CommandHostElement` 出现 **0** 次，官方走的是工厂里
   手写的 `V1.RegDecorator<…>.Done`（`Dsl.cs:1251`），与 `XamlPageElement` / `XamlHostElement`
   同一条"不进生成 87 条"的路 ⇒ 归入 `DecoratorSetExempt`，不是补一条 Set。
   本库还多两条硬理由：那块 `Grid` 的 `Children` 归协调器（`Set` 里塞子级会被下一轮
   `PatchPanelChildren` 静默摘掉），`KeyboardAccelerators` 归 `Entries` 表
   （`Set` 里加快捷键会让表与现实脱钩，卸载时没人摘委托）。

> 这两条的存在理由在这一批被实测兑现了：它们扫的是**全树**，所以新文件一进 `Reactor.uwp/`
> 就被纳入视野。如果只跑库编译与探针，这两处会一路带到真机才露出来（前者表现为
> "同一条快捷键按一次执行两遍"，后者表现为凭空多一条官方没有的公开重载）。

### 25.6 第四档已补齐：`CommandHostProbePage` + `diag-command-host.ps1`（2026-10-22）——它当场抓出库里一个真缺陷

**结论先说**：两条只能真机答的前提**都成立**，七步跑完 **19 条红线全绿（退出码 0）**；
量具顺手量出一条静态面永远读不出来的库缺陷——`KeyboardAccelerator(...)` 那条**通用 fluent
路径从不置 `e.Handled`**，而 UWP 在没人置的时候会把同一条组合键往**同一只**原生
`KeyboardAccelerator` **派发两遍**：按一次 Ctrl+S，回调跑两遍。这一条与 CommandHost 无关
（四只宿主全程各只 +1），它红的是本库相对官方**少了**官方那半句。

落地的东西：`UwpApp/CommandHostProbePage.cs`（TestShell 下标 26，七步绑死脚本顺序）+
`diag-command-host.ps1`（四条 diag 脚本里**唯一一条要从外面投键**的：前台化那只框架窗口 +
SendInput，页面写 `ch-request.json`、脚本回 `ch-reply.json`，用握手不用固定 sleep）。

#### 25.6.1 七步读数（`command-host.ndjson`，seq 12/17/23/30/36/42/48）

| 步 | 焦点落在 | 投的键 | 实测增量 | 这一步证的事 | 红线 |
| --- | --- | --- | --- | --- | --- |
| 1 | `a_box`（内层 A，命令启用） | Ctrl+S | `innerA_v1+1` | **前提①成立**：快捷键挂在一裸 `Grid` 上、焦点在它的子树里，UWP 真把 `Invoked` 交回来 ⇒ handler 不是死代码，不必改投 `ScopeOwner` | R2 |
| 2 | `b_box`（内层 B，`CanExecute=false`） | Ctrl+S | `-`（谁都不执行），且 `canary` 全程不涨 | **禁用仍咽掉这一弦**（官方 `:983` 置 `Handled` → `:984` 才看 `IsEnabled` 那道次序在 UWP 上照样成立） | R3 R9 |
| 3 | `outer_box`（只在外层子树里） | Ctrl+S | `outer+1`，内层 0 | 内层判据不成立且**不咽**：链上一位拿到 | R4 |
| 4 | `outside_button`（四只宿主之外） | Ctrl+S | `canary+1`（**修之前这里是 `canary+2`**） | 控制组：键真投进来了、路由到根也没人截 ⇒ 步 1-3 里"兜底没响"才能读成"被咽掉" | R5 R16 |
| 5 | `a_box`（命令换新闭包、定义不变） | Ctrl+S | `innerA_v2+1`，宿主 A 原生对象号 `0x03C353C8` 与步 1 **相同** | **我们那条偏离落地**：定义相同就复用、只换槽（官方每轮 clear+re-add） | R6 R12 R13 |
| 6 | `a_box`（换定义 Ctrl+S→Ctrl+T） | Ctrl+T | `innerA_v3+1`，号换成 `0x02488D05` | 换定义 ⇒ 走拆了重建那一支 | R7 |
| 7 | `a_box`（A 已不声明 Ctrl+S） | Ctrl+S | `outer+1`（`outer` 总 2） | 内层不声明 ⇒ 链按**声明**走，不是按焦点独占 | R8 |

四条量具自检：R0 七发全 `sendInput=4/4`、`cbSize=40`、`lastError=0`、投之前 `foreground=true`；
R1 七步都接到回执 + 进程存活；R11 七步焦点全部落到请求的那个候选（焦点没落位则上面所有结论作废）；
R14 双臂焦点读数全程 `same=True`（库里"根为空退到窗口级"那一支没有分叉）；
R15 四只宿主 `KeyboardAcceleratorPlacementMode` 都读成 `Hidden`（官方 `:959-960` 那句条件写在
UWP 对象上的落点）；R10/R17 兄弟宿主与 `canaryT` 全程 0 次。

#### 25.6.2 那个"响两遍"是怎么定案的：往原生对象上直接挂一条探针回调

候选有两种，而既有读数**分不开**它们（`rootAcc` 现读 `n=2` 只说明根上 Ctrl+S 与 Ctrl+T 各一份，
既不证明重复添加、也不证明重复订阅）：① 库里托管订阅挂重了；② 平台把同一条组合键派发两遍。
分法：绕开本库，由探针页**直接**在 `RootPanel.KeyboardAccelerators` 里那只
`Key=S / Modifiers=Control` 的原生对象上，只加**一条**自己写的回调（`accel_probe`，整轮只挂一次）。
它响几回就是平台真的派发几回——库里的回调响两回可以说"我挂重了"，探针响两回只能解释成派发两回：

| 时刻 | `canary` | `accel_probe` | `handled` | 判读 |
| --- | --- | --- | --- | --- |
| 修之前（步 4 一发 Ctrl+S） | +2（相隔 6ms） | **响 2 回** | 两回都是 `False` | ① 被否：探针只挂了一次却响两回 ⇒ **② 平台双派发** |
| 修之后（同一位置、同一发） | +1 | **响 1 回** | `True` | 库那条订阅在先、它置的 `Handled` 探针读得到，第二遍派发没了 |

同一轮里四只 CommandHost 各自置 `Handled`、每发只 +1，是这一判读的反向对照。

#### 25.6.3 修的是哪里，官方口径是什么

`Reactor.uwp/Internal/InputApplier.cs` 的 `Rebind` 里那个委托，原先是
`handler = (_, _) => invoke();`——从不碰 `e.Handled`。现在与官方同形：先置 `Handled`、后调回调
（顺序照官方：回调自己抛的时候这一弦已经咽下，不再漏给链上别处，与本库
`Handlers.Template.cs:1503`、`ElementExtensions.Frame.cs:51` 那两处同一口径）。

官方**两处**都这么写，现读到行号：`Core/V1Protocol/CompositeLifecycle.cs:983`（CommandHost：
`:983` 置 `Handled` → `:984` 看 `IsEnabled` → `:985` 执行），以及
`Reactor.Advanced/Docking/Native/DockingNativeInterop.cs:206-218`——后者正是"裸挂在一只 `Border`
上的 `KeyboardAccelerator` + 订阅 `Invoked`"，与本库这条路形状最接近；它 `:214` 那句 `return` 在前，
即**没有回调可执行就不算咽下这一弦**。
（注意这一条**不能按符号名对齐**：官方没有元素级通用 `KeyboardAccelerator` fluent 修饰符，
`skills/reactor.api.txt` 与全库检索都是零，本库 `Elements/ElementExtensions.Input.cs` 的
`KeyboardAccelerator<T>` / `KeyboardAccelerators<T>` / `CtrlShortcut<T>` 三条是超集面。
所以照的是"官方遇到同一件事怎么处理"，不是名字。）

钉它的是两层：无头**第廿七道** `EchoContractTests.AcceleratorHandlerSwallowsTheChord`
（合成反例 + 真源码，判 `e.Handled = true` 排在 `invoke()` 之前），运行期是红线 **R18**。

第廿七道落地时自己踩了一次坑：判据的窗口写成"方法声明之后 40 行"，而我给那段代码补的解释注释
有 13 行，于是 `invoke()` 被切在窗外、真源码读成"没置 Handled"（合成反例那两条照旧绿，只有真源码红——
**判据切歪与判据根本没生效同形**，是坑清单第 11 条那一族的又一形状）。改成"窗口开到下一个方法声明
为止"才与注释长度解耦。

#### 25.6.4 量具这一侧记下的三件事

1. **前台锁**：外部抢前台会被系统挡回去。本机另一只 UWP（`ClashUWP`）占着前台时，
   `SetForegroundWindow` + `AttachThreadInput` + `SwitchToThisWindow` 连试 4 秒**三道全不成**，
   第四道——把**自己**那扇 `ApplicationFrameWindow` 最小化再恢复——才拿到前台
   （回执读数 `lever=Minimize+Restore`），此后每一步第一道就够（`lever=SetForegroundWindow`）。
   应用内 `CoreWindow.Activate()` 也试过：不抛（页面记 `自激活=true`）但**没把窗口抬起来**，
   所以它只能当第二道、不能当判据。`ForceForeground` 现在把起作用的招数记进 `lastLever` 一列，
   下一轮不必靠猜。
2. **"没投进键"与"投了但没人执行"同形**，而且本轮真撞上了：连着两轮七发 `sendInput=0/4`、
   所有 delta 全空，而 R16、R17 因为"没有任何重复 / 没有 canaryT"双双读成**绿**。
   所以 R18 写成"探针正好响 1 回"而不是"≤1 回"——**空转必须判红**；总闸门是 R0（投键那两列）
   与 R1（每步都接到回执）。安全口径不变：前台判据不是本应用就一条键都不投，宁可这一步空投。
3. **这一批第一次需要用户的手**：四道都抢不动时只剩"人工点一下 UwpApp 那扇窗口"，
   配 `-ForegroundWaitSec 60~120` 等人点。§25.6 上一版写着"不需要用户动手"，那句只对了一半——
   建壳、起包、读证据都不需要，**抢前台在别的程序不放手时需要**。

#### 25.6.5 第四档之后：读数与还欠的账

| 尺子 | §25.4（三档那批） | 第四档这批（全部现跑重读） | 差 |
| --- | --- | --- | --- |
| api_gap 五面名义缺口 | 321 | **321**（工厂 30 / 修饰符 234 / 钩子 32 / 主题 0 / 元素 25） | 0 |
| 探针 real 桶 | 31 点 / 26 名 | **31 点 / 26 名** | 0 |
| 无头套件 | 2496 | **2499** | +3（第廿七道：合成 2 + 真源码 1） |
| `port_diff` | 55 / 41 / 14 / 0 | **55 / 41 / 14 / 0** | 0 |
| 真机 | 无 | **19 条红线全绿，退出码 0** | 第四档从"一条证据都没有"到齐 |

名义面一格没动是对的：这一批改的是**运行期行为**与量具，没加任何公开名——两本账互不借账。

这一族的判据链现在四档齐。**仍然没验的只剩一条，且它不属于 CommandHost**：`MenuItems`
（`MenuFlyout` 那一族）还压在探针的 real 桶里（`samples/CommandingDemo/App.cs` 就是那 140 个
脏文件之一），那是 #2（P1-b：`Reconciler` / `Diagnostics` / `MenuFlyoutItemBase` / `Animations`）
那一批的账。

---

## 26. W4.1 零散六名：一名接上（内联函数组件一族，四档齐），五名带着官方行号排队

靶子是探针 real 桶里点数 ≤2 的六个零散名——`AccessibilityScanner`、`RenderEachTime`、
`ValidationRuleDsl`、`ValidationVisualizerDsl`、`Animations`、`Microsoft.UI.Reactor.Diagnostics`
（全列见 `migration-blockers.md` 那张"真缺口"表）。口径还是那句**能接的接，接不到的原地保错**，
这一批判下来是另一句话：**一名全程能接，其余五名不是"接不到"，是各自一整族的立项**——
它们与本批不同车的原因全部是规模，不是平台缺口，§26.6 逐条给了官方行号与现读行数。

### 26.1 落了什么（六支文件，每一处都给了两侧行号）

| 我们的落点 | 内容 | 官方同一处（本轮逐条现读） |
| --- | --- | --- |
| `Core/Element.cs:805` `:831` | `FuncElement` / `MemoElement` 两条记录，**照官方留成可继承**（不写 `sealed`） | `Core/Element.cs:1616` / `:1622`，含 `object?[]? Dependencies = null` 那个缺省值 |
| `Core/ComponentNode.cs:26` `:45` `:52` `:59` `:67` | `ComponentType`→`Type?`、`Instance`→`Component?`、`Context` 改成节点自带且 `required`、新增 `SourceElement` 与 `MemoDependencies` | 官方 `ComponentNode` 那两条都可空（`Core/Reconciler.cs:5890-5908`），`MemoDependencies` 同名字段 |
| `Internal/InlineComponentPolicy.cs`（新） | `NormalizeDependencies` + `MemoShouldRerender` + `DepsEqual` 三件，纯 BCL、可被无头工程直接 Link | `Elements/Dsl.cs:1177-1178` 的归一、`Core/Reconciler.cs:2027-2033` 的闸门、`:3097-3105` 的 `DepsEqual` |
| `Internal/Reconciler.cs:123` `:247` `:557` `:670-671` `:776` `:783` | 三类同一处分发；挂载时 `new RenderContext()`；`node.SourceElement switch` 取委托；FuncElement 支**没有闸门**；MemoElement 支按依赖，且 skip 那一轮仍换 `SourceElement` | `Reconciler.Update.cs:220-225`（`ComponentElement`/`FuncElement`/`MemoElement` 三条 arm 全走 `UpdateComponent`）、`Reconciler.Mount.cs:884`/`:923`（两处的第一行都是 `var ctx = new RenderContext();`）、`Reconciler.cs:2036-2042`（skip 仍 `node.Element = newEl`，issue #151 的 stale-delegate guard）、`:2188-2189`（依赖基线只在真渲染之后写） |
| `Elements/Factories.cs:159` `:175` | `RenderEachTime`、`Memo(render, params object?[] dependencies)`；**不提供 `Func` 别名** | `Dsl.cs:1240`、`Dsl.cs:1177`；不改名的理由在官方自己的注释里（`samples/CommandingDemo/App.cs:143-146`："migrated from `Func(...)` to `RenderEachTime(...)` to make the always-re-render intent explicit"，spec 033 §4） |

### 26.2 四条口径，逐条读到的原文

这四条是这一族的全部语义，一条都不许凭记忆写：

1. **空数组归一成 `null`**：`=> new(render, dependencies.Length == 0 ? null : dependencies)`
   （`Dsl.cs:1178`）。归一是**承重的**——判据里"两侧都 null = 永不随父重渲染"这一支，
   没有归一就走不到（哨兵 A 面把这条钉成了变异可识破）。
2. **两侧都 `null` 时不重渲染**：官方注释原文 `// both null = render once, never re-render from parent`
   （`Reconciler.cs:2030`），落在三元表达式的第一支。
3. **`DepsEqual` 只有长度 + 逐项 `Equals`**（`:3097-3105`）：**没有结构深比较、没有委托特判**。
   所以两个"内容相同但各新造"的闭包永远算不等——这不是漏，是官方语义；照抄。
4. **跳过重渲染那一轮仍要换掉声明元素**（`:2039`，issue #151）：不刷这一步，节点上挂的还是
   挂载那一份委托，之后由它自己状态触发的渲染会用**旧闭包**跑出旧内容。这一条是唯一
   只能由第四档读出真值的（见 §26.5 的 R7）。

### 26.3 两处偏离，写在声明上而不是藏在实现里

- **没有 `HasConsumedContextChanged`**：官方 memo 闸门除了依赖还看"本节点消费过的 Context 变没变"
  （`Reconciler.cs:2025` 与 `:2033` 两处调用）。我们整个组件层没有 context 版本追踪，
  类组件同账——`Provide` 值变了不会单独戳一轮 memo 渲染。记在 `MemoElement` 的 remarks，
  与 §22.4 的跨屏 DPI 同一本账。
- **`KeyedMemoElement` 不在本批**：官方 `Element.cs:1658` + `Dsl.cs:1180` 起的 `Memo(key, () => …)`
  （issue #327）。它的价值全在虚拟化容器那份按 key 的 LRU（`ElementFactory<T>`），
  UWP 侧虚拟化走 `Internal/NativeElementFactory.cs` 那条原生投影，key 缓存得先在那层立起来。
  ⇒ 名义面因此仍挂着这个名字（`docs/parity/gap/off_elem.txt:40`），本批的 −4 里不含它。

### 26.4 无头为什么分成"政策真跑"与"方法体文本"两层

`Reactor.Core.Tests` 是 `EnableDefaultCompileItems=false` 的纯 BCL 工程，只 Link 得动无平台依赖的
文件；`Reconciler.cs` 整支带 XAML 投影，Link 进来立刻 CS0234。官方自己也是这么切缝的（判据住在
静态方法里，调用点才在协调器上），所以这一族的哨兵分两层：`InlineComponentPolicy` 那三个方法
**真跑真值表**，协调器那一半用大括号配平切出五个方法体做**文本判据**。四面形状：

A 面真值表（两侧 null / 一侧 null / 逐项等 / 逐项不等 / 长度不等 / null 值 / `1` vs `1.0` /
record 按值 / 同一委托 vs 两个闭包 / 嵌套数组）+ `NormalizeDependencies` 三条 + 四个错写法对照
（丢 both-null 支、丢单侧 null 支、只比长度、改递归 `DeepEquals`）；B 面把 §26.2 那四条与工厂
逐字对照官方文本，含两条**反向禁令**（不许声明 `Func` 别名、不许声明 `KeyedMemoElement`）；
C 面钉接线（三类分发、`context = component.Context`、FuncElement 支里不许出现依赖判据、
memo 支那两处次序、卸载共用同一张 `_componentNodes` 表、全库禁 `node.Instance.Context`、
导航钩子读 `node.Context` 正好 2 处）；D 面五发变异（丢分发 / 给 func 加闸门 / 不刷 `SourceElement` /
提前写依赖基线 / 改回 `Instance.Context`），且**判据先在真源码上自校准**再跑变异。

新采到的两个坑（第廿三、廿四道）：

- **注释剥离必须 `TrimStart` 之后再判 `//`**。`Reconciler.cs:1564` 那句解释性注释是缩进的，
  在只判 `StartsWith("//")` 的剥离器眼里它"不是注释"而存活下来，于是"全库没有 `Instance.Context`"
  这条反向禁令假红、D 面自校准同时红。红的是尺子。
- **外层 `SequenceEqual` 不是变异**。官方 `DepsEqual` 是"长度 + 逐项 `Equals`"，而逐项 `Equals`
  对数组本身就是引用比较——把判据写成"外层再套一层 `SequenceEqual`"与真判据**逐行同结果**，
  拿它自证等于没自证。现在这条以反向断言钉住：明确断言两者同结果，并另备一版真递归的
  `DeepEquals`（只在嵌套 `object?[]` 那行才不同）作为可识破的变异。

### 26.5 三把尺子 + 无头 + 真机（本轮全部重跑）

| 尺子 | §25.6.5 基线 | 本批 | 差 |
| --- | --- | --- | --- |
| api_gap 工厂面 官方独有 | 30 | **28** | −2（`Memo`、`RenderEachTime`） |
| api_gap 元素面 官方独有 | 25 | **23** | −2（`FuncElement`、`MemoElement`） |
| api_gap 修饰符 / 钩子 / 主题 | 234 / 32 / 0 | **234 / 32 / 0** | 0（这一族没有 fluent，也没有钩子） |
| api_gap 五面名义缺口合计 | 321 | **317** | **−4** |
| 探针 real 桶 | 31 点 / 26 名 | **30 点 / 25 名** | **−1 / −1**（`RenderEachTime` 出列） |
| 探针：零错误文件 / 可搬动 / 脏文件 | 214 / 219 / 140 | **214 / 219 / 140** | 0 |
| 探针：去重错误 / 独立卡点 | 488 / 459 | **487 / 458** | −1 / −1，与 real 桶同一笔 |
| 无头套件 | 2499 | **2589** | +90（`InlineComponentTests` 四面） |
| `port_diff` | 55 / 41 / 14 / 0 | **55 / 41 / 14 / 0** | 0（本批是语义搬运，不是逐文件原样搬） |
| 真机 | CommandHost 19 条红线 | **再加一条量具：15 条红线全绿，退出码 0** | 第五档量具上线 |

两把尺子的差值**本该不对称**，实测就是这个形状：名义面 −4 是"两个工厂名 + 两个记录名"进了我们的
声明清单；探针 −1 点/−1 名是 `samples/CommandingDemo/App.cs:147` 那**一个调用点**从 CS0103 转成
编得过。`Memo` 这个名字在探针语料里根本没有调用点，所以它只能出现在名义账上——**两本账不互借**
（坑 12），任何一侧单独涨都要回头查另一侧。

库 Debug / Release 各 **0 警告 / 0 错误**，`UwpApp` x64 **0 警告 / 0 错误**（本批当场复跑）。

### 26.6 剩下五名：官方行号、现读规模、为什么不同车

| 名字 | 官方声明处 | 现读规模 | 卡住的调用点 | 处置 |
| --- | --- | --- | --- | --- |
| `AccessibilityScanner` | `src/Reactor/Core/AccessibilityScanner.cs:112`（`public static partial class`） | **747 行**单文件 | 2 点 | **能接，但是一整批**：平台无关，可整搬；唯一要换的是 `:326` 那段按 child 类型的 switch——我们已经有 `IElementHandler.ChildrenOf`，搬的时候用它替，别把 WinUI3 的类型表抄进来 |
| `ValidationRuleDsl` | `src/Reactor/Controls/Validation/ValidationRule.cs:27` | 整个 `Validation/` 目录 **3333 行**（11 支文件 + `Validators/` 子目录） | 1 点 | 一族立项：规则、可视化器、reconciler、render scope、四个 extension 一起才有意义 |
| `ValidationVisualizerDsl` | `src/Reactor/Controls/Validation/ValidationVisualizer.cs:55` | 同上 | 1 点 | 同上，与 `ValidationRuleDsl` 同批才有落点 |
| `Animations` | `src/Reactor/Core/Animation.cs:60`（`Animate` 在 `:79`，泛型版在 `:91`） | `Animation.cs` **95 行** + `Core/Internal/AmbientAnimation.cs` **101 行** | 1 点（`samples/apps/animated-list-demo/App.cs:74`） | 关键不在行数，在**ambient 事务**：`Animations.Animate` 靠 `using new AnimationAmbient.Scope(...)` 嵌一层，真正的活是渲染栈里那些容器插入/移动/移除去读这个 ambient 值 ⇒ 要与协调器一起做，单独补个类是死代码 |
| `Microsoft.UI.Reactor.Diagnostics` | `src/Reactor/Core/Diagnostics/`（5 支文件：`ReactorDiagnostics.cs` / `ReactorEventSource.cs` / `DiagnosticLog.cs` / `LogCategory.cs` / `HResults.cs`） | 现读 `wc -l` 合计 **1065 行**（282 + 509 + 165 + 43 + 66） | 1 点 | 别整目录搬：先只补 `source-map-explorer` 真正调用的那几个入口。`ReactorEventSource` 那 509 行是 ETW，UWP 侧能不能落要另查，不许先声明"平台做不到" |

`Reconciler`（2 点）、`MenuFlyoutItemBase` + `MenuItems`（形状要拍板，见 roadmap 选项 I）、
窗口面那 13 名（§23.7 已按口径原地保错）仍留在 real 桶里，与这五名同账不同批。

### 26.7 第五个真机量具，以及它自己先红的那两条

`UwpApp/InlineComponentProbePage.cs` + `diag-inline-component.ps1`（TestShell 数组末尾，下标 **27**；
0..26 已有脚本在用，只许追加）。九步固定顺序：挂载 → 父级三轮 → 戳 memo 自己 → 换依赖 + 父级第四轮
→ 再戳一次 → 卸载 → 重挂。触发源**全在应用内**（父级 setState、内联组件自己的 setState、整块卸载重挂），
不需要投键、不需要动系统设置——这是它与前四个量具的分工，也是这一族的第四档**能无人值守跑完**的原因。

读数（`LocalState\inline-component.ndjson`，32 行一轮）：`func=6`（挂载 + 父级四轮 + 重挂）、
`memo_stable=4`（挂载 + 两次自渲染 + 重挂，父级四轮一次没带它）、`memo_var=3`（挂载 + 换依赖那一轮 + 重挂）、
`class_child=5`（对照组：props 变才渲染）、`cleanup` 1 行、`effect_mount` 2 行、`driver_failed` 0、
静置 4 秒 `idle_growth=0`（无自激环）。**R7 是本族最硬那条**：父级已渲染到 round=3 时戳 memo 自己，
那一行读出 `tick=3`，第二次自渲染读出 `tick=4`——若 skip 那一轮没换 `SourceElement`，节点上还是挂载
那份委托，读出来恒为 `tick=0`，内容退回上一版。R9 重挂后 `ctx` 实例号换新
（`0x00BEC4D5` → `0x00C9E799`），配 `effect_mount` 正好 2 行 ⇒ 卸载真把节点从表里摘了、重挂新建 `RenderContext`。

首跑有两条红线是**红的，而红的是脚本自己**：R4 / R6b 报错文案是"动的是 memo_stable"——
读数（`delta=memo_stable+1`）从头到尾正确，PowerShell 把函数返回的**单元素数组摊平成字符串**，
`$moved[0]` 取到的是首字符 `'m'` 而不是元素，于是"只动了一块"永远判不过。修法是在取值处再包一层
`@(...)`（已写进脚本注释）。**这条不是平台结论，是量具 bug**——把它写成"平台不配合"就是坑 15
那一类（"没编"与"全绿"同形）的反面：假红与真红同形。修完重跑到退出码 0 才算这一族收口。
