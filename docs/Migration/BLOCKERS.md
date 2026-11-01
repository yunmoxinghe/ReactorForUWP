# BLOCKERS — 暂时无法适配的问题

> 登记规则：先查明官方 API 实际用途、确认 UWP 无对应能力、尝试最小替换失败后，才允许登记 BLOCKED。
> 每条必须写清：官方用法、阻塞点、已尝试方案、后续解锁条件。

| 编号 | 文件/位置 | 官方用法 | 阻塞点 | 已尝试 | 解锁条件 |
|---|---|---|---|---|---|
| B-001 | `src/Reactor/Reactor.csproj`（原 `Microsoft.Windows.SDK.BuildTools.MSIX` 引用） | 官方注释：给消费者兜底的 MSIX 打包工具链版本下限（修 WinAppSDK#6795/#6394 的 PRI 展开与 .pri 丢失问题） | 该包是 WinAppSDK 打包管线组件，UWP（AppX/.NET 9+ UWP 工具链）无对应物 | 阶段2① 最小处理：整体移除引用并在 csproj 就地保留官方注释原文 | 阶段 3 评估 UWP 侧 PRI/资源打包链路后确认是否需要替代物；若确认无需求，改为正式关闭 |

## 历史参考

- `docs/parity/migration-blockers.md`：旧策略（示例探针驱动）下的卡点台账，354 个卡点的分桶结论仍有效，阶段 2/3 处理 WinUI 3→2 API 差异时应优先对照。
- `tools/migration/out-of-scope.md`：Charting 子系统在旧策略下登记为范围外；新策略已把 `Reactor.Advanced` 整体纳入复制范围，该登记在新基线下的口径待阶段 2 复核。
