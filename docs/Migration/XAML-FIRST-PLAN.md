# Reactor UWP：官方 XAML-first 收敛计划

日期：2026-11-19  
分支：`rebuild/p0p1`  
状态：P0/P1 Framework MSBuild 编译与打包有历史通过记录；P2 当前 C# bootstrap 冷启动通过；P3 Page/Nested 构造期 `InitializeComponent` 失败并已回退。2026-11-20 隔离 probe 证明库内物理 basename 为 `App.xaml` 的 ApplicationDefinition 可被纯代码 consumer 自动加载（`RequestedTheme=Dark`），但原文件到该 basename 的生产构建 alias、NuGet/PRI 复制链尚未打通。

## 1. 目标

继续以 **UWP + WinUI 2.8.7** 为目标平台，但核心库不再坚持“无 XAML”。

以官方 `microsoft-ui-reactor` 为实现基准，恢复：

- `src/Reactor/Hosting/ReactorApplication.xaml` 的真实 XAML 编译；
- 编译器生成的 `InitializeComponent`；
- `ReactorApplication.xbf` 的生成、打包与运行时加载；
- 官方 `ReactorApplication` 作为资源入口的一等地位。

最终目的是删除“为了避免编译 XAML”而增加的私有替代，不再设计 UWP 版 WinUI 3 Core XAML 编译桥。

## 2. 非目标与边界

本计划不做以下事项：

- 不改回 WinUI 3 / Windows App SDK；运行时 API 仍按 UWP / WinUI 2 适配。
- 不自研 `dotnet build` 的 UWP XAML 编译器适配器；XAML 编译由 Visual Studio 的 Framework MSBuild 驱动。
- 不重写 Reconciler、组件模型或官方 Hosting 架构。
- 不把 `[ReactorXaml]` 静态骨架生成器与本次切换混为一谈。它是独立优化，先冻结，不在本计划中扩写或批量删除。
- 不顺手清理工作区中大量既有改动，不回滚无关文件。

> 官方 XAML 只负责载入 `XamlControlsResources`。现有主题覆盖、资源修补等逻辑不能因“删除 Bootstrap”而被一并误删，必须单独做语义对照。

## 3. 已确认事实

### 官方基准

官方核心库包含：

```text
src/Reactor/Hosting/ReactorApplication.xaml
```

其职责仅为：

```xml
<Application x:Class="Microsoft.UI.Reactor.ReactorApplication">
  <Application.Resources>
    <XamlControlsResources xmlns="using:Microsoft.UI.Xaml.Controls" />
  </Application.Resources>
</Application>
```

官方没有独立的 `ReactorApplication.xaml.cs`；类的其余实现位于现有 Hosting 源码中。官方项目还包含 `_PackReactorApplicationXbf`，把：

```text
Reactor/Hosting/ReactorApplication.xbf
```

作为构建输出打入 NuGet，供 `LoadComponent` 使用。

### 当前私有替代

本仓此前为避免库内 XAML 编译，增加了：

- `Hosting/ReactorApplication.AppXaml.cs`：手写 `InitializeComponent` 等效入口；
- 程序化 WinUI 2 资源引导；
- XBF 预编译、静态 XAML 生成及宿主等配套机制。

其中只有与 `ReactorApplication` 直接重复的部分属于本次退役范围。

### 当前未提交探针

`src/Reactor/Reactor.csproj` 当前已经：

```xml
<UseUwpTools>true</UseUwpTools>
```

并暂时排除手写入口：

```xml
<Compile Remove="Hosting\ReactorApplication.AppXaml.cs" />
```

原来的 `<Page Remove="Hosting\ReactorApplication.xaml" />` 已移除，因此官方 XAML 可重新进入默认 XAML 项。

**本节是 2026-11-19 执行前的状态说明，已被后续记录取代。** Framework MSBuild 已生成 `.g.cs`、`.g.i.cs` 与 XBF，XBF 已进入包；但该 XAML 被编为 Page/Nested，P3 实测构造期调用其 `LoadComponent` 失败。P2 冷启动走的是程序化资源引导，不代表根 XBF 实际参与运行。手写文件仍保留作回退。

## 4. 分阶段执行

### P0：冻结范围，先验证最小编译闭环

只处理 `ReactorApplication`，暂不扩散到主题字典或 `[ReactorXaml]`。

1. 用 Visual Studio / Framework MSBuild 构建 `src/Reactor/Reactor.csproj`。
2. 确认 XAML 项唯一：不能同时被 `ApplicationDefinition` 与 `Page` 重复收录。
3. 确认编译器生成 `InitializeComponent`，且不再编译手写 `ReactorApplication.AppXaml.cs`。
4. 记录实际生成的 `.g.cs`、`.g.i.cs`、`.xbf` 和类型信息产物，不预设所有文件名都必须与 WinUI 3 相同。
5. 若失败，只修复该 XAML 入口及必要的项目项配置；不改 Reconciler 或控件实现。

**通过门槛：** Framework MSBuild 编译成功；生成代码中真实存在 `InitializeComponent`；产生 `ReactorApplication.xbf`。普通 `dotnet build` 不是这一关的验收依据。

### P1：恢复官方 XBF 打包链路

以官方 `_PackReactorApplicationXbf` 为基准做最小 UWP 适配：

1. 恢复 XBF 缺失时的打包错误，禁止静默漏包。
2. 保持包内相对路径为 `Reactor/Hosting/ReactorApplication.xbf`。
3. 检查消费方构建后，XBF 是否真实进入 AppX 布局，而不只是存在于 nupkg。
4. 从实际生成的 `InitializeComponent` 和运行异常中确认组件 URI，不猜 `ms-appx` 路径。
5. 如消费方需要额外复制/PRI 配置，只增加这一条资源链所需的最小 targets，不重建通用 XAML 编译系统。

**通过门槛：** 新消费的最低示例在干净输出目录中同时具有 `Reactor.dll` 与预期路径的 XBF；包内路径、AppX 路径和 `LoadComponent` URI 三者一致。

### P2：最小应用运行取证

使用标准部署链路验证，不用 `dotnet build` 加松散注册替代 VS 部署。

按顺序检查：

1. 冷启动创建 `ReactorApplication`，不在构造函数或 `OnLaunched` 阶段抛出 XAML 解析/加载异常。
2. `InitializeComponent` 确实由 XAML 编译产物执行。
3. `Application.Resources` 中存在 WinUI 2 的 `XamlControlsResources`。
4. 最小 Reactor 页面能创建 WinUI 2 控件并显示。
5. 一次 State 更新与一次增量更新正常。
6. 检查是否出现重复资源合并、主题覆盖丢失或二次初始化。

**通过门槛：** 有实际运行日志/截图或既有诊断脚本输出；不能仅凭编译成功宣布完成。

### P3：删除已证明重复的替代层

P0–P2 全部通过后，再按小批次处理：

1. 删除手写 `ReactorApplication.AppXaml.cs`，同时移除临时 `<Compile Remove>`。
2. 将资源初始化职责拆分审查：
   - `XamlControlsResources` 改由官方 XAML 负责；
   - 主题覆盖、平台修补等额外职责若仍有语义价值则保留，不整段误删。
3. 删除仅为手写入口服务的重复调用与无效分支。
4. 每批删除后重复 P2 的最小运行验证。

**通过门槛：** 没有手写 `InitializeComponent` 与编译器生成版本并存；资源行为与切换前一致；无新增启动回退。

### P4：收敛私有 XAML 设施

先盘点引用，再决定删除或保留，禁止按名称批量清理：

| 设施 | 本次处理原则 |
|---|---|
| `ReactorApplication.AppXaml.cs` | P3 后删除 |
| `ReactorBuildXbfHost` / `ReactorXamlXbfHost` | 若只服务已恢复链路，验证无引用后退役 |
| `Reactor.XamlGen.targets` / `Reactor.Xaml.Cli` | 属于 `[ReactorXaml]` 独立功能，暂不扩写；另行决定保留或删除 |
| `Reactor.Xaml.Generator` | 同上，不与官方 `ReactorApplication.xaml` 混同 |
| `Reactor.ThemeOverrides.Generator` / 主题 XBF | 默认保留；只有证明官方 XAML 已覆盖同等语义后才调整 |

## 5. 回退策略

任一阶段未通过时：

- 保持手写文件不删，直到运行验证完成；
- 仅回退本次 XAML-first 探针涉及的项目项与调用点；
- 不动工作区其他既有修改；
- 把真实错误、产物路径和失败阶段写入 `BLOCKERS.md`，禁止用 try/catch 或静默回退掩盖加载失败。

## 6. 文档与提交纪律

每完成不超过 20 处文件改动就暂停并同步：

- `FILE-MAPPING.csv`：官方 XAML 仍为 `COPIED`；项目文件及 Hosting 代码按实际情况标为 `MODIFIED`；
- `ADAPTATION-LOG.md`：记录从手写入口改为官方 XAML 编译入口的原因、语义差异和验证结果；
- `BLOCKERS.md`：记录 Framework MSBuild、AppX 资源布局或运行时尚未解决的问题；
- `BASELINE.md`：继续使用冻结基线；官方上游漂移只登记，不在本计划中顺带迁移。

不得在 `main` 上直接执行 Git 操作，不 push。

## 7. 执行记录（2026-11-19）

### 已通过

- **P0 库编译**：用 `ClashUWP/Tools/UwpBridge` 调用 VS Framework MSBuild 构建 `Reactor.csproj`，exit=0。
  - 生成 `Hosting/ReactorApplication.g.cs`、`.g.i.cs`、`ReactorApplication.xbf`。
  - `ReactorApplication.g.i.cs:29` 真实含 `public void InitializeComponent()`。
- **P1 XBF 打包**：恢复官方 `_PackReactorApplicationXbf` 后 `Pack` exit=0。
  - nupkg 清单确认 `lib/net11.0-windows10.0.26100/Reactor/Hosting/ReactorApplication.xbf`（656 B）。
  - 最小应用输出也出现 `Reactor/Hosting/ReactorApplication.xbf`。
- **桥本身可用**：`uwp-bridge.exe` 由 `dotnet build -c Release` 编出，一次性 `-Build` 模式能正确调用 VS MSBuild 并返回完整日志。
- **P2 冷启动取证（有限通过）**：本次 `net11.0` Debug 产物已松散注册并冷启动成功；该结果证明当前启动路径可运行，不证明 `ReactorApplication.xbf`/生成 `InitializeComponent` 被执行。完整 P2 门槛第 2 项仍未满足，不能写成“根 XAML 加载通过”。
  - 注册前先 `Remove-AppxPackage` 卸载了指向 `Release/net10.0/publish`（11/17 旧版）的旧注册，再用 `Add-AppxPackage -Register` 注册本次布局 `bin/x64/Debug/net11.0-windows10.0.26100.0/win-x64/AppxManifest.xml`。
  - `InstallLocation` 确认指向本次 net11 Debug 布局；`IsDevelopmentMode=True`、`Status=Ok`。
  - 启动后进程 `UwpTemplateReactor` (PID 18588) 的 `Path` 为本次布局内 `UwpTemplateReactor.exe`，`ApplicationFrameHost` 窗口标题「UWP 模板」，`Responding=True`，最近 3 分钟无 `Application Error` / `W ER` / `.NET Runtime` 崩溃事件。
  - 本次布局内 `Reactor/Hosting/ReactorApplication.xbf`（02:17，656 B）与 `Reactor.dll`（02:18）均为新构建，确认运行的就是含官方 XBF 的版本。
  - 部署形态说明：采用项目自带 `run-UWPTemplate.Reactor.ps1` 同款松散注册（`Add-AppxPackage -Register`），这与 VS F5 部署是同一机制，不是标准 MSIX 签名安装；此前 MSIX 证书信任阻塞（B-026）因此绕过，但仅用于本机运行取证，不作为发布结论。

### 已修改文件

- `src/Reactor/Reactor.csproj`：恢复官方 XBF 打包目标与 `.xbf` 打包白名单。
- `src/Reactor/build/Reactor.XamlGen.targets`：修复生成 Page 的相对/绝对路径重复身份（`WMC1013`）。
- `samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj`：新增默认关闭的 `ReactorXamlFirstVerify=true` 局部开关，用于生成正式 MSIX；不作为全局属性传播。

### 未通过 / 阻塞

- `[ReactorXaml]` 生成的 Page 在 `MarkupCompilePass2` 报 `WMC9999`；已用 `ReactorDisableXamlGen=true` 隔离，应用本体才编译成功。详见 `BLOCKERS.md B-025`。
- 最小应用工程没有 `Deploy` 目标，`-Target Build,Deploy` → `MSB4057`；标准签名 MSIX 安装仍受证书信任阻塞（`0x800B0109`）。这两项只针对正式 MSIX 部署，不阻塞本机运行取证。

### 下一步

不得按旧计划删除手写回退/程序化资源引导，也不得在构造期重新调用 Page/Nested 生成的 `InitializeComponent`。真正 `ApplicationDefinition` 的 `App.xaml` basename 根加载及纯代码 consumer 已在隔离原型中通过；下一步解决官方源 XAML 到该 basename 的稳定 build alias、XBF/PRI/NuGet 输出路径与完整打包。以上生产链验证通过前，保留当前 dispatcher bootstrap。`[ReactorXaml]` 的 `B-025` 独立处理；正式发布（签名 MSIX）仍需受信任证书，另行解决。


## 2026-11-20 补充：App.xaml basename 根加载 probe

**运行机制已实测通过（仅隔离原型）：** 将 `Hosting/ReactorApplication.xaml` 的相同内容临时以物理 `App.xaml` 名称作为 Reactor 库唯一 `ApplicationDefinition` 编译；consumer 代码只有 `ReactorApp.Run<TextOnlyRoot>()`，无 consumer `App.xaml`、无自定义 Application 类或手写初始化器。生成的 `Reactor/App.xbf` 为 669 B；XAML 设置的 `RequestedTheme="Dark"` 在应用首个 DispatcherQueue 回调中读回为 `Dark`，LocalState 观测文件落盘，进程持续运行。源 `ReactorApplication.xaml` 的 SHA-256 前后相同，临时 `src/Reactor/App.xaml` 已清除。

**不能据此宣告产品完成：** 原始文件 `Hosting/ReactorApplication.xaml` 直接设 `Link/TargetPath=App.xaml`，clean 后仍报 `CS2001`（缺 `ReactorApplication.g.i.cs`）；预声明 `obj/App.xaml` 并在 XAML 编译前复制的临时 target，Framework XAML compiler 仍报 `WMC9999` 找不到该中间文件。物理 `App.xaml` 原型的完整 consumer Build 也在 MSIX recipe 阶段因 `MRMSupportLibrary.GetLocation` 空引用报 `APPX0002`；XAML/C# 产物与松散注册 runtime probe 可用，但正式包链未通过。

**下一步：** 在不改 consumer 根代码、不改官方源 XAML 内容的前提下，继续解决可重复的 MSBuild `App.xaml` alias 与库包/consumer PRI 资源路径；随后用干净 PackageReference consumer 检查 `XamlControlsResources`、metadata、控件创建和视觉。当前产品继续保留 C# dispatcher bootstrap；不把 Page/Nested `InitializeComponent` 接回构造函数，也不删除手写回退层。


## 2026-11-20 生产 App.xaml 根接入与两个消费者复核

本节更新并补充 §7、§8、此前“下一步解决 App.xaml alias/PRI”的结论；不改变 consumer 入口/根组件。

- `src/Reactor/App.xaml` 现为物理 `App.xaml`，内容与 `Hosting/ReactorApplication.xaml` 当前字节一致（SHA-256 `7C852E4317DFC452998F07F26F1297941BE3C1810256B726FA17ACB3A7027FFF`）；csproj 将其作为唯一 `ApplicationDefinition`，排除这两个文件的 Page 编译。官方命名源 XAML 未改。
- Framework MSBuild Reactor Debug/x64 构建通过，产生约 656 B 的 `Reactor/App.xbf`。`Reactor.targets` 将该资源复制到 PackageReference consumer output/publish 的 `Reactor/App.xbf`。模板和 Gallery 的 `makepri dump` 都可见 `Files/Reactor/App.xbf`。
- 模板包 `Microsoft.UI.Reactor.UwpTemplate` 与 Gallery GUID identity 均松散注册为 `Status=Ok`；两者 `ActivateApplication` 均返回 `0x00000000`。模板启动时见窗口「UWP 模板」且进程 `Responding=True`；Gallery 日志含 `MAIN`、`RUN_BEGIN`、`APP_CTOR type=App`、主题 XBF 资源统计；脚本在约 6.938 秒捕获可见「Reactor WinUI 2 Gallery」窗口。本轮匹配 Application 1000/1001 崩溃事件为 0。
- Gallery 后续 `Get-Process.Responding=False`，再后续窗口/进程轮询为空；无崩溃事件，退出/挂起原因未确定。启动日志出现 `Animate.State` attachable property 未找到的两项诊断。故这里只判定 **包注册、激活、窗口创建和资源路径存在**；持续响应、真实输入交互、完整 State/增量更新/卸载与视觉等价仍未验证。
- 模板/Gallery 的 consumer `Program.cs` 与 `App.cs` 相对 HEAD 均未改。普通 consumer Build 产物已生成，但两者 MSIX recipe 均在 `APPX0002` / `MRMSupportLibrary.GetLocation` 空引用处失败；松散注册是本机运行验证，不等同标准 MSIX 发布成功。`ReactorDisableXamlGen=true` 隔离已知 B-025；B-025 本身未解决。
- ReactorApp 在已编译主题资源加入前先检查根 `Application.Resources` 或 `MergedDictionaries` 中的 `XamlControlsResources`；有则复用，无则构造 `ControlsResourcesVersion.Version2` fallback。该代码避免重复合并，但本轮未直接向生产启动日志写出根 `Application.Resources` 的 runtime type；隔离 probe 的 `RequestedTheme=Dark` 是根 XAML 被平台物化的直接标记证据。Reactor 的主题覆盖 XBF `loaded=xbf` 是另一资源，不应误记为 `App.xbf` 的运行时读回。

**阶段状态**：App.xaml basename 根加载机制已有隔离直接读数；生产工程编译/分发链与双消费者松散部署现已接通并实际激活。完整 MSIX recipe、直接生产 Resources 对象读回、持续 Gallery 响应、控件交互/State 闭环和像素对照仍未通过或未验证；不进入 P3 删除 bootstrap，不更新冻结 `BASELINE.md`。
