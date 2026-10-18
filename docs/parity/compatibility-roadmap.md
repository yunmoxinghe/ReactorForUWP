# 官方示例集兼容推进计划表

> 基准：探针实测 @ `8dcc5ee`（354 个官方 `.cs` 示例文件）
> 口径：官方 samples → 我们库（UWP + WinUI 2 双层）
> 节奏基准：近 4 天完成约 4–5 个 API 族（`.Set` 三层 75 重载 + Flex 语法 + a11y 全族 + 10 个文本斜坡工厂 + 测试文档）

## 0. 现状读数（必须对齐的前提）

| 指标 | 值 |
|---|---|
| 示例文件总数 | 354 |
| 编译零错误（裸搬） | 212（60%） |
| 编译零错误（+桥接别名表，已落地） | **214（61%）** |
| 可搬动（零错误 + 只卡形状码） | 219 |
| 脏文件 | 140 |
| 脏文件分桶 | writestyle **0**（桥接已清零）/ real **44 点 / 30 名** / otherpkg 219 点 / external 160 点 |

> 读数口径：探针已在 `tests/Reactor.Migration` 工程**永久引入**桥接别名表（`Reactor.uwp/MigrationBridge/Usings.cs`），所以下表"已落地"就是指纹一线的真实消费方读数，不是乐观估计。

**四桶性质与归属：**

| 桶 | 点数 | 谁改 | 清零路径 |
|---|---|---|---|
| writestyle | **0**（已清零） | 消费方脚手架 | 桥接别名表（`MigrationBridge/Usings.cs`，类型级别名，随 NuGet contentFiles 注入）已实测清零 |
| real | 44 / 30 名 | **我们补 API** | 真缺口，逐族补（见 P1–P2） |
| otherpkg | 219 | 范围决策 | Charting 157 + Wrappers 25 = 立项搬库 |
| external | 160 | 不是我们的账 | Copilot SDK / Sqlite / CommunityToolkit.WinUI / Win2D（部分 UWP 不可用） |

**real 桶具名缺口（30 名，探针实测 `bucketed.txt` 去重）：**
`ButtonElement.Resources`(7) `Page`(3) `AccessibilityScanner`(2) `BorderElement.RequestedTheme`(2) `ImageElement.AccessibilityHidden`(2) `Reconciler`(2) `RichTextParagraph`(2) `WindowSpec`(2) `Animations`(1) `CommandHost`(1) `Header`重载(1) `Icon`(1) `MenuFlyoutItemBase`(1) `MenuItems`(1) `ValidationRuleDsl`(1) `ValidationVisualizerDsl`(1) `Diagnostics`(1) `NavigationViewElement.WithNavigation`(1) `RenderEachTime`(1) `StackElement.RequestedTheme`(1) `TitleBarElement.WithNavigation`(1) `UseReducedMotion`(1) `UseWindow`(1) `UseWindowPosition`(1) `UseWindowSize`(1) `Panel`(1) `Symbol`(1) `UserControl`(1) `MenuFlyoutItemBase` 等（共 30，完整见 `bucketed.txt`）

> 注：早期估计的"21 名"是吞报未解除时的读数；桥接别名表落地后吞报解除，body 层缺口（`ButtonElement.Resources`(7) 等）显形，real 桶涨到 30 名——这是预期内的"显影效应"，已计入 P2 缓冲。

---

## 1. 主计划表（分阶段）

| 阶段 | 周期 | 任务 | 交付物 | 里程碑 | 风险 |
|---|---|---|---|---|---|
| **P0 脚手架（已完成）** | W0（1–2 天） | ① 桥接别名表做成 NuGet `contentFiles` 自动注入<br>② 写 `Microsoft.UI.*`→`Windows.UI.*` 改写脚本（保留 `Controls` 一支）<br>③ 探针永久引入别名表 | `Reactor.uwp/MigrationBridge/Usings.cs` + csproj contentFiles + `tools/migration/rewrite_usings.ps1` | 零错误 212→**214**（可搬 219）；**writestyle 桶清零**；探针读数=消费方真实读数 | 低 |
| **P1 快赢** | W1 | `Page`(3 文件) `Reconciler`(2) `RichTextParagraph`(2→UserControls 全绿) `MenuFlyoutItemBase`(1) `Diagnostics`(1) `CommandHost`(1) `Header`重载(1) | 补 ~7 名，转绿 ~12 文件 | 单文件 app 基本全绿；`TestApp/Demos` 转绿过半 | 低–中（吞报显形） |
| **P2 中活** | W2–W3 | 窗口族 `WindowSpec`+`UseWindow`+`UseWindowPosition`+`UseWindowSize`+`UseReducedMotion`+`TitleBar/NavigationView.WithNavigation`+`StackElement.WithContextFlyout`<br>Validation DSL（2 名）<br>`Animations` `Panel` `RenderEachTime` `MenuItems`<br>别名显形的 body 层 5 名 | 补余下 ~24 名 | **核心示例集（排除 Charting/外部包 app）编译零错误** | 中（吞报分批显形，留缓冲） |
| **P3 行为验证** | W2–W4（并行） | 40/52 逐行相同文件中 2 个只编不跑的、`InfiniteResource`、`a11y` 全族运行时上真机/台架验收 | 行为认账清单 | 编过 = 跑过 | 高（平台天花板） |
| **范围外** | 永不 | Charting 6 app / CommunityToolkit（wct-controls）/ 外部 SDK（Copilot/Sqlite/Win2D）/ 行为一致 | — | 明确写进"不在兼容范围" | 平台 / 范围 |

---

## 2. 按周展开

### W0（第 0 周，1–2 天）✅ 已完成
- D1：桥接别名表 `Reactor.uwp/MigrationBridge/Usings.cs` 写入（`global using` 类型级别名，排除 `Brush`/`Button` 等工厂），NuGet `contentFiles` 注入（`Reactor.uwp.csproj`）
- D1：改写脚本 `tools/migration/rewrite_usings.ps1` 写好，负向先行断言保护 `Microsoft.UI.Xaml.Controls` 一支（实测：167 文件 / 259 处命中，0 处误伤 Controls）
- D2：探针 `tests/Reactor.Migration` 工程永久 `<Compile Include>` 别名表源文件，重跑探针验证 —— 零错误 212→**214**，writestyle 桶 **177 点全清零**
- 实测读数：零错误 214 / 可搬 219；吞报解除后 real 桶显形到 44 点 / 30 名

### W1（快赢周）
- 补 `Page`(3 文件) `Reconciler`(2) `RichTextParagraph`(2) `MenuFlyoutItemBase` `Diagnostics` `CommandHost` `Header`重载
- 周末读数：`TestApp/Demos` 24 脏 → 转绿过半；单文件 app 基本全绿

### W2（中活 A）
- 窗口族一整组（`WindowSpec`/`UseWindow`/`UseWindowPosition`/`UseWindowSize`/`UseReducedMotion`）
- `TitleBar/NavigationView.WithNavigation` `StackElement.WithContextFlyout`
- `a11y` 全族 **运行时** 验收（不再只编不跑）
- 周末：核心 app 大面积转绿

### W3（中活 B + 缓冲）
- Validation DSL（2 名）`Animations` `Panel` `RenderEachTime` `MenuItems`
- 别名显形的 body 层 5 名（`ButtonElement.Resources`(7) `AccessibilityScanner`(2) `BorderElement.RequestedTheme`(2) `ImageElement.AccessibilityHidden`(2) `Icon`(1)）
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

- **节奏外推非承诺**：按近 4 天实际（4–5 族/周）外推，P1–P3 编译面约 3 周；但**吞报效应**会让缺口分批显形（本次桥接落地即演示 real 从 21 名显形到 30 名），实际批数只多不少 → 留 1 周缓冲。
- **行为验证是隐性成本**：A 类条目教训——编过 ≠ 跑过。每个族补完还要真机/台架验，不计入编译排期。
- **Charting 是范围决策不是能力缺口**：搬它 = 数千行立项，不在本计划内，需单独拍板。
- **桥接别名表已随包交付**：`global using` 不跨程序集，已通过 NuGet `contentFiles`（`contentFiles\cs\any\Reactor.Uwp\`）注入消费方，装包即用，无需手改。

---

## 5. 即刻可执行的下一步（等你拍板）

| 选项 | 动作 | 收益 |
|---|---|---|
| **（P0 已完成）** | 桥接别名表 + 改写脚本已落地，探针读数已更新 | 消费方 NuGet 装包即获桥接；官方样本可用改写脚本预处理 |
| B（推荐，进 P1） | 补 `Page`(3) `Reconciler`(2) `RichTextParagraph`(2) `MenuFlyoutItemBase` `Diagnostics` `CommandHost` `Header`重载 | 一批转绿 ~12 文件，单文件 app 基本全绿 |
| C | 先定 Charting / 外部包的范围边界 | 锁定"核心示例集"定义，避免排期漂移 |
