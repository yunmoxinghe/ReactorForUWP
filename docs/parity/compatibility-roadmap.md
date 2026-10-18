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

**按文件反推（排期真正该看的数）**：只有 1 个卡点的文件 97 个，其中 **real 独占 6 个**——补 `Page` 转绿 3 个文件、补 `Reconciler` 1 个、补 `Diagnostics` 1 个、补 `MenuFlyoutItemBase` 1 个。这 6 个就是 P1 的靶子。

---

## 1. 主计划表（分阶段）

| 阶段 | 周期 | 任务 | 交付物 | 里程碑 | 风险 |
|---|---|---|---|---|---|
| **P0 脚手架（已完成）** | W0（1–2 天） | ① 桥接别名表做成 NuGet `contentFiles` 自动注入<br>② 写 `Microsoft.UI.*`→`Windows.UI.*` 改写脚本（保留 `Controls` 一支）<br>③ 探针永久引入别名表 | `Reactor.uwp/MigrationBridge/Usings.cs` + csproj contentFiles + `tools/migration/rewrite_usings.ps1` | 别名表随包交付；改写脚本 dry-run 167 文件 / 259 处命中、0 处误伤 Controls | ~~低~~ **实际踩坑**：别名表被 glob 编进本库 ⇒ 全库 CS1537 编不过，而探针吃旧 dll 照出读数。已修：`Compile Remove` + 探针库失败 `exit 1` 闸门 |
| **P1 快赢** | W1 | `Page`(3 点 / 3 文件) `Reconciler`(2) `Diagnostics`(1) `MenuFlyoutItemBase`(1)——这四个是 real 独占文件的全部靶子；顺带 `CommandHost`(1) `Header`重载(1) `Icon`(1) | 补 7 名 / 10 点，转绿 6 个整文件 | 单文件 app 基本全绿；`TestApp/Demos` 转绿过半 | 低–中（吞报显形） |
| **P2 中活** | W2–W3 | 窗口与钩子族 11 点：`WindowSpec`(2) `UseWindow` `UseWindowPosition` `UseWindowSize` `UseReducedMotion` `UseColorScheme` `UseIsDarkTheme` `TitleBar/NavigationView.WithNavigation`(各 1) `StackElement.WithContextFlyout`<br>a11y / record 属性层 16 点：`ButtonElement.Resources`(7) `StackElement.Resources`(1) `AccessibilityScanner`(2) `BorderElement.RequestedTheme`(2) `StackElement.RequestedTheme`(1) `ImageElement.AccessibilityHidden`(2) `TextBlockElement.LiveRegion`(1)<br>Validation DSL 2 点、`Animations` `MenuItems` `RenderEachTime` 3 点 | 补余下 22 名 / 32 点 | **核心示例集（排除 Charting/外部包 app）编译零错误** | 中（吞报分批显形，留缓冲） |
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

### W1（快赢周）
- 补 `Page`(3 文件) `Reconciler`(2) `Diagnostics`(1) `MenuFlyoutItemBase`(1) `CommandHost`(1) `Header`重载(1) `Icon`(1)
- 周末读数目标：real 42→32 点、29→22 名；零错误 214→~220

### W2（中活 A）
- 窗口与钩子族一整组（`WindowSpec`/`UseWindow`/`UseWindowPosition`/`UseWindowSize`/`UseReducedMotion`/`UseColorScheme`/`UseIsDarkTheme`）
- `TitleBar/NavigationView.WithNavigation` `StackElement.WithContextFlyout`
- `a11y` 全族 + 富文本一族 **运行时** 验收（不再只编不跑；这两族都有只能真机看的账）
- 周末：核心 app 大面积转绿

### W3（中活 B + 缓冲）
- Validation DSL（2 名）`Animations` `MenuItems` `RenderEachTime`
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
- **尺子的前提是库编得过**：探针刻意 `BuildProjectReferences=false` 换速度，代价是库坏掉时它会静默吃旧 dll。闸门已加（库失败 `exit 1`），任何一次"读数变了"的声明都要确认那一次闸门没跳过。

---

## 5. 即刻可执行的下一步（等你拍板）

| 选项 | 动作 | 收益 |
|---|---|---|
| **（P0 已完成）** | 桥接别名表 + 改写脚本 + 库的 `Compile Remove` + 探针致命闸门 | 消费方 NuGet 装包即获桥接；探针读数从此可信 |
| **（富文本一族已完成）** | 裸记录树 + 八条工厂 + fluent + 真渲染 + `RichTextFamilyTests` 哨兵 | real 桶 `RichTextParagraph`(2) 关闭；§C5 新增三条真机账 |
| B（推荐，进 P1） | 补 `Page`(3) `Reconciler`(2) `Diagnostics`(1) `MenuFlyoutItemBase`(1) `CommandHost`(1) `Header`重载(1) `Icon`(1) | 一批转绿 6 个整文件（前四个是 real 独占文件的全部），单文件 app 基本全绿 |
| C | 先定 Charting / 外部包的范围边界 | 锁定"核心示例集"定义，避免排期漂移 |
| D | P4：别名表补 `Window`/`Application`/`LaunchActivatedEventArgs` | writestyle 92 点里的 13 点，成本低、不动库 API |
