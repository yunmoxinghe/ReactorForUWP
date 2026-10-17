# Reactor.Uwp 0.1.0-alpha.13

**主题：基础控件调用形状对齐 + Yoga 引擎落地。**

这一版把第八把尺子（`sig_gap.sh --type`）里"callable as-is"那族里能补的全补了：
SettingsCard 的 `isClickEnabled` 自动推导、BitmapIcon/ImageIcon 的 Uri 重载、
ListBox 的 string[] 重载、Expander 的受控展开。同时把第四批 Yoga 引擎（10 个文件、4,471 行）搬进来，
并让官方 26 份 YogaGenerated 测试在无头面跑起来当行为预言。

包内符号差：新增 **5 个公开 API**（`ExpanderElement.OnIsExpandedChanged`、
`FlexPanel`/`YogaNode`/`YogaConfig` 等引擎类），其余为内部实现与测试。

---

## 1. SettingsCard：`isClickEnabled` 自动推导

**官方的形状**：官方没有库层的 SettingsCard 工厂——它是生成器从 Toolkit 控件的依赖属性直接包出来的，
`isClickEnabled` 保持控件自己的默认 `false`。所以官方示例里两个是一起写的：

```csharp
SettingsCard(header: "About", description: …, isClickEnabled: true, onClick: () => setClicks(clicks + 1))
```

在官方那一侧，只写 `onClick` 不写 `isClickEnabled: true`，卡片点了没反应——不是 bug，是"直包装"的定义。

**我们的偏离**：`SettingsCardElement.IsClickEnabled` 是 `bool?`，`null`（默认）时由 `OnClick` 推：
给了点击回调就算要点（`Internal/Handlers.Template.cs` 的 `ResolveClickEnabled`，挂载与更新两条路共用同一个出处）。

**为什么值得偏离**：Toolkit 的 `IsClickEnabled=false` 让这张卡片在 UIA 里退化成不可交互的分组——
这不是理论，`UwpApp/LabPages.cs:602-606` 那段取证注释就是踩过之后写下的。
"能点、但辅助技术看不见它是个按钮"比"多写一个参数"严重。

**代价，必须如实记账**：从我们这里往官方方向迁移调用点，
`SettingsCard(header: "About", onClick: f)` **两边都编得过，到官方那一侧静默失灵**。
这是本条偏离唯一的、也是真实的代价。反向（官方→我们）没有这个问题，
我们收 `isClickEnabled` 这个具名参数（本批补的，参数名与默认值都按官方示例对齐）。
显式写 `isClickEnabled: false` 可以逐点取消这层推导。

详见 `docs/official-parity.md` §B5。

---

## 2. BitmapIcon / ImageIcon：Uri 重载

**缺口**：官方有 `BitmapIcon(Uri)` / `ImageIcon(Uri)` 两个工厂，我们没有。
语料里大量 `BitmapIconSource(uriString)` 这种写法在我们的库里要写成 `BitmapIcon(new Uri(...))`，
多一层构造。

**补法**：在 `Factories.Template.cs` 里各加一个重载：

```csharp
public static MuxControls.BitmapIcon BitmapIcon(string uri)
    => new MuxControls.BitmapIcon { UriSource = new Uri(uri) };

public static MuxControls.ImageIcon ImageIcon(string uri)
    => new MuxControls.ImageIcon { Source = new BitmapImage(new Uri(uri)) };
```

**验证**：`CallShapeTests` 里两条 sentinels（`BitmapIcon("ms-appx:///...")` /
`ImageIcon("ms-appx:///...")`）各自有 Wiring + Mutation 两层自证。

---

## 3. ListBox：string[] 重载

**缺口**：官方有 `ListBox(params string[] items)`，我们没有。语料里 `ListBox("A", "B", "C")` 这种写法
在我们的库里要写成 `ListBox(items: new[] { "A", "B", "C" })`。

**补法**：在 `Factories.Template.cs` 里加一个重载：

```csharp
public static Windows.UI.Xaml.Controls.ListBox ListBox(params string[] items)
{
    var lb = new Windows.UI.Xaml.Controls.ListBox();
    foreach (var item in items) lb.Items.Add(item);
    return lb;
}
```

**验证**：`CallShapeTests` sentinel + 变异自证（把 `params` 去掉，编译报错被捕获）。

---

## 4. Expander：受控展开 + 回执通道改用 DP 监视

**官方的形状**：WinUI 3 的 Expander 有 `Expanding` / `Expanded` / `Collapsed` 三个事件，
`isExpanded` 是 `Optional<bool>`（`Unset` = 永不写）。

**我们的偏离**（三层）：

| 层 | 官方 | 我们 | 原因 |
|---|---|---|---|
| 回执通道 | `Expanding` / `Collapsed` 事件 | `RegisterPropertyChangedCallback(IsExpandedProperty)` | WinUI 2 的事件在框架写的时候发不发，本地无源码可验；DP 监视是 DependencyObject 语义保证的 |
| 受控开关 | `isExpanded == Optional<bool>.Unset` | `OnIsExpandedChanged != null`（回调存在性） | 我们没有 `Optional<T>`，用回调存在性当闸门；文档化了 footgun：给了回调但不绑 `isExpanded` 会导致卡片秒关 |
| 参数位置 | 第 4 位（`headerIcon` 之前） | 第 5 位（`headerIcon` 之后） | 避免破坏已有的 positional calls；named migration 无损 |

**实现细节**：

- `ExpanderElement.OnIsExpandedChanged { get; init; }`（`Elements.Template.cs`）
- `ExpanderHandler` 完整重写（`Handlers.Template.cs`）：
  - `WeakTable<MuxControls.Expander, Action<bool>?> Callbacks` 存回调
  - `WeakTable<MuxControls.Expander, long> WatchTokens` 存 DP 监视 token
  - Mount：注册 DP watch，设初始值
  - Update：受控路径用官方判据 `control.IsExpanded != newElement.IsExpanded`；defaultValue 路径只在声明值变时才写
  - Unmount：注销 DP watch，清表
- `EchoContractTests` 扩展 IsExpanded 通道正则，把 `RegisterPropertyChangedCallback` 加进去；
  把 IsExpanded 从 `UncontrolledByDesign` 移到 `EchoProne`

**验证**：
- `CallShapeTests` sentinel：`Expander(..., onIsExpandedChanged: v => ...)` + 变异自证（删掉参数名，编译报错被捕获）
- 1754 项测试全绿，其中 635 项是官方 Yoga 测试当外部行为预言

详见 `docs/official-parity.md` §B6。

---

## 5. Yoga 引擎落地（第四批，4,471 行）

**搬了什么**：官方 `src/Reactor.Yoga/` 下 10 个纯 BCL 文件（`YogaNode` / `YogaConfig` /
`YogaValue` / `FlexDirection` / `Justify` / `Align` / `Wrap` / `PositionType` / `Dimension` / `Edge`），
共 4,471 行，零平台依赖。

**行为预言**：把官方 26 份 `YogaGenerated` 测试（`tests/Reactor.Tests/YogaGenerated/*.cs`，
678 个 `[Fact]`）搬进无头面，靠 `XunitShim.cs` + 反射 runner + `OfficialCorpusUsings.cs` 跑起来。
官方文件一个字没改，期望值不经我们手。

**读数**：632 执行 + 46 随官方 Skip，全部通过。

**缺的只剩**：`FlexPanel.cs`（978 行平台文件，要逐条核对 UWP 适配）和 `.Flex()` 修饰符链。
这两条留到下一批。

详见 `docs/parity/api-gap.md` §15 与 `docs/official-parity.md` §A9。

---

## 6. 探针口径修正（坑 7 / 9 修复后重算）

**背景**：第三批之后发现两个静默出错坑（[[project-probe-and-assert-traps]] 坑 7 / 9）：
- 坑 7：一个声明级未解析名字会吞掉整批方法体的绑定 → 旧分母 329 虚高
- 坑 9：分桶判据里成员名要按诊断码型设闸门 → 旧读数把类型名和成员名并成一套集合

**修法**：
- 按官方 sample 项目分组编译（34 组，每组一次，入口文件按 CS8802 每组各留一个）
- 成员名只在确实由成员级诊断（CS0103 / CS1061 / CS0117 / CS1501）报出来时才用

**新读数**（2026-10-17，第四批 Yoga 之后）：
- 语料 354 个文件、零错误 **207**（只卡形状码 +3 ⇒ 搬得动 **210**，59%）
- 去重错误 679 / 独立卡点 607
- 声明级 622 / body 级 51（另有 144 个文件自己的方法体仍读不到 ⇒ body 层是**下界**）
- 真缺口 real **129 点 / 43 名**

旧的 329/178/115 点 19 名那组读数属于"一次编译"口径，**不能跨口径比大小**。

详见 `docs/parity/api-gap.md` §12–§15 与 `docs/official-parity.md` §A6–§A9。

---

## 7. 状态数字（本轮实测）

- 框架编译：`dotnet build Reactor.uwp/Reactor.uwp.csproj -c Debug` → **0 警告 0 错误**。
- 全量控制台测试：**1754 项通过 / 0 失败**（alpha.12 基线 773，Yoga 测试 +981）。
- CONTROLLED-SITES marker：28 → **29**（新增 Expander）。
- sig_gap type 类：189 / 142 signatures，**51 callable as-is**（稳定）。

---

## 8. 仍未闭环（如实）

1. **真机没验。** SettingsCard 的 `isClickEnabled` 推导、Expander 的受控展开、NavigationView 的选中态联动，
   仍然只有用户在 VS 里 Ctrl+Shift+B 能取证。打包示例禁止原地 CLI 构建。
2. **FlexPanel.cs 还没搬。** 978 行平台文件，要逐条核对 UWP 适配（ScrollView / Flex 层 UWP 都没有等价物）。
3. **`.Flex()` 修饰符链还没落地。** 对应官方 `FlexElement` / `FlexAttached` / `Flex` 工厂。
4. **API 形状差 259 处仍只有名字级分诊。** 编译器终审那条路依赖 `probe_types.py`，本机没有可用 Python。
5. **nuget.org 上可装的最新仍是 alpha.9。** 打 tag 才触发 CI 打包推送，而 `git tag` 停在 `v0.1.0-alpha.12`。
   本轮要打到 `v0.1.0-alpha.13`。
