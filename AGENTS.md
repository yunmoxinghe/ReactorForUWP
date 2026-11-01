# AGENTS.md — ReactorForUWP 迁移工作约束

任何在本仓库工作的 Agent，开工前必须先读完本文件和 `docs/Migration/` 四件套。

## 最高优先级约束

**官方代码优先，复制优先，最小修改优先。**
禁止因为 Agent 自己认为某种实现更合理而重写官方架构。

## 核心迁移策略

**批量复制 → 整体编译 → 集中修复 → 平台适配 → 功能验证**

官方仓库 `microsoft/microsoft-ui-reactor` 是实现的唯一基准。迁移目标是让官方代码在 UWP 环境中工作，而不是重新实现一套相似的框架。任何时候都不能因为局部问题而重新设计整体架构。禁止边复制、边重写、边重新设计。

## 阶段定义与禁令

### 阶段 1：批量复制（当前阶段）

- 按官方目录结构复制范围内全部文件，保留文件名、类名、命名空间、目录层级、注释、XML 文档、条件编译。
- **本阶段不要求编译通过。**
- 禁止：重写任何官方类；重新设计 Reconciler；合并或拆分官方文件；修改官方算法；为消除编译错误删代码；提前设计 UWP 兼容抽象；因某个依赖暂时不可用而放弃整个文件。

### 阶段 2：整体编译与集中修复

按序处理：① NuGet 依赖 → ② TargetFramework/SDK → ③ 命名空间与类型冲突 → ④ WinUI 3 与 WinUI 2 API 差异 → ⑤ UWP 不支持的 WinAppSDK API → ⑥ CsWinRT 投影与 COM 接口 → ⑦ Native AOT。
一律采用最小修改。官方 API 无法直接使用时：先查明实际用途 → 找 UWP 对应能力 → 最小范围替换 → 没有对应实现则登记 BLOCKED。**不得直接删除调用或重写调用方业务逻辑。**

### 阶段 3：平台适配

UWP 生命周期、Dispatcher、XAML 控件与依赖属性、WinRT/COM 接口、UWP 不支持的桌面 API。

### 阶段 4：功能验证

Component → Element Tree → WinUI 2 控件创建 → 用户交互 → State 更新 → 增量更新 → 卸载与资源清理。AOT 验证放在基础运行闭环之后。未验证的内容不得标记为完成。

## 修改边界（每次修改官方代码时必须）

1. 保留官方原始版本（git 历史 + FILE-MAPPING.csv 中的 OriginalHash）。
2. 说明修改原因。
3. 说明原实现与新实现的区别。
4. 说明修改是否改变官方行为语义。
5. 更新 FILE-MAPPING.csv（Status: COPIED → MODIFIED）。
6. 更新 ADAPTATION-LOG.md。

禁止为了修复单个问题而重构其他模块。禁止在没有证据的情况下推断某段官方实现可以简化。

## 持久化迁移状态（状态只认文件，不认对话记忆）

必须维护的四份文件：

- `docs/Migration/BASELINE.md` — 官方仓库 URL、commit、版本、复制范围
- `docs/Migration/FILE-MAPPING.csv` — 官方文件与本地文件一一对应
- `docs/Migration/ADAPTATION-LOG.md` — 每次修改的原因和内容
- `docs/Migration/BLOCKERS.md` — 暂时无法适配的问题

FILE-MAPPING.csv 字段：`OfficialPath,LocalPath,Status,OriginalHash,AdaptationReason`
Status 取值：`COPIED`（原样复制）/ `MODIFIED`（已适配）/ `BLOCKED`（存在阻塞）/ `EXCLUDED`（明确排除）/ `UNVERIFIED`（尚未验证）。

## 执行约束

每次开始任务：

1. 读取本文件。
2. 读取 BASELINE.md 和 FILE-MAPPING.csv。
3. 检查 git status。
4. 确认官方基线 commit 没有漂移（命令见 BASELINE.md）。
5. 从当前迁移阶段继续，不提前开启未授权的后续工作项。

每次结束任务：

1. 更新迁移文档。
2. 记录实际修改的文件。
3. 记录编译和测试结果。
4. 记录未解决问题。

不得直接在 main 分支执行 Git 操作，除非得到明确授权。不得 push，除非得到明确授权。

## 工程纪律

- **分批落盘**：每完成不超过 20 处文件改动就立即提交并同步台账，避免中断后重复工作。
- **诚实读数**：观测结果如实记录，不得为优化指标放宽判据或隐瞒风险；禁止用 try/catch、注释代码、删除代码等方式掩盖真实问题。
- **范围纪律**：如果当前代码与映射表不一致，先调查差异，不要直接覆盖。
