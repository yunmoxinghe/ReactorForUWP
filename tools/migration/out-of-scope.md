# out-of-scope 登记：Charting 子系统不在 UWP 支持范围

> 登记于 2026-11-01（P1 批 3 前半）。这份登记回答"探针报出来的这条错，谁也不用改"。
> 探针报告（`docs/parity/migration-blockers.md`）里它单列一桶 `out-of-scope`，
> **out-of-scope ≠ 缺陷**：不进补 API 队列、不算库的账、不算 sample 的账。

## 决定

**Charting 子系统（官方 `src/Reactor.Advanced/Charting/` 整棵子树）不在 UWP 支持范围。**
它是范围决定（scope decision），不是能力缺口——我们的库没搬、也不打算按"补几个类型"的方式搬。

## 依据

- Charting 不是一两个类型：官方 `src/Reactor.Advanced/Charting/` 下有
  `Accessibility/`、`D3/`（Array/Chord/Color/Contour/Ease/Format/Interpolate/Layout/
  Path/Polygon/Random/Scale/Shape/Voronoi 共 14 节）、`Charts.*.cs` 句柄体系等，
  是一整套 D3 风格的图表渲染子系统。
- 探针实测（批 3 重跑读数）：`Microsoft.UI.Reactor.Charting` 命名空间本身卡住
  **157 个调用点**，加上声明在 Charting/ 子树里的 `D3Color` / `ForceGraphHandle` /
  `LinearScale` 各 1 点，共 **160 个调用点 / 4 个名字**。
- 这些名字在 UWP 编译面上（平台 UnionMetadata + WinUI 2 winmd）一个都不存在——
  改 `using`、改写法消不掉，它们不是"平台拆分了命名空间"（写法层）那种情况。

## 影响哪些 sample

按官方 `samples/` 引用 `Microsoft.UI.Reactor.Charting` 实测（grep 全量，53 个 .cs）：

| sample 组 | 文件数 | 说明 |
|---|---|---|
| `ReactorCharting.Gallery` | 45 | Charting 专属 gallery（Program.cs + Samples/ 44 个图表示例） |
| `apps/netpulse` | 6 | 仪表盘 app：`Charts/` 5 个图表组件 + `Brushes.cs` |
| `ReactorCharting.Sample` | 1 | Charting 最小示例（Program.cs） |
| `Reactor.TestApp/Demos/RichTextDemo.cs` | 1 | 混用：using Charting + using static Charts，主体是富文本演示 |

前三个组（52 文件）是 Charting 专属/重度用户，整个组 out-of-scope；
`RichTextDemo.cs` 单文件混用，日后若纳入 Charting 才需要处理它——现在不动，
**原有 sample 代码一行不删**（编译读数归探针，支持范围归这份登记，两本账）。

## 若日后纳入，需要做什么

**子系统级移植，不是改引用。** 至少要有这些工作项：

1. 把 `src/Reactor.Advanced/Charting/` 整棵子树移植到 UWP 编译面：D3 几何/比例尺/
   布局/插值那一层多半是纯 C#、平台无关，可平移；渲染层（Charts 句柄 → XAML 元素
   的绑定、渲染循环挂钩）要对齐我们的 `Reactor.Uwp` 元素体系，这块是主要工作量。
2. 上游 Charting 依赖核心包的元素/hook 面与 Reactor.Advanced 的其它部分
   （`Charts.*.cs` 引用 `Microsoft.UI.Reactor.Advanced` 根命名空间的类型），
   移植前要先理清它与 Docking/Controls 的耦合，不能只拷 Charting/ 目录。
3. 探针侧只需一步：确认 Charting 名字在官方 src 声明位置变化后，
   `run_probe.sh` 的 out-of-scope 判据（`src/<项目>/Charting/` 子树声明的名字）
   自动把它们移出该桶——判据是现场生成的，不用改脚本。
4. 样例验证：至少 ReactorCharting.Sample 编译 + 真机出图。

## 判据怎么进探针桶的（可复核）

`run_probe.sh` 分桶时，"otherpkg"（官方放在核心包之外的项目）再细分一层：
名字**只被一个项目声明**、且该声明在该项目 `Charting/` 子树下 → 进 `out-of-scope` 桶。
多项目共名的不自动进（留给人工核对）。当前人工核对结论：

| 名字 | 结论 |
|---|---|
| `Microsoft.UI.Reactor.Charting`（157 点） | out-of-scope：namespace 声明在 `Charting/` 子树 |
| `D3Color` / `ForceGraphHandle` / `LinearScale`（各 1 点） | out-of-scope：分别声明于 `Charting/D3/Color/D3Color.cs`、`Charting/Charts.Tree.cs`、`Charting/D3/Scale/LinearScale.cs` |
| `TreeNode`（1 点） | **待定，留在 otherpkg**：`Charting/D3/Layout/TreeLayout.cs:9` 有 `TreeNode<T>`，但 `Reactor.Devtools/TreeWalker.cs:21` 也有非泛型 `TreeNode`，探针剥掉元数后分不出是哪个；缺的证据 = 看探针 err.txt 里这条的具体 file:line 与上下文 |

## 相邻子系统**不**在本登记内

以下仍是 otherpkg（官方分包的范围决定，另议），不因本登记改变：
Docking 子树（`Microsoft.UI.Reactor.Docking` 5 点、`ToolWindow` 6 点、`Document` 1 点）、
`Microsoft.UI.Reactor.Advanced` 根命名空间（11 点，DataGrid/Markdown 等混用）、
`Microsoft.UI.Reactor.Markdown`（1 点）、Win2D、
`Microsoft.UI.Reactor.Interop.WinForms`（2 点 + `XamlIslandControl` 1 点）、
`Microsoft.UI.Reactor.Devtools`（1 点）。
