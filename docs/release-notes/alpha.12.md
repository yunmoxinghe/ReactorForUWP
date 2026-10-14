# Reactor.Uwp 0.1.0-alpha.12

**主题：机制对齐 —— 受控选中的"该不该放行"只留一个出处，并把这句话变成一条契约。**

上一版之后做的事不是加功能，而是把三处**手写重复**收敛成一份，然后发现台账里
三条"欠账"的表述**全都过期了**。这一版没有新的用户可见行为：
`NavigationView` 吞与放行的结论和改之前一致（一致本身是要守的东西，见 §1 末）。

包内符号差：本版**不新增公开 API**，与 alpha.11 的公开面一致。

---

## 1. 改了什么：`NavigationView` 的两个 trampoline 改走共用判据

`SelectionChanged` / `ItemInvoked` 原来各手写一条判断链（`Rebuilding` 一问、`IsReady` 一问），
`ComboBox` / `RadioButtons` / 泛型 `Selector` / `Pivot` / `Tabs` 那五处走
`SelectionGate.Decide` → `SelectionGate.Suppress`。判据内容差不多，**但少接了三样东西**：
`Reason` 归因、`ReadyStats.Suppressed` 计数、`ShouldRestoreAfterSuppress` 那条纠正路径的入口。

后果不是"判错"，是**演进时各漂各的**：某一道闸门补一次判据，只有共用路径那五处跟上，
`NavigationView` 停在旧行为——表现就是"ComboBox 上点了没反应修好了，NavigationView 上还复现"。

现在 8 处站点全部出自同一个纯函数：

```csharp
var verdict = SelectionGate.Decide(
    item is not null && item.Tag is int,          // 判据零
    ReadyGate.IsReady(control),                    // 判据一
    Rebuilding.TryGetValue(control, out var busy) && busy);  // 判据二

if (SelectionGate.Suppress(verdict))
{
    ReadyStats.Suppressed++;
    ReactorLog.Gate($"NavigationView{…} {SelectionGate.Reason(verdict)}，吞一发");
    return;
}
```

**一处差点改错的地方，记下来免得被"顺手优化"掉**：`ItemInvoked` 的判据零必须写成
`Decide(true, …)`，不能拿"容器有没有 Tag"当判据零。`ItemInvoked` 回答的是"被点了一下"，
back 按钮压根没有 item container、`Settings` 项有容器但没有我们写进去的 `Tag`，
这两种点击旧代码都是把 `-1` 发给回调的（模板里"再点一次主页 → 回主页"就靠它）。
用 `item?.Tag is int` 当判据零会把这两发判成 `CancelTransient` 吞掉 —— 真错了一次，改回来了。

## 2. 新契约：第二十五道 `GateJudgedFromOneSource`

`tools/../tests/Reactor.Core.Tests/EchoContractTests.cs`，口径 `Internal/Handlers.*.cs`（24 个文件）。
三条形状判据：

1. **分支行里不许出现状态查询。** `if (` / `while (` 这类行里出现 `ReadyGate.IsReady(`
   或 `Rebuilding.TryGetValue(` 就是违约——这两问只能当 `Decide` 的实参存在。
2. **那一问必须看得见。** 每个 `Decide` 调用的实参区间里必须有真查询，
   或者**写明了的**具名豁免（`isReady: true`）。
   豁免是有前科的：`Handlers.Selectors.cs` 里泛型 `Selector` 没有模板闸门，
   "未就绪"在那儿不是一个可问的问题，所以它写成具名豁免并留了注释。
   而把位置实参悄悄换成裸 `true` 与具名豁免长得几乎一样，**后果相反**，
   所以这一条只在"位置实参"形态下检查常量格。
3. **判定结果必须有出处。** 每个 `if (SelectionGate.Suppress(v))` 上方 25 行内必须有
   `v = SelectionGate.Decide(`，且每个文件里"判据调用数 == 闸门块数"。
   （窗口取 25 不是拍脑袋：实测 8 处站点最远一跳 10 行，而 `NavigationView` 两个
   trampoline 相隔 34 行——窗口放到 40 就会摸到上一个站点那条 `Decide`，
   "摘掉这一处的出处"这种变异会被上一处的赋值顶掉。）

**变异自证**：8 处站点 × 4 个方向（就绪格换 `true`、重建格换 `false`、
闸门行换成手写 `if (!ReadyGate.IsReady(control))`、`Decide` 换成手拼枚举）
**每一次都必须多报违约**，而第二十道（只问闸门块退没退）**全程无反应**——
两道道的分工写死在测试里：一条管"拦没拦"，一条管"依据谁判"。
合成样本 6 档（健康 / 手写链 / 具名豁免 / 常量格 / 手拼枚举 / 两块只坏一块）各自有断言。

## 3. 台账里三条"欠账"被推翻（`docs/official-parity.md` §C1 §C2 §C3）

这一节比 §1 §2 更值得读，因为**这三条错在取证方式，不是错在素材**。

| 条目 | 原来写的 | 实测 |
|---|---|---|
| §C1 | "`Loaded +=` 6 处、`Unloaded +=` 0 处 → 从来没有成对的退订" | 退订一律走 **`Loaded -=`，实测 7 处**；6 处订阅里 **5 处成对**，只剩 `Handlers.Virtual.cs` 的 Canvas 路径一处没退（`Mount` 每次 `new ScrollViewer`，所以不发作；**一旦引入控件池立刻变成 N 次 `Refresh`**，官方有 `ElementPool` / `PoolPolicy` 这一族）。搜 `Unloaded` 就是搜错了事件名——这正是台账 §E 规矩 6 自己写的那个陷阱，第一个违反它的是我自己这条。 |
| §C2 | "真正剩下的欠账只有一条：没有批量消音作用域" | **`EchoGuard.Silence`（`:100`）就是它**：深度计数、可嵌套、**不消耗** token、`Consume` 里排在登记查询**之前**、`EchoStats.Silenced` 有账；现用 **19 处**（命令原始命中 20，多的一处在 `EchoGuard.cs:87` 的示例注释里）。剩下的差异只有两处，且都不对称：臂的处置方向（官方"触发即清臂"，我们保留登记 + 25 行内必撤销，实测 `Expect` 与 `CancelIfUnconsumed` 各 **30** 处一一对上）、作用域粒度（官方挂控件、我们挂每张守卫表）。 |
| §C3 | "NavigationView 事件侧只有回声一道" | 改前也不准：它手写了两问，只是没走共用函数。**本轮收敛后**，剩下的是覆盖度：`ShouldRestoreAfterSuppress` 6 处、`ShouldDeferNotReady` / `ShouldFlushDeferred` 各 2 处，**`NavigationView` 两处都没有** —— 这两层是我们比官方多的（官方靠下一轮渲染收敛），所以缺它们不等于偏离官方，而是**自家五张受控选中表不齐**；会不会因此在 NavigationView 上复现"点已选中项停在无选中"，**未取证**。 |

台账的 F.1（可信度切片）里补了一段：这三条错全在【事实·自证】和【原文】两级里，
即"可信度最高"的那 9 条内 —— **可信度标签只回答"这句话有没有出处"，不回答"出处还在不在"**。

## 4. 状态数字（本轮实测）

- 框架编译：`dotnet build Reactor.uwp/Reactor.uwp.csproj -c Debug` → **0 警告 0 错误**（14.7 s）。
- 全量控制台测试：**773 项通过 / 0 失败**（alpha.11 基线 763，第二十五道 +10）。
- 判据落点（`grep -rhoP "SelectionGate\.\w+(?=\()" Internal/ | sort | uniq -c`）：
  `Decide` 8、`Suppress` 8、`Reason` 8、`ShouldExpectEcho` 7、`ShouldRestoreAfterSuppress` 6、
  `ShouldDeferNotReady` 2、`ShouldFlushDeferred` 2。
- `if (!ReadyGate.IsReady(` 在 `Internal/` 下 **0 命中**（第二十五道把它钉住）。
- 变异全部逐字节还原（`MutateCounted` 的还原自检仍是同一份账）。

## 5. 仍未闭环（如实）

1. **真机没验。** 这一版把 `NavigationView` 的吞放行归到共用判据，
   但"切页手感 / 转场 / 回退栈 / 选中态联动"仍然只有用户在 VS 里 Ctrl+Shift+B 能取证。
   打包示例禁止原地 CLI 构建（增量清理会毁掉 VS 生成的 MSIX 布局）。
2. **`NavigationView` 少那两层**（§3 第三条）。要不要补，取决于真机上能不能复现症状；
   现在补属于没有证据的加层。
3. **`Handlers.Virtual.cs` 那一处 `Loaded` 不退订**（§3 第一条）。引入复用之前不发作。
4. **API 形状差 259 处仍只有名字级分诊**（`docs/parity/api-gap.md` §3）。
   编译器终审那条路依赖 `probe_types.py`，本机没有可用 Python（WindowsApps stub，退出码 49），
   `tools/parity/type-probe.json` 是过期数据 —— 这条缺口**没被本轮覆盖**。
5. **这一版（以及 alpha.10 / alpha.11）还没发布。** 打 tag 才触发 CI 打包推送，
   而 `git tag` 停在 `v0.1.0-alpha.9`；实测 nuget.org 上可装的最新就是它：
   ```bash
   curl -sL https://api.nuget.org/v3-flatcontainer/reactor.uwp/index.json
   # → 0.1.0-alpha.1 … alpha.9，没有 alpha.10 以后
   ```
   README 的安装片段此前写着 `alpha.11`（**照它装是装不上的**），本轮改回 `alpha.9`
   并注明"alpha.10–alpha.12 需自行打包"。要打 tag 由用户决定，本轮没有打。

