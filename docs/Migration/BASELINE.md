# BASELINE — 迁移基线

> 每次开工先核对本文件。上游 commit 漂移 = 停下报告，不得继续。

## 冻结信息

| 项 | 值 |
|---|---|
| 上游仓库 | https://github.com/microsoft/microsoft-ui-reactor |
| 冻结 commit | `68892293142959bb51a36cdd497ed6d28f08c08d` |
| commit 日期/标题 | 2026-11-13，"deps: Bump Microsoft.Testing.Extensions.HangDump from 2.5.2 to 2.5.3 (#1522)" |
| 上一基线 | `74791562c11792f7c0e2dd875f1e82b94d70b397`（2026-10-30）；2026-11-17 合并 59 个 commit 后前滚，详见 ADAPTATION-LOG |
| 本地克隆 | `C:\Users\gold\source\repos\参考仓库\microsoft-ui-reactor`（**只读**，禁止在其中改动） |
| 冻结日期 | 2026-11-01 |
| 漂移检查命令 | `git -C 'C:\Users\gold\source\repos\参考仓库\microsoft-ui-reactor' ls-remote origin refs/heads/main` 必须等于上面 commit（本地克隆工作树仍停在 74791562，仅作只读参考，不作为基线判据） |

## 阶段 1 复制范围（9 个项目，607 个项目文件 + 8 个根部文件 = 615 个文件）

| 项目 | TFM | 文件数 | 纳入理由 |
|---|---|---|---|
| Reactor | net10.0-windows10.0.22621.0 | 343 | 框架核心 |
| Reactor.Advanced | net10.0-windows10.0.22621.0 | 141 | 框架本体（依赖 Reactor） |
| Reactor.Wrappers.Abstractions | net10.0 | 2 | Reactor 直接引用 |
| Reactor.Wrappers.Generator | netstandard2.0 | 13 | Reactor 直接引用（源码生成器） |
| Reactor.SourceMap.Generator | netstandard2.0 | 5 | Reactor 直接引用 |
| Reactor.Localization.Generator | netstandard2.0 | 3 | Reactor 直接引用 |
| Reactor.Analyzers | netstandard2.0 | 91 | Reactor 直接引用 |
| Reactor.Analyzers.Internal | netstandard2.0 | 4 | Reactor 直接引用 |
| Reactor.Compile.Analyzer | netstandard2.0 | 5 | 编译期分析器，框架构建闭包 |

## 明确排除（EXCLUDED）

| 项目 | 原因 |
|---|---|
| Reactor.Cli | 命令行工具，非框架 |
| Reactor.Devtools | 调试工具，非框架（依赖 Reactor + Advanced，后续需要再评） |
| Reactor.Interop.WinForms | WinForms 桌面互操作，与 UWP 无关 |
| vs-reactor / vscode-reactor | IDE 扩展 |
| tests/ 全目录 | 阶段 4 验证时再评估 |
| samples/ 全目录 | 本仓已有 samples 体系；官方 samples 作为探针语料已有专门流程 |

## 布局偏差登记

| 编号 | 上游位置 | 本仓位置 | 原因 |
|---|---|---|---|
| D-001 | 根部 `Directory.Build.props`、`Directory.Build.targets`、`Directory.Packages.props`、`nuget.config`、`global.json` | `src/` 下 | 本仓根部已有 UWP 用 `Directory.Build.targets`，放根部会冲突；放 `src/` 可限定作用域 |
| D-002 | 根部 `LICENSE`、`ThirdPartyNoticeText.txt` | `src/LICENSE.microsoft-ui-reactor.txt`、`src/ThirdPartyNotices.microsoft-ui-reactor.txt` | 许可合规保留，改名避免与本仓根部 LICENSE 混淆 |
| D-003 | 根部 `local-nupkgs/.gitignore` | `src/local-nupkgs/.gitignore` | `nuget.config` 引用的本地包源目录必须存在，否则 restore 报 NU1301；阶段 1 漏复制，阶段 2 restore 时补齐（内容逐字节相同） |

## TFM 现实（阶段 2/3 的工作内容，阶段 1 不处理）

上游核心 TFM 为 `net10.0-windows10.0.22621.0`（WinUI 3 / WinAppSDK 世界）；本仓目标是 UWP（WinUI 2）。两者差距按 AGENTS.md 阶段 2 顺序集中处理，**不在复制阶段逐文件解决**。

## 备注

- 上游根部自带 `AGENTS.md` / `SKILL.md`（上游自己的 Agent 指引）。阅读上游源码时可参考，但**不复制进本仓**，避免与本仓 `AGENTS.md` 混淆。
- 上游为 Microsoft 项目，复制源码须保留其 LICENSE（已按 D-002 落地）。
