# Reactor.Uwp 0.1.0-alpha.11

**主题：接通 —— `NavigationHost` 从"文件在"变成"真在切页"，两个示例一起从 `Frame` 迁走。**

alpha.10 把导航族整块搬进来了，但协调器还不认识它。这一版补上最后一段：
`NavigationHostElement` 有了 handler、`Reconciler` 有了宿节点、生命周期钩子按官方顺序触发。
包内符号差是这条线的硬证据：`NavigationHostLifecycle` / `NavigationHostNode` / `ThemeRef`
只在 alpha.11 的 dll 里出现。

> **两版同源，逐版归属请注意**：alpha.10 与 alpha.11 是同一段未提交工作打出的两个包
> （`artifacts/` 里两份 nupkg 的时间戳分别 10-13 16:47 与 10-13 23:25）。
> 上面那些"哪个符号在哪个包"的判断是按包内字符串实测的，不是按提交历史 —— 提交历史在这里是空的。

---

## 1. 接线落在三处

| 位置 | 内容 |
|---|---|
| `Internal/Reconciler.cs:1166` 起（本版 +295 行） | `NavigationHostNode`（per-instance 宿节点：路由订阅、当前子内容、句柄引用）+ `CleanupNavigationHostNode`（卸载时摘订阅、detach 句柄）+ `MountChild` / `UnmountChildControl` / `UpdateChildControl` 三个供 `NavigationHostLifecycle` 调的入口 |
| `Internal/ElementHandler.cs:303` | `Register<NavigationHostElement, NavigationHostHandler>()` —— 注册之前这个元素类型走的是"没有 handler"的路径 |
| `Internal/Handlers.Template.cs:1460` | `NavigationHostHandler : ElementHandler<NavigationHostElement, Grid>`，对齐官方 `NavigationHostHandler` 的 Path B 委派结构；`Unmount` 摘 per-instance 状态 |

组件侧 API（`Core/Component.cs`）：

```csharp
var nav = UseNavigation(new Route());              // :67  root 模式，句柄持栈
var inherited = UseNavigation<Route>();            // :96  取祖先发布的句柄，取不到就抛
UseNavigationLifecycle(onNavigatingTo: …, …);      // :115 四段回调，任一 Cancel 回滚
NavigationHost(nav, r => r switch { … })          // Factories.Template.cs:257
    with { CacheMode = NavigationCacheMode.Enabled, CacheSize = 5 };
```

两个值得单独说的形状决定：

- **栈变更靠版本号 bump 触发重渲染**，不是 `SetState(handle)`：句柄引用不变、
  变的是它内部状态，写回同一个值会被当成"没变化"跳过渲染（`Component.cs:56-64`）。
- **无参重载找不到句柄时抛异常**而不是回退默认值：静默回退给的是一个"存在但没人管"的栈，
  它不报错，只让导航悄悄失灵 —— 比抛异常难查得多（`Component.cs:90-95`，对齐官方
  *"Throws if no ancestor provides one"*）。

## 2. `ThemeRef`：活引用画笔

alpha.11 的第三个新符号。官方每次渲染重解一次主题资源，本框架把解析结果桥成
**活引用**（`Theme.cs:14-19`）：切主题时画笔自己跟上，不需要重渲染一遍树。
这一处是**比官方多做**，不是照抄，写在这里以免被读成"官方也有"。

## 3. 示例迁移：`Frame` 在仓库内已无用户

`grep -rn "FrameElement\|Frame(" samples UwpApp` 现在是**空的**。

| 文件 | 改动 |
|---|---|
| `samples/Reactor.Gallery/SampleShell.cs` | 内容区从 `Frame` 改成 `NavigationHost(nav, r => ContentOf(…))`（:171），`GoBack()` 出栈即返回、`CanGoBack` 决定返回按钮亮不亮 —— 不再把 `stackDepth` 喂给 `Frame` 猜方向，也不收 `Frame` 的 `onNavigated` 回执 |
| `samples/Reactor.Template/MainPage.cs` | 同上迁移（:113），`isBackButtonVisible: Auto` |
| `samples/Reactor.Gallery/App.cs` / `AppSettings.cs` | 新增 `Material` 设置项与 `ApplyWindowProperties`（640×500 首选最小尺寸） |
| `UwpApp/TestShell.cs:95` | 测试壳（23 个用例）也换成 `UseNavigation(Cases[seed].Name)` + `NavigationHost`，注释写的是判据："框架里不再有 Frame 那套第二栈" |
| `UwpApp/BlankTemplateApp.cs` | 空白模板同步迁移（:100）——它是新项目的起点，起点不该留旧路径 |

这也让 alpha.10 §4 那三条 `Frame` 行为变更在仓库内没有存量影响。

## 4. 同一批里带进来的画廊对齐（additive，不改行为）

外壳与页面按官方 WinUI 3 Gallery 逐行对了一遍，台账在 `docs/parity/winui3-gallery.md` §5.7/§5.8：
首页 hero（`GalleryHeaderImage.png` + `#99000000` 暗底顶住白字，替代官方 WASDK 的
`OpacityMaskView` 径向遮罩）、hero 下方横滚 Tile 行、搜索页从竖排列表改成与浏览页
**同一张**卡片网格（`Size(300, 96)`，对齐官方 `SearchResultsPage`）并补"没有结果"整屏、
条目缩略图走脚本生成的映射表 `Gallery/ControlImages.cs`（113 张官方 `ControlImages`，
规则 `kebab → PascalCase` + 一张 `ALIASES` 兜底表；**生成物，不要手改**）。
搜索改为按空格分词逐词 AND。

素材取舍补了一条：官方 `SampleMedia` 里的 `animated.gif` / `ninegrid.gif` /
`MirrorPCConsent.svg` **不再搬**，Gallery 的 `Content` 也不再登记 `*.gif`。理由是框架画不出来
——`Handlers.Controls.cs:1531` 只走 `new BitmapImage(uri)`，gif 只出第一帧（不动画），
而全仓库没有 `SvgImageSource`（grep 为空）。之前这三张是死重：gif 进了包，svg 连包都进不去。

## 5. 一次真实的自伤：变异遗留把框架写坏了

收尾时框架**编不过**。原因不是逻辑错，是上一轮某次跑到一半被打断，
把契约测试的变异写留在了真源码里：

```csharp
tip.Closed /*drop*/ closed;      // Reactor.uwp/Internal/ToolTips.cs:214，原本是 -=
```

`-=` 是那一行的全部语法作用，注释掉它等于连语句一起废掉；而 `Closeds.Remove(tip)`
仍然执行 —— 于是这一处变成"键摘了、订阅没摘"，正是 alpha.9 花一整版消灭的那个形状。
`EchoContractTests` 的变异 helper 用 `l.Replace("-=", "/*drop*/")`（:3751）改写**真文件**
再在 `finally` 里逐字节还原，所以中断窗口就是这一类损坏的来源。

已做两件事：

1. 还原 `-=`（`ToolTips.cs` 现在与 HEAD 逐字节一致）。
2. `MutateCounted` 自己在 `finally` 里复核字节（`EchoContractTests.cs`），
   并新增一条 `Program.Check("变异结束后真源码逐字节还原…")`。
   `DetachedContractTests` / `PropertyDriftTests` / `SingleSlotTests` 早有同类断言，
   只有这一处变异 helper 没有 —— 补齐后三道与它的行为一致。

**这条断言管不到进程被杀那一路**（`finally` 都没跑），那一路由第十二道
（"没有幂等保护的订阅点必须有人认领"）在**下一次跑测试**时兜住 —— 本次就是它报的：
`1 处没人认领：Internal/ToolTips.cs 的 Closed`。修好后该条从"20 处 / 23 个订阅点"
回到 **19 处 / 22 个订阅点**。

## 6. 状态数字（本轮实测）

- 全量控制台测试：**763 项通过 / 0 失败**（alpha.9 基线 607，导航三件套 +155，第 5 节那条还原自检 +1）。
  那条自检本轮覆盖 **52 次**真源码改写，逐字节比对全部还原。
- 框架编译：`dotnet build Reactor.uwp/Reactor.uwp.csproj -c Release` → **0 警告 0 错误**（约 32 s）
- 示例工程隔离编译：**0 警告 0 错误**（约 41 s）。
  ⚠ 但这一条**不是** `python tools/parity/build_probe.py` 跑出来的：本机 `python` 是
  `WindowsApps` 那个商店占位符（`python --version` 直接 exit 49，无输出），
  真 Python 没装。所以照 `build_probe.py` 的步骤手工复现了一遍
  （复制 11 项到 `%TEMP%/reactor-parity-build`、把 `ProjectReference` 换成框架工程绝对路径、
  带 `-p:AppxPackageSigningEnabled=False -p:GenerateTemporaryStoreCertificate=False -p:AppxBundle=Never` 编译）。
  **`tools/parity/` 下所有脚本在这台机器上都是跑不了的**，下次要用先装 Python，
  或者照这一节的命令手工做——别以为"脚本跑过了"。
- 一键复核（表会漂，命令不会）：

```bash
cd /d/fluentapps/repos/test/ReactorForUWP
grep -rn "Loaded += "  --include=*.cs Reactor.uwp/ | wc -l   # 当前 6
grep -rn "Unloaded +=" --include=*.cs Reactor.uwp/ | wc -l   # 当前 0
```

## 7. 仍未闭环（如实）

| 项 | 状态 |
|---|---|
| 真机验证 | **没有**。本版是"接通 + 编译 + 单测"，切页手感、过渡观感、回退栈与 `NavigationView` 选中态联动都要在 VS 里 `Ctrl+Shift+B` 后真机跑（示例工程不能 CLI build，`dotnet build` 的增量清理会删掉 VS 生成的 MSIX） |
| 模板里的心跳探针 | `samples/Reactor.Template/MainPage.cs:181` 仍挂着 `UseEffect(() => Heartbeat.Start())`，文件头自陈"一次性排查工具，验完即删"，并且注释写了**"删掉探针之后又不能操作了"** —— 这说明探针在掩盖一个还没定位的现场（观察者效应），不是一个可以直接删掉的注释。**本版不动它** |
| alpha.10 §3 那批未接线项 | `DeepLinkMap` / `UiSettingsCapabilities` / `ReactorDiagnostics` / `NavigationDiagnostics` 的 7 个事件仍然是零调用方 |
| `docs/official-parity.md` §C1–C4 | **本版一条都没还**：`Loaded +=` 仍 6、`Unloaded +=` 仍 0；`SelectionGate.cs` 不在改动集里；面包屑未动。但 §C2 的前提**有新证据**，见下 |
| §C2 的前提要改 | 官方原文现在本地可读：`microsoft-ui-reactor/src/Reactor/Core/ChangeEchoSuppressor.cs`（181 行）。它**不是**"已从计数器迁到值比对"——文件注释原话是 *the counter remains the mechanism everywhere else*，值比对臂（`ArmExpectedEcho` / `ShouldSuppressEcho`）只用于"migrated single-value, exact-comparable, synchronous controlled round-trips"；另有第三种机制 `EchoSuppressScopeDepth`（§8.2，包 `ApplySetters`、**不消耗**计数）。而它存储用 **attached DP 而不是 CWT**，理由正是本仓库 alpha.9 打的那类问题：WinRT 会把同一个原生对象交成两个 RCW（issues #86 / #114）。**下一轮 §C2 要按这个原文重写，别照旧说法动手** |
