# ADAPTATION-LOG — 适配修改日志

> 每次修改官方代码（含布局调整）必须在此登记。字段：日期 / 文件或编号 / 原因 / 原实现 → 新实现 / 语义是否变化。
> 阶段 1 原则上是纯复制，本表应只有布局类条目；出现第二种类型的条目说明越界了。

| 日期 | 对象 | 类型 | 原因 | 原 → 新 | 语义变化 |
|---|---|---|---|---|---|
| 2026-11-01 | D-001（见 BASELINE） | 布局 | 避免覆盖本仓根部 UWP 用 `Directory.Build.targets` | 上游根部 5 个构建文件 → `src/` 下同内容文件 | 无（内容逐字节相同，仅作用域收窄到 src 子树） |
| 2026-11-01 | D-002（见 BASELINE） | 布局 | 许可合规 + 避免与本仓 LICENSE 混淆 | `LICENSE`/`ThirdPartyNoticeText.txt` → `src/*.microsoft-ui-reactor.txt` | 无 |
| 2026-11-02 | D-003（见 BASELINE） | 布局/补复制 | 阶段 2 `dotnet restore` 报 NU1301：`nuget.config` 引用的本地源 `local-nupkgs` 不存在（阶段 1 复制清单漏了该目录） | 上游 `local-nupkgs/.gitignore` → `src/local-nupkgs/.gitignore`（逐字节相同，SHA256 `c4ec477b…`） | 无 |
| 2026-11-02 | `src/Reactor/Reactor.csproj` | 阶段2② TFM/SDK + ① 依赖 | 生成 UWP 错误清单的前置：WinUI3/WinAppSDK 形态在 UWP 不可用；用户拍板走"现代 .NET 系列"，对齐本仓 `Reactor.uwp` 已验证形态 | TFM `net10.0-windows10.0.22621.0`→`net10.0-windows10.0.26100.0`；`UseWinUI`→`UseUwp`；MinVersion 17763→19041；删 `SupportedOSPlatformVersion`；删 `Microsoft.Windows.SDK.BuildTools.MSIX` 引用（官方注释原文已就地保留，登记 B-001）；新增 `Microsoft.UI.Xaml`（2.8.7，经 nuget.org 核实最新稳定） | 编译目标平台变化（预期内）；包内容/业务逻辑未动 |
| 2026-11-02 | `src/Reactor.Advanced/Reactor.Advanced.csproj` | 阶段2② TFM/SDK + ① 依赖 | 同上 | TFM/UseUwp/MinVersion 同上；删 `WindowsPackageType=None`（WinAppSDK 打包属性）与 `SupportedOSPlatformVersion`；`Microsoft.Graphics.Win2D` 1.4.0→`Win2D.uwp`（1.28.3，经 nuget.org 核实最新稳定，提供 net8.0-windows10.0.19041.0 资产） | 编译目标平台变化（预期内） |
| 2026-11-02 | `src/Directory.Packages.props` | 阶段2① 依赖 | 上两条新增的包需要 CPM 版本钉版 | 追加 `Microsoft.UI.Xaml` 2.8.7、`Win2D.uwp` 1.28.3 两条 `PackageVersion`；原有 WinAppSDK/Win2D 钉版保留未动 | 无（纯新增） |
| 2026-11-02 | `src/Reactor/Reactor.csproj`（探针B） | 阶段2④ 命名空间桥接探针 | 用户拍板"先探针再定"：验证纯全局 using 的错误削减量 | csproj 追加 18 条全局 `Using Include="Windows.UI.Xaml.*"`（清单对齐本仓 Reactor.uwp）；不改任何 .cs | 无（仅编译解析范围变化）。效果：2247→959 |
| 2026-11-02 | `src/Reactor/Core/Element.cs`、`src/Reactor/Core/Reconciler.cs`（探针A） | 阶段2④ 命名空间桥接探针 | 同上：验证源码改名路线的削减量 | 两文件内 `Microsoft.UI.Xaml`→`Windows.UI.Xaml`、`Microsoft.UI.Text`→`Windows.UI.Text`（正则整体替换，含 using 指令与 `global::` 限定；`Microsoft.UI.Reactor.*` 不受影响） | 命名空间指向变化（探针目的即此）；已知误伤：WinUI 2 控件被改到不存在的命名空间，需例外清单（见 PHASE2-ERROR-LIST 探针节）。效果：两文件 804→165 |
| 2026-11-02 | `src/Reactor` + `src/Reactor.Advanced` 共 178 个 .cs（探针两文件之外的全量） | 阶段2④ WinUI3→2 命名空间改名（全量） | 探针 A/B 已证明显式 `using Microsoft.UI.Xaml.*` 是热点文件错误大头，只有源码改名能消；用户拍板"都接 WinUI 2 / 或者抄 WinUI 3" | 5 条纯字符串机械替换：`Microsoft.UI.Xaml`→`Windows.UI.Xaml`、`Microsoft.UI.Text`→`Windows.UI.Text`、`Microsoft.UI.Composition`→`Windows.UI.Composition`、`Microsoft.UI.ColorHelper`→`Windows.UI.ColorHelper`、`Microsoft.UI.Colors`→`Windows.UI.Colors`（共 890 处命中；均不匹配 `Microsoft.UI.Reactor`，自身命名空间不受影响）。**刻意不动** `Microsoft.UI.Dispatching/Input/Windowing/WindowId/Win32`（UWP 无 1:1 对应，留待逐点处理）。已知误伤：WinUI 2 控件（NumberBox/TeachingTip 等）被改到不存在的 `Windows.UI.Xaml.Controls` 类型，下一轮按 `mux-2.8.7-types.txt` 例外清单用 `MuxControls` 别名回指 | 命名空间指向变化（预期内）；业务逻辑零改动。分 9 批提交（每批 ≤20 文件），逐批同步 FILE-MAPPING |

## 执行备注

- 2026-11-01 阶段 1 复制：提交历史中存在**两个「批次1/31」**（`cabcff0`、`b5956a2`）。原因是复制脚本首版在提交循环里误用 `$it`（应为 `$_`），导致批次清单除 CSV 外全为空路径，`cabcff0` 只落入了 CSV + 1 个文件；修复后重跑产生后续全部批次。期间终端回显与实际 git 状态一度不一致（回显称"无变化"、实际已提交），**最终判定一律以 `git log` / `git ls-files` 为准**。最终态经三方核对（上游 hash / 本地 hash / CSV 登记 hash）：614/614 逐字节一致。
