# Reactor.Uwp 0.1.0-alpha.14

**主题：真缺口队列收窄（real 129→27）+ Flex 调用点语法层落地。**

这一版把迁移探针（`tools/migration/run_probe.sh --full`）的排期队列往下砍了一大截：
官方示例里"编不出来"的真缺口从 alpha.13 的 **129 点 / 43 名** 收到 **27 点 / 22 名**。
补的基本是"名字对不上"那一族——数据枚举、命令载体、样式修饰符、元素占位记录、命名空间占位——
让官方调用点能原样编得过。收尾把 Flex 这一支的**调用点语法层**（`.Flex` 修饰符 + `FlexAttached` +
`Flex` 工厂）按我们自己的附着属性链补齐（任务 #16）。

探针口径全程未变（`tools/migration/` 在 `v0.1.0-alpha.13..HEAD` 区间零改动，已核），
所以 129→27 是同口径可比数，不是跨口径减法。

---

## 1. 真缺口队列收窄（24 笔提交的主线）

alpha.13 时 real 桶 **129 点 / 43 名**；本轮按调用点频次从高到低逐块补：

- **文本样式工厂**（11 个：Body / BodyLarge / BodyStrong / Caption / Display / Heading /
  SubHeading / Subtitle / Title / TitleLarge 等）——对齐官方 `Factories.TextStyles`。
- **PropertyGrid 属性注解特性**（7 个：PropertyCategory / Description / DisplayName / Hidden /
  Order / ReadOnly + ReactorSourceTransparent）。
  **【发布后补披露，2026-10-18】这一条是假闭环，上面那句"队列收窄"对它不成立。**
  `dfb1364` 只写了七个特性**声明**（`Core/PropertyAttributes.cs`，55 行），提交说明里当时就写了
  "UWP 侧没有 PropertyGrid 消费方，补声明让调用点能编过……运行时不生效"。
  现读复核三条都成立：我们库里 `GetCustomAttribute` **一处都没有**；七条特性除自身声明文件外零引用；
  官方唯一那份消费方在 `src/Reactor/Controls/PropertyGrid/ReflectionTypeMetadataProvider.cs:243,267-271`
  （宿主是 PropertyGrid / DataGrid 列工厂，我们整族没搬）。
  于是探针 real 桶里那 40 个调用点是因为**编得过**才消失的，不是因为有了行为。
  **用法上请把这七条特性当成"只有形状的占位"**：写上去不报错，也确实不会被任何东西读到。
  账与修法记在 `docs/official-parity.md` §C5（首条）与 `docs/parity/api-gap.md` §15.3 的追加块。
- **命令族**：`Command` / `Command<T>` record + `IReactorKeyed` + `StandardCommand` 静态类
  （22 个常用工厂方法），随后把 `Command.Icon` / `Accelerator` 改用真实类型
  `IconData` / `KeyboardAcceleratorData`，并补 `StandardCommand.SelectAll`（Action / Func&lt;Task&gt; 两重载）。
- **窗口/标题栏/宽高比/动画 4 族纯数据枚举**（WindowSizeToContent 等）。
- **`Observable<T>` INPC 载体 + `UseObservable` / `UseCommand` 钩子**。
- **数据分页 `Page<TItem, TCursor>`**：曾按探针 arity-strip 假阳性补了一个 `Microsoft.UI.Reactor.Page`，
  与官方真身 `Microsoft.UI.Reactor.Core.Page`（`InfiniteResource.cs:36`，本来就在）撞 `CS0104` 二义，
  已删（`07a82cb`）。**这不是缺口**，见 official-parity.md §C5。
- **元素/工厂占位记录**：`ScrollViewElement` + `ScrollView` 工厂（返回真类型而非占位）、
  `Card` 命名样式工厂、`TitleBarElement` + `Factories.TitleBar`、`FormFieldElement` +
  `ShowWhen` + `FormField` DSL、`TreeViewNodeData`、`Hosting` / `Animation` / `Interop` / `Elements` 占位命名空间。
- **TextBox 选区全链**：`OnSelectionChanged` / `SelectionStart` / `SelectionLength`（#31）。
- **样式修饰符 `CornerRadius` + 主题令牌描边（ThemeRef 活引用）**（#29）。

队列读数的中间落点（同为 `--full` 分组口径）：
`9000af8` 77/46 → `3dc9a3b` 69/44 → 本批概念拆分提交后 `3c26d15` 30/24。

---

## 2. Flex 调用点语法层（任务 #16）

**官方的形状**：`.Flex()` 是挂在元素上的 fluent 修饰符，官方 `FlexExtensions.Flex<T>`
（`reactor.api.txt:595`）有 11 个具名参数 + 4 条校验；`FlexAttached`（api.txt:2527）
是承载记录；`Flex(params)` / `Flex(FlexDirection, params)` 是工厂（`Dsl.cs:651/662`）。
官方用通用 `Element.SetAttached(new FlexAttached(...))` 存附着属性。

**我们落地的层（调用点语法）**：
- `FlexExtensions.Flex<T>(this T el, grow, shrink, basis, minWidth, minHeight, alignSelf,
  position, left, top, right, bottom)`——11 个参数名/默认值/4 条校验逐字对齐官方，
  `ArgumentNullException` 与校验文案都照抄。
- `FlexAttached` record：`Shrink` 默认 1、`Position` 默认 `Relative`，与官方一致。
- 值存进 `ElementModifiers.Flex` 槽（`Core/Element.cs` 加了字段 + `Merge` 里
  `Flex = other.Flex ?? Flex`，后写覆盖前写的官方语义）。走我们自己的手写附着链
  （参照 GridAttached/GridExtensions 先例），不用通用的 `SetAttached`。
- `Factories.Flex(params)` / `Flex(FlexDirection, params)` 两个重载。

**代价如实记账 —— 只落了语法层，没落行为层**：
`FlexElement` 仍是惰性数据记录，`.Flex()` 的值目前**没有消费者**。真正的布局计算在官方
978 行平台文件 `FlexPanel.cs`（Yoga 驱动 Measure/Arrange），那是任务 **#15**，还没搬、真机未验。
所以这一版能编过、能存值，但**不谎称 flex 布局已生效**。
`FlexShapeTests` 也刻意只断言调用形状与存储链，**不断言任何布局接线**。

---

## 3. 状态数字（本轮实测）

- 框架编译：`dotnet build Reactor.uwp/Reactor.uwp.csproj -c Debug` → **0 警告 0 错误**。
- 全量控制台测试：**1762 项通过 / 0 失败**（alpha.13 基线 1754，Flex #16 的 `FlexShapeTests` +8）。
- 迁移探针（`--full`，34 组分组编译，口径同 alpha.13）：
  - 语料 354 文件，零错误 **212**，搬得动（零错误 + 只卡形状码）**216**。
  - 去重错误 561 条 / 独立卡点 532；声明级 507 / body 级 45（136 个文件自身仍带声明级错误 ⇒ body 层是下界）。
  - 分桶：writestyle 176/43 ｜ otherpkg 219/19 ｜ external 68/47 ｜ **real 27/22**。

---

## 4. 仍未闭环（如实）

1. **真机没验。** 打包示例禁止原地 CLI 构建；TextBox 选区、CornerRadius/ThemeRef 描边、
   Flex 语法链的观感，只有用户在 VS 里 Ctrl+Shift+B 跑真机能取证。
2. **FlexPanel.cs（#15）还没搬。** 978 行平台文件，要逐条核对 UWP 适配；落地前 `.Flex()` 是"能写不生效"。
3. **real 桶还剩 27 点 / 22 名**：主要是 `RichTextParagraph` 家族（架构分歧，见 §C5）、
   `Reconciler`/`WindowSpec`/`Animations`、`UseWindow*`/`UseReducedMotion` 钩子族、
   `*.WithContextFlyout`/`*.WithNavigation` fluent 族等。排期队列见 `docs/parity/migration-blockers.md`。
4. **API 形状差仍只有名字级分诊。** 编译器终审那条路依赖 `probe_types.py`，本机无可用 Python。
5. **nuget.org 上可装的最新仍是 alpha.9。** 打 tag 才触发 CI 打包推送；本轮要打到 `v0.1.0-alpha.14`。
