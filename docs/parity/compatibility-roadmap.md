# 官方示例集兼容推进计划表

> 基准：探针实测 @ `4dbfe45`（库的 `Compile Remove` 修好 + 探针致命闸门 + 富文本一族落地；354 个官方 `.cs` 示例文件）
> 口径：官方 samples → 我们库（UWP + WinUI 2 双层）
> 节奏基准：近 4 天完成约 4–5 个 API 族（`.Set` 三层 75 重载 + Flex 语法 + a11y 全族 + 10 个文本斜坡工厂 + 测试文档 + 富文本一族）

## 0. 现状读数（必须对齐的前提）

| 指标 | 值 |
|---|---|
| 示例文件总数 | 354 |
| 编译零错误 | **214（61%）** |
| 可搬动（零错误 + 只卡形状码） | **219** |
| 脏文件 | 140 |
| 去重后错误 / 独立卡点 / 分桶覆盖 | 499 条 / 470 点 / 421 个「名字 × 位置」对 |
| 脏文件分桶 | writestyle **92 点 / 34 名** / real **42 点 / 29 名** / otherpkg **219 点 / 19 名** / external **68 点 / 47 名** |

> 读数口径：探针在 `tests/Reactor.Migration` 工程**永久引入**桥接别名表（`Reactor.uwp/MigrationBridge/Usings.cs`），并且现在带致命闸门——**库编译失败时探针直接 `exit 1`，不再拿旧 dll 出声**。所以上表是"库真编得过"前提下的消费方一线读数。

**旧读数作废清单（写在这里，防止再被拿去对比）：**

| 曾写过的数 | 为什么不再引用 |
|---|---|
| 「零错误 212→214 是桥接别名表的功劳」 | `a9bd11c` 那次实测时**整个库编不过**：本工程没关 `EnableDefaultCompileItems`，`MigrationBridge/Usings.cs` 被默认 glob 编进本库，和 `Handlers.Pivot.cs` / `Handlers.Tabs.cs` 的同名文件级别名相撞（CS1537）。而探针每组是 `BuildProjectReferences=false`，于是吃着**上一份旧 dll** 照样出读数。214 这个数今天仍然成立，但它是「库修好 + 桥接引入探针 + 富文本一族落地」三件事同批的读数，**桥接单独的贡献没有在带闸门的条件下复测过**。 |
| 「writestyle 桶 177 点全清零」 | 算术上不可能：别名表只有 14 条**类型级**别名，且设计上（红线 1 / 红线 4）绝不做命名空间级别名——`Microsoft.UI.Text` 这种带点的名字做别名就是 CS1002。别名表只清掉的是简单名写法那一族（`Panel` / `Symbol` / `UserControl` 等，见 real 桶旧名单里这三条已消失）。今天剩下点数最大的两项恰好全在别名管不到的那一侧：`Microsoft.UI.Xaml.Media.Animation`(20) / `Microsoft.UI.Text`(7)，它们要靠 `tools/migration/rewrite_usings.ps1` 改文件。 |
| 「writestyle 0 / external 160 点 / real 44 点 / 30 名」 | 同一次作废读数的产物。并且它的**分桶本身不可复现**：`run_probe.sh` 自 `6a0d345` 起一字未改、元数据面判据（平台 UnionMetadata + Mux winmd）也一样，可同一个名字 `Microsoft.UI.Xaml.Media.Animation`(20 点) 在那次落在 external、今天落在 writestyle——旧读数把一批写法层名字错记进了 external 和 real（旧 real 名单里的 `Panel` `Symbol` `UserControl` 今天全在 writestyle）。 |
| 「吞报解除，real 从 21 名显形到 30 名是预期内显影」 | 显影效应本身是真的（旧 real 26 点 / 21 名 → 今天 42 点 / 29 名，`ButtonElement.Resources`(7) 这类 body 层缺口确实是被声明级错误压住后顶出来的），但"30 名"这个数是混了错桶的产物，现行数是 **29 名**。 |

**四桶性质与归属（现行数）：**

| 桶 | 点数 / 名数 | 谁改 | 清零路径 |
|---|---|---|---|
| writestyle | 92 / 34 | 消费方脚手架 | 两条腿：简单名写法靠桥接别名表（`MigrationBridge/Usings.cs`，随 NuGet `contentFiles` 注入，已实测清掉 `Panel`/`Symbol`/`UserControl` 一族）；**带点的命名空间前缀写法只能靠 `rewrite_usings.ps1` 改文件**（`Microsoft.UI.Xaml.Media.Animation` 20、`Microsoft.UI.Text` 7 在这一支）。另有 `Window`(7) / `Application`(3) / `LaunchActivatedEventArgs`(3) 三个名字**根本不在别名表里**，属下一批要补的别名。 |
| real | 42 / 29 名 | **我们补 API** | 真缺口，逐族补（见 P1–P2） |
| otherpkg | 219 / 19 | 范围决策 | Charting 157 + Wrappers 25 = 立项搬库 |
| external | 68 / 47 | 不是我们的账 | Copilot SDK / Sqlite / CommunityToolkit.WinUI / Win2D（部分 UWP 不可用） |

**real 桶具名缺口（29 名 / 42 点，探针实测全列）：**
`ButtonElement.Resources`(7) `Page`(3) `AccessibilityScanner`(2) `BorderElement.RequestedTheme`(2) `ImageElement.AccessibilityHidden`(2) `Reconciler`(2) `WindowSpec`(2) `Animations`(1) `CommandHost`(1) `Header`重载(1) `Icon`(1) `MenuFlyoutItemBase`(1) `MenuItems`(1) `Validation.ValidationRuleDsl`(1) `Validation.ValidationVisualizerDsl`(1) `Reactor.Diagnostics`(1) `NavigationViewElement.WithNavigation`(1) `RenderEachTime`(1) `StackElement.RequestedTheme`(1) `StackElement.Resources`(1) `StackElement.WithContextFlyout`(1) `TextBlockElement.LiveRegion`(1) `TitleBarElement.WithNavigation`(1) `UseColorScheme`(1) `UseIsDarkTheme`(1) `UseReducedMotion`(1) `UseWindow`(1) `UseWindowPosition`(1) `UseWindowSize`(1)

> 与旧名单的差集，逐个有出处：`RichTextParagraph`(2) 本轮富文本一族关闭；`Panel`(1) `Symbol`(1) `UserControl`(1) 是错桶产物（它们是 writestyle 的名字，别名表已覆盖）；新增的 `StackElement.Resources`(1) `StackElement.WithContextFlyout`(1) `TextBlockElement.LiveRegion`(1) `UseColorScheme`(1) `UseIsDarkTheme`(1) 是声明级错误解除后新显形的 body 层缺口。

**本轮改判（探针已把它做成审计段：`migration-blockers.md` 的"审计：real 里与 UWP 面同名"）：**

`Page`(3 点) **不是缺口**。三处卡点全是 `class X : Page`——XAML 页基类，UWP 面上就有 `Windows.UI.Xaml.Controls.Page`；官方那个分页载荷 `Page<TItem, TCursor>`（`Core/InfiniteResource.cs:11`）我们早就搬了（`Reactor.uwp/Core/InfiniteResource.cs`）。判据把两个东西记成了一个，因为**元数在计数前就被剥掉**（边界 2），名字层分不出来。这三份文件还都是 `.xaml.cs`：`InitializeComponent()` 由兄弟 `.xaml` 的生成器提供，而探针工程是 `Library`、没有 XAML 管线 ⇒ **它们在探针里永远编不过**（现在被基类那层的声明级错误吞着，坑 6）。

- 所以**有效队列 = 39 点 / 28 名**；探针照旧报 42 / 29，**不改桶**——换桶要重算新旧读数的等式（脚本头注坑 8），审计段只增信息。
- 同批被点名的另外四个名字经核对**是真缺口**，别跟着 `Page` 一起误判：`MenuFlyoutItemBase`（官方 `Core/Element.cs:2819` 确实声明了同名 abstract record，补时要防与 `Windows.UI.Xaml.Controls.MenuFlyoutItemBase` 撞 CS0104）、`Icon` / `Animations` / `MenuItems`（都响 CS0103 = 缺工厂 / 缺静态成员，不是缺类型）。

**按文件反推（排期真正该看的数）**：只有 1 个卡点的文件 97 个，其中 real 独占 6 个——但 `Page` 那 3 个刚被改判出局，**真靶子是 3 个**：`Reconciler`(1 文件)、`Microsoft.UI.Reactor.Diagnostics`(1 文件)、`MenuFlyoutItemBase`(1 文件)。逐个量过口径之后它们都不"快"：`Reconciler` 要动公共扩展面（见 P2-a）、`Diagnostics` 是官方 `src/Reactor/Diagnostics/` 一整目录 773 行、菜单族是数据记录族。

---

## 1. 主计划表（分阶段）

| 阶段 | 周期 | 任务 | 交付物 | 里程碑 | 风险 |
|---|---|---|---|---|---|
| **P0 脚手架（已完成）** | W0（1–2 天） | ① 桥接别名表做成 NuGet `contentFiles` 自动注入<br>② 写 `Microsoft.UI.*`→`Windows.UI.*` 改写脚本（保留 `Controls` 一支）<br>③ 探针永久引入别名表 | `Reactor.uwp/MigrationBridge/Usings.cs` + csproj contentFiles + `tools/migration/rewrite_usings.ps1` | 别名表随包交付；改写脚本 dry-run 167 文件 / 259 处命中、0 处误伤 Controls | ~~低~~ **实际踩坑**：别名表被 glob 编进本库 ⇒ 全库 CS1537 编不过，而探针吃旧 dll 照出读数。已修：`Compile Remove` + 探针库失败 `exit 1` 闸门 |
| **P1 快赢（重排过：原来的"快赢"不存在了）** | W1 | `Header`(重载) 1 点：官方 `Elements/ElementExtensions.cs` 六条 fluent（1463 TextBox / 1503 ComboBox / 1535 Slider / 1560 ToggleSwitch / 1606 PasswordBox / 1620 AutoSuggestBox），我们**一条 `Header(this …)` 都没有**，只有记录上的 `Header` 属性；`Icon` 1 点：官方 `Dsl.cs:1956/1959/1962` 三条工厂 + `Core.IconElement`（`IconData` 一族我们已经搬在 `Core/IconData.cs`） | 补 2 名 / 2 点 | 两处签名级补丁，不动架构 | 低 |
| **P2-a 公共扩展面** | W2 | `Reconciler`(2 点 / 1 文件)：官方 `Core/Reconciler.cs:31` 是 `public sealed partial class`，第三方控件靠 `RegisterType<TElement, TControl>(mount, update, unmount)`（:1061）注册；我们是 `internal sealed class Reconciler`（`Reactor.Uwp.Internal`）+ `ElementHandler.Register<TElement, THandler>()` 静态表——**两条路不同形**，这不是"改个修饰符"能了事的，是"第三方控件接入面"这一整个决定 | 公共面 + 注册语义对齐 | `monaco-editor` / `regedit` 这类自定义元素示例能编 | **高**（碰公共 API 形状，需拍板） |
| **P2 中活** | W2–W3 | 窗口与钩子族 11 点：`WindowSpec`(2) `UseWindow` `UseWindowPosition` `UseWindowSize` `UseReducedMotion` `UseColorScheme` `UseIsDarkTheme` `TitleBar/NavigationView.WithNavigation`(各 1) `StackElement.WithContextFlyout`<br>a11y / record 属性层 16 点：`ButtonElement.Resources`(7) `StackElement.Resources`(1) `AccessibilityScanner`(2) `BorderElement.RequestedTheme`(2) `StackElement.RequestedTheme`(1) `ImageElement.AccessibilityHidden`(2) `TextBlockElement.LiveRegion`(1)<br>菜单数据族（`MenuFlyoutItemBase` + `MenuItems` + `MenuFlyoutContentElement`，官方 `Element.cs:2817-2840` 那组**数据记录**，我们目前是 `MenuFlyoutItemElement` 那种元素形状——同形分歧，不许用继承垫片糊过去）<br>命令宿主（`CommandHost` 1 点：`Core.CommandHostElement` + `Core.Command[]`）<br>内联函数组件（`RenderEachTime` 1 点：官方 `FuncElement` 走 `MountFuncComponent` + 独立 hook 作用域 + `Element.cs:947` 的相等 arm）<br>`Animations`（官方 `Core/Animation.cs` 95 行，`Animate(kind, action)` 环境事务栈）<br>Validation DSL 2 点<br>Diagnostics 命名空间（官方 `src/Reactor/Diagnostics/` 一整目录 **773 行**，与我们已有的 `Microsoft.UI.Reactor.Core.Diagnostics` 是**两个命名空间**） | 补 25 名 / 35 点。等式闭合：有效队列 28 名 / 39 点 = P1（2 名 / 2 点）+ P2-a（1 名 / 2 点）+ 本行（25 名 / 35 点）；42/29 是探针口径，多出的 `Page` 3 点 / 1 名已改判不计 | **核心示例集（排除 Charting/外部包 app）编译零错误** | 中–高（吞报分批显形，留缓冲） |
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

### W1（真·快赢周）
- `Header` 六条 fluent 重载（官方 `ElementExtensions.cs` 行号见 P1 行）+ `Icon` 三条工厂（`Dsl.cs:1956/1959/1962`，`IconData` 已在库内）
- 同周并行开 P2-a 的**拍板**：公共扩展面要不要按官方形状放开（`public Reconciler` + `RegisterType`），这一条决定 `monaco-editor` / `regedit` 两个 app 的成败，也决定"第三方控件接入"这条墙要不要拆
- 周末读数目标：real 42→40 点、29→27 名（`Page` 那 3 点属探针口径，不计进度）
- **不再承诺"一批转绿 6 个文件"**：那 6 个里有 3 个是 `.xaml.cs`，探针里永远编不过

### W2（中活 A）
- 窗口与钩子族一整组（`WindowSpec`/`UseWindow`/`UseWindowPosition`/`UseWindowSize`/`UseReducedMotion`/`UseColorScheme`/`UseIsDarkTheme`）
- `TitleBar/NavigationView.WithNavigation` `StackElement.WithContextFlyout`
- `Animations`（官方 95 行环境事务栈）+ `RenderEachTime`/`FuncElement`
- `a11y` 全族 + 富文本一族 **运行时** 验收（不再只编不跑；这两族都有只能真机看的账）
- 周末：核心 app 大面积转绿

### W3（中活 B + 缓冲）
- 菜单数据族（`MenuFlyoutItemBase` + `MenuItems`）+ 命令宿主（`CommandHost`）
- Validation DSL（2 名）、Diagnostics 命名空间（773 行，看是否值得整目录搬——先只补 `source-map-explorer` 用到的那几个入口）
- record 属性层 7 名（`ButtonElement.Resources`(7) `StackElement.Resources`(1) `AccessibilityScanner`(2) `BorderElement.RequestedTheme`(2) `StackElement.RequestedTheme`(1) `ImageElement.AccessibilityHidden`(2) `TextBlockElement.LiveRegion`(1)）
- 吞报显形补丁（每补一批顶一批，本周围进缓冲）
- 周末：**核心示例集（排除 Charting / 外部包 app）编译零错误**

### W4（收尾 + 行为验收）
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
| B（推荐，进 P1） | `Header` 六条 fluent 重载 + `Icon` 三条工厂（`IconData` 已在库内，是两处签名级补丁） | real 42→40 点、29→27 名；不动架构，一两天收口 |
| C（要你拍板） | P2-a：要不要按官方形状放开公共扩展面（`public Reconciler` + `RegisterType<TElement,TControl>(mount,update,unmount)`） | 决定 `monaco-editor`/`regedit` 两个 app 能不能搬，也决定"第三方控件接入"这堵墙拆不拆；**这是 API 决策不是补漏** |
| D | P4：别名表补 `Window`/`Application`/`LaunchActivatedEventArgs` | writestyle 92 点里的 13 点，成本低、不动库 API |
| E | 先定 Charting / 外部包的范围边界 | 锁定"核心示例集"定义，避免排期漂移 |
