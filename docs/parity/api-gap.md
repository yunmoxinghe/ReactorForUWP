# API 形状差集：还有多少空子，以及"无缝互迁移"能兑现到哪一层

> 生成方式：`bash tools/parity/api_gap.sh --lists`（逐条清单落在 `docs/parity/gap/`）。
> 基准是**官方自己生成的签名索引** `microsoft-ui-reactor/skills/reactor.api.txt`
> （6,416 行，文件头写明 "Source of truth: Reactor.dll public surface"，
> 用 `mur --regen-api` 重生成）。本文所有数字都是脚本产物，不靠印象。

## 0. 一句话结论

**调用点级别"基本可迁移"，类型引用级别"需要一张别名表"，行为级别"永远差一层平台"。**
按符号名比，六个公开面里已经有两面接近或完全对齐（Theme 36/36、元素类型 68/98），
真正的大口子只有一个：**fluent 修饰符**（官方 401 个名字，我们 89 个）。
而 346 个缺口拆开看，**近三分之一是我们已经有了、只差一层 fluent 皮**。

## 1. 六个公开面的对齐度

| 面 | 官方 | 我们 | 同名 | 官方独有 | 我们独有 | 读数 |
|---|---|---|---|---|---|---|
| 工厂 Factories | 143 | 106 | 91 | 52 | 15 | 64% 覆盖；缺的多是文本糖与 DSL 概念件 |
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
