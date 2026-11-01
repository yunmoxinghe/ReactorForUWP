# ADAPTATION-LOG — 适配修改日志

> 每次修改官方代码（含布局调整）必须在此登记。字段：日期 / 文件或编号 / 原因 / 原实现 → 新实现 / 语义是否变化。
> 阶段 1 原则上是纯复制，本表应只有布局类条目；出现第二种类型的条目说明越界了。

| 日期 | 对象 | 类型 | 原因 | 原 → 新 | 语义变化 |
|---|---|---|---|---|---|
| 2026-11-01 | D-001（见 BASELINE） | 布局 | 避免覆盖本仓根部 UWP 用 `Directory.Build.targets` | 上游根部 5 个构建文件 → `src/` 下同内容文件 | 无（内容逐字节相同，仅作用域收窄到 src 子树） |
| 2026-11-01 | D-002（见 BASELINE） | 布局 | 许可合规 + 避免与本仓 LICENSE 混淆 | `LICENSE`/`ThirdPartyNoticeText.txt` → `src/*.microsoft-ui-reactor.txt` | 无 |
