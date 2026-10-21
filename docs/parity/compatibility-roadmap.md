# 官方示例集兼容推进计划表

> 基准：探针实测 @ `2aafb8c`（P1 收官之后又落了一批**名字层三条别名**；354 个官方 `.cs` 示例文件），§0 的数已在 **P1.5 复测**后同口径重跑（见 W1.5）
> **现行读数（W4.1 之后）：探针 real 30 点 / 25 名**；§0 那张表停在 `2aafb8c` 的 33 点 / 22 名，
> 中间的差值分五笔：`Resources` 一族 −8 点 / −2 名（→ 25 / 20，见 §20.5→§21.1 的基线）、
> §21 那批 48 个修饰符名字 **−0**（名义 −46、点数不动）、W1.6 环境钩子 −4 点 / −4 名（→ 21 / 16）、
> **W2.1 窗口宿主层 +13 点 / +13 名（→ 34 / 29，是分辨率变高不是回归**——类型整段缺失时响 CS0246
> 把成员级吞掉，类型补上后同一批缺口改由 CS0117 / CS1061 逐条出声，见 §23.2）、
> **W3 三族 −2 点 / −2 名（→ 32 / 27，名义面降 32 名**：32 个清掉的名字里只有 `WithNavigation`
> 以 fluent 形态被语料调用，其余 30 条语料不用那个形态，见 §24.4）
>
> **W3.4 命令宿主 −1 点 / −1 名（→ 31 / 26）**：名义面 −2（记录 `CommandHostElement` 与工厂
> `CommandHost` 各进一名），而这两个名字在语料里只对应**一个**调用点
> （`CommandingDemo/App.cs:249`），所以 −2 对 −1 是平的，见 §25.4
>
> **W4.1 内联函数组件 −1 点 / −1 名（→ 30 / 25）**：名义面 **−4**（工厂 `Memo` + `RenderEachTime`、
> 记录 `FuncElement` + `MemoElement` 各进一名），而探针语料里只有 `RenderEachTime` 有调用点
> （`samples/CommandingDemo/App.cs:147`），`Memo` 一个调用点都没有 ⇒ −4 对 −1 是平的，两本账不互借，见 §26.5
> 口径：官方 samples → 我们库（UWP + WinUI 2 双层）
> 节奏基准：近 5 天完成约 5–6 个 API 族（`.Set` 三层 76 重载 + Flex 语法 + a11y 全族 + 10 个文本斜坡工厂 + 测试文档 + 富文本一族 + 独立图标一族 + 名字层三条别名）

## 0. 现状读数（必须对齐的前提）

| 指标 | 值 |
|---|---|
| 示例文件总数 | 354 |
| 编译零错误 | **214（61%）** |
| 可搬动（零错误 + 只卡形状码） | **219** |
| 脏文件 | 140 |
| 去重后错误 / 独立卡点 / 分桶覆盖 | 491 条 / 462 点 / 412 个「名字 × 位置」对 |
| 脏文件分桶 | writestyle **92 点 / 34 名** / real **33 点 / 22 名** / otherpkg **219 点 / 19 名** / external **68 点 / 47 名** |

> 读数口径：探针在 `tests/Reactor.Migration` 工程**永久引入**桥接别名表（`Reactor.uwp/MigrationBridge/Usings.cs`），并且现在带致命闸门——**库编译失败时探针直接 `exit 1`，不再拿旧 dll 出声**。所以上表是"库真编得过"前提下的消费方一线读数。
>
> 本表是 **P1 收官后**的 `--full` 复测（`Header` 六条 fluent + `Icon` 三条工厂与 `Core.IconElement` + `AccessibilityHidden` 简写）。上一档同口径读数是 **42 点 / 29 名**，两者可直减：差的 4 点 / 3 名就是 `Header`(1) `Icon`(1) `ImageElement.AccessibilityHidden`(2)——`Icon` 那一点关闭后先显形成 `IconElement.AccessibilityHidden`(1)，同批被 `AccessibilityHidden` 一并关掉，所以净数是 4 点而非 3 点。零错误 214 与搬得动 219 没动：那几个文件的其余卡点（`AccessibilityScanner`(2) 之类）还压着。
>
> 中间态是实测过的，不是推出来的：本批先只落 `Icon` 一族时跑了一次 `--full`，real 仍是 41 点 / 28 名，队列里那一格的名字从 `Icon` 换成 `IconElement.AccessibilityHidden`（`Icon(icon)` 现在编得过，紧接着的 `.AccessibilityHidden()` 才第一次有机会被报出来——**同一个调用点的两个卡点，前一个把后一个吞掉了**，坑 13 的那件事在名字层也成立）。落完 `AccessibilityHidden` 才是上表这个数。

> **P1.5（`2aafb8c`，名字层三条别名）之后同口径复测**：real **38/26 → 33 点 / 22 名**。
> 关掉的四个名字都是"槽早就有、公开名不同"那一族：`BorderElement.RequestedTheme`(2) 与
> `StackElement.RequestedTheme`(1)（我们叫 `Theme<T>`）、`StackElement.WithContextFlyout`(1)
> （我们叫 `ContextMenu<T>`）、`TextBlockElement.LiveRegion`(1)（我们叫 `AutomationLiveSetting<T>`）。
> 三条都做成**转发**，不开第二个字段（判据见 `FluentAliasTests`，出处 `official-parity.md` §A16）。
> 两把尺子这次同向但不等：api_gap 缺口 414 → **411**（−3 名，修饰符面 −3，其余四面一字未动），
> 探针 −5 点 / −4 名是因为 `RequestedTheme` 一名卡两点——**两本账各自复测，不许互借**（`api-gap.md` §20.1）。
> **零错误文件数仍 214、脏文件仍 140**：这四个名字各自所在的文件还压着别的卡点，
> 所以"补一个名字就整文件转绿"那张表本轮还是 4 行（`Page` 3 + `Reconciler` / `Diagnostics` / `MenuFlyoutItemBase` 各 1）。

**旧读数作废清单（写在这里，防止再被拿去对比）：**

| 曾写过的数 | 为什么不再引用 |
|---|---|
| 「零错误 212→214 是桥接别名表的功劳」 | `a9bd11c` 那次实测时**整个库编不过**：本工程没关 `EnableDefaultCompileItems`，`MigrationBridge/Usings.cs` 被默认 glob 编进本库，和 `Handlers.Pivot.cs` / `Handlers.Tabs.cs` 的同名文件级别名相撞（CS1537）。而探针每组是 `BuildProjectReferences=false`，于是吃着**上一份旧 dll** 照样出读数。214 这个数今天仍然成立，但它是「库修好 + 桥接引入探针 + 富文本一族落地」三件事同批的读数，**桥接单独的贡献没有在带闸门的条件下复测过**。 |
| 「writestyle 桶 177 点全清零」 | 算术上不可能：别名表只有 14 条**类型级**别名，且设计上（红线 1 / 红线 4）绝不做命名空间级别名——`Microsoft.UI.Text` 这种带点的名字做别名就是 CS1002。别名表只清掉的是简单名写法那一族（`Panel` / `Symbol` / `UserControl` 等，见 real 桶旧名单里这三条已消失）。今天剩下点数最大的两项恰好全在别名管不到的那一侧：`Microsoft.UI.Xaml.Media.Animation`(20) / `Microsoft.UI.Text`(7)，它们要靠 `tools/migration/rewrite_usings.ps1` 改文件。 |
| 「writestyle 0 / external 160 点 / real 44 点 / 30 名」 | 同一次作废读数的产物。并且它的**分桶本身不可复现**：`run_probe.sh` 自 `6a0d345` 起一字未改、元数据面判据（平台 UnionMetadata + Mux winmd）也一样，可同一个名字 `Microsoft.UI.Xaml.Media.Animation`(20 点) 在那次落在 external、今天落在 writestyle——旧读数把一批写法层名字错记进了 external 和 real（旧 real 名单里的 `Panel` `Symbol` `UserControl` 今天全在 writestyle）。 |
| 「吞报解除，real 从 21 名显形到 30 名是预期内显影」 | 显影效应本身是真的（旧 real 26 点 / 21 名 → 那一档 42 点 / 29 名，`ButtonElement.Resources`(7) 这类 body 层缺口确实是被声明级错误压住后顶出来的），但"30 名"这个数是混了错桶的产物，那一档的现行数是 **29 名**（本批 P1 收官后是 26 名，见 §0）。 |

**四桶性质与归属（现行数）：**

| 桶 | 点数 / 名数 | 谁改 | 清零路径 |
|---|---|---|---|
| writestyle | 92 / 34 | 消费方脚手架 | 两条腿：简单名写法靠桥接别名表（`MigrationBridge/Usings.cs`，随 NuGet `contentFiles` 注入，已实测清掉 `Panel`/`Symbol`/`UserControl` 一族）；**带点的命名空间前缀写法只能靠 `rewrite_usings.ps1` 改文件**（`Microsoft.UI.Xaml.Media.Animation` 20、`Microsoft.UI.Text` 7 在这一支）。另有 `Window`(7) / `Application`(3) / `LaunchActivatedEventArgs`(3) 三个名字**根本不在别名表里**，属下一批要补的别名。 |
| real | 38 / 26 名 | **我们补 API** | 真缺口，逐族补（见 P2） |
| otherpkg | 219 / 19 | 范围决策 | Charting 157 + Wrappers 25 = 立项搬库 |
| external | 68 / 47 | 不是我们的账 | Copilot SDK / Sqlite / CommunityToolkit.WinUI / Win2D（部分 UWP 不可用） |

**real 桶具名缺口（22 名 / 33 点，探针实测全列）：**
`ButtonElement.Resources`(7) `Page`(3) `AccessibilityScanner`(2) `Reconciler`(2) `WindowSpec`(2) `Animations`(1) `CommandHost`(1) `MenuFlyoutItemBase`(1) `MenuItems`(1) `Validation.ValidationRuleDsl`(1) `Validation.ValidationVisualizerDsl`(1) `Reactor.Diagnostics`(1) `NavigationViewElement.WithNavigation`(1) `RenderEachTime`(1) `StackElement.Resources`(1) `TitleBarElement.WithNavigation`(1) `UseColorScheme`(1) `UseIsDarkTheme`(1) `UseReducedMotion`(1) `UseWindow`(1) `UseWindowPosition`(1) `UseWindowSize`(1)

> 与上一档（26 名 / 38 点）的差集：`BorderElement.RequestedTheme`(2) `StackElement.RequestedTheme`(1)
> `StackElement.WithContextFlyout`(1) `TextBlockElement.LiveRegion`(1) 由 P1.5 那三条**名字层别名**关闭（见 §0 的 P1.5 注与 `api-gap.md` §20）。
> 再上一档（29 名 / 42 点）关掉的是 `Header`重载(1)、`Icon`(1)、`ImageElement.AccessibilityHidden`(2)（P1，`api-gap.md` §19）。

> 与旧名单的差集，逐个有出处：`RichTextParagraph`(2) 本轮富文本一族关闭；`Panel`(1) `Symbol`(1) `UserControl`(1) 是错桶产物（它们是 writestyle 的名字，别名表已覆盖）；新增的 `StackElement.Resources`(1) `StackElement.WithContextFlyout`(1) `TextBlockElement.LiveRegion`(1) `UseColorScheme`(1) `UseIsDarkTheme`(1) 是声明级错误解除后新显形的 body 层缺口。

**本轮改判（探针已把它做成审计段：`migration-blockers.md` 的"审计：real 里与 UWP 面同名"）：**

`Page`(3 点) **不是缺口**。三处卡点全是 `class X : Page`——XAML 页基类，UWP 面上就有 `Windows.UI.Xaml.Controls.Page`；官方那个分页载荷 `Page<TItem, TCursor>`（`Core/InfiniteResource.cs:11`）我们早就搬了（`Reactor.uwp/Core/InfiniteResource.cs`）。判据把两个东西记成了一个，因为**元数在计数前就被剥掉**（边界 2），名字层分不出来。这三份文件还都是 `.xaml.cs`：`InitializeComponent()` 由兄弟 `.xaml` 的生成器提供，而探针工程是 `Library`、没有 XAML 管线 ⇒ **它们在探针里永远编不过**（现在被基类那层的声明级错误吞着，坑 6）。

- 所以**有效队列 = 30 点 / 21 名**；探针照旧报 33 / 22，**不改桶**——换桶要重算新旧读数的等式（脚本头注坑 8），审计段只增信息。
- 同批被点名的另外四个名字经核对**是真缺口**，别跟着 `Page` 一起误判：`MenuFlyoutItemBase`（官方 `Core/Element.cs:2819` 确实声明了同名 abstract record，补时要防与 `Windows.UI.Xaml.Controls.MenuFlyoutItemBase` 撞 CS0104）、`Icon` / `Animations` / `MenuItems`（都响 CS0103 = 缺工厂 / 缺静态成员，不是缺类型）。四个里 `Icon` 已在 P1 关闭（`Core.IconElement` + 三条工厂，见 §0），剩下三个仍在 P2。

**按文件反推（排期真正该看的数）**：只有 1 个卡点的文件 97 个，其中 real 独占 6 个——但 `Page` 那 3 个刚被改判出局，**真靶子是 3 个**：`Reconciler`(1 文件)、`Microsoft.UI.Reactor.Diagnostics`(1 文件)、`MenuFlyoutItemBase`(1 文件)。逐个量过口径之后它们都不"快"：`Reconciler` 要动公共扩展面（见 P2-a）、`Diagnostics` 是官方 `src/Reactor/Diagnostics/` 一整目录 773 行、菜单族是数据记录族。

---

## 1. 主计划表（分阶段）

| 阶段 | 周期 | 任务 | 交付物 | 里程碑 | 风险 |
|---|---|---|---|---|---|
| **P0 脚手架（已完成）** | W0（1–2 天） | ① 桥接别名表做成 NuGet `contentFiles` 自动注入<br>② 写 `Microsoft.UI.*`→`Windows.UI.*` 改写脚本（保留 `Controls` 一支）<br>③ 探针永久引入别名表 | `Reactor.uwp/MigrationBridge/Usings.cs` + csproj contentFiles + `tools/migration/rewrite_usings.ps1` | 别名表随包交付；改写脚本 dry-run 167 文件 / 259 处命中、0 处误伤 Controls | ~~低~~ **实际踩坑**：别名表被 glob 编进本库 ⇒ 全库 CS1537 编不过，而探针吃旧 dll 照出读数。已修：`Compile Remove` + 探针库失败 `exit 1` 闸门 |
| **P1 快赢（已完成，2026-10-19）** | W1 | ① `Header`(重载) 1 点：官方 `Elements/ElementExtensions.cs` 六条 fluent（1463 TextBox / 1503 ComboBox / 1535 Slider / 1560 ToggleSwitch / 1606 PasswordBox / 1620 AutoSuggestBox），落在 `Elements/ElementExtensions.Header.cs`，与我们自有的零参 `Header<T>()` 具名样式 fluent 按元数共存<br>② `Icon` 1 点：`Core/IconElement.cs` + `Factories.Template.cs` 三条工厂（`Dsl.cs:1956/1959/1962`）+ `IconResolver`/`IconElementHandler`，顺带把同一调用点上被吞掉的 `AccessibilityHidden`(1) 与 `ImageElement.AccessibilityHidden`(2) 一起关闭（`ElementExtensions.Input.cs`，官方口径是 `AccessibilityView(Raw)` 的简写） | 补 3 名 / 4 点：real 42/29 → **38/26** | 签名级 + 一族 handler，不动既有模型 | ~~低~~ **实际踩坑三条**（全部现读取证，出处见 `api-gap.md` §19.4 与 `official-parity.md` §A15 的投影事实表）：①`IconElement` 与平台控件同名，五个文件得加 `WuControls` 限定，写反方向编译器不响 ⇒ 哨兵盯"双 import 文件里不许裸写"；②文档里先前那句"UWP 有 `Geometry.Parse`、本机探针实测可编"是**错的**（CS0117 当场打回，`Windows.winmd` 现读确认没有），改成装 `Path` 读 `Data` 的机制；③另外两句"实测"也被现读推翻——平台 `IconElement` 派生自 **`FrameworkElement` 不是 `Control`**（`ilspycmd -t` 一验），UWP 与 WinUI 3 的 `Symbol` 表**逐名逐值相同、各 197 条**（两份本机元数据对拍，diff 零差异），所以"官方独有符号名要靠字形兜底"那句不成立。同一批还按官方 `IconResolver.cs:57` 补回了漏掉的那半截兜底（空符号名给 `SymbolIcon(Placeholder)` 而不是 null→抛），**补完复跑 `--full` 读数一字未动**（38/26），因为那条只在运行期发作 |
| **P2-a 公共扩展面** | W2 | `Reconciler`(2 点 / 1 文件)：官方 `Core/Reconciler.cs:31` 是 `public sealed partial class`，第三方控件靠 `RegisterType<TElement, TControl>(mount, update, unmount)`（:1061）注册；我们是 `internal sealed class Reconciler`（`Reactor.Uwp.Internal`）+ `ElementHandler.Register<TElement, THandler>()` 静态表——**两条路不同形**，这不是"改个修饰符"能了事的，是"第三方控件接入面"这一整个决定 | 公共面 + 注册语义对齐 | `monaco-editor` / `regedit` 这类自定义元素示例能编 | **高**（碰公共 API 形状，需拍板） |
| **P2 中活** | W2–W3 | 窗口与钩子族 10 点：`WindowSpec`(2) `UseWindow` `UseWindowPosition` `UseWindowSize` `UseReducedMotion` `UseColorScheme` `UseIsDarkTheme` `TitleBar/NavigationView.WithNavigation`(各 1)（`StackElement.WithContextFlyout` 已由 P1.5 的别名关闭）<br>**record 属性层 / 资源注入 10 点**：`ButtonElement.Resources`(7) `StackElement.Resources`(1) `AccessibilityScanner`(2)——**`Resources` 这一族不是一条 fluent 而是五件配套**：官方 `ResourceBuilder.cs` 全文 88 行 + `ElementExtensions.cs:1428` + 记录级 `ResourceOverrides` 槽（`Core/Element.cs:316`，实存 `ElementExtras`）+ `Reconciler.cs:5603/5627` 的 `ApplyResourceOverrides`（往 `fe.Resources[key]` 注入）+ `ResourceOverridesEqual`（`Element.cs:1479`，issue #675）+ `ChildDiffHints.cs:119` / `ChildReconciler.cs:199/769`（带 `ThemeRefs` 的子树不许走快路径）。**门槛（一处写错的断言已当场更正）**：`ThemeRef` **本库早就有**（`Core/Theme.cs:35`，含 `Resolve` / 缓存 / `InvalidateResolutionCache`，失效点在 `ReactorHost.cs:105`，fluent 侧 `Background` / `BorderBrush` / `WithBorder` / `Foreground` 四条已在用它），所以 `Set(string, ThemeRef)` 那条重载**没有前置成本**；真正没有的是 `ResourceBuilder` + `ResourceOverrides` + `ApplyResourceOverrides` 注入 + 相等判定与两处快路径退让（`ThemeBindings` 也没有，但那是 Validation 一批的事）。⇒ 这一族**整套做**，不再存在"只做 Literals"那条岔路（原先那句门槛写在一条判据坏掉的 grep 上，出处与教训见 `api-gap.md` §20.5）；**只补 fluent 名字不做注入按本仓库规矩算假闭环**（`api-gap.md` §20.5、`official-parity.md` §C5）<br>菜单数据族（`MenuFlyoutItemBase` + `MenuItems` + `MenuFlyoutContentElement`，官方 `Element.cs:2817-2840` 那组**数据记录**，我们目前是 `MenuFlyoutItemElement` 那种元素形状——同形分歧，不许用继承垫片糊过去）<br>命令宿主（`CommandHost` 1 点：`Core.CommandHostElement` + `Core.Command[]`）<br>内联函数组件（`RenderEachTime` 1 点：官方 `FuncElement` 走 `MountFuncComponent` + 独立 hook 作用域 + `Element.cs:947` 的相等 arm）<br>`Animations`（官方 `Core/Animation.cs` 95 行，`Animate(kind, action)` 环境事务栈）<br>Validation DSL 2 点<br>Diagnostics 命名空间（官方 `src/Reactor/Diagnostics/` 一整目录 **773 行**，与我们已有的 `Microsoft.UI.Reactor.Core.Diagnostics` 是**两个命名空间**）<br>**图标模型分歧**（P1 补完 `Icon` 之后才看得见的那笔账）：官方 `Dsl.cs:1940-1952` 的 `SymbolIcon` / `FontIcon` / `BitmapIcon` / `PathIcon` / `ImageIcon` 五个工厂返回的是 **`IconData`**，我们这五个同名工厂返回的是**元素记录**（`FontIconElement` 那一族，`Elements.Template.cs`）；官方另外把图标数据铺成槽属性、槽名就叫 `IconElement`（`Core/Element.cs:2738/2823/2831/2835/2839/2867/2874` 七处 `public IconData? IconElement { get; init; }`），我们的同名槽位一律是 `Element?`（`Elements.Menus.cs:37/81/106/143`、`Elements.Shell.cs:113/148`、`Elements.Template.cs:150/196/226`、`Elements.Input.cs:103` 等），本库里**没有**一个叫 `IconElement` 的属性。后果是 `Icon(FontIcon("…"))` 这类调用从"名字不存在"改口成 **CS1503 参数类型对不上**（P1 实测：CS1503 30 → 31，P1.5 复测仍是 31）。**这条不进点/名等式**——CS1503 是形状码、探针不收进名字表（脚本 line 320 只收 CS1501），所以它的账要在图标模型那一批单独结：要么把五个老工厂改成返回数据（打散所有图标槽调用点），要么给 `IconData` 与元素记录之间补一层显式转换。**不许**用继承垫片糊（同 P2 菜单族那条纪律） | | 补 20 名 / 28 点。等式闭合：有效队列 21 名 / 30 点 = P2-a（1 名 / 2 点）+ 本行（20 名 / 28 点）；33/22 是探针口径，多出的 `Page` 3 点 / 1 名已改判不计。P1（3 名 / 4 点）与 P1.5（4 名 / 5 点）收掉的都不再出现在这一行 | **核心示例集（排除 Charting/外部包 app）编译零错误** | 中–高（吞报分批显形，留缓冲） |
| **P3 行为验证** | W2–W4（并行） | 40/52 逐行相同文件中 2 个只编不跑的、`InfiniteResource`、`a11y` 全族、富文本一族（选区 / 内联 UI 状态 / 泄漏 / 滚动位置）运行时上真机或台架验收 | 行为认账清单 | 编过 = 跑过 | 高（平台天花板 + 只能用户跑） |
| **P4 写法层收口** | 与 P2 并行 | 别名表补 `Window` / `Application` / `LaunchActivatedEventArgs` 三支（先 grep 确认不是本库工厂）；把 `rewrite_usings.ps1` 写进消费方迁移文档 | writestyle 92 点里可桥接的部分 | "装包即用"覆盖到官方示例最常见的写法 | 低（设计红线：禁命名空间级别名、禁给工厂名做别名） |
| **范围外** | 永不 | Charting 6 app / CommunityToolkit（wct-controls）/ 外部 SDK（Copilot/Sqlite/Win2D）/ 行为一致 | — | 明确写进"不在兼容范围" | 平台 / 范围 |

---

## 2. 按周展开

### W0（第 0 周，1–2 天）✅ 已完成（含一次返工）
- D1：桥接别名表 `Reactor.uwp/MigrationBridge/Usings.cs` 写入（14 条 `global using` 类型级别名，排除 `Brush`/`Button` 等工厂），NuGet `contentFiles` 注入（`Reactor.uwp.csproj`）
- D1：改写脚本 `tools/migration/rewrite_usings.ps1` 写好，负向先行断言保护 `Microsoft.UI.Xaml.Controls` 一支（实测：167 文件 / 259 处命中，0 处误伤 Controls）
- D2：探针 `tests/Reactor.Migration` 工程永久 `<Compile Include>` 别名表源文件
- **D3（返工）**：发现别名表被默认 glob 编进本库 ⇒ CS1537 全库编不过，而探针 `BuildProjectReferences=false` 吃着旧 dll 照样出声。补两处：`Reactor.uwp.csproj` 加 `<Compile Remove="MigrationBridge\Usings.cs" />`；`run_probe.sh` 加"库编译失败即 `exit 1`"闸门。**本表 §0 的读数是重跑以后的。**
- **D4（尺子自检）**：`run_probe.sh` 新增两个审计段——"real 里与 UWP 面同名的名字"（带错误码、卡住文件、人工核对结论列）与"XAML code-behind 语料形状"（8 个 `.xaml.cs` 各自卡在哪些名字上）。**只增信息不改判定**，所以 42/29 这一组数没动。就是这两个段把 `Page`(3) 抓出来改判的。

### W1（真·快赢周）✅ 已完成（2026-10-19）
- `Header` 六条 fluent 重载（官方 `ElementExtensions.cs` 行号见 P1 行）+ `Icon` 三条工厂（`Dsl.cs:1956/1959/1962`，`IconData` 已在库内）——**实际落地不止这两处**：`Icon` 那一条要的是"独立图标能站进内容槽"，光给工厂没有意义，所以同批给了 `Core/IconElement.cs`、`IconResolver`（五族数据 → 平台控件/IconSource + 同族就地改）、`IconElementHandler`、以及新的复用钩子 `IElementHandler.CanReuse`（换族必须重建，`Reconciler.CanPatch` 第三臂）
- 顺手关闭同批显形的 `.AccessibilityHidden()`（官方口径：`AccessibilityView(Raw)` 的简写，不开新槽）
- 哨兵：`HeaderFluentTests`（接收者集合现读官方）、`IconFamilyTests`（形状/工厂/五族分派/**Symbol 臂兜底两侧不对称对齐**/同名消歧，**三处变异自证**）、`TypeRampTests` 加三条简写身份判据、`SetContractTests` 补"限定名反查"这条尺子盲区。当批无头 **1919 项全绿**（W1.5 之后现行 **1947**）
- **写文档时又被现读推翻三条自己的"实测"断言**（`Geometry.Parse` 不存在、平台 `IconElement : FrameworkElement` 不是 `Control`、UWP 与 WinUI 3 的 `Symbol` 表逐名逐值相同各 197 条），取证与更正全在 `api-gap.md` §19.4；同一批按官方 `IconResolver.cs:57` 补回漏掉的空符号名兜底（`SymbolIcon(Placeholder)` 而不是 null→抛），**补完复跑 `--full` 退出码 0、读数一字未动**——那条只在运行期发作，探针量不到（`official-parity.md` §C5 已记账）
- 周末读数目标：real 42→40 点、29→27 名（`Page` 那 3 点属探针口径，不计进度）。**实际到 38 / 26**——比承诺多收一名，是 `AccessibilityHidden` 那 2 点在计划里根本没出现（它是被 `Icon` 的吞报压住的 body 层缺口，坑 13 在名字层的又一例）
- 同周并行开 P2-a 的**拍板**：公共扩展面要不要按官方形状放开（`public Reconciler` + `RegisterType`），这一条决定 `monaco-editor` / `regedit` 两个 app 的成败，也决定"第三方控件接入"这条墙要不要拆——**仍未拍板，等你一句话**
- **不再承诺"一批转绿 6 个文件"**：那 6 个里有 3 个是 `.xaml.cs`，探针里永远编不过。本批复测这个数仍是 6，而零错误文件数一点没动（214）——`Header`/`Icon` 这两处补的都是**大文件里的一格**，它们所在文件还压着别的名字，所以进度只能看点数/名数那一列，不能看转绿数

### W1.5（名字层三条别名）✅ 已完成（2026-10-19，`2aafb8c`）
- `RequestedTheme<T>` / `LiveRegion<T>`（默认 `Polite`）/ `WithContextFlyout<T>` 三条公开名落地，
  **全部是转发**到既有的 `Theme<T>` / `AutomationLiveSetting<T>` / `ContextMenu<T>`，
  没开第二个字段、没写第二处实现——探针队列里那 4 名 / 5 点（38/26 → **33/22**）量的就是"名字不同"
- 新哨兵 `FluentAliasTests`（28 项）：三条链（官方写到哪条槽 → 我们是转发 → 槽只有一个写入点且
  在 `Internal/` 真被读走）+ 两种变异（改名 / 复制出第二个写入点）+ 一条空气对照（注释里的别名不算数）
- 撞到并记下一条 CS0119：`AutomationLiveSetting.Polite` 作默认值时，类作用域里那个名字先绑到**同名扩展方法**，
  类型名被挡住 ⇒ 参数类型与默认值都写全限定名（官方那条签名同样是全限定写的，出处 `api-gap.md` §20.3）
- 留下一条已知分歧没动：官方槽名 `ContextFlyout`（`Element.cs:2146`）vs 我们的 `ContextMenu`（`Element.cs:208`），
  本批只对齐调用面；判据 `DeviationPin` 盯着它（`official-parity.md` §C5）
- 验证边界：库 Debug 0 警告 0 错误、无头 **1947 项全绿**、`port_diff.sh` 退出码 0、`--full` 退出码 0。
  三条都是转发到既有实现 ⇒ **本批没有新增运行期风险，也没有新增运行期证据**（真机账仍是那三条各自的旧账）

### W1.6（环境钩子一族）✅ 已完成（2026-10-20，`7f65f6e`→`5756296`）
- `Core/ColorScheme.cs`（零改动搬运，`port_diff` 逐行相同）+ `Core/RenderContext.Environment.cs`
  （新增 partial）+ `Component.cs` 十条 `protected` 表达式体转发：色彩 / 高对比度 / 减少动效 /
  窗口度量 / DPI / 断点，共 **8 条官方名**（钩子面 41 → **33**）。探针 real **25 点 / 20 名 → 21 / 16**——
  §21.6 那 6 条钩子里关掉 4 条，剩下两条（`UseWindow` / `UseWindowPosition`）**故意没做**：
  它们要官方的 `ReactorWindow`/`WindowSpec` 宿主层，UWP 面连窗口位置都取不到（winmd + 编译探针取证），
  单独造壳就是 `api-gap.md` §21.3 那条假旋钮的重演 ⇒ 这两点与 `WindowSpec`(2 点) 是**同一批**的活
- 槽位纪律钉进判据：`UseColorScheme` / `UseIsDarkTheme` **不消耗 hook 槽位**（与官方同形），
  给它们加缓存会把官方组件之后每条钩子的槽号 +1
- 新哨兵 `EnvironmentHookTests`（**87 项**，9 个分节、26 处变异自证，判据全在方法体上）；
  第十二道（订阅必须幂等）撞到尺子自己的两处"窗口切歪"并修掉（局部函数被当成方法 / 兜底退到整文件
  把 `add`/`remove` 合成一个窗口 ⇒ 台账判失效），两个方向各钉一条合成样本
- `api_gap.sh` 钩子面那条**先剥注释再抽名字**：本批"没做的两条"那段注释里的
  `UseWindow()` / `UseWindowPosition()` 曾被读成两条转绿（假降 41→31，真降 41→**33**），
  三条自证（真声明要在 / 行首行尾注释里的名字要不在）钉在脚本里；残余记在 `api-gap.md` §22.2
- 验证边界：库 Debug/Release 各 0 警告 0 错误、无头 **2132 项全绿**、`port_diff` 退出码 0、
  `api_gap` 自证全过、`--full` 退出码 0。**运行期为零**：这一族每条都读真值、订真事件，
  但触发靠人手（切主题 / 开高对比度 / 缩放窗口 / 跨屏 / 开关动画），探针只编不跑 ⇒ 五种情形一个没实测，
  外加"每显示 vs 每窗口"那条 DPI 语义差（`api-gap.md` §22.8）
- **同日追加：这笔真机账偿了一半，并当场挖出一条静态面全绿的错**（`api-gap.md` §22.9）。
  实验室页加了 `LocalState` 两个开关 + 应用内改窗口尺寸的"自动驾驶"（不占 hook 槽位），
  配 `diag-env-hooks.ps1` 一条命令无人值守取证：
  挂载八条钩子全返回不抛、`Window.SizeChanged` 缩小与**放大**两个方向都推进读数、
  `UseBreakpoint(900)` false/true 各翻一次、跑完静置 8 秒零新增行（无自激环）。
  **改掉的错**：`UseDpi()` 原读 `RawDpiY`＝面板物理密度（实测 158），官方那个数是缩放 DPI
  （`GetDpiForWindow`，实测同号的 144）——两个落点在静态面完全同形，编译/哨兵/探针一起放过。
  落点换 `LogicalDpi`，`Case` 新增 `NotInBody` 反向判据 + `DpiSemanticsPin`，无头 **2132 → 2139 项全绿**；
  两把尺子读数不动（钩子面官方独有 33、探针 real **21 点 / 16 名**）——语义修复不体现在名字面上，本该如此。
  还欠的：主题 / 高对比度 / 减少动效三种**翻转**要动系统设置（本机可用性，脚本不碰）、
  卸载退订那条路径、`≥1400` 断点的 true 臂（本机工作区宽 1280 到不了）、跨屏 DPI 语义差

### W2.1（窗口宿主层）✅ 已完成（2026-10-20，基线 `54e9f1b` → 本批工作树）
- 口径是用户定的那句「**能接 CoreWindow 的接，不能接的就原地保错**」：
  `Hosting/{ReactorWindow,WindowSpec,WindowEvents}.cs` 三个新文件 + `ReactorApp`/`ReactorApplication`/
  `ReactorHost` 三处接线，只声明 UWP 真做得到的那一部分——官方 43 名里 **17 条**、37 个 spec 字段里 **8 条**、
  4 个事件载荷类里 **1 个**；其余 **26 名 / 29 字段 / 3 载荷类一条不声明**，官方调用点照常报错。
  `UseWindow()` 随之落地（一次纯读、不占 hook 槽位），`UseWindowPosition()` 仍不落——
  这次的理由从"前提没立"换成"落点不存在"（UWP 没有窗口位置可读、没有位置变化事件）
- **探针这次报的是涨**：real **21 点 / 16 名 → 34 点 / 29 名**。不是回归，是分辨率：
  类型整段缺失时响 CS0246 并把成员级缺口吞掉，类型补上后同一批缺口改由 CS0117(+11) / CS1061(+5) 逐条出声，
  等式 `21 −1 −2 +11 +5 = 34` 两侧对齐；零错误文件 **214 → 214**，名义面降 1 条、真搬动的文件 0 个
- **运行期第一批窗口层证据**（`diag-env-hooks.ps1` 第 23 页，7 步自动驾驶）：
  `SetSize(800×600)` → 事件回来 `800.0×599.3`（**同一次调用内读 `Window.Bounds` 还是上一帧的值** ⇒ `TryResizeView` 异步生效），
  `Update(spec with {Title})` → `spec` 与 `ApplicationView.Title` 同步且**不产生新帧**（现读官方 `ReactorWindow.cs:2803-2853` 同形），
  `Activated` seq=1、`IsActive` false→true、窗口 `Dpi=144`＝`LogicalDpi`、静置 8 秒零新增行
- **运行期抓到一条时机错**：官方第 1 帧 `UseWindow()` 非 null（窗口对象先于首帧），我们原来在
  `ReactorHost` 构造里就渲染 ⇒ 首帧拿到 null。修法：`eagerFirstRender` + 幂等 `Mount()`，公开构造仍即时渲染。
  **原来的顺序判据是绿的**——它只比四个相对事件、没提首帧：形状与体都判对了，时机仍然能错
- **尺子自己的第二条假转绿（`run_probe.sh` 坑 10）**：按文件聚合那张表吃的是「名字 × 位置」，
  而 CS0117 / CS1061 / CS1501 / CS7036 这一族**只抽名字、位置当场丢** ⇒ "类型补上、成员还缺"的文件
  集体假装只剩一个卡点。实测 `apps/window-styles/Program.cs` 19 条错里 16 条是成员级，表上只报 1 个卡点，
  `UseWindowPosition` 因此被列成"补一个名字就整文件转绿"的新靶子（**假靶子**）。
  修法只补位置那一维（新的 `posname.member.txt`，不并进 `posname.txt`——并进去会让同一条缺口计两遍、
  分桶调用点数翻倍），加一条"每一条成员级卡点必须落到某个文件上"的致命自证。
  修后：该文件 1 → 16 个卡点、真缺口独占**回到 7**、`NavigationDemo/App.cs` 这种"以前根本不在表上"的文件显形；
  **队列没新增靶子**，§22.7 那四个（`Reconciler` / `Diagnostics` / `MenuFlyoutItemBase` / `Animations`）照旧
- 验证边界：库 Debug/Release 各 0 警告 0 错误、`UwpApp` x64 0/0、无头 **2325 项全绿**（新哨兵
  `WindowHostTests` **186 项**，含 9 处逐处变异自证 + 三条双向名单判据 + 三个"假官方成员"反向核对）、
  `port_diff` 一字未动（55/41/14/0 ⇒ 本批 0 条零改动搬运，全是换落点改写）、`api_gap` 钩子面 −1 名（356→355）
- 明说没修 / 没验（全文见 `api-gap.md` §23.8）：`DpiChanged` 与 `Deactivated` 的**触发**、`Closed`+`Dispose` 的退订、
  `ExtendsContentIntoTitleBar=false`、`ActivateOnOpen=false`、`Presenter=CompactOverlay`、
  启动期两轴齐的 `PreferredLaunchViewSize`、`MinWidth`/`MinHeight` 逐轴、`Run<TRoot>(WindowSpec)` 入口本身、
  跨屏 DPI 语义差、主题/高对比度/减少动效三种翻转（要动系统设置，挂真人）。
  另有一条**读数可用性**的标注：`IsVisible` 与平台 `Window.Current.Visible` 同帧都读 false，
  别拿它当"窗口在不在屏幕上"的判据；现读官方后同一批写下的"官方是 `IsWindowVisible(hwnd)` 现读"
  是**错的**（官方也是自记标志，src 里那个 Win32 调用 0 命中），已改，见 `api-gap.md` §23.5

### W2（中活 A）
- 窗口与钩子族一整组（`WindowSpec`/`UseWindow`/`UseWindowPosition`/`UseWindowSize`/`UseReducedMotion`/`UseColorScheme`/`UseIsDarkTheme`）
  —— **钩子那四条已在 W1.6 关闭；`WindowSpec` + `UseWindow` 已在 W2.1 关闭**，
  本组只剩 `UseWindowPosition`（1 条名 / 1 点），且它在 UWP 上**没有落点**（无窗口位置读数、无位置变化事件）⇒ 长期挂账，不是排队里的活
- `TitleBar/NavigationView.WithNavigation` **已在 W3.2 关闭**（两条都是 `WithNavigation<TRoute>`，
  探针 real −2 点 / −2 名；`StackElement.WithContextFlyout` 已在 W1.5 关闭）
- `Animations`（官方 95 行环境事务栈）+ `RenderEachTime`/`FuncElement`
- `a11y` 全族 + 富文本一族 **运行时** 验收（不再只编不跑；这两族都有只能真机看的账）
- 周末：核心 app 大面积转绿

### W3.1–W3.3（导航栏 / 顶栏 / Frame 与页面三族）✅ 已完成（2026-10-21，基线 `54e9f1b` → 本批工作树）
- **导航栏族清账**（W3.2）：官方 `Element.cs:4966-5106` 现读是形参 2 + 属性 **33**，我们补到
  形参 2 + 属性 **36**（多的 `OnItemInvokedIndex` / `SelectedIndex` / `OnSelectedIndexChanged` 是超集，
  不算 1:1），**缺 0**；四条破坏性签名全部翻正（`OnItemInvoked` → `Action<string?>`、
  四个枚举删镜像改平台类型、`Header` → `Element?`、形参顺序 → `(MenuItems, Content)`），
  默认值现读 2.8.7 winmd 的 `[MUXPropertyDefaultValue]` 订成 `Auto`；22 条 fluent + `WithNavigation<TRoute>`
- **顶栏族按"复刻行为"处置**（W3.1）：UWP 面上没有 `Microsoft.UI.Xaml.Controls.TitleBar`，
  所以自建 `Grid` 逐条抄官方控件的列序（`TitleBar.xaml`）、尺寸（`TitleBar_themeresources.xaml:77-99`
  ⇒ 32/48、按钮 40+Margin2+FontSize16、图标 16×16）、显隐规则（`TitleBar.cpp` 的五个 `Update*`）；
  官方 14 名我们 12 名，**刻意少 2**（`AutoRefreshDragRegions` / `SuppressIcon`，哨兵钉死不许声明）；
  `HeightOption` 只接一半（`CoreApplicationViewTitleBar.Height` 只读，写它 CS0200 实测）
- **Frame 与页面族先实测再定形状**（W3.3）：UWP 上 `Frame.Navigate(纯代码 Page)` 直接把进程打在
  `coreclr.dll` 的 0xc0000005（两次同偏移），`NavigationFailed` 不响、托管异常抓不到 ⇒ 闸门是必需的，
  九条平台事实编号 F1–F9 全部真机现读（`diag-frame-nav.ps1`，11 条红线全 PASS）。
  新增 `Hosting/{FrameNavigation,FrameNavigationHost,XamlInterop}.cs` + `Internal/Handlers.{XamlInterop,TitleBar}.cs`；
  `XamlInterop.Register` **不出**（形参 internal 类型会撞 CS0059，且我们 `Run<TRoot>` 没有 `configure:` 口子），
  反向嵌入改走 handler 分发，真机 R8/R10/R12 为证（`diag-frame-interop.ps1` 12 条红线全 PASS、58 行证据 6 阶段）
- **尺子这次给了两条新账**（全文见 `api-gap.md` §24.5/§24.6）：① 元素面对 `Hosting/` **两侧对称失明**，
  所以补了两个元素类型而元素面一字未动；② **链式调用上游一崩，整条链的成员缺口一条不报**
  （三臂对照：HEAD 库 11 条错里 0 条与 Frame 有关；工作树去掉那 3 条 fluent 才冒出 1 条 CS1061，
  且三个缺口只算 1 点；补全后 11 → 10）。⇒ fluent 一族"补了几条"只能由 `api_gap` 与哨兵负责，
  探针上"没动"不许读成"没补"，"动 1 点"也不许读成"只补了 1 条"
- **名义 −32 / 探针 −2 的账是平的**：32 个清掉的名字里，语料以 `X(` 形态调用的只有
  `WithNavigation`(3) 与 Frame 那三条（且这 3 条结构性隐身），其余 28 条只以属性初始化器或压根不出现
  ⇒ `api_gap` 五面 355 → **323**，探针 real 34/29 → **32/27**、去重 489、卡点 460、CS1061 7→5
  （那 −2 的等式只有一条来源：基线 7 条 CS1061 里的 `NavigationViewElement.WithNavigation`
  与 `TitleBarElement.WithNavigation`，另 5 条 `ReactorWindow` 一字未动）
- 验证边界：库 Debug/Release 各 **0 警告 0 错误**、无头 **2457 项全绿**（本批 +132，四族新哨兵
  `TitleBarFamilyTests` / `FrameNavigationGuardTests` / `FrameWiringContractTests` / `XamlInteropContractTests`）、
  `port_diff` **55/41/14/0 一字未动**（这 11 个新文件是语义搬运，配对表里 `Hosting/` 一条都没有）、
  打包示例走隔离编译 **Gallery 0W/0E、Template 0W/0E**（配方本轮补的三条见 §24.11），
  另留一条诚实结论：`Template/MainPage.cs` 按**已发布的 alpha.11** 编译必报 2 条 `CS1503`
  ⇒ 示例的调用点 retyped 与下一个包发布耦合
- 明说没修 / 没验（全文见 `api-gap.md` §24.11/§24.12）：`ErrorBoundaryElement`（官方
  `Element.cs:1553` + `Reconciler.Mount.cs:796-820`）没有 ⇒ 我们 `Build` 的宽捕获比官方宽；
  `XamlInterop.Register` 与 `configure:` 入口没有；回退栈随 `Parameter` 增长且无清栈口子（官方同源）；
  菜单族仍整表重建（`ReconcileMenuItems` 那套原地更新没做）；`HeightOption=Tall` 那档改不动系统标题栏高度；
  顶栏拖拽与两个按钮的**手感**、主题/高对比度/减少动效翻转、多屏 DPI、面板轻扫关闭 —— 全挂真人

### W3.4（命令宿主一族 `CommandHost`）✅ 四档齐（2026-10-21 代码与三档 / 2026-10-22 第四档）
- 判定：**这一族全程能接**（`KeyboardAccelerators` / `Invoked` / `FocusManager` 两条读数 /
  `KeyboardAcceleratorPlacementMode`(17134) / `VisualTreeHelper` 全在 UWP 面上，投影现读）
  ⇒ 按逐条对齐官方行为做，没有一条原地保错
- 记录 + 工厂与官方逐字同形（`Element.cs:2882` / `Dsl.cs:1248`，唯一偏离 `sealed`），
  宿主走 handler（`Internal/Handlers.Commanding.cs` 新）：`Grid` + 协调器挂子树、
  条件写 `Hidden`、只有带 `Accelerator` 的命令进清单、委托里
  【判作用域 → `Handled` → `IsEnabled`】、`Unmount` 逐条真解绑再摘表，
  外加一条**本库自加的**优化（定义没变就复用原生对象、只换槽，与 `InputApplier` 同机制）
- 三条偏离全部成文并钉住：不照抄"拿不到 `XamlRoot` 就 return"（UWP 上会静默全灭）、
  不用平台 `ScopeOwner`（会丢"越界不咽事件"那半截官方语义）、记录 `sealed`
- **两条库级契约当场把它拦下**（订阅认领 + `Set` 覆盖）：新代码过了库编译与探针，
  却被 `EchoContractTests` 第十二道与 `SetContractTests` 各报一处 —— 前者补登记（代码本来对的，
  口径按"同一个方法体内"找配对），后者归入 `DecoratorSetExempt`
  （现读官方 `ElementExtensions.cs`：`CommandHostElement` 0 次，官方走 `Dsl.cs:1251` 的
  `RegDecorator`）⇒ 契约有电的实测证据，见 §25.5
- 哨兵新加一层**判据自校准**：次序 / 条件写 `Hidden` / `continue` 三条先跑官方原文再跑我们；
  这一步当场逼出"官方的 `if` 没有花括号"这个形状差，判据改成两支都认才两侧同时成立（§25.3）
- 读数：api_gap 五面 323 → **321**、探针 real 32/27 → **31/26**（去重 488 / 卡点 459，各 −1）、
  无头 2457 → **2496**、`port_diff` 55/41/14/0 一字未动、库 Debug/Release 各 0W/0E
- **第四档已完成**（2026-10-22，`UwpApp/CommandHostProbePage.cs` + `diag-command-host.ps1`，
  TestShell 下标 26）：七步、**19 条红线全绿、退出码 0**。那一版写的"三问"三问都有答案——
  焦点在里面真触发并咽掉（步 1/5/6）、焦点在外面放行链上下一位（步 3/7，控制组步 4 证明键真进来了）、
  `IsEnabled=false` 那一发是"咽掉不执行"（步 2 的 delta 空且根上兜底全程不涨）。
  前提①（快捷键挂在裸 `Grid` 上、焦点在子树里，UWP 会把 `Invoked` 交回来）**成立**
  ⇒ handler 不是死代码，不必改投 `ScopeOwner`
- **量具当场抓出一条库缺陷（不在这一族里）**：通用 fluent 路径 `InputApplier.Rebind` 的委托
  从不置 `e.Handled`，而 UWP 在没人置时把同一条组合键往**同一只**原生
  `KeyboardAccelerator` **派发两遍** ⇒ 一发 Ctrl+S 让回调跑两遍（步 4 实测 `canary+2`，
  原生对象上直挂的探针也响两回、两回 `handled=False` ⇒ 排除"库内重复订阅"）。
  官方两处同形都先置 `Handled` 再调回调（`CompositeLifecycle.cs:983`、
  `DockingNativeInterop.cs:206-218`），已照官方补上；钉它的是无头**第廿七道**
  `AcceleratorHandlerSwallowsTheChord` + 运行期红线 R18（修后：`canary+1`、探针响 1 回、`handled=True`）。
  详见 §25.6
- 第四档这批的读数：api_gap **321**、探针 real **31 点 / 26 名**、`port_diff` **55/41/14/0** 一格没动
  （改的是运行期行为，不加公开名），无头 2496 → **2499**
- **这一批第一次需要用户的手**：别的程序（本机 `ClashUWP`）占着前台时，
  `SetForegroundWindow` / `AttachThreadInput` / `SwitchToThisWindow` 三道连试 4 秒都不成，
  第四道（把自己那扇框架窗口最小化再恢复）成了；四道都不成时只剩"人工点一下 UwpApp 的窗口"
  （`-ForegroundWaitSec` 调大等人点）。§25.6 上一版那句"不需要用户动手"只对了一半。
  另外那两轮"七发全没投、所有 delta 全空"里 R16/R17 双双读成绿 ⇒ 空转与成功同形，
  所以 R18 判"正好响 1 回"，总闸门是 R0 + R1

### W4.1（real 桶零散六名 → 内联函数组件一族）✅ 四档齐（2026-10-22）
- 前置是"把六个零散名逐个读到官方行号"（`AccessibilityScanner` / `RenderEachTime` /
  `ValidationRuleDsl` / `ValidationVisualizerDsl` / `Animations` / `Microsoft.UI.Reactor.Diagnostics`），
  判下来 **一名能接、五名是五桩立项**——五名不同车的原因全是规模与耦合，没有一条是"平台做不到"
- 接上的那一族按官方逐字同形：`FuncElement`（`Element.cs:1616`）/ `MemoElement`（`:1622`，含
  `object?[]? Dependencies = null` 那个缺省）/ 工厂 `RenderEachTime`（`Dsl.cs:1240`）与
  `Memo`（`Dsl.cs:1177-1178` 的"空数组归一成 null"）；协调器三条 arm 全走同一条
  `UpdateComponent`（`Reconciler.Update.cs:220-225`）、挂载各建新 `RenderContext`
  （`Reconciler.Mount.cs:884` / `:923`）
- 四条语义一条不许凭记忆：both-null = 永不随父重渲染（`:2030` 注释原文）、`DepsEqual`
  **只有长度 + 逐项 `Equals`**（`:3097-3105`，没深比较、没委托特判）、**跳过那一轮仍换
  `node.Element`**（`:2039`，issue #151 stale-delegate guard）、依赖基线只在真渲染之后写
  （`:2188-2189`）⇒ 最后两条只能由第四档读出真值
- 架构改动：`ComponentNode.Instance`/`ComponentType` 改成可空、`Context` 改节点自带且 `required`、
  新增 `SourceElement` 与 `MemoDependencies`（类组件与内联组件共用同一张 `_componentNodes` 表）。
  这一步顺手修真 NRE：两处导航钩子原先读 `node.Instance.Context`，在 `RenderEachTime` 节点上必崩
- 无头 2499 → **2589**（+90，四面）：**判据拆两层**（能 Link 的 `InlineComponentPolicy` 真跑真值表，
  协调器那一半用大括号配平切方法体做文本判据 + 五发变异），因为测试工程是
  `EnableDefaultCompileItems=false` 的纯 BCL 工程，XAML 投影 Link 进来就是 CS0234
- 两处偏离成文（§26.3）：没有 `HasConsumedContextChanged`（`Reconciler.cs:2025`/`:2033`，
  类组件同账）；`KeyedMemoElement`（`Element.cs:1658` + `Dsl.cs:1180`）推迟——它要
  `ElementFactory<T>` 的按 key LRU，得先在 `Internal/NativeElementFactory.cs` 立 key 缓存
- 第五个真机量具：`UwpApp/InlineComponentProbePage.cs` + `diag-inline-component.ps1`
  （TestShell 下标 **27**，0..26 已有脚本在用），九步、**15 条红线全绿、退出码 0**。
  触发源全在应用内（父级 setState / 内联自 setState / 卸载重挂），不需要投键也不需要动系统设置
  ⇒ 这一族的第四档第一次能纯无人值守跑完
- 读数：api_gap 五面 321 → **317**（工厂 −2、元素 −2，修饰符 / 钩子 / 主题不动）、
  探针 real 31/26 → **30/25**（`RenderEachTime` 出列；去重错误 488 → **487**、独立卡点 459 → **458**），
  `port_diff` **55/41/14/0** 一字未动，库 Debug/Release 与 `UwpApp` x64 各 0W/0E。
  名义 −4 对探针 −1 **本该不对称**（`Memo` 在探针语料里没有调用点），两本账不互借
- 量具自己先红过两条：R4 / R6b 的失败文案"动的是 memo_stable"证明读数全程正确，
  根因是 PowerShell 把单元素数组**摊平成字符串**、`[0]` 取到首字符 ⇒ 假红与真红同形，
  修的是脚本不是结论（§26.7）

### W3（中活 B + 缓冲）
- 菜单数据族（`MenuFlyoutItemBase` + `MenuItems`）—— **`CommandHost` 已在 W3.4 关闭**（−1 点 / −1 名）；
  菜单这一族本批没做的原因不是"接不到"，是**形状要先拍板**。两侧现读的落差是这样的：
  官方是**数据记录族**——抽象基类 `abstract record MenuFlyoutItemBase`（`Element.cs:2819`）
  + 五个 `…Data`（`:2820` `MenuFlyoutItemData` … `:2837` `RadioMenuFlyoutItemData`）
  + `MenuFlyoutContentElement(MenuFlyoutItemBase[])`，工厂 `MenuItems(params MenuFlyoutItemBase[])`
  在 `Dsl.cs:1048`，`MenuItem(string text, Action? onClick = null, string? icon = null)` 在 `:1064`；
  我们已是**元素记录族**（`MenuFlyoutItemElement:34` / `Separator:50` / `SubItem:76` /
  `Toggle:103` / `Radio:140`，全在 `Elements.Menus.cs`），工厂形参次序与数量都不同
  （`Factories.Menus.cs:28`：`(text, icon, onClick, acceleratorText, isEnabled)`），
  连 `MenuBarItemData` 的形参也是 `IReadOnlyList<Element?>` 而不是 `MenuFlyoutItemBase[]`，
  且 `MenuFlyoutContentElement` 这个名字我们**根本没有**（这就是探针里 `MenuItems` 那一点）。
  ⇒ 两套并存会造出两份清单；adopt 官方形状要动的仓内调用面，本轮 grep 实测的量级是
  `MenuItem(` **54 行** + `MenuItems(` **4 行** + 三个 `MenuFlyout*Element` 类型名 **7 行**
  （均已滤掉声明行与文档注释）。**先量清影响面再动**，与图标模型分歧同一档
- Validation DSL（2 名）、Diagnostics 命名空间（773 行，看是否值得整目录搬——先只补 `source-map-explorer` 用到的那几个入口）
- record 属性层 3 名 / 10 点（`ButtonElement.Resources`(7) `StackElement.Resources`(1) `AccessibilityScanner`(2)）——
  `ImageElement.AccessibilityHidden`(2) 已在 P1 关闭，`BorderElement.RequestedTheme`(2)
  `StackElement.RequestedTheme`(1) `TextBlockElement.LiveRegion`(1) 已在 W1.5 关闭。
  **`Resources` 这一族不是"补一条 fluent"**：官方是 `ResourceBuilder` + 记录级 `ResourceOverrides`
  + `ApplyResourceOverrides` 注入 `fe.Resources[key]` + `ResourceOverridesEqual` + 两处"带 `ThemeRefs` 不许走快路径"。
  `ThemeRef` 本库早就有（`Core/Theme.cs:35`）⇒ 整套做，不必先拍板；缺的就是那四件
  （`api-gap.md` §20.5 / `official-parity.md` §C5）
- 图标模型分歧（`IconData` vs 元素记录，见 P2 行末那条）：先量清"改五工厂"与"给 `IconData`↔元素显式转换"两条路的调用点影响面，再决定动哪一侧；**这是 P2 里唯一会打散既有示例的一族**，排在窗口族与菜单族之后
- 吞报显形补丁（每补一批顶一批，本周围进缓冲）
- 周末：**核心示例集（排除 Charting / 外部包 app）编译零错误**

### W4（收尾 + 行为验收）
- **W4.1 已关闭**（内联函数组件一族，见上面那节与 §26）；real 桶 **30 点 / 25 名**
- 下一批按 §26.6 那张表排队，第一名是 **`AccessibilityScanner`**：747 行单文件、平台无关、
  卡 2 点，唯一要换的官方写法是 `AccessibilityScanner.cs:326` 那段按 child 类型的 switch
  ——我们已经有 `IElementHandler.ChildrenOf`，搬的时候用它替，别把 WinUI 3 的类型表抄进来
- 其后：Validation 一族（`ValidationRule.cs:27` + `ValidationVisualizer.cs:55`，整个目录现读
  **3333 行**）、`Animations`（`Animation.cs:60`，95 + 101 行，但**必须与协调器的 ambient 事务
  一起做**，单独补类是死代码）、`Microsoft.UI.Reactor.Diagnostics`（`Core/Diagnostics/` 五支文件
  现读 **1065 行**，先只补 `source-map-explorer` 用到的入口；ETW 那 509 行能不能落 UWP 要现查，
  不许先声明"平台做不到"）、`KeyedMemoElement`（要先在 `Internal/NativeElementFactory.cs` 立 key LRU）
- P3 收口：`InfiniteResource`、2 个只编不跑文件、其余逐行相同文件真机验收
- 产出"行为认账清单"（哪些行为两边天然一致、哪些永久差一层）

---

## 3. 到不了的两项（写进文档，避免反复被问）

1. **全部 354 文件永远到不了** —— Charting 6 app（数千行立项）+ `wct-controls` 卡的全是 `CommunityToolkit.WinUI`（UWP 无）+ 外部 SDK（Copilot/Sqlite/Win2D 部分 UWP 不可用）。除非把"兼容"重定义为"用户自装对应 UWP 包后能编"。
2. **行为一致永远差一层** —— 官方跑 WinUI 3，我们跑 UWP + WinUI 2 双层；回声抑制 / 闸门 / 转场 / 选中纠正同一份代码两边跑结果不同，且消除不了（官方 `src` 无 `WinUI2|WINDOWS_UWP|#if UWP` 条件编译可复用）。

---

## 4. 关键假设与风险

- **节奏外推非承诺**：按近 4 天实际（4–5 族/周）外推，P1–P2 编译面约 3 周；**吞报效应**会让缺口分批显形（本轮实测：real 从 26 点显形到 42 点），实际批数只多不少 → 留 1 周缓冲。
- **行为验证是隐性成本**：A 类条目教训——编过 ≠ 跑过。每个族补完还要真机/台架验，不计入编译排期；而本仓库的打包示例禁止原地 CLI 构建，真机手感只能用户在 VS 里跑。
- **Charting 是范围决策不是能力缺口**：搬它 = 数千行立项，不在本计划内，需单独拍板。
- **桥接别名表已随包交付**：`global using` 不跨程序集，已通过 NuGet `contentFiles`（`contentFiles\cs\any\Reactor.Uwp\`）注入消费方，装包即用，无需手改。**但它只救简单名写法**，命名空间前缀写法必须走改写脚本——这两条腿缺一不可，别把"桥接已交付"读成"写法层已清零"。
- **尺子的前提**是库编得过：探针刻意 `BuildProjectReferences=false` 换速度，代价是库坏掉时它会静默吃旧 dll。闸门已加（库失败 `exit 1`），任何一次"读数变了"的声明都要确认那一次闸门没跳过。
- **分桶判据看的是名字，不是意思**：元数在计数前被剥掉（边界 2），所以官方 `Page<TItem, TCursor>` 与 XAML 页基类 `Page` 在 real 桶里是同一个字符串——`Page`(3 点) 就是这条的实测代价（占"real 独占文件"的一半）。现行处置是让探针**自己点名**（审计段列同名 + 错误码 + 人工结论），排期前先读那张表，别拿桶数直接当队列。反向的坑也在边界 4 写着：winmd 字符串堆装 TypeRef，极短名字可能被误判进写法层。

---

## 5. 即刻可执行的下一步（等你拍板）

| 选项 | 动作 | 收益 |
|---|---|---|
| **（P0 已完成）** | 桥接别名表 + 改写脚本 + 库的 `Compile Remove` + 探针致命闸门 + 两个审计段 | 消费方 NuGet 装包即获桥接；探针读数从此可信、同名撞车会自己点名 |
| **（富文本一族已完成）** | 裸记录树 + 八条工厂 + fluent + 真渲染 + `RichTextFamilyTests` 哨兵 | real 桶 `RichTextParagraph`(2) 关闭；§C5 新增三条真机账 |
| **（P1 已完成，2026-10-19）** | `Header` 六条 fluent 重载 + `Core.IconElement` 与 `Icon` 三条工厂（含 resolver / handler / `CanReuse` 钩子）+ `.AccessibilityHidden()` 简写 + 四组哨兵 | real 42→**38** 点、29→**26** 名（比承诺多收一名，见 W1）；顺带把"限定名反查"这条尺子盲区补上 |
| **（P1.5 已完成，2026-10-19，`2aafb8c`）** | 名字层三条别名 `RequestedTheme` / `LiveRegion` / `WithContextFlyout`（三条都是转发到既有实现）+ `FluentAliasTests` 28 项 | real 38→**33** 点、26→**22** 名；api_gap 名义缺口 414→**411**；顺带记下 CS0119 那条坑与 `ContextMenu` 槽名分歧 |
| **（G 已完成，见 W2/§21）** | `Resources` 一族：`ResourceBuilder`（88 行，五条 `Set`）+ 记录级 `ResourceOverrides` + `ApplyResourceOverrides` 注入 `fe.Resources[key]` + `ResourceOverridesEqual` + 两处"带 `ThemeRefs` 不许走快路径" | 队列里曾最大的一块：8 点 / 2 名（`ButtonElement.Resources`(7) + `StackElement.Resources`(1)）**已出列**——现行 real 桶（31 点 / 26 名）里两个 `*.Resources` 一条不剩。**只补 fluent 名字不做注入 = 假旋钮**（`api-gap.md` §20.5） |
| **H（已完成，2026-10-22）** | `CommandHost` 的**第四档**：`UwpApp/CommandHostProbePage` + 新脚本 `diag-command-host.ps1`（这套量具里唯一一条从外面投键的） | 四档齐：19 条红线全绿（退出码 0），那一版"三问"三问都有答案；顺带量出一条库缺陷——通用 fluent 快捷键路径不置 `e.Handled`，UWP 于是把同一条组合键**派发两遍**（一发 Ctrl+S 跑两遍回调），已按官方两处同形补上并配第廿七道哨兵（§25.6）。**一处确实占了用户的手**：别的程序占着前台且四道招数都不成时，得人工点一下 UwpApp 那扇窗口 |
| **H′（下一批，不需拍板）** | 把红线 R18 那套投键量具接到 `MenuItems` / `MenuFlyout` 那一族上：先按选项 I 定形状，再取第四档 | real 桶里 `MenuFlyoutItemBase`(1) + `MenuItems`(1) 现在是"名字与调用点都还没有"的状态，形状一旦定下来就得同批补真机凭证，不能只靠无头哨兵收尾 |
| **I（要你拍板）** | 菜单数据族形状：adopt 官方 `MenuFlyoutItemBase` + 五个 `…Data`（≈65 行调用点要动），还是保留我们的元素记录、只补 `MenuFlyoutContentElement` + `MenuItems` 两个名字做兼容层 | 决定 real 桶里 `MenuFlyoutItemBase`(1) + `MenuItems`(1) 怎么关，也决定 `regedit` 那个 app 能不能搬。**这是 API 决策不是补漏**，两侧现读落差已列在 W3 第一条 |
| **D（推荐，成本最低）** | P4：别名表补 `Window`/`Application`/`LaunchActivatedEventArgs` | writestyle 92 点里的 13 点，不动库 API；与 P1 之后任何一族都不冲突 |
| C（要你拍板） | P2-a：要不要按官方形状放开公共扩展面（`public Reconciler` + `RegisterType<TElement,TControl>(mount,update,unmount)`） | 决定 `monaco-editor`/`regedit` 两个 app 能不能搬，也决定"第三方控件接入"这堵墙拆不拆；**这是 API 决策不是补漏** |
| F（要你拍板） | 图标模型分歧：五个同名工厂（`SymbolIcon`/`FontIcon`/`BitmapIcon`/`PathIcon`/`ImageIcon`）返回元素 vs 官方返回 `IconData`，官方那七处 `IconData? IconElement` 槽我们收 `Element` | 两条路都要打散既有调用点：改工厂返回类型，或给 `IconData`↔元素补显式转换。**不动它，`Icon(FontIcon("…"))` 这类写法在两边永远不同形**（本批 CS1503 30→31 就是它第一次出声） |
| E | 先定 Charting / 外部包的范围边界 | 锁定"核心示例集"定义，避免排期漂移 |
