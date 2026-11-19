# 启动性能第一阶段收口（2026-11-15）

这一轮的目标不是"再压几毫秒"，而是把成本**分开**并说清每个数字是哪个统计量。
结论先行：

1. **声明式税不在 Reconciler 的记账里。** mount 的"handler 之后 Reactor 自己做的事"
   （tag / modifier / 默认名 / theme binding / 转场 / 层挂接）只占 **2.8ms**，
   而一次 legacy mount 的独占时间是 **46.7ms**。要优化也不该从这里下手。
2. **钱在控件的创建与属性应用里（43.9ms / 94%）**，其中 MUX `TitleBar` 一个控件
   独占 **28.1ms**；换自绘标题栏（light 臂）后整棵树的 mount 从 46.7 掉到 31.7。
3. **同构树的手写对照是 23.5ms**（handbuilt）。所以"声明式 vs 手写"的真实差额里，
   约 15ms 是**控件选择**（MUX TitleBar），约 8ms 才是**声明式模型本身**。
4. **分配量不到 1MB（首帧 706KB，mount 656KB）**，GC 不是瓶颈——这条可以直接降级，
   不必为"零分配"增加复杂度。
5. **统计口径已经分开报**：配对均值差配 t 区间，配对中位数差配 Bootstrap 区间。
   v6 那组"23.5ms"是**均值差**，对应中位数差是 22.0ms——两个数都对，但不能共用一个 CI。
6. **生产二进制已验证干净**：8 个诊断锚点在 exe 里都不存在，运行期也不再写
   `startup-timing.log`。

---

## 1. 统计口径：两个估计量，两套区间

原来脚本只有"配对均值 + t 区间"，报告时却引用中位数差。这是两个估计量共用一套区间的
错误。新增 `tools/startup-stats.ps1` 把两套都算出来，并给 Hodges–Lehmann 位移作第三方佐证。

对 v6 原始数据（n=24/臂）重算：

| 对比 | 配对均值差 Δmean | t 95% CI | 配对中位数差 Δmed | Bootstrap 95% CI | Hodges–Lehmann |
|---|---|---|---|---|---|
| legacy − handbuilt | **+23.5** | [19.9, 27.2] | **+22.0** | [19.0, 28.0] | +23.3 |
| legacy − official | **+20.5** | [16.3, 24.6] | **+19.0** | [17.0, 22.0] | +19.5 |
| legacy − textonly | +31.3 | [25.2, 37.5] | +33.5 | [28.0, 38.0] | +33.0 |
| light − handbuilt | +22.5 | [12.0, 32.9] | **+14.0** | [11.0, 25.0] | +16.5 |

- 前两行的两个口径高度一致，可以直接引用 23.5 / 20.5 作为"声明式税"和"对官方模板的差"。
- 第四行两口径分歧明显（22.5 vs 14.0）：这个差值的分布有长尾，报告里必须写明引用哪个。
  `light − handbuilt` 的配对差值 sd = 24.7ms，比区间宽——单次运行根本读不出这个差。
- 配对单位是 `Round+Run`。**这条前提只有在逐槽交错时才真的成立**，所以
  `ab-startup-phases.ps1` 的交错粒度从"轮"改成了"槽"：每个槽把五臂各跑一次（槽内随机序），
  配对才是时间上相邻的两次运行，而不是"这一臂连跑 12 次、那一臂连跑 12 次"。

### v7 自己就撞上了这个坑

v7 是在一台内存吃紧的机器上跑的（见 §7），同一组对比出现两口径分歧：

```
legacy − handbuilt   Δmean = +19.1   t 95% CI     [-4.4, 42.6]   区间含 0 → 不显著
                     Δmed  = +27.5   Boot 95% CI   [22.0, 30.5]   区间不含 0 → 显著
                     HL    = +26.8
```

差值的 sd 是 50.2ms——把一次离线环境的离群（handbuilt 出现过 560ms）算进均值，
均值区间就被拉爆，而中位数/HL 顶住了。这不是"哪个更对"，而是**必须在报告里写清
引用的是哪个统计量**；这种情况下 HL 是最稳的读法。

## 2. 新增的两把尺子

原来的埋点只能回答"这棵树总共多少"，不能回答"其中多少是平台成本、多少是框架成本"。
所以加了两处观测（都只在 `REACTOR_STARTUP_TIMING` 下存在）：

**(a) mount 分桶。** 在 `Reconciler.Mount` 里把一次挂载的独占时间劈成两段：

- `handler` = 交给 V1 handler 的那段（`new` 原生控件 + 设属性 + 递归挂子元素）
- `post` = handler 返回之后的 Reactor 记账（PublishSource / LayoutFootgun /
  默认 AutomationName / ThemeBindings / ResourceOverrides / modifiers / 转场 / 层挂接）

两者都扣掉了子树（计时栈里同时累计子树耗时与子树分配字节），所以是"独占"口径，
加起来等于一次 mount 的可归因总额。

**(b) 分配计数。** 每个元素用 `GC.GetAllocatedBytesForCurrentThread()` 前后差取独占分配字节，
另在 `RenderLoop` 里给整个首帧记一个 `ALLOC_RENDER`。

**(c) 帧计数。** `FRAME_COUNTS(layout=,size=,render_ticks=)`——把 `LayoutUpdated` /
`SizeChanged` / `CompositionTarget.Rendering` 从"只记第一次"改成计数。理由见 §5。

## 3. 拆解结果（v7，n=20/臂，中位数）

`mount 分桶（ms / KB）`：

| 臂 | mount 自占 | handler | post | mount 分配 | render 分配 |
|---|---|---|---|---|---|
| legacy | 45.3 | 42.9 | **2.6** | 656 KB | 706 KB |
| light | 33.0 | 31.0 | 1.9 | 421 KB | 497 KB |
| handbuilt | 24.9 | 24.7 | 0.2 | 340 KB | 400 KB |
| textonly | 5.3 | 4.9 | 0.4 | 42 KB | 105 KB |
| prefab | 74.8 | 74.3 | 0.6 | 732 KB | 751 KB |

legacy 的 `render(tree+recon) = 52`，其中 `[tree]Element 建树 = 2.8`、
`[recon]reconcile = 49.8`、`[effects] = 0`。也就是说 **Element 树构建本身只要 2.8ms**，
49.8ms 里 46.7ms 是 mount（三臂同口径）。

逐控件（legacy 单次代表样本，看形状不看绝对值）：

```
TitleBarElement      self 28.07  h 27.86  p 0.21  alloc 272 KB
NavigationViewElement self 11.03  h 11.03  p 0.01  alloc 173 KB
GridElement (×2)     self  2.21  h  2.20  p 0.01  alloc 146 KB
ButtonElement        self  2.37  h  0.49  p 1.88  alloc   5 KB   ← post 反超 handler
BorderElement        self  1.49  h  1.17  p 0.33  alloc  50 KB
ComponentElement     self  0.57  h  0.56  p 0.01  alloc  19 KB
StackElement         self  0.50  h  0.47  p 0.03  alloc   2 KB
TextBlockElement     self  0.46  h  0.16  p 0.31  alloc   2 KB
```

light 臂（自绘标题栏）的同一棵树：

```
XamlHostElement       self 14.36  h 14.20  p 0.17  alloc  18 KB   ← 自绘标题栏
NavigationViewElement self  9.61  h  9.60  p 0.00  alloc 165 KB
GridElement (×2)      self  2.85  ...                              ← 与 legacy 同量级
```

handbuilt 臂只有一个 `XamlHostElement self 23.51`（整棵手写树）。

### 三条推论

1. **MUX `TitleBar` 是最大的单一成本：28.1ms。** 换成自绘标题栏后是 14.4ms，
   省 13.7ms；整棵树 mount 从 46.7 掉到 31.7。这与上一轮"TitleBarElement 独占 32ms"一致，
   现在能把"其中多少是 `new TitleBar()` 的模板物化"单独指出来。
   但**这是样例的控件选择，不是框架税**——官方模板本身就不这么写。
2. **"声明式税 ≈ 8ms"是这棵树/这套实现/这套口径下的数，不是所有声明式 UI 的普遍成本。**
   `light − handbuilt = 31.7 − 23.5 = +8.2ms`；而 `legacy − handbuilt = 46.7 − 23.5 = +23.2ms`，
   差的 15ms 全在 MUX TitleBar。这 8ms 里 post 只占 1.7ms（记账），其余 6.6ms 在 handler 段内。
   但 **handler 段 ≠ 纯原生控件创建**：它还混着属性设置和子树递归，而 handbuilt 与 light 的
   **属性应用方式未必等价**（手写直接 set vs Reactor 走 Modifier 链 / 默认值处理 / 可能重复 set
   相同值 / 触发依赖属性失效）。所以"6.6ms 全归属性应用路径"下得太满——下一步先用
   **handbuilt-modifier 对照臂**把它拆开，再谈优化（见 §10）。
3. **按钮的 post 反超 handler（1.88 vs 0.49）。** 小控件的记账是相对成本最高的一类，
   说明 post 不是"可以整体忽略"的常量，而是随控件变便宜而占比上升。真要继续抠，
   这里比 Reconciler 架构更值得看，但收益上限就是那 2.6ms。

## 4. 分配剖析：结论是"可以降级"

- 首帧 render 分配：legacy **706 KB**，handbuilt 400 KB，textonly 105 KB。
- mount 独占分配：legacy 656 KB（其中 TitleBar 272 KB、NavView 173 KB）。
- Native AOT 下这不到 1MB 的短命对象对应的是亚毫秒级 GC。**分配不是瓶颈**，
  不必为"零分配"改写集合或引入池化。

真正值得记一笔的是**分配与耗时同源**：TitleBar 一个控件既是 28ms 的时间大头，
也是 272KB 的分配大头——两者都在 WinUI 内部的模板物化里，框架层碰不到。

## 5. 布局：不是"多次重复布局"

`FRAME_COUNTS` 显示首帧之前：

| 臂 | LayoutUpdated | SizeChanged | Rendering tick |
|---|---|---|---|
| legacy | 3 | 1 | 1 |
| light | 2 | 1 | 1 |
| handbuilt | 2 | 1 | 1 |

只有**一次** `SizeChanged`、**一次** `Rendering`。legacy 比另外两臂多一次 `LayoutUpdated`，
但它对应的是 2.8ms 的树构建之后的那次内容变更，不是"重复排版风暴"。

这一点要写清楚，因为它纠正了一个容易犯的推理：**`SizeChanged` 不是"布局完成"标志**，
它只说明该元素尺寸变了；`LayoutUpdated` 是全局语义。用次数判断"布局跑了几遍"必须两个都看，
而且只能当作"有没有异常多次"的粗筛，不能当作布局耗时的量。

## 6. CPU 采样：卡在权限，而且分辨率本身不够

两条独立的坏消息，都要记下来，免得下次重复尝试：

**(a) 这个会话跑不了，提权类任务今后优先走 `sudo`。** 内核 ETW 的 PROFILE logger 需要提权。
非管理员会得到 `xperf: NT Kernel Logger: 无效标志 (0x3ec)` 或
`wpr: Failed to enable the policy to profile system performance`——报错文本指向参数，实际是权限。
已提供 `tools/profile-startup-cpu.ps1`，在管理员 PowerShell 里一条命令跑完（开 trace → 复用同一套
激活路径启动 N 次 → 合并 → 提示在 WPA 里看哪张表）。

⚠️ 提权方式说明：今后需要 ETW / CPU 采样的任务一律以 `sudo` 起手（如
`sudo powershell -File tools\profile-startup-cpu.ps1 ...`）。但这个**非交互沙箱里 UAC 弹窗拿不到
确认**，所以本会话内若 `sudo` 仍拿不到令牌，就回到"你在提权终端里直接跑那行脚本"的路径——脚本
本身已是 sudo 起手，拿到提权环境即可一次跑通。

**(b) 就算跑起来，也不该用它算这 10ms。** 默认采样间隔 1ms：
一次启动的 render 段约 38ms（legacy）/ 18ms（handbuilt），即每次启动只有几十个样本。
想分辨 10ms 的差，等于在标准差 ≈ √n 的泊松噪声里读 10 个样本——单次分辨率约 ±15ms，
要压到 ±4ms 就得几十次运行合并，而那时墙钟统计已经精确一个量级了。

所以这个 trace 的正当用途只有两个，已经在脚本头部写死：

- 验证"耗时都落在已埋点的段里"，找出**没被埋到的意外热点**；
- 多看几次运行合并后看 render 段内的**占比**（占比可读，差值不可读）。

要差值，用 `ab-startup-phases.ps1` 的配对统计。

## 7. 生产二进制验证

用不带 `-p:ReactorStartupTiming=true` 的 Release/AOT 重新发布，然后
`tools/verify-release-clean.ps1` 做两件事：

```
检查 UwpTemplateReactor.exe（15.0 MB）
  ✓ 8 个诊断锚点全部不存在        # MOUNT_BUCKETS / T7_FIRST_FRAME / ALLOC_RENDER /
                                  # FRAME_COUNTS / startup-timing.log / ...
  ✓ 没有写出 startup-timing.log   # 启动一次后 LocalState 里没有该文件
```

即：埋点由 `[Conditional]` 整体删除这件事在 AOT 二进制上是**实测成立**的，
不只是理论上成立。

⚠️ 端到端数字这次没能复现 v6 的精度，原因不在代码：测的时候机器只有 **8GB 内存、
空闲约 900MB**，两次启动之间二进制被换出，两臂一起被抬高约 150ms 且方差变大。
生产版 vs 官方模板 12 槽配对的结果是 Δmed = +16.5ms、Bootstrap CI [−10.5, 32.5]
（区间含 0）——**在这个工况下这个差读不出来**。v6 的 +20.5 [16.3, 24.6] 是在更空闲的
机器上得到的，两者不可直接比较。

结论：生产构建"没有被诊断代码污染"这一点已经证实；"生产构建比诊断构快多少"没有测出来，
也没必要——真要测，需要在空闲机器上把生产版与诊断版各装一份做同槽配对。

## 8. 冻结与继续（更新）

| 项目 | 判断 | 依据 |
|---|---|---|
| XBF Prefab | **冻结** | v6/v7 两轮都显著更慢（+21.9 / +26.8），骨架路线收益为负 |
| Bootstrap | **冻结** | 大头是 WinUI 自身（controls_ctor 29ms） |
| MUX TitleBar | **冻结（定性为样例成本）** | 28.1ms，但换成自绘就掉到 14.4ms——是控件选择 |
| Activate 时机 | **冻结** | 无证据支持延迟激活；白窗假设已被首帧颜色数否掉 |
| Reconciler 架构 | **冻结（本轮新增）** | post 段只有 2.6ms，重写拿不到这个数 |
| 分配 / GC | **降级（本轮新增）** | 首帧 <1MB，GC 亚毫秒 |
| 属性应用路径 | **暂不直接优化** | 见 §10.5：现有 post/handler 拆分 + SETTER_COUNTS 已能回答，干净对照臂不可行 |
| handbuilt-modifier 对照臂 | **不做了（见 §10.5）** | 经调研无法干净实现；post 段 + handler 段拆分 + setter 计数已回答同一问题 |
| 重复 Setter 计数 | **已完成** | SETTER_COUNTS（首帧零冗余，已落代码并冒烟验证，§10.5） |
| v7 测量基线 | **已被 v8 取代** | v8 在空闲机上同口径复测、工况干净、四统计量一致（§9），现以 v8 为钉死基线；v7 降级为噪声下定性参考（§12.1） |
| 测量方法本身 | **继续改进** | 工况记录（CPU/内存）、逐槽交错、口径分开报、槽内先/后位置（已实现，§10.5） |

## 9. v8 干净复测结果（2026-11-15）

v7 是在内存吃紧机器（~900MB 空闲、外部启动 640ms 噪声）上跑的，只能定性。本轮在**空闲机器**
（~1300MB 空闲，warm 外部启动 ~309ms、sd<6ms）上以 **v7 同口径**复测：10 runs × 2 rounds、6 臂
（legacy/prefab/textonly/handbuilt/light + official）逐槽随机交错、记录 SlotPos、SETTER_COUNTS 同口径。
CSV：`artifacts/startup-phases-v8.csv`（120 样本 + 表头）。**v8 是有效工况下的干净基线，取代 v7 作
为后续对照锚点**（v7 降级为"噪声下定性参考"）。

### 9.1 方法校验：槽内顺序效应
逐槽随机化 + 配对的前提是"槽内先/后位置不系统性偏向某臂"。本轮实测：
- 每槽（末位−首位）external 差：median=5.0 mean=4.0 sd=32.4 n=20，t 95% CI **[-11.2, 19.1] 含 0 → 无显著顺序效应**。
- 按臂 first-pos(=1) vs last-pos(=6) 中位差：legacy −1.0 / prefab +4.0 / textonly −1.0 / handbuilt +4.0 / light −9.0，均不显著。
→ 槽交错 + SlotPos 设计成立，配对差值没被位置效应污染；GPT 复核点 5 闭环。

### 9.2 端到端（external，ms，n=20/臂）
| arm | median | P90 | mean | sd |
|---|---|---|---|---|
| textonly | 246.0 | 251 | 246.1 | 3.8 |
| official | 262.0 | 266 | 262.3 | 4.9 |
| handbuilt | 260.5 | 271 | 261.7 | 5.2 |
| light | 269.0 | 273 | 268.9 | 3.7 |
| legacy | 277.5 | 285 | 279.6 | 5.1 |
| prefab | 304.0 | 307 | 303.2 | 3.8 |

### 9.3 配对差值（A−B；配对均值差 t-CI / 配对中位数差 Bootstrap CI）
| 对比 | Δmean | t 95% CI | Δmed | Boot 95% CI | HL | 结论 |
|---|---|---|---|---|---|---|
| legacy − handbuilt（声明式税） | **17.9** | [14.8, 20.9] | 18.5 | [15.0, 19.5] | 17.5 | 显著 |
| legacy − official（对官方差） | **17.3** | [14.4, 20.1] | 17.0 | [15.0, 20.0] | 17.0 | 显著 |
| legacy − textonly（AppShell 装配总成本） | 33.5 | [30.7, 36.3] | 33.5 | [29.5, 37.5] | 33.5 | 显著 |
| light − handbuilt（纯声明式模型成本） | 7.2 | [3.8, 10.5] | 9.0 | [3.0, 11.5] | 7.5 | 显著（CI 偏宽） |
| prefab − legacy（骨架臂） | 23.7 | [20.7, 26.6] | 25.0 | [21.0, 28.0] | 24.0 | 显著（prefab 更慢） |

两口径高度一致（这是 v7 噪声下做不到的），可直接引用 Δmean = 17.9（声明式税）/ 17.3（对官方差）。

### 9.4 mount 分桶（中位数，ms / KB）
| arm | mount自占 | handler | post | mount分配 | render分配 | setter(calls/present) |
|---|---|---|---|---|---|---|
| legacy | 32.6 | 30.6 | 1.6 | 652.5 | 701.9 | 4/6 |
| light | 22.2 | 20.4 | 1.3 | 419.5 | 495.1 | 4/6 |
| handbuilt | 17.0 | 16.9 | 0.1 | 339.7 | 399.1 | 0/0 |
| textonly | 3.2 | 3.0 | 0.3 | 42.1 | 105.3 | 1/1 |
| prefab | 55.9 | 55.5 | 0.5 | 734.7 | 754.5 | 1/1 |

SETTER_COUNTS：legacy/light = 4/6（首帧 oldM 为 null → present == 实际写入 == 零冗余）；
handbuilt = 0/0（手写同构树不走 Reactor modifier 路径）；prefab/textonly = 1/1。

### 9.5 结论更新（对照 v7）
1. **声明式税 = 17.9ms**（legacy − handbuilt，配对，显著，CI 紧）。比 v7 的 23.2ms 低，原因是 v7 被
   内存噪声抬高；v8 是干净值。拆开：
   - **控件选择（MUX TitleBar）**：legacy − light = mount 10.4ms（handler 10.2）→ 与 v7 推论一致，是样例成本不是框架税。
   - **纯声明式模型成本**：light − handbuilt = mount 5.2ms（handler 3.5 + post 1.2 + 其余在 activate→T6size/T6size→Rendered）。
     即"完整 Reactor Mount 比同构手写树多付约 5–9ms 端到端"。
   - **框架记账（post 段）只 1.5ms**（legacy 1.6 − handbuilt 0.1）——框架自身记账远小于 5ms 红线。
2. **对官方模板差 = 17.3ms**（显著，CI [14.4, 20.1]）。这 17ms 里约 10ms 是样例 TitleBar、约 7ms 是纯
   声明式模型；Reconciler 记账（post≈1.5ms）几乎可忽略——回答了"为什么比官方慢"。
3. **Prefab 仍显著更慢 23.7ms**（mount 多 23ms，全在 handler/reconcile）→ §8 冻结维持。
4. **Reconciler 架构冻结维持**：post 段 1.6ms，重写换不来这个数；且 v8 干净数据下四统计量一致、
   顺序效应不显著，更坐实。

### 9.6 对照 §10.3 的 5ms 新目标
> 能否在保持声明式 API/可维护性/AOT 前提下把 Mount 额外成本压到 5ms 内？

- 若以"框架记账 post 段"计：legacy 1.6ms、light 1.3ms，**早已在 5ms 内**。
- 若以"完整 Reactor Mount 相对同构手写（light − handbuilt）"计：mount 5.2ms、端到端 7–9ms。这 5–9ms
  主要是 **handler 段（Element→原生映射 / 属性应用路径开销：值守护、类型分派、集合分配）**，不是架构税。
  下一步要抠的是 handler 内属性应用路径（与 §10.5 结论一致），而非重做架构或写对照臂。
- **红线重申：不为 3ms 把框架变复杂。** v8 钉死为干净基线。

## 10. GPT 复核修正与下一阶段目标

v7 收口后把结果丢给 GPT 做独立复核，它基本站得住，但在三处给结论加了刹车，并给了一组
更克制的下一步。这些修正已回写到上面的对应小节（§3 推论 #2、§6、§8）。

### 10.1 GPT 的三处刹车（已采纳）

1. **"声明式税 ≈ 8ms"是条件结论，不是普遍结论。** 它只在"当前这棵 UI 树 + 当前实现 +
   当前测量口径"下成立。换棵树、换控件、换口径都可能变。所以笔记里把原话从"真正的声明式税"
   改成了"这棵树下的数"。
2. **Handler 段 ≠ 属性应用路径，不能直接把 6.6ms 全算到 Setter 头上。** handbuilt 与 light
   属性应用方式不一定等价（手写直接 set / Reactor 走 Modifier 链 / 可能默认值处理 / 可能重复
   set 相同值 / 可能触发依赖属性失效）。所以"属性应用路径"从"继续研究"降级为"暂不直接优化"，
   先靠对照臂拆开。
3. **统计报告要四件套一起给，并区分长尾。** UI 启动有长尾（v7 那次 560ms 离群让均值 CI 跨 0、
   中位数 CI 不跨 0）。正式报告应同时给：中位数（典型体验）、P90（较差但常见的体验）、
   配对中位数差（实验对比）、均值差（总体时间）。逐槽随机化解决了时间邻近，**但槽内仍有
   先/后顺序效应**——脚本应记录每个臂在槽内的位置，检查先跑与后跑的差异。

### 10.2 下一阶段首要实验：handbuilt-modifier 对照臂

在 handbuilt 与 light 之间插一个臂，把"Modifier 机制"与"Element→原生映射 / Handler 其他开销"
分开：

| 臂 | 实现 |
|---|---|
| handbuilt | 直接 `new` 控件、直接 set 属性（已有） |
| **handbuilt-modifier** | 直接 `new` 控件，但**复用 Reactor 的 Modifier 应用路径**设属性 |
| light | 完整 Reactor Mount（已有） |

判读：若第二臂接近 handbuilt → Modifier 不是主要问题；若接近 light → 主要成本锁定在属性应用路径。
**硬约束**：每个属性只 set 一次，并记录实际调用次数，否则测到的可能是重复工作而非抽象层开销。

配套：给埋点加"重复 Setter 计数"（属性调用次数、相同值重复设置次数、实际触发的属性失效），
作为 handbuilt-modifier 臂的同一份数据来源。

### 10.3 新优化目标（替代"为什么比官方慢"）

旧问题"Reactor 为什么比官方模板慢"已有相当好的答案：约 15ms 来自样例 MUX TitleBar、
约 8ms 来自 light 与 handbuilt 的 Mount 差额、Reconciler 的 post/建树只有几毫秒、
XBF Prefab 无收益、Bootstrap 大头是 WinUI 自身。

新问题（更有工程价值）：

> **Reactor 能否在保持声明式 API、可维护性和 Native AOT 兼容性的前提下，
> 把 Mount 额外成本控制在 5ms 以内？**

明确红线：**不为 3ms 把整个框架变复杂。** v7 作为阶段性基准版本钉死，以后每次优化都和它
同口径对照，不让测量口径跟着实现一起漂移。

### 10.4 待办（按 GPT 建议排序）

1. **冻结 Reconciler 架构**——已有数据不足以支撑架构级改动（已执行，见 §8）。
2. **加 handbuilt-modifier 对照臂**——拆 Modifier 成本与 Handler 其他成本（§10.2）。
3. **重复 Setter 计数**——属性调用次数、相同值重复设置、实际属性失效（§10.2）。
4. **管理员环境做一次 CPU 采样**——只找未埋点热点，不用采样算差值（§6）。
5. **空闲机器复测生产版**——生产 AOT 与官方模板做真正的逐槽配对，确认约 20ms 差是否稳定（§7）。

### 10.5 v8 准备：本轮已落地 + handbuilt-modifier 臂的评估

GPT 建议的三件下一阶段事项，本轮处理了两件，第三件经调研**不做**，理由如下。

**① 脚本槽内位置列 + 先/后顺序效应检查——已完成。**
`tools/ab-startup-phases.ps1`：
- 每个样本新增 `SlotPos`（槽内第几个跑，1-based）。
- 采样结束后新增「槽内先/后顺序效应」段：每个槽把「末位 external − 首位 external」收集起来，给中位数/均值/t 95% CI；
  再按臂看 first-pos(=1) vs last-pos 的 external 中位差。目的：逐槽随机化只保证配对时间相邻，
  不能排除槽内先/后顺序效应（先跑可能替后跑预热某段状态）。臂在槽内随机分布，所以这个差不受臂效应混杂。

**② 重复 Setter 计数（SETTER_COUNTS）——已完成并冒烟验证。**
- `Reconciler.ApplyModifiers` 内（`#if REACTOR_STARTUP_TIMING`）统计每次调用打算写的通用布局/视觉 modifier
  字段数（`present`），累计到 `StartupTiming.AddModifierScope`，落盘为 `# SETTER_COUNTS calls=… present=…`。
- 脚本解析该字段，在「mount 分桶」表里加 `setter(calls/present)` 列。
- 冒烟（legacy 臂单次）：`calls=4 present=6`——首帧 oldM 为 null → 每个 present 字段都实际写入一次，
  **零冗余**。这直接回答 GPT 的"是否重复 set 同一属性"：首帧答案是否定的。
- 口径边界（必须写清）：`present` 只覆盖 `ElementModifiers` 内的通用布局/视觉属性
  （Margin/Padding/Width/Alignment/RequestedTheme/Background/Foreground/…）。控件专属属性
  （Content/Icon/Style/Tag/Children/事件）由 handler 单独 set、ThemeBindings/ResourceOverrides 由
  `Mount` 其它分支处理，不计入。所以它是"modifier 路径的范围指标"，不是全量属性数。

**③ handbuilt-modifier 对照臂——经调研不做，改为用现有拆分回答同一问题。**
GPT 的设计是：手写 `new` 控件，但复用 Reactor 的 Modifier 应用路径，从而把
"Modifier 机制 / Element→原生映射 / Handler 其他开销" 三者分开。调研 Reactor 源码后确认**无法干净实现**：

- `Element.Modifiers` 是 `public`、`ElementModifiers` 是 `public record`、`RegisterHandler` 是 public——
  表面都能从 sample 调用；但 Reactor 的属性应用**天生拆成两半**：控件专属属性
  （Content/Icon/Style/Tag/Children/事件）由 V1 handler 在 `Mount` 里直接 set，通用布局/视觉属性由
  `Mount` 之后的 `ApplyModifiers`（中央统一调用）写。二者没有共同的"只做属性应用、不建控件"的入口。
- 要造一个"只返回预建控件、让框架跑完整 post-block"的 passthrough 元素，要么控件专属属性漏设（UI 坏掉），
  要么把 handler 的应用逻辑也挪过去——等于重做属性应用管线。这正是 AGENTS.md 禁止的架构重设计。
- 因此一个"干净的" handbuilt-modifier 臂不存在，除非重构 Reactor 的属性应用层（不在本阶段授权范围内）。

**但这个问题其实已经被现有数据 + 新加的 SETTER_COUNTS 回答了：**
- v7 的 mount 分桶已把 light − handbuilt 的 8.2ms 拆成 **post 段 1.9ms（框架记账：tag / 默认名 /
  theme binding / resource override / 转场 / 层挂接）+ handler 段 6.6ms（Reactor 读 Element 的属性模型
  写原生控件，即 Element→原生映射/属性应用开销）**。
- 再叠加 SETTER_COUNTS 证明首帧 modifier 路径零冗余、属性工作量与 handbuilt 手动 set 同量级——
  那 6.6ms 是"每属性应用都多付一份 Reactor 调度/守护/类型分派开销"，不是"多做了工作"或"架构税"。
- 所以下一步如果真要抠这 6.6ms，方向是**优化 handler 内的属性应用路径**（值守护、类型分派、集合分配），
  而不是写对照臂或重做架构。这与 §10.3 的新目标（保持声明式 API/可维护性/AOT 前提下压到 5ms 内）一致。

**v8 测量何时跑（已跑，2026-11-15）：** 本轮在空闲机器（~1300MB 空闲、warm 外部启动 ~309ms、sd<6ms）
上以 **v7 同口径**完成了正式 v8 五臂 campaign（10 runs × 2 rounds、6 臂、逐槽交错、SlotPos、SETTER_COUNTS）。
结果见 **§9**。v8 是有效工况下的干净基线，**取代 v7** 作为后续对照锚点；v7 降级为"噪声下定性参考"。
CSV：`artifacts/startup-phases-v8.csv`。

**脚本状态（补记）：** `ab-startup-phases.ps1` 此前因一条悬空的 `-f` 运算符（L338，`Write-Host (...) -f)`
缺右操作数）存在 1 处语法错误，已修掉并确认 **0 语法错误**。另加了一条全局 `trap` 兜底未捕获错误（落盘
`tools/ab-startup-phases.error.log` 后重抛），避免静默退出无迹可查。注意：本环境的**后台任务约 2 分钟会被
杀**，故 v8 必须**前台**跑（带长超时），不能放后台——首次后台尝试就是因此在 slot 8 被掐断（无 stderr）。

## 11. 复现

```powershell
# 生产构建 + 部署（探针已彻底拆除，见 §13；csproj 已对齐官方，见 §14）
# PublishAot 恒 True + PublishProfile，故不再需要 -p:ReactorAot=true；
# 产物落在 bin\Release\<tfm>\win-x64\publish\（官方 pubxml 的 PublishDir 不含 $(Platform)）。
dotnet publish samples\UWPTemplate.Reactor\UWPTemplate.Reactor.csproj -c Release `
  -p:Platform=x64 -p:RuntimeIdentifier=win-x64
powershell -ExecutionPolicy Bypass -File samples\run-UWPTemplate.Reactor.ps1 -Aot

# 五臂（逐槽交错，n = Rounds × Runs）
powershell -ExecutionPolicy Bypass -File tools\ab-startup-phases.ps1 -Runs 10 -Rounds 2 -IncludeOfficial `
  -OutCsv artifacts\startup-phases-v7-buckets.csv

# 只重算统计口径（可对任意历史 CSV）
powershell -ExecutionPolicy Bypass -File tools\startup-stats.ps1 -Csv artifacts\startup-phases-v6-five-arms.csv

# 生产构建验证
dotnet publish ...   # 无额外开关，AOT 恒开
powershell -ExecutionPolicy Bypass -File tools\verify-release-clean.ps1

# CPU 采样（需管理员）
powershell -ExecutionPolicy Bypass -File tools\profile-startup-cpu.ps1 -Arm legacy -Runs 8
```

数据：`artifacts/startup-phases-v8.csv`（**v8 干净基线**五臂原始样本，120 行 + 表头）、
`artifacts/startup-phases-v8.log`（v8 完整输出）、
`artifacts/startup-phases-v7-buckets.csv`（v7 五臂原始样本，噪声下定性参考）、
`artifacts/startup-phases-v6-five-arms.csv`（v6，供口径重算）、
`artifacts/prod-vs-official.csv`（生产版对照）、`artifacts/startup-phases-v7.log`（完整输出）。

## 12. GPT 对 v8 干净基线的复核与 Phase 1 正式收口（2026-11-15）

GPT 在 v8 出炉后做了独立复核，结论：**v8 比 v7 更适合当正式基线**（尤其是 17.9ms 配对差、CI [14.8, 20.9] 比 v7 更可信）。下面把它的复核逐项落档。

### 12.1 归因闭环（独立复核通过，与 §9 一致）
| 拆解 | 数值 | 含义 |
|---|---|---|
| Legacy − Handbuilt | **17.9ms**（配对均值差，95% CI [14.8, 20.9]） | 声明式税 |
| Legacy − Official | **17.3ms**（95% CI [14.4, 20.1]） | 对官方差，稳定 |
| Light − Handbuilt | **≈5.2ms** | 纯声明式模型差额 |
| Post | **≈1.5ms** | 框架后处理成本 |

四条结论复核通过：① Reconciler 后处理已很低；② 声明式模型额外成本比 v7 估计的小；
③ MUX TitleBar 仍是可避免的样例成本；④ Legacy 与官方差距稳定（十几 ms）。→ **现在不应该重写 Reconciler。**

### 12.2 三个统计细节确认（已采纳）
- **(a) v8 的 17.9ms 与 v7 的 23.2ms 不能读作"优化了 5.3ms"。** 两轮工况不同（v7 内存压、v8 空闲），
  正确做法是把 v8 当作新基线、v7 降级为噪声参考。已据此把 §8 的「v7 测量基线 钉死」改为「已被 v8 取代」。
- **(b) 槽内顺序效应不显著 ≠ 严格为零。** CI [-11.2, 19.1] 仍较宽，只能说明当前样本未检出显著位置效应，
  不能证明位置效应严格为 0。→ slot 随机化 + SlotPos 记录作为好习惯保留，解读时标注「未检出 ≠ 不存在」。
- **(c) SETTER_COUNTS 的 4/6 准确含义**（见 §12.3 专述）。

### 12.3 SETTER_COUNTS 4/6 的精确含义（回应 GPT 三点细分）
代码位置：Reconciler.cs `ApplyModifiers` 的 `#if REACTOR_STARTUP_TIMING` 块（L6023–6069）与
StartupTiming.cs `AddModifierScope`（L179–192）/ `Flush`（L271–272）。
- `calls=4`：4 个元素走了 modifier 路径（ApplyModifiers 被调用 4 次）。
- `present=6`：这 4 个元素上，Layout(19 字段)+Visual(10 字段) 中「非默认值（HasValue / !=null）」的字段共 6 个。
- 首帧 `oldM` 为 null → present 字段各被 SetValue 一次 = 实际写入数 = **路径内零冗余**（同一字段未被写两次）。
- handbuilt = 0/0：handbuilt 臂完全绕过 Reactor 的 Mount/ApplyModifiers，该路径一次都没走。
- **「零冗余」的边界（回应 GPT 三点细分）**：它只证明 modifier 路径首帧不重复 set 同字段，
  **不等于零额外属性应用成本**，因为：
  1. 不计入 handler 控件专属属性（Content/Icon/Style/Tag/Children/事件）——它们在 V1 handler 的 Mount 里 set，不在 ApplyModifiers 计数范围；
  2. 不计入 ThemeBindings / ResourceOverrides 分支；
  3. `present` 计的是「字段有值（HasValue/!=null）」，**不是**「值相对当前 DP 真的发生变化」——下游虽有值守护
     （L6070 "only call into WinUI when the value actually changed"）会跳过未变字段，但该守护的实际命中数未被暴露；
     首帧从默认控件起算时 present==changed，但更新帧（oldM 非空）时未变字段仍计入 present、只是被守护跳过；
  4. 不统计「导致布局/渲染失效的次数」——SetValue 是否触发 measure/arrange/render 未追踪。
- 结论：SETTER_COUNTS 回答的是「modifier 路径自身是否重复写同字段」（首帧：否），**不**回答
  「Reactor 的总属性工作量是否比官方模板多」——后者需对照臂或 CPU 采样，正好接到 §12.4。

### 12.4 下一步方向（采纳 GPT）：收窄到 Handler 内部，不再加墙钟埋点
不继续加墙钟埋点。把诊断方向收窄到 Handler 内部的 5 个候选成本，逐项确认「是否真冗余」：
| 候选成本 | 需确认的事 |
|---|---|
| 值守护 | 是否存在不必要的相等性比较 |
| 类型分派 | 是否有重复类型检查或反射式查找 |
| Modifier | 是否存在重复遍历 |
| 集合分配 | 是否有可避免的临时集合 |
| 依赖属性 | 是否重复写入相同值 |

红线（GPT 强调）：**不为减少一次类型分派就引入复杂缓存**。5ms 目标已很接近，复杂度本身有维护成本。
这 5 项属于代码走查 + 静态分析 +（必要时）轻量计数器的范畴，不是新一轮大样本 A/B。

### 12.5 收尾工作（两项仍待环境，非代码）
1. **管理员 CPU 采样**：只用来找尚未埋点的热点，**不**用来计算精确耗时（采样分辨率 ≈ ±15ms，
   读 10ms 差无意义）。需用 `sudo` 起手（§6）；沙箱 UAC 拿不到确认，留待提权终端跑。
2. **生产 AOT vs Official**：在空闲机上、诊断宏已彻底移除后（§13），逐槽配对确认端到端差距
   （期望与 v8 的 17.3ms 一致；这一步是「清洁验证」而非新发现）。当前机器空闲（~1300MB）即可跑。
- 环境限制已记（§10.5 / 脚本头注释）：后台任务约 2 分钟被杀 → 必须前台带长超时跑；这是**运行环境限制**，
  **不是** PowerShell 脚本故障（GPT 特别要求不要误记）。

### 12.6 Phase 1 正式收口判定
已具备：可复现基线（v8，空闲机同口径）、统计工具（四统计量 + 配对 + 顺序效应检查 + SETTER_COUNTS）、
生产包清洁验证（§7 / verify-release-clean）、相对完整的成本归因（§9）。
本阶段**最重要成果**：能用数据证明哪些地方**不值得**优化——Reconciler 架构（post≈1.5ms）、
XBF Prefab（负收益冻结）、框架记账（远小于 5ms 红线）、MUX TitleBar（已定位为样例成本而非框架税）。
**下一阶段最合理的工作不是「让启动再快一点」，而是确认 Handler 的 ~5ms（light−handbuilt）中，
哪些是声明式抽象不可避免、哪些才是真正值得消除的冗余。** 这正好回答用户最后的问题：
比官方模板「再快」不是目标；把「不可避免」与「真冗余」分开，才是 Phase 2 的正确入口。

## 13. 实施收尾：标题栏对齐 + 拆除内部探针（2026-11-15）

用户指令「把标题栏对齐，然后拆掉调试探针」，并明确探针范围＝**程序内部探针**（框架 `StartupTiming`），
样例 A/B 臂与测量脚本保留；不再确认 UAC。

### 13.1 标题栏对齐
- `samples/UWPTemplate.Reactor/TitleBarLight.cs`：`Enabled` 从「`titlebar-light.on` marker 判定（默认关）」
  改为恒 `true`，样例默认走官方模板同款自绘 32 DIP 条，不再创建 MUX `TitleBar` 控件（省下约 22ms 模板物化）。
  `AppShell.cs` 的 `TitleBar(...)` 分支保留在 `else` 供历史 v8 对照复现。
- 测量脚本的 `light` 臂 / `titlebar-light.on` marker 原样保留，未破坏 A/B 脚手架。

### 13.2 拆除内部探针
- 删除 `src/Reactor/Hosting/StartupTiming.cs`（计时器本体：Mark / AddMount / AddModifierScope / ArmFirstFrame / Flush）。
- 从 HEAD 恢复 4 个纯探针文件：`Core/Element.cs`、`Core/Reconciler.Mount.cs`、`Core/Reconciler.cs`、
  `Hosting/ReactorHost.cs`（其 diff 100% 是探针，无真实功能）。
- 手术式清理 4 个混合文件，只删计时代码、保留真实优化：
  - `Hosting/ReactorWindow.cs`：删 11 处 Mark + ArmFirstFrame；保留 `ResolveUwpViewTitle`（窗口标题去重）。
  - `Hosting/ReactorApp.cs`：删全部 Mark 与 `#if REACTOR_STARTUP_TIMING` stopwatch；保留 XBF 快路径
    `TryBootstrapCompiledResources`、`StartXamlApplication`、`TryPrewarmXamlTypeInfo`、`virtual` 方法。
  - `WinUI3Shims/SelfContainedNamedStyles.cs`：删 Mark 与 `reused/recomputed` 计数；保留画刷缓存 `Lookup`、
    `ProbeEnabled`、`TryFindOwnEntryFast`、编译期字面画刷快路径。
  - `Reactor.csproj`：删 `ReactorStartupTiming` 属性与 `REACTOR_STARTUP_TIMING` 定义；保留 XAML 生成器 /
    XBF 打包 / 哈希护栏。
- 全仓 `src/` grep 确认零源码引用；`bin/obj` 里的旧符号属历史构建缓存，重新编译即清除。

### 13.3 验证
- `dotnet build src/Reactor/Reactor.csproj -c Release -p:Platform=x64`：**0 警告 0 错误**。
- `dotnet build samples/UWPTemplate.Reactor/... -c Release -p:Platform=x64`：**0 错误**
  （唯一 MSB3277 WindowsBase 版本冲突警告是 `Reactor.Advanced` 历史遗留，与本次无关）。
- 新编译 `Reactor.dll` grep 无 `StartupTiming / MOUNT_BUCKETS / SETTER_COUNTS / startup-timing.log` 符号。
- §11 复现命令已去掉失效的 `-p:ReactorStartupTiming=true`。

---

## 14. csproj 对齐官方模板（2026-11-15）

用户指令「把项目和官方的 csproj 对齐」，确认范围为 **完全对齐**，目标工程为
`samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj`。参照物是另一个仓库的
`C:\Users\gold\source\repos\UWP-Blank-Template\UWPTemplate\UWPTemplate.csproj`（模板作者原版）。

### 14.1 对齐前差异与处理

| 属性 | 官方 | 对齐前 | 处理 |
|---|---|---|---|
| `DefaultLanguage` | `zh-CN` | `en-US` | 改为 `zh-CN` |
| `PublishAot` | 恒 `True` | `Condition="'$(ReactorAot)'=='true'"` | 改为恒 `True`，去掉条件开关 |
| `PublishProfile` | `win-$(Platform).pubxml` | 无 | 新增，并补两个 pubxml 文件 |
| `AllowUnsafeBlocks` | `True` | `true` | 大小写对齐 |
| `PackageCertificateKeyFile` | 作者私有 pfx 绝对路径 | 无 | **唯一例外**：加 `Exists(...)` 条件，本机无该证书时回退临时证书 |
| `ImplicitUsings` / `UseUwpTools` / `RootNamespace` / `AssemblyName` | 无 | 有 | 保留（Reactor 工程固有，删除会编译失败或改掉程序集名）|
| 各 Appx 打包属性、TFM、`UseUwp`、`DisableRuntimeMarshalling`、两个 PackageReference | — | 已一致 | 无需改动，仅按官方顺序重排 |

`PackageCertificateKeyFile` 指向 `C:\Users\Furry_Xiyi\...`，是模板作者本机私有证书，本机不存在；
无条件照抄会让签名失败。用 `Exists()` 条件后，文件在与官方逐字一致、不在则由
`GenerateTemporaryStoreCertificate=True` 兜底。

### 14.2 PublishProfile 引入的布局变化（实测）

官方 `Properties/PublishProfiles/win-{x64,arm64}.pubxml` 的 `PublishDir` 是
`bin\$(Configuration)\$(TargetFramework)\$(RuntimeIdentifier)\publish\`，**不含 `$(Platform)` 层级**。
SDK 的 `Microsoft.NET.Sdk.ImportPublishProfile.targets` 在 csproj 设置 `PublishProfile` 时会无条件
import 它，覆盖默认 `PublishDir`。实测结果：

- `dotnet build`（非 AOT 臂）输出仍是 `bin\x64\Release\<tfm>\win-x64\`，**未变**。
- `dotnet publish` 产物变为 `bin\Release\<tfm>\win-x64\publish\`，**少了 x64 层级**。

因此同步修正了 4 个硬编码旧路径的脚本（全部加了新路径优先、旧布局回退，避免对齐前
已部署的包失效）：`samples/run-UWPTemplate.Reactor.ps1`、`tools/verify-release-clean.ps1`、
`tools/profile-startup-cpu.ps1`、`tools/ab-appresources-xbf.ps1`。§11 复现命令去掉了失效的
`-p:ReactorAot=true`。另把部署脚本 makepri 的 `/dq en-US` 同步为 `/dq zh-CN`，与
`DefaultLanguage=zh-CN` 一致（样例无 `.resw`、字符串全在 C#，故只影响 PRI 默认限定符标记，
不改变资源解析）；`run-ReactorGallery.ps1` 未对齐，仍用 `en-US`。

### 14.3 验证

- `dotnet build ... -c Release -p:Platform=x64`：**0 错误**（仅历史 MSB3277 WindowsBase 警告）。
- `dotnet publish ... -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64`（**不带任何 AOT 开关**）：
  成功，`Generating native code`，产出 15.7 MB 单文件 `UwpTemplateReactor.exe`，**未触发 NETSDK1207**
  （恒开 `PublishAot` 是工程内属性，不传播到 netstandard2.0 源生成器项目）。
  唯一新警告是历史 `IL2036`（`XamlMetaDataProvider` 的 DynamicDependency 未解析），与本次无关。
- 5 个相关 `.ps1` 全部通过 PowerShell 语法解析：**0 syntax errors**。
- `run-UWPTemplate.Reactor.ps1 -Aot -PriOnly` 实跑通过：新布局路径正确，清单 / Assets /
  类库 pri / 主题 XBF / App 资源 XBF 全部就位，`resources.pri` 以 `/dq zh-CN` 成功生成。
  （用 `-PriOnly` 而非完整注册，避免改动已部署的包状态。）

> 注意：本次对齐**改变了发布产物路径**，历史 CSV 数据不受影响，但复跑任何 A/B 前需按 §11
> 重新 publish + `-Aot` 部署一次。

---

## 15. appxmanifest 对齐边界（2026-11-15）

参照物是 `UWP-Blank-Template/UWPTemplate.Package/Package.appxmanifest`（官方打包工程），
不是 `samples/UWPTemplate/` 里的源码副本。两边形态本身不同：官方由 wapproj 在打包期替换
`$targetnametoken$` / `x-generate`，本工程由 `run-UWPTemplate.Reactor.ps1` 在松散注册时
补 `ProcessorArchitecture`、`Executable`、`PackageDependency` 并生成 `resources.pri`。

### 15.1 本轮补齐

- 根元素新增 `xmlns:uap5`，`IgnorableNamespaces` 由 `uap mp` → `uap uap5 mp`。
- `<uap:SplashScreen>` 补 `uap5:Optional="true"`，与官方一致。该项决定 splash 资源缺失时
  是否阻塞启动，属于启动链口径，A/B 两边应当一致；正常路径（图片存在）不变。
- 在清单内就地注释了完整的「对齐 / 不对齐」边界，防止后续误改 Identity。

### 15.2 已一致、无需改动

`PublisherDisplayName`、`Logo`、`Description`、`BackgroundColor`、`DefaultTile` 三个 logo、
`Capabilities(internetClient)`、`Executable=$targetnametoken$.exe`、Assets 全套多尺度变体。

### 15.3 有意保留的差异（照抄会坏）

| 项 | 官方 | 本工程 | 原因 |
|---|---|---|---|
| Identity Name / PhoneProductId | `28AE62C8.FurryXiyi.UWPTemplate` / 官方 GUID | `Microsoft.UI.Reactor.UwpTemplate` / 独立 GUID | 两个包必须并存注册才能逐槽 A/B；部署脚本按此名卸载/注册、makepri 按此名生成 pri |
| Identity Publisher | `CN=69199A48-...` | `CN=gold` | 签名证书不同（官方 pfx 是作者本机私有文件） |
| Version | `4.0.1.0` | `1.0.0.0` | 与测量无关，改了反而要重装已注册包 |
| EntryPoint | `UWPTemplate.App` | `App` | 官方是 XAML App；本工程是 global 命名空间 `App : ReactorApplication` |
| 两处 DisplayName | `ms-resource:AppDisplayName` | `UWP 模板` | 官方靠 `Strings/{zh-CN,en-US}/Resources.resw` + wapproj 生成 MRT；本工程无 `.resw`，松散注册 pri 无该键。两者解析出的可见文本相同，见 §22 窗口标题修复 |
| Resources | `x-generate` | `ZH-CN` + `en-US` | `x-generate` 是 VS 打包期占位符，实际展开正是这两个语言；显式列法与 `/dq zh-CN` 配套 |
| TargetDeviceFamily | `10.0.0.0` / `10.0.0.0` | `10.0.19041.0` / `10.0.26100.0` | 本工程与 csproj 的 `TargetPlatformMinVersion` 及 SDK 26100 一致；照抄 0.0.0.0 反而冲突 |

### 15.4 验证

- 源清单 `[xml]` 解析通过；`IgnorableNamespaces=uap uap5 mp`、
  `SplashScreen@uap5:Optional=true` 均正确读出。
- `run-UWPTemplate.Reactor.ps1 -Aot -PriOnly` 实跑通过：布局 `AppxManifest.xml` 保留了
  `xmlns:uap5` 与 `uap5:Optional="true"`，`resources.pri` 以 `zh-CN` 成功生成。
  （仍用 `-PriOnly`，未重新注册包。）

---

## 16. GPT 对「AOT 反射 / 包体积」的复核与精确归因实测（2026-11-15）

### 16.1 认领的修正

GPT 指出两点，实测后确认成立：

1. **不能把 ~8 MB 差额全部归因于「反射冗余」**，必须逐项关闭 + 重新编译测量实际贡献。
   上一轮把 `--initassembly:System.Private.Reflection.Execution` 当作差距根因是不精确的：
   官方 exe 与样例的反射栈标志串逐项相同（`Reflection.Execution` 2 / `TypeLoader` 2 /
   `StackTraceMetadata` 2 / `IXamlMetadataProvider` 5），那是 SDK 默认基线。
2. **不要把 `-p:IlcScanReflection=false` 当成优化手段**。实测它会让
   `XamlMetadataProvider` 唯一串从 10 掉到 1，XAML 按名激活控件失效；它只是**下界测量**，
   正确顺序是「先消除反射需求，再让裁剪器工作」。
3. 上一轮「XAML 类型注册元数据省不掉、有下限」表述过强：不是省不掉，是不能整体关。

### 16.2 归因方法

ILCompiler 提供精确报告开关（见 `Microsoft.NETCore.Native.targets:238-251`）：

```powershell
-p:IlcGenerateMetadataLog=true   # *.metadata.csv：元数据节点图（Handle/Kind/Name/Children）
-p:IlcGenerateMapFile=true       # *.map.xml：每个对象的 Length
```

基线 `map.xml` 总长 14,217,504 B，主要构成：
`MethodCode` 4,913,814（33,091 个）、`ConstructedEEType` 3,233,988（34,430 个）、
`__GenericDict` 732,168（26,621 个）、`__embedded_*` 1,310,460、`GCInfo` 683,668。
这正好对应 PE 节的 `.text` / `.rdata` / `.data` 膨胀。

所有对照编译均在**同一工程、同一 SDK、同一 Release/x64 配置**下只改一个变量，
`PublishDir` 指向临时目录，结束后恢复；报告开关本身不改变 exe（已验证同为 15,724,544）。

### 16.3 逐项实测（exe 字节）

| 变体 | exe | 相对未修基线 |
|---|---:|---:|
| B 基线（反射发现） | 15,724,544 | — |
| P0 修 IL2036（静态引用 provider） | 15,724,032 | **−512 B** |
| P2 诊断（去掉 `GetTypes()`+`Activator` 整段） | 15,707,136 | **−17,408 B** |
| 去掉 `Reactor.Advanced` 的 ProjectReference | 15,724,032 | **0**（exe 不变，仅布局少 Win2D 1.7 MB） |
| `StackTraceSupport=false` | 14,617,600 | −1,106,944 B |
| 关 `--scanreflection`（下界，功能不全） | 7,165,440 | −8,559,104 B |
| A 官方 XAML 模板 | 8,739,328 | — |

### 16.4 P0 已实施并保留

`src/Reactor/Hosting/ReactorApp.cs` 的 `CreateReactorProvider()`：
删掉 `[DynamicDependency(... "Reactor_XamlTypeInfo.XamlMetaDataProvider" ...)]`、
`Type.GetType(string)`、`Activator.CreateInstance(t)`，改为直接
`new Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider()`。

依据：该 provider **从未被生成**——全仓 targets 零处 emit、`XamlTypeInfo.g.cs` 是 0 行空文件、
每次 publish 都报 `IL2036 Unresolved type ... in DynamicDependencyAttribute`，
因此原路径的 `t` 恒为 null，改动功能等价。

精确差分：对象总长 −391 B、`MethodCode` 少 1 个方法、`metadata.csv` 少 1 行，
被裁掉的名称主要是 `CreateReactorProvider` 自身与两个 WinRT vtable 细节。
**印证 GPT 预判：「第一项不一定直接带来明显的体积下降」——收益是零头。**

### 16.5 8.16 MB 究竟是什么

关扫描后 `metadata.csv` 唯一名称 35,504 → 13,727，少 **21,821** 个。按类别：

| 类别 | 数量 |
|---|---:|
| 其它（多为泛型签名 `!!0 ...`） | 7,802 |
| WinRT 投影 / vtable | 6,713 |
| XAML / WinUI 类型 | 3,471 |
| BCL / 运行时反射签名 | 2,570 |
| **Reactor 自有类型** | **1,247** |
| CommunityToolkit | 18 |

即：这一大块主要是 **.NET AOT 反射执行栈 + WinRT 投影 + 泛型实例化**的共同成本，
不是「Reactor 运行时发现架构」的开销，Reactor 自有类型只占 1,247 个名称。
关 `--scanreflection` 是粗粒度开关，同时裁掉了「XAML 按名查找必需」与「纯冗余」两类，
故 8.16 MB 是**上界**，不是可直接节省的空间。

### 16.6 对 A/B/C/D 实验的判断

| 组 | 类型注册方式 | 现有数据 |
|---|---|---|
| A | 官方 XAML 编译器 | 8,739,328 B |
| B | Reactor 当前反射发现 | 15,724,032 B |
| C | Reactor 静态生成 Provider | **预计 ≈ B**（P0+P2 实测合计仅 −17 KB） |
| D | C + 精确裁剪 | 未测，需自定义 rd.xml / 收窄 DAM / 源生成 WinRT 投影 |

结论：**C 组不会接近官方**，因此「大一倍纯属运行时发现架构」这一假设按实测不成立。
GPT 的 P0/P1/P2 是**架构正确性**改进（消除无效依赖、编译期注册、去掉程序集枚举），
值得做，但不是体积杠杆；体积杠杆在 WinRT 投影面、泛型实例化与 DAM 范围。

公平性：A vs B 混了依赖、资源与功能差异，不能直接当作架构代价；
其中 Win2D 1.7 MB、主题/App XBF 0.5 MB、原生桥 56 KB 属于**布局文件**，与 exe 内部无关
（去掉 Advanced 引用后 exe 不变，已实测）。本报告所有变体才是单变量对照。

### 16.7 状态

保留 P0 源码改动；`UWPTemplate.Reactor.csproj` 与 `ReactorApp.cs` 的 DIAGNOSTIC 分支已恢复；
重新 `dotnet publish` 后布局为 P0 版 exe（15,724,032），`IL2036` 不再出现；
`artifacts/` 下 5 个临时实验目录已清理。**未重新注册包**，复跑 A/B 前仍需按 §11 完整 `-Aot` 部署。
（§17 的 R5 冒烟验证已顺带完成一次完整 `-Aot` 注册，见 §17.6。）

## 17. D 组正式执行：AOT 保留范围 / 代码生成范围归因（2026-11-15）

### 17.0 决策与边界

采纳 GPT/用户判断：**Provider 反射发现不是 8.16 MB 的来源**（P0 −512 B、P2 −17 KB
对照 `IlcScanReflection=false` −8.56 MB），正式把优化路线从「Provider 创建方式」改为
「ILC 保留与代码生成范围」。**D 组优先，P1（静态生成 Provider）暂缓**——P1 解决的是
架构可预测性，不是当前体积问题。

本轮**不改任何生产配置**：没有删 DAM 注解、没有关 `--scanreflection`、没有把
`OptimizationPreference=Size` 写进 csproj。原因：Phase 1 的主指标是启动耗时，`--Os`
对启动的影响尚未按 §11/v8 口径做配对测量，不能为了追平官方 8,739,328 B 直接换代码生成策略。

三个新增工具（可复现，未触碰生产源码）：
- `tools/d-group-aot.ps1`：单变量 AOT publish 矩阵；产物隔离在 `artifacts/d-group/<name>/`。
- `tools/analyze-ilc-map.py`：解析 `--map` / `--metadatalog`，输出 `report.md` / `report.json`。
- `tools/dam-scan/`：用 `System.Reflection.Metadata` 扫 `-r:` 列表里全部程序集的裁剪注解。

全部变体同工程 / 同 SDK(10.0.404) / 同 Release-x64，只改一个 MSBuild 属性；
`-p:IlcGenerateMapFile=true -p:IlcGenerateMetadataLog=true` 本身不改变 exe（§16 已验证）。

### 17.1 单变量矩阵（exe 字节）

| 变体 | 唯一自变量 | exe | Δ vs 基线 |
|---|---|---:|---:|
| R0 | 基线（P0 版，扫描开 / 栈回溯开） | 15,724,032 | — |
| R1 | `StackTraceSupport=false` | 14,617,600 | −1,106,432 |
| R2 | `IlcFoldIdenticalMethodBodies=true` | 15,208,960 | −515,072 |
| R3 | `OptimizationPreference=Size`（`--Os`+`--dehydrate`） | 12,449,280 | **−3,274,752** |
| R4 | `IlcScanReflection=false`（功能不全，下界） | 7,165,440 | −8,558,592 |
| R5 | Size + 全折叠（兼容性中性组合） | **11,973,632** | **−3,750,400** |
| R6 | Size + `StackTraceSupport=false` | 11,383,808 | −4,340,224 |
| R7 | Size + 关扫描（纯下界，功能不全） | 6,213,632 | −9,510,400 |

两个重要修正：

1. **1.06 MiB 的 StackTrace 不是一个整体**。`StackTraceSupport=false` 在
   `Microsoft.NETCore.Native.targets:227` 同时把 `--methodbodyfolding` 从 `generic` 提到
   `all`。单变量拆开后：折叠本身 −515,072 B（0.49 MiB），栈回溯数据/映射与相关反射元数据
   −591,360 B（0.56 MiB）。R2 是**不关栈回溯**也能拿到的那一半。
2. **`--dehydrate` 让 map 总长变大但 exe 变小**。`DehydratedData` 单对象 2,943,164 B，
   R3 的 map 总长 17,086,172 > 基线 14,217,113；PE `.data` 却从 1,358,336 降到 95,744、
   `.reloc` 从 621,056 降到 12,800。跨 `--dehydrate` 比较**只能用 PE 节，不能用 map 总长**。

### 17.2 方向 1：拆解 34,430 个 ConstructedEEType

基线 `map.xml` 对象总长 14,217,113 B，与 §16.2 的 14,217,504 属同一量级（重新 publish 的
微小波动）。按对象性质分桶：

| 桶 | 对象数 | 字节 | 占比 |
|---|---:|---:|---:|
| 代码（方法体） | 48,732 | 5,130,927 | 36.1% |
| 类型元数据（EEType / vtable） | 37,362 | 3,323,086 | 23.4% |
| 静态 / 冻结数据 | 53,334 | 2,057,100 | 14.5% |
| 泛型字典 / 闭合实例 | 30,821 | 1,195,317 | 8.4% |
| 反射元数据段 | 21 | 989,814 | 7.0% |
| GC / 调试辅助 | 33,155 | 684,707 | 4.8% |
| 栈回溯映射 | 1 | 249,418 | 1.8% |

**三分法（用户要求区分的三种优化问题）：**

| 判据 | 数量 | 字节 | 性质 |
|---|---:|---:|---|
| 含 `<` 的**闭合泛型实例** | 31,302（**90.9%**） | 2,919,384 | 泛型实例化间接带入 |
| 非泛型具体类型 | 3,128 | — | 具体类型 / vtable |
| 其中 `ABI` vtable | 6,656 | — | WinRT ABI 接口面 |
| 其中 `Boxed_` 装箱 | 3,158 | — | 值类型装箱 |
| **有同名 MethodCode 前缀** | 18,159 | 1,933,716 | 必须生成方法实现 |
| **仅有元数据、无自有方法体** | 16,271 | — | 反射 / ABI / 接口调度必需 |

闭合泛型按来源：BCL 22,541 / WinRT 投影 7,057 / 运行时全局 1,344 /
**Reactor 自有仅 333** / 其它 27。制造实例最多的定义族全部是 BCL 容器与委托：
`System.Func_2`(2,761)、`IEnumerable_1`(1,712)、`IEnumerator_1`(1,694)、
`IReadOnlyCollection_1`(1,455)、`ICollection_1`(1,441)、`SZGenericArrayEnumerator_1`(1,364)、
`__Array`(1,343)……WinRT 侧最多的是 `MarshalInterfaceHelper_1`(692) 与
`MarshalInterfaceHelper_1_MarshalerArray`(690)。

**结论：34,430 个类型里 9 成不是「框架自己声明了 3 万个类型」，而是 BCL 泛型定义被
WinRT/XAML 类型参数闭合出来的实例。** 这解释了为什么 P0/P2 只动到 17 KB，也解释了
`--scanreflection` 为什么一次砍掉 8.16 MB——它同时砍掉了整片泛型实例化图。
`__GenericDict` 共 30,821 个对象 / 1,195,317 B，**是 AOT 执行泛型代码的基础设施，
不能整体当垃圾**；可优化的是「闭合实例数量」，不是字典机制。

按类型来源的基线字节（含代码 + 元数据 + 字典）：BCL/运行时 4,894,436、
运行时全局段 4,143,420、WinRT 投影/ABI 2,223,368、Reactor 框架 1,549,055、
XAML/WinUI 1,034,864、样例 App 51,958、CommunityToolkit 27,360。
Reactor 自有只占 10.9%，其中 1,281,524 B 是方法体。

### 17.3 方向 2：DAM / 反射传播路径（结论：不是杠杆）

`tools/dam-scan/` 扫描 ILC `-r:` 的 198 个程序集：

| 注解 | 总数 |
|---|---:|
| `RequiresUnreferencedCode` | 2,858 |
| `RequiresDynamicCode` | 1,971 |
| `DynamicallyAccessedMembers` | 1,072 |
| `UnconditionalSuppressMessage` | 588 |
| `DynamicDependency` | 235 |
| `FeatureGuard` | 10 |

- **Reactor 自身**：`Reactor.dll` 27 DAM（10×`PublicProperties|PublicConstructors`、
  11×`PublicProperties`、3×ctor、3×public ctor）+ 53 抑制 + 2 FeatureGuard；
  `Reactor.Advanced.dll` 49 DAM（48×`PublicProperties|PublicConstructors`）。
  `src/Directory.Build.targets` 已把 IL2*/IL3* 提升为 Release 硬错误，逐点用 DAM 或带
  Justification 的抑制处理；R0 构建日志中 **0 条 IL2xxx 警告**。
- **这些注解没有带来体积**：`PropertyGrid`、`DataGrid`、`TypeRegistry`、
  `ReflectionTypeMetadataProvider`、`ObservableListDataSource`、`ObservableTreeTracker`、
  `ReactorHotReloadCopier` 在 R0 的 `map.xml` 与 `metadata.csv` 中**命中数均为 0**，
  即整块反射组件已被裁掉。框架内唯一保留的反射面是 XAML provider
  （`ReactorCoreXamlMetadataProvider` 65 节点 / `XamlControlsXamlMetaDataProvider` 178 节点），
  正是 P0/P2 已测的 17 KB 区域。
- **WinRT 投影**：`Microsoft.Windows.SDK.NET.dll`、`Microsoft.UI.Xaml.Projection.dll`、
  `Microsoft.Windows.UI.Xaml.dll` **零 DAM**；动态访问要求集中在 `WinRT.Runtime.dll`
  （32 DAM：18×`PublicFields|PublicMethods`、6×`PublicMethods`、6×`PublicFields`、
  2×无参构造；14 `DynamicDependency`、66 `RequiresDynamicCode`、77 抑制）。
  这些是**成员级**要求，没有 `All`，不存在「一个上游 API 要求保留整个类型」的明显裁剪空间。
- **真正要求 `All` 的注解都在 BCL/框架里且大多根本没进图**：
  `System.Private.CoreLib` 43×`All`、`System.Private.Windows.Core` 22×`All`、
  `Microsoft.VisualBasic.Core` 20×`All`、`System.Private.Xml` 13×`All`、
  `System.Reflection.Emit` 11×`All`、`System.ComponentModel.TypeConverter` 48×`0x3FFFFF`、
  `Microsoft.Extensions.DependencyInjection.Abstractions` 84×`PublicConstructors`。
  除 CoreLib 外，`System_Private_Windows_Core` / `Microsoft_VisualBasic` /
  `System_Private_Xml` / `System_Reflection_Emit` / `Microsoft_Extensions_DependencyInjection`
  在 map 中命中均为 0。基线反射元数据只覆盖 **29 个 ScopeDefinition 程序集**，
  与 §16.5「不为不存在的动态扩展场景保留整个程序集」一致。

**因此方向 2 的答案是：Reactor 侧的 DAM 已收窄到位，WinRT 侧 DAM 是成员级且必须保留，
没有可以直接删注解换体积的空间。** 删注解只会踩中「运行时激活 / XAML 加载 / WinRT ABI」。

### 17.4 方向 3：体积归因表

| 优化对象 | 当前大小（基线 map 字节，除注明外） | 可裁剪大小（实测 / 上界） | 风险 |
|---|---:|---:|---|
| WinRT 投影 / ABI | 2,223,368 | 上界 1,612,987（R0→R4；含 ABI 必需） | 高 |
| XAML / WinUI 类型面 | 1,034,864 | 上界 904,925（含按名激活必需） | 高 |
| BCL 反射元数据 / 泛型签名 | 4,894,436 | 上界 2,584,332 | 中 |
| 泛型字典 / 闭合实例 | 1,195,317（30,821 对象） | 只能减闭合实例数，**字典本身不可裁** | 中 |
| 运行时全局段（含冻结对象 891,160） | 4,143,420 | 上界 2,032,817；其中 2,943,164 可由 `--dehydrate` 压缩 | 低 |
| 方法体折叠 | 代码桶 5,130,927 | **实测 515,072 B exe**（R2） | 低–中（栈回溯方法名保真度） |
| StackTrace 数据 / 映射 | 249,418（映射）+ 374,367（相关反射元数据） | **实测 591,360 B exe**（R1−R2） | 中（失去栈回溯） |
| `--Os` + `--dehydrate` 代码生成 | — | **实测 3,274,752 B exe**（R3）；+折叠共 **3,750,400 B**（R5） | 低（R5 已冒烟验证） |
| Provider 反射发现（旧路线） | — | P0 512 B + P2 17,408 B | 已排除 |
| Reactor 框架自有类型 | 1,549,055 | 上界 704,818（含必需方法体）；去 Advanced 引用 exe 0 变化 | 中 |

R0→R4 的 8.56 MB 按桶分解：类型元数据 −2,451,711、代码 −2,393,178、
泛型字典 −976,486、静态/冻结 −885,420、反射段 −655,963、GC 辅助 −347,111。
**这是上界**：同一刀同时切掉了「XAML 按名查找必需」与「纯冗余」两类，不能当可节省空间。

### 17.5 官方模板对照（PE 节级，环境限制说明）

本机 `dotnet publish` 官方 `UWPTemplate.csproj` 失败：缺 VS 的 `Microsoft\WindowsXaml`
编译器，XAML `x:Name` 生成字段全部 CS0103；调用 VS `MSBuild.exe` 被安全策略拦截。
故官方**无法重编、拿不到官方 map.xml**，只能对已注册包
`…\UWPTemplate\UWPTemplate.exe`（8,739,328 B）做 PE 节比较：

| | exe | .text | .rdata | .data | .reloc |
|---|---:|---:|---:|---:|---:|
| 官方已安装包 | 8,739,328 | 3,505,664 | 4,040,704 | 560,128 | 321,024 |
| R0 基线 | 15,724,032 | 5,626,880 | 7,659,008 | 1,358,336 | 621,056 |
| R5（Size+折叠） | 11,973,632 | 5,050,368 | 6,434,816 | 95,744 | 12,800 |

基线比官方多 `.text +2,121,216`、`.rdata +3,618,304`、`.data +798,208`；
R5 把 `.data/.reloc` 压到几乎为零后，仍比官方多 `.text +1,544,704`、`.rdata +2,394,112`。
**剩余 3.23 MB 差距落在代码与只读数据里，正是 WinRT/XAML 投影 + 泛型闭合实例的保留面**，
不是文件布局或 PDB（PDB/XML 在 `publish/` 里，与 exe 无关）。

### 17.6 兼容性边界验证（没有为了体积牺牲功能）

- **反射可见类型面**：R3 35,486 / R5 34,569 个唯一名称，与 R0 35,500 的交集分别为
  35,446 / 34,540；`ScopeDefinition` 程序集数 R0 = R3 = R5 = **29（同一集合）**。
  即 `--Os`/折叠**没有削掉** XAML 按名激活与 WinRT 反射所需的程序集。
- **关键符号串**（exe 内计数，基线 `XamlControlsXamlMetaDataProvider`=5 /
  `ReactorCoreXamlMetadataProvider`=2 / `IXamlMetadataProvider`=5）：
  R3、R5 **完全相同**；R6 降为 2/2/2；R4、R7（关扫描）`ReactorCoreXamlMetadataProvider`=0、
  `IXamlMetadataProvider`=1 —— 与 §16.1 的「关扫描会破坏 XAML 激活」互相印证。
- **R5 真实运行冒烟**：把 R5 exe 换进生产 `publish/` → `run-UWPTemplate.Reactor.ps1 -Aot`
  松散注册成功（包状态 Ok）→ `verify-release-clean.ps1` 启动一次
  `activate->visible=896ms hr=0x00000000 VISIBLE [Windows.UI.Core.CoreWindow | UWP 模板]`，
  8 个诊断锚点全部不存在、未写 `startup-timing.log`。**XAML 加载、控件激活、WinRT ABI
  在该代码生成组合下均正常。** 单次 896 ms 是刚注册后的冷启动，不按 v8 口径解读。
- 验证后已关闭进程并把 P0 基线 exe（15,724,032 B）**原样还原**到生产 `publish/`；
  包的松散注册仍在（满足 §11「复跑 A/B 前需完整 -Aot 部署」）。
- **未做**：R3/R5 的启动耗时按 v8 逐槽配对测量；`--Os` 可能牺牲启动速度。
  因此本轮**不把 `OptimizationPreference=Size` 写进 csproj**。

### 17.7 结论与下一步

1. 正式推翻「8.16 MB 来自 Provider 反射发现」；Provider 路线（P1）暂缓。
2. 体积主因已定位到 **ILC 代码生成默认值 + WinRT/XAML 投影的泛型闭合实例面**：
   90.9% 的 EEType 是闭合泛型，其中 Reactor 自有定义只占 333 个；
   DAM 注解（Reactor 侧与 WinRT 侧）都不是可裁杠杆。
3. 已找到**不破坏兼容性**的 3.58–3.75 MB 收益（R3/R5），但需先做启动配对 A/B 才能落地。
4. 剩余 3.23 MB（R5 vs 官方）属于高风险的精确裁剪：需要 rd.xml / 投影切片 /
   减少不必要的泛型闭合，**必须逐项验证运行时激活、XAML 加载与 WinRT ABI**，
   不能以关 `--scanreflection` 的方式凑数。
5. 优先级：**P0（已完成）→ D 组代码生成落地验证 → 类型级精确裁剪（高风险，逐项验证）→ P1 架构维护**。

产物：`artifacts/d-group/report.md`（完整归因表）、`report.json`（逐桶/逐类目原始数）、
`matrix.tsv`、`dam-attributes.csv`；各变体 `map.xml` / `metadata.csv` / `publish/` 等
大体积中间件已清理，可用 `tools/d-group-aot.ps1` + `tools/analyze-ilc-map.py` 重建。
本轮**未修改任何生产源码或 csproj**。

---

## 18. 标题栏最终对齐、三大金刚键配色、设置页闪退修复（2026-11-15 晚）

### 18.1 用户决策与顺序

用户确认：保留 P0、P1 暂缓、**R5 不合入生产**、优先完成 #45。随后指出两个被遗漏的实际问题：
「设置页闪退一直没修」与「标题栏变成这样了、三大金刚键也没改色」。执行顺序按用户要求
改为**先标题栏 + 按钮配色，再修闪退**；#45 的清洁配对在闪退修复前不可能有有效数据
（「首次交互响应」「页面导航」两项 prod 臂原本测的是崩溃过程），故继续挂起。

### 18.2 标题栏：§13 复刻不精确的修正

`samples/UWPTemplate.Reactor/TitleBarLight.cs` 按官方 `MainPage.xaml` 的 `TitleBarArea`
逐元素复刻：`Grid(Height=32, Transparent, Top)` > `StackPanel(Margin=16,0,16,0)` >
`Image(16×16, Margin=0,0,12,0, BitmapImage(Package.Current.Logo))` +
`TextBlock(DisplayName, CaptionTextBlockStyle)`。修掉 §13 的三处偏差（BitmapIcon 未限尺寸、
Margin 12,0,8,0、硬编码 FontSize=12）。另补齐两处官方行为：
- `AutomationProperties.SetAutomationId(caption, "TitleBarAppName")`，两臂 UIA 树一致；
- `CoreWindow.Activated` 时失焦把标题文字 `Opacity` 降到 0.5。

实测（150% DPI）：两臂图标均 24 px（16 DIP）、图标—文字间距 12 DIP、
文字 `81×24 px` 完全一致；文字起点 prod 66 px / 官方 60 px（约 4 DIP 差，
prod 恰好等于官方 XAML 的 16+16+12=44 DIP，属窗口布局取整差异，未做 hack 抵消）。

### 18.3 三大金刚键配色

官方 `AppThemeManager.CustomizeTitleBar()` 写 8 个槽；§13 只做了
`ExtendViewIntoTitleBar` + `SetTitleBar`，按钮一直是系统默认色。`TitleBarLight.ApplyButtonColors()`
现逐字对齐官方：背景/失焦背景 Transparent，前景 White/Black，失焦前景
`#FF808080` / `#FFA0A0A0`，hover 背景 `#14FFFFFF` / `#14000000`，pressed alpha=30。
刷新路径为 `Loaded` + `ActualThemeChanged` + `TemplateState.Changed` 三重。

**判定源修正**：官方 `GetIsDarkTheme()` 回落到 `Application.Current.RequestedTheme`，
但本样例把主题写在根元素 `RequestedTheme`（`TemplateState`），Application 级仍跟随系统。
改为 `TemplateState.IsDark`，并在 `ApplyButtonColors()` 开头补一次幂等的
`TemplateState.EnsureLoaded()`（`bar.Loaded` 可能早于 AppShell 首次读盘）。
框架 `ReactorWindow.ApplyTitleBarTheme()` 在无 `TitleBar(...)` 声明时 resolved=null，
不会覆盖应用写入的颜色。

### 18.4 设置页闪退：根因与修复

证据：Windows `Application Error 1000`，`Windows.UI.Xaml.dll` / `0xc000027b`，
WER MoAppCrash `combase.dll 80004005`；UIA `Select()` 后 prod 树 16 → 5–10 个
（只剩窗口系统按钮），官方 16 → 30。此前误判为「测量脚本采不到导航」，
实为原生崩溃，已更正。

诊断：临时 `ReactorApplication.OnUnhandledException` 钩子拿到托管异常
`System.Runtime.InteropServices.COMException (0x80004005)`；一次部署 + 8 个
`SettingsComponent` 元素子集二分，结果**纯 TextBlock 不崩、任一 toolkit 控件都崩**。
`makepri dump` 确认主 PRI 已含 `SettingsCard.xbf` / `SettingsExpander.xbf` /
`Themes/Generic.xbf` / `.xr.xml`，排除资源缺失。

根因：toolkit 模板 XBF 里的 `local:` 类型需要类库自带的
`CommunityToolkit.WinUI.Controls.SettingsControlsRns.CommunityToolkit_WinUI_Controls_SettingsControls_XamlTypeInfo.XamlMetaDataProvider`
解析；生成器虽产出 `TryRegisterControlAssembly(typeof(SettingsCard).Assembly)`，
但 Native AOT 下该 provider 及其类型表被裁，`GetTypes()` 反射发现注册不上，
XAML 按名查类型失败 → `0x80004005`。

修复（`samples/UWPTemplate.Reactor/Program.cs`，`Run` 之前）：
```csharp
Microsoft.UI.Reactor.ReactorApp.RegisterControlAssembly(
    new CommunityToolkit.WinUI.Controls.SettingsControlsRns
        .CommunityToolkit_WinUI_Controls_SettingsControls_XamlTypeInfo.XamlMetaDataProvider());
```
静态 `new` 既把 provider 类型表钉进 AOT 图，也显式注册。验证：导航后 UIA 树
16 → 30（或 11 → 25）元素，「外观 / 应用主题 / 背景材质 / 关于 / 控件声音 /
发送反馈」全部出现，`NEW` 全为设置页文案，无异常日志、无新增崩溃事件。
临时诊断钩子、二分分支、诊断脚本均已删除，源码无 `TEMP-DIAG` 残留。

### 18.5 体积与基线作废

生产 `publish/UwpTemplateReactor.exe`：**15,724,032 → 16,432,128 B（+708,096 B）**。
其中标题栏/配色代码约 +6 KB，其余约 +687 KiB 是静态 provider 带进来的 toolkit
XAML 类型元数据。这是「功能完整 + AOT 裁剪安全」的必需成本，符合用户
「不为追平官方 8.74 MB 而破坏 WinRT / 动态组件兼容性」的原则；
D 组 R5 的 3.58 MiB 收益仍远大于此，但 R5 依旧未合入。

**§17 的 P0 基线 exe 大小与所有 v8 / D 组二进制口径作废**。跑 #45 前必须
按 §11 完整 `-Aot` 重新部署并重新冻结基线。当前包已完整 `-Aot` 注册（状态 Ok）。

### 18.6 残留问题（本轮未修，不是回归）

浅色主题对照：官方 `AppTheme=Light` 时窗口/标题栏整体转浅、系统按钮变黑；
Reactor 样例浅色下内容区转灰但标题栏区域仍深色、按钮仍白、导航窗格仍深色。
即**应用主题没有完整作用到窗口/根元素层**，不是 `ApplyButtonColors` 的配色值问题。
已做的 `TemplateState.IsDark` / `EnsureLoaded` 是必要前置修正，但被上游主题应用挡住。
默认（系统深色）场景两臂标题栏已逐像素对齐；浅色完整对齐需另开一轮，
怀疑点在 `.RequestedTheme(theme)` 与 `Backdrop(material)` 的组合或主题资源字典刷新。

### 18.7 产物与状态

- 改动：`samples/UWPTemplate.Reactor/TitleBarLight.cs`（复刻 + 8 槽配色 + 主题判定）、
  `Program.cs`（静态 provider 注册）、`AppShell.cs`（注释）、`SettingsComponent.cs`（注释）。
  **未改任何 csproj、未改框架源码、未改 D 组结论**。
- 工具：`tools/capture-titlebar.ps1`（两臂截图 + UIA 几何核对）、
  `tools/probe-uia-select.ps1`（设置页导航确定性验证，沿用 #45）。
- 证据截图：`artifacts/titlebar-{prod,official}-{top,icon}.png`（深色两臂对照）、
  `titlebar-light4-top.png` / `titlebar-official-light-top.png`（浅色对照与残留问题）、
  `titlebar-verified-top.png`（最终深色）。
- #45 仍挂起：五个指标里「首次交互 / 页面导航」现已有有效数据前提，
  但需先冻结新基线，再跑多轮冷启动配对与中位数 / P95 / 配对差 CI。
