# API 形状差集：还有多少空子，以及"无缝互迁移"能兑现到哪一层

> 生成方式：`bash tools/parity/api_gap.sh --lists`（逐条清单落在 `docs/parity/gap/`），
> 以及反向那把尺子 `bash tools/parity/inert_props.sh`（属性级空隙，见 §8）。
> 基准是**官方自己生成的签名索引** `microsoft-ui-reactor/skills/reactor.api.txt`
> （6,416 行，文件头写明 "Source of truth: Reactor.dll public surface"，
> 用 `mur --regen-api` 重生成）。本文所有数字都是脚本产物，不靠印象。

## 0. 一句话结论

**调用点级别"基本可迁移"，类型引用级别"需要一张别名表"，行为级别"永远差一层平台"。**
按符号名比，六个公开面里已经有两面接近或完全对齐（Theme 36/36、元素类型 68/98），
真正的大口子只有一个：**fluent 修饰符**（官方 401 个名字，我们 89 个）。
而 346 个缺口拆开看，**近三分之一是我们已经有了、只差一层 fluent 皮**。

反过来量"我们自己声明了却没人读"的那一半（§8）：**546 个 init 属性里 0 个真空隙**。
曾经唯一的 `NavigationViewItemData.Tag` 在本批修掉了（官方那套 tag 寻址落地），
其余报警项逐条核下来都是口径产物。

## 1. 六个公开面的对齐度

| 面 | 官方 | 我们 | 同名 | 官方独有 | 我们独有 | 读数 |
|---|---|---|---|---|---|---|
| 工厂 Factories | 143 | 108 | 93 | 50 | 15 | 65% 覆盖；缺的多是文本糖与 DSL 概念件（本轮补进 `NavItem` / `NavItemHeader`，见 §9） |
| 修饰符 Modifiers | **401** | **89** | 55 | **346** | 34 | **最大的口子**，见 §3 三档拆分 |
| 钩子 Hooks | 54 | 12 | 9 | 45 | 3 | 第二大口子，且**大部分补不了**，见 §4。"我们独有 3"里只有 `UseEffectInternal` 是真的，另两条（`UsesWinUI…Specification`）是从注释里抽出来的噪声 |
| 主题 Theme | 36 | 37 | **36** | **0** | 1 | **完全对齐**；我们多的那条是 `Theme.Ref(resourceKey)`（按任意资源键取色的兜底口，`Core/Theme.cs:239`） |
| 元素类型 Element | 98 | 97 | 68 | 30 | 29 | 数量相当、**名字各走各的**，见 §5 |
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
以及 `Set`（官方在 **83 个元素类型**上暴露 `.Set(Action<TControl> configure)` 兜底口，
**我们一个都没有**——`Elements/ElementExtensions.cs:48` 里的 `Set` 是私有的改写辅助，不是公开口）。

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
| 调用点语法（`Button("x").Padding(8)`、`TextBox(value: s, onChanged: …)`) | **能**，且已经很接近 | 补 §3 前两档（89 条机械 fluent）+ 公开 `.Set()`（83 个接收者）+ 文本糖工厂 10 条 |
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
合计 **471 个名字**。这个数不能直接当排期——它既不区分"真缺"与"归属差"，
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

**读数（2026-10-16 本批，全量 329 个文件）**：零错误 169 个文件（51%），
去重后 736 条错、665 个独立卡点。五个桶按"这条该谁改"分：

| 桶 | 调用点 | 名字 | 处置 |
|---|---|---|---|
| real | 217 | 37 | **补 API**：官方核心包 `src/Reactor` 声明过、我们编不出来 |
| otherpkg | 203 | 14 | **范围决定**：官方放在核心包之外（`Reactor.Advanced` 的 Charting 154、`Reactor.Wrappers.Abstractions` 的作者向特性 25…） |
| writestyle | 165 | 35 | **改引用**：UWP 元数据面上有（`SolidColorBrush` 45、`RoutedEventArgs` 12、`DependencyObject` 10…） |
| external | 64 | 44 | 第三方包（`Microsoft.Data.Sqlite`、Copilot SDK、CommunityToolkit.WinUI.*） |
| samples | 11 | 8 | 示例自己声明的类型，语料切片没带全 |

分桶判据全部现场生成，没有白名单：**官方 src 里声明过这个 name 没有**（并记下它在哪个
项目——核心包 `Reactor` 就是我们要对齐的那一个）、**samples 自己声明过没有**、
**UWP 的编译面上有没有这个字符串**（平台 `UnionMetadata/Windows.winmd` +
我们 csproj 里那版 `Microsoft.UI.Xaml` 的 winmd，版本号从 csproj 现读，尺子不会跟着包过期）。

real 那 37 个名字就是队列，形状很清楚：**三个命名空间**（`Microsoft.UI.Reactor.Layout` 50、
`.Controls` 31、`.Data` 21 —— 官方按分节放类型，我们集中在 `.Core`，CS0234 全在这一族）+
**PropertyGrid 那套作者向特性**（`PropertyCategory` 18、`PropertyDescription` 8、
`PropertyDisplayName` 5、`PropertyOrder` 4、`PropertyReadOnly` 3、`PropertyHidden` 1，共 39）+
**数据族**（`IDataSource` / `RowKey` / `DataRequest` / `DataPage` / `Page` / `LoadState` /
`AsyncValue` / `Callbacks` / `DataSourceCapabilities` / `FilterDescriptor` / `FilterOperator` /
`IValidator` / `IKeyedDataSource` / `FieldDescriptor` / `TreeViewNodeData`，共 42）+
`Command`(4)、`IReactorKeyed`(4)、`PinPosition`(2)、`Reconciler`(2)、`RichTextParagraph`(2)。

调用点数衡量"搬不动的代码量"，但排期真正要问的是"**补哪一处能让整个文件搬过来**"。
探针把卡点按文件聚合（同名同文件只算一次）后，159 个搬不过来的文件里有 **89 个只被一个名字卡住**：
其中 otherpkg 47（几乎全是 `Microsoft.UI.Reactor.Charting` 那一句 `using`）、real 30、
写法层 11、第三方 1。real 那 30 个的分布本身就是队列的头三行：

| 补这一个名字 | 能整文件转绿 |
|---|---|
| `Microsoft.UI.Reactor.Layout` | 19 个文件 |
| `Page` / `Microsoft.UI.Reactor.Hooks` | 各 3 个文件 |
| `Callbacks` | 2 个文件 |
| `TreeViewNodeData` / `Reconciler` / `Command` | 各 1 个文件 |

同一份聚合还给出反面的量：159 个搬不过来的文件里 **70 个同时缺 2 个以上名字**，
补单个 API 转不了绿——它们要的不是"某个名字"，是一整块分节。
换句话说：**头三行是点，其余是面**。面那部分不能按名字排，得按分节立项，
这就是 §11 那把尺子。

读之前得知道的五条边界（详细版在 `docs/parity/migration-blockers.md` 末尾）：
"次数"是**卡住的调用点数**不是缺口个数；特性的 `[X]` 简写会让编译器同位置报两条
（`X` 与 `XAttribute`），按"只留长名"归并，不归并时 `GenerateReactorWrapper` 一族虚高到 50；
泛型元数（`IDataSource<>`、`Page<,>`）在计数前剥掉，否则同一条缺口裂成两行、两行还落到不同的桶；
元数据判据是"字符串在 winmd 里出现过"，极短的名字（`Page`、`Panel`）可能被无关同号字符串
判进写法层——那两条本轮已经靠 src 归属优先判对了，但这类名字要人再看一眼。

## 11. 第五把尺子：把"点"与"面"分开——按分节量官方的实现规模

§10 的头三行（`Microsoft.UI.Reactor.Layout` 19 个文件、`Page` 3、`.Hooks` 3）看着像
"补三个名字就行"，但这个数没告诉我们**这一句 `using` 背后是多大一块东西**。所以再立一把：

```
bash tools/migration/section_anatomy.sh      # 约 45 秒，只读官方 src/ 与本仓库
```

语料口径与探针一致（用 `probe.manifest.txt` 那 329 个文件，不是整个 `samples/`）；
词频表一趟生成，之后每个名字只查表，不重扫语料。读数（2026-10-16 本批）：

| 分节 | 官方类 | 语料用到 | 我们已有 | 缺且在用 | 官方行数 | 缺的是哪些 |
|---|---|---|---|---|---|---|
| `Layout` | 52 | 5 | 0 | 5 | **10898** | `FlexPanel` `FlexAlign` `FlexDirection` `FlexJustify` `FlexWrap` |
| `Hosting` | 24 | 3 | 1 | 2 | 7864 | `ReactorHostControl` `XamlInterop` |
| `Core` | 140 | 27 | 26 | 17 | **62722** | `ItemsView` `StandardCommand` `IReactorKeyed` `PersistedScope` `QueryCache` … |
| `Controls` | 42 | 4 | 0 | 4 | 6976 | `TypeRegistry` `Editors` `VirtualListRef` `Element` |
| `Hooks` | 25 | 0 | 0 | 0 | 5494 | （语料没用到具体类型，缺的只是 `using` 那一句） |
| `Navigation` | 26 | 2 | **26** | 0 | 4746 | — |
| `Input` | 16 | 4 | 0 | 4 | 2102 | `DragOperations` `ElementRef` `DragData` `PanGesture` |
| `Data` | 16 | 8 | 0 | 8 | 1410 | `RowKey` `DataSourceCapabilities` `FilterOperator` `IDataSource` `SortDirection` `PinPosition` … |
| `Diagnostics` | 6 | 1 | 0 | 1 | 1546 | `ReactorSourceMap` |
| `Animation` | 9 | 3 | 0 | 3 | 1626 | `Easing` `Edge` `AnimationScope` |

这张表改变了排期的单位，给出三条以前看不到的判断：

1. **`Layout` 那 19 个文件是"点"，但这一节是"面"。** 语料只用了 5 个 flex 类型，
   官方实现是 10898 行（Yoga 引擎 + `FlexPanel`）。补一句 `using` 能编，不等于有布局行为——
   这一节要立项搬 flexbox，不能按名字补。
2. **`Data` 是唯一"面小点密"的一节**：官方 1410 行里缺 8 个类型，语料用量还不低
   （`RowKey` 31、`FilterOperator` 27、`DataSourceCapabilities` 20、`IDataSource` 12）。
   按"每行官方实现换多少卡住的调用点"排，它是最划算的第一批。
3. **`Navigation` 一列 26/26 是对前几批的独立复核**：这把尺子与 §1、§9、§10 口径不同，
   却给出同一结论——那一族已经能原样搬。

三条口径限制，读之前必须知道：「已有」按类型**简单名**比，同名不同义（`Panel`、`Grid`）算已有，
是乐观值；「语料用到」是**词频**命中，`Edge`、`Page`、`Element` 这类常见词会把不相干的同名标识符
算进来（`Element` 那 605 次大概率是 DSL 里已经在用的 `Element` 基类，不是官方的
`Controls.Element`——这一条没法自动分辨，是这把尺子的已知失真）；
「官方行数」含注释与 internal，是工作量上限不是净码量。所以这张表只用来分"点/面"与排顺序，
**"能不能编"仍然只认 `run_probe.sh`**。
