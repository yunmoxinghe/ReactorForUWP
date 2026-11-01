# ADAPTATION-LOG — 适配修改日志

> 每次修改官方代码（含布局调整）必须在此登记。字段：日期 / 文件或编号 / 原因 / 原实现 → 新实现 / 语义是否变化。
> 阶段 1 原则上是纯复制，本表应只有布局类条目；出现第二种类型的条目说明越界了。

| 日期 | 对象 | 类型 | 原因 | 原 → 新 | 语义变化 |
|---|---|---|---|---|---|
| 2026-11-01 | D-001（见 BASELINE） | 布局 | 避免覆盖本仓根部 UWP 用 `Directory.Build.targets` | 上游根部 5 个构建文件 → `src/` 下同内容文件 | 无（内容逐字节相同，仅作用域收窄到 src 子树） |
| 2026-11-01 | D-002（见 BASELINE） | 布局 | 许可合规 + 避免与本仓 LICENSE 混淆 | `LICENSE`/`ThirdPartyNoticeText.txt` → `src/*.microsoft-ui-reactor.txt` | 无 |
| 2026-11-02 | D-003（见 BASELINE） | 布局/补复制 | 阶段 2 `dotnet restore` 报 NU1301：`nuget.config` 引用的本地源 `local-nupkgs` 不存在（阶段 1 复制清单漏了该目录） | 上游 `local-nupkgs/.gitignore` → `src/local-nupkgs/.gitignore`（逐字节相同，SHA256 `c4ec477b…`） | 无 |

## 执行备注

- 2026-11-01 阶段 1 复制：提交历史中存在**两个「批次1/31」**（`cabcff0`、`b5956a2`）。原因是复制脚本首版在提交循环里误用 `$it`（应为 `$_`），导致批次清单除 CSV 外全为空路径，`cabcff0` 只落入了 CSV + 1 个文件；修复后重跑产生后续全部批次。期间终端回显与实际 git 状态一度不一致（回显称"无变化"、实际已提交），**最终判定一律以 `git log` / `git ls-files` 为准**。最终态经三方核对（上游 hash / 本地 hash / CSV 登记 hash）：614/614 逐字节一致。
