# XAML 运行时逆向报告（系统 XAML 加载行为 + 优化依据 · 本阶段只读产物）

- 仓库：`ReactorForUWP`（UWP 应用，宿主 = OS `Windows.UI.Xaml.dll` + 引用 WinUI 2 控件库）
- 上游权威：`microsoft-ui-reactor`（WinUI 3 框架，Reactor 出自其中，见其 `SKILL.md`）
- 逆向工具：`rizin v0.9.1`（portable，无头反汇编）、`ilspycmd`（托管层）
- 日期：2026-11-12。所有地址/行号为当日实读读数；原生层地址来自 rizin 对 `C:/Windows/System32/Windows.UI.Xaml.dll` 的实测。
- 性质：**只读逆向 + 优化依据**，未改动任何代码、未动迁移台账。

---

## 0. 结论（先说清楚）

1. **XBF 读取器是纯内部实现，无公开 API**。对 `Windows.UI.Xaml.dll` 的导出表实测只有 **20 个 framework 内部辅助函数**（`DllGetActivationFactory`、`CreateString`、`OverrideXamlMetadataProvider`、`OverrideXamlResourcePropertyBag`…），**没有任何 XBF 读取器 / `LoadComponent` / `XamlReader` 的公开导出**。App 只能拿到 WinRT 公开类型，调不到内部 XBF 引擎。
2. **`Application.LoadComponent` 是唯一的官方可用入口**，且内部**已经走 XBF 快路径 + 自带结果缓存**（字符串 `LoadComponent: Retrieving XAML for %s from cache` 实锤）。我们想"吃官方 XBF 速度"只能走它，不能绕过它去调内部读取器。
3. **系统为什么快（逆向坐实）**：① 系统主题资源本身就是预编译 XBF（`themeresources.xbf`，零文本解析）；② 类型/属性用**稳定整数索引**引用（`StableXbfTypeIndex::%d`），运行时零反射；③ 类型激活是"名称 → 整数索引 → O(1) 工厂查表"（`DllGetActivationFactory` 反汇编确认）；④ `{ThemeResource}` 在**加载期一次性求值**；⑤ `Application` 的 `InitializeComponent` 在**构造期不做任何 XAML 解析**（XBF 由框架在 ctor 返回后、首个 `DispatcherQueue` 回调前延后物化）。
4. **我们慢在哪（自损，非平台必然）**：`WinUI2ThemeOverrides.xaml`（467KB / 4970 行）每次冷启动都 `XamlReader.Load(文本)` 整份重解析——官方那份东西是烧进框架 XBF 的，零解析。这是头号可消除的启动税。

---

## 1. 角色澄清：WinUI 2 / WinUI 3 / OS 框架（先钉死，避免混用）

| | **WinUI 2** | **WinUI 3** | **OS UWP 框架** |
|---|---|---|---|
| NuGet 包 | `Microsoft.UI.Xaml` 2.8.7 | `Microsoft.WindowsAppSDK.WinUI` | 系统组件 |
| 本质 | **Fluent 控件 + 样式库**，跑在 OS UWP XAML 框架之上 | **完整、解耦的独立 XAML 框架**，自带宿主 | XAML 运行时 + XBF 读取器所在 |
| XBF 读取器位置 | 不在此：控件/样式层，不含反序列化器 | 它自己的 `Microsoft.UI.Xaml.dll`（WinAppSDK 带来，不用 OS 框架） | **`C:/Windows/System32/Windows.UI.Xaml.dll`（17.9MB，原生）** |
| 在 ReactorForUWP | ✅ 活跃运行时（Fluent 控件/样式） | ❌ 仅移植来源/参考（`WinUI3Shims/`、`Reactor.TypeAliases.targets` 把 WinUI3 类型映射回 UWP） | ✅ 框架宿主 |
| 公开契约 | `Windows.UI.Xaml.winmd` 同 OS 契约 | 自有 winmd | `C:/Windows/System32/WinMetadata/Windows.UI.Xaml.winmd` |

**关键纠正记录**：本仓是 **UWP 应用，跑在 OS `Windows.UI.Xaml` 框架上**，引用 WinUI 2 拿 Fluent 控件/样式。`Microsoft.UI.Xaml`（WinUI2 包里的 `tools/AppX/.../Microsoft.UI.Xaml.2.8.appx`）是控件/样式层，XBF 反序列化器在 **OS `Windows.UI.Xaml.dll`**，不是 WinUI2 那个 DLL。早期把两者混为一谈已纠正。

---

## 2. XAML 编译器逆向（build-time，仅确认"无运行时入口"）

对象：`C:/Program Files (x86)/Windows Kits/10/bin/10.0.28000.0/XamlCompiler/Microsoft.Windows.UI.Xaml.Build.Tasks.dll`（ilspycmd 类型地图）。

| 层 | 类型 | 作用 |
|---|---|---|
| MSBuild 入口 | `Microsoft.Windows.UI.Xaml.Build.Tasks.CompileXaml` / `CompileXamlInternal` | UWP 构建 `Microsoft.UI.Xaml.Markup.Compiler.targets` 调起的编译任务 |
| XBF 写出 | `Microsoft.Xaml.XBF.XbfGenerator`（**internal**）→ `NativeMethodsHelper.Write` → **原生 `genxbf.dll`**（x86/x64/arm64） | 把 XAML 流序列化成 XBF 二进制流 |
| 代码生成 | `Microsoft.Xaml.XamlCompiler.XamlCodeGenerator` + `Microsoft.UI.Xaml.Markup.Compiler.CodeGen.*`（每个 `Step` 一个 `CodeGenerator`） | 产出 `*.g.cs` 里的 `InitializeComponent()` 建树代码 |
| 类型解析 | `Microsoft.MetadataReader`（元数据只读反射，不加载真实程序集） | 编译期解析类型 |
| DOM | `Microsoft.Xaml.XamlDom` / `Microsoft.Xaml.DirectUI` | XAML 对象模型 + DirectUI 绑定 |

**决定性证据**（`XbfGenerator`）：
```csharp
internal class XbfGenerator                              // ← internal，App 代码调不到
private static Dictionary<Version, IntPtr> s_GenXbfDllHandles = ...;  // 按版本缓存 genxbf.dll 句柄
internal virtual bool GenerateXbfFromStreams(IntPtr dllHandle, IStream[] inputStreams, IStream[] outputStreams, ...)
{
    int num = NativeMethodsHelper.Write(dllHandle, inputStreams, inputStreams.Count(), checksums,
                                        64, xbfMetadataProvider, targetOS, xbfGenerationFlags,
                                        outputStreams, out errorCode, ...);   // ← P/Invoke 进原生 genxbf.dll
}
```

**结论**：整个编译器是 **build-time 专属**，产出 XBF 的入口 `XbfGenerator` 是 `internal` 且实际写出是 P/Invoke 进原生 `genxbf.dll`；框架侧读 XBF 的 `XamlBinaryReader` 同样 internal、不暴露。**App 代码无法自己产 XBF、也无法直接读 XBF 流**——XBF 是纯构建产物，唯一消费方式是 `InitializeComponent()` → `Application.LoadComponent` 加载构建产物 `.xbf`。

---

## 3. 系统 XAML 运行时原生逆向（`Windows.UI.Xaml.dll`，rizin）

### 3.1 文件 / 导出
- `rz-bin -I`：x86-64 原生 PE，`canary=true`，subsystem=Windows GUI，无 managed 元数据（`ilspycmd` 实测 "PE file does not contain any managed metadata"）。
- `rz-bin -E`：导出函数**仅 20 个**，全为 framework 内部辅助（含 `DllGetActivationFactory`、`CreateString`、`OverrideXamlMetadataProvider`、`OverrideXamlResourcePropertyBag`、`DllCanUnloadNow`、`DllGetClassObject` 等）。**无**任何 `XBF*` / `*LoadComponent*` / `*XamlReader*` 公开导出。

### 3.2 关键字符串（`.rdata` / `.rsrc`，utf16le 编码——证实为原生 WinRT 组件）
| 字符串 | 实测地址 | 含义 |
|---|---|---|
| `windows.ui.xaml;component/themes/themeresources.xbf` | `0x180efacc0` | **系统主题资源本身就是预编译 XBF**（零文本解析） |
| `StableXbfTypeIndex::%d` | `0x180f4ad88` | XBF 用稳定整数索引引用类型 |
| `StableXbfPropertyIndex::%d` | `0x180f4adf0` | XBF 用稳定整数索引引用属性 |
| `EnforceXbfV2Stream` | `0x180ee9f58` | 系统强制 XBF v2 |
| `LoadComponent: Retrieving XAML for %s from cache` | `0x180f5ede0` | **`LoadComponent` 自带结果缓存** |
| `DirectUI.XBFXamlMetadataProviderWrapper` / `XBFXamlTypeWrapper` / `XBFXamlMemberWrapper` | `0x180f53ed0` 起 | XBF 元数据在 DirectUI 层（对应 §2 托管 `XbfXamlType`，但这是原生实现） |

### 3.3 `DllGetActivationFactory` 反汇编（@ `0x18018d2c0`）
核心逻辑揭示系统如何实例化 XAML 类型（稳定整数索引 → O(1) 工厂查表，零反射）：
```
cmp edx, 0x2ca            ; 注册类型表上界 = 714 个
lea r11, [rcx+rcx*2]      ; 索引 * 3
mov eax, [r15+r11*8+0xdb71f8]   ; 从类型索引表（基址 +0xdb71f8）取哈希
and eax, 0x3fffffff       ; 掩码去标志位
... cmp 比对类型名字符串（防哈希碰撞）
mov rbx, [r15+rbp*8+0xfe1ee0]   ; 命中后从工厂指针表（基址 +0xfe1ee0）取工厂
call 0x180c7f010          ; 首次命中惰性建工厂
```
这正是 `StableXbfTypeIndex` 的运行时化身：**类型名 → 整数索引 → 查表实例化，零反射**。Reactor 首帧靠 `ControlRegistry` 懒注册付"首次命中"税，而系统靠这张预编译整数索引表消除了同样的开销。

### 3.4 `OverrideXamlMetadataProvider` 反汇编（@ `0x180737ad0`）
只做一件事：替换全局元数据提供者指针（对象偏移 `0x298` / `0x2a0`，vtable `0x180dbecb8`）。这是 **framework-internal 钩子**，供框架自身挂载 XBF 元数据包装器，非第三方可用。

### 3.5 七条来自原生层的硬证据（汇总）
1. 系统主题资源预编译 XBF（`themeresources.xbf`）——零文本解析铁证。
2. XBF 用稳定整数索引引用类型/属性（零反射）。
3. 系统强制 XBF v2（`EnforceXbfV2Stream`）。
4. `LoadComponent` 自带结果缓存。
5. XBF 元数据在 DirectUI 层（原生 `XBFXaml*Wrapper`）。
6. 类型激活 = 稳定整数索引 → O(1) 工厂查表（`DllGetActivationFactory`）。
7. 导出表仅 20 个内部函数，无 XBF 公开 API（决定性）。

---

## 4. 官方 UWP 模板加载序列（来自团队 `BLOCKERS B-024` 反编译 + 实测）

**① Application 引导路径**
```
进程入口(PE→«Main»/Program.Main) → new App()
  └─ App() 构造器: this.InitializeComponent();
       └─ 生成的 InitializeComponent()(App.g.i.cs / SDK 中间名 CSharpAppPass1.cs):
            • _contentLoaded 守卫（已加载则 return）
            • 一个 DEBUG 钩子
            • ★ 不含 LoadComponent（反编译确认）
  ── 构造器返回后、首个 DispatcherQueue 回调之前 ──
  └─ XAML 框架内部物化 App.xbf → 反序列化进活的 Application 对象图 → 填充 Application.Resources
  └─ Application.Start → OnLaunched（此时 Resources 才可读）
```
**② Page / UserControl 路径（对比）**
普通 Page 的生成 `InitializeComponent()` **会同步调**：
```csharp
Windows.UI.Xaml.Application.LoadComponent(
    this, new System.Uri("ms-appx:///MainPage.xaml"),
    Windows.UI.Xaml.Controls.Prism.ComponentResourceLocation.Nested);
```
这正是托管层 `LoadComponent` → 原生 XBF 读取器的交接点。

**③ 平台硬约束（B-024 实测）**：在 `Application` 构造器里调 `LoadComponent` / 读 `Resources` / 设 `Resources` → 全部 `COMException 0x8000FFFF`；框架把 App.xbf 物化推迟到 ctor 之后，**构造期 `Resources` 根本不可读**。团队实测 6 种探针（B-024 ①–⑥）全印证。当前解法（目标 A）：构造器只 `DispatcherQueue.TryEnqueue`，队列回调在 `OnLaunched` 之前完成资源合并 → `hr=0x00000000`、崩溃 0。

---

## 5. 我们 vs 系统的差距 = 优化清单（按 ROI）

| # | 系统做法（逆向坐实） | 我们现状 | 优化动作 | 收益 / 改动量 |
|---|---|---|---|---|
| **1** | 预编译二进制，零文本解析（系统主题资源即 XBF） | `WinUI2ThemeOverrides` 每次 `XamlReader.Load` 重解析 **467KB / 4970 行**文本 | 改成 app 工程**松散 `.xaml`**（UWP 自动编译 XBF）+ 运行时 `Source` 合并；或 **xaml→C# 代码生成**（运行时无需 xaml 文件，库自带）。两种都不必改消费方 app 工程 | **干掉每次 467KB 文本解析**——收益最大。集中改 `WinUI2ThemeResources.cs` |
| **2** | 加载期一次性资源求值 | 每元素运行时查 `Application.Resources`（O(n) 线性扫描）+ 部分类型无缓存 | `ThemeResource.Get<T>`（CornerRadius/Thickness/double）加 `(key,theme)` 记忆化；`ResourceLookup.TryFindOwnEntry` 建字典自身索引 O(1) | 多元素共享资源时消除重复遍历 |
| **3** | 预索引元数据（稳定整数索引 + O(1) 工厂表） | 首帧 Handler 懒注册、首次命中付税 | 启动调用 **`RegisterAllBuiltIns()`**（`ReactorApp.BuiltIns.cs`） | 首帧全走缓存快臂，复刻系统稳定索引机制 |
| **4** | 构造期无解析税（XBF 延后物化） | 构造期程序化合并（已用 `DispatcherQueue` 延后，OK） | 把静态资源固化进 XBF，减少运行时合并 | 启动更轻 |
| **5** | XBF 无多余元素 | 每个 Component 强制套 `Border`（`MountComponent`/`MountFuncComponent`/`MountMemoComponent`/`MountErrorBoundary` 均 `new Border()`） | 可省略时直接返回孩子控件而非 `Border` 包裹（需另寻 `ComponentNode` 身份锚点载体） | 元素数近减半 |
| **6** | 静态外壳原生瞬时 + `x:Load` 延迟 | 全量首帧交给 Reactor 现生成 | 静态外壳/导航走真编译 XAML，动态内容才给 Reactor | 首帧更轻 |

> 注意：`XamlReader.Load`（运行时**文本** XAML）**不是**答案——它比 XBF 还慢、且运行时不支持 `{ThemeResource}`/`{x:Bind}`。要混就混**编译期 XAML 页面**（经 `LoadComponent`/`Source`），不是运行时字符串。

---

## 6. 关键边界与纠正记录（避免后续 agent 再踩）

- **"必须有 xaml 文件"**：仅对"走官方 XBF 编译快路径"这一种追求成立，且要求 xaml 在 **app 工程**（XBF 须编入应用包资源索引 `resources.pri`）。框架库（NuGet/松散 DLL）带不动被消费方识别的 XBF——`B-021` 原话："包内 xbf 会被编入包自身的资源索引，无法并入消费方应用，语义不成立"；`_PackReactorApplicationXbf` 实测让 `dotnet pack` 失败。但**消启动解析税不必须 xaml 文件**：用 §5 #1 的 "xaml→C# 代码生成" 即可，运行时零 xaml 依赖，库自带。
- **"我们已用官方 XBF / `ReactorApplication.xaml` 编译成 XBF 经 `InitializeComponent` 加载"**：**之前误判，已收回**。`ReactorApplication.xaml` 仅在 WinUI 3 侧产 `lib\<tfm>\ReactorApplication.xbf`；UWP 侧不生成 `.xbf`、运行时也无代码加载它（csproj 注释"全仓不生成 .xbf"）。全 `src` 真调用 `LoadComponent(`/`InitializeComponent()` 排除注释后**零次**。
- **"两头绑（OS 框架 vs WinUI2）是冲突过渡态"**：**误报，已收回**。`global using Windows.UI.Xaml`（OS 基础类型）+ 引用 `Microsoft.UI.Xaml`（WinUI2 控件）是标准 WinUI2-on-UWP 配置，非冲突。
- **"WinUI2 的 XBF 读取器在 `Microsoft.UI.Xaml.dll`"**：**混淆，已纠正**。WinUI2 那个 DLL 是控件/样式层；XBF 反序列化器在 **OS `Windows.UI.Xaml.dll`（System32）**，逆向对象应锁定它。
- **"Ghidra 要上 GB"**：**夸张，已纠正**。Ghidra ≈ 0.3–0.4 GB；rizin ≈ 几十 MB 即可对系统 DLL 做行为还原。本次用 rizin v0.9.1 portable 即够。
- **"彻底 xaml-free / 完全没有 XAML"**：**错误**。准确表述：框架里**没有任何被 UWP 编译管线编译进来的 XAML 文件**，但**运行时 XAML 行为无处不在**（`XamlReader.Load` 文本解析遍布 `Element.cs`/`Reconciler.cs`/`IconResolver.cs`/`SelfContainedNamedStyles.cs`/`TitleBar.cs`/`UwpControlCompat.cs`，资源字典程序化合并）。

---

## 7. 实施结果：启动期主题资源的三级回落链（2026-11-12 / 11-13）

§5 #1 那把"最划算的一刀"已经落地，并按 §7.7 的纠正记录修掉了它自己暴露出来的三个真问题。
这一节记录**做成了什么、怎么证的、怎么再生成**。

### 7.1 三条路径与实测数字

主题覆盖字典（`WinUI2ThemeOverrides.xaml`，467KB）现在按三级回落加载：

| 级 | 载体 | 谁在用 | 何时 |
|---|---|---|---|
| ① | **预编译 XBF**（`ReactorThemeOverrides.xbf`） | 原生 XBF 读取器（零文本解析、自带结果缓存） | 文件在**包根**时 |
| ② | 编译期生成的 C# 字典（`Reactor.ThemeOverrides.Generator` 源生成器） | `ResourceDictionary` 构造器 | XBF 不可用时 |
| ③ | 内嵌 XAML 文本 `XamlReader.Load` | 运行时文本解析 | 生成器不可用时（兜底） |

三级回落**语义完全一致**（同一份 XAML 的三种表示），差异只在启动税。

**Native AOT Release 实测**（`samples/ReactorGallery`，x64，各 5 轮取中位数，
`samples/ab-theme-source.ps1`；只切换布局根目录里有没有 XBF，其余完全相同）：

| | load | alias | merge | MAIN→THEME_RESOLVE | 端到端（激活→窗口可见） |
|---|---|---|---|---|---|
| **XBF 快路径** | **18 ms** | 4 ms | **22 ms** | **670 ms** | **878 ms** |
| 编译期生成 | 96 ms | 5 ms | 101 ms | 766 ms | 966 ms |
| 差 | **−78 ms** | −1 ms | **−79 ms** | −96 ms | −88 ms |

> 两腿必须**同一台机器、同一个时段**测：本机跨时段复测时 generated 腿的 load
> 在 84~125 ms 之间浮动（机器负载敏感的区间），单次数字没有可比性。

运行时诊断（启动日志 `THEME_RESOURCES` 行，AOT Release）：

```
loaded=xbf:Default:1718,Light:1283,HighContrast:1372 themes=Default/Light/HighContrast hc=n/a
aliases=added=60 missing=0 unique=20 src=lit:40/fast:15/inh:5/snap:0
mergeMs=36 expect=1718/1283/1372 seg=load:28 alias:8 add:0 inv:0 []
```

`expect=1718/1283/1372` 是**完整性判定**的断言：三主题条目数与编译期记录完全一致，
说明拿到的是完整字典而不是被截断/回退过的版本。

`snap:0` 是硬不变量：**别名阶段一次主题字典枚举都没有**（见 §7.4）。

### 7.2 XBF 快路径的机制（怎么命中、为什么必须在包根）

```csharp
Application.LoadComponent(
    dictionary,
    new Uri("ms-appx:///ReactorThemeOverrides.xaml"),
    Windows.UI.Xaml.Controls.Primitives.ComponentResourceLocation.Application);
```

- `ComponentResourceLocation.Application` ⇒ 只在**应用自己的包**资源索引里找。
- URI `ms-appx:///ReactorThemeOverrides.xaml` → PRI 资源路径 **`Files/ReactorThemeOverrides.xbf`**。
  解析只看 **URI→PRI 路径**，与 XBF 内部资源名无关（实测：把 XBF 改名为
  `ReactorThemeOverrides.xbf` 后仍能正常物化）。
- ⇒ 这个文件**必须在包根**。放进任何子目录都匹配不上：实测
  `Assets/ReactorThemeOverrides.xbf` 不会被命中（它被索引成 `Files/Assets/…`）。
- PRI 由 `makepri new /pr <布局>` 扫整个布局目录生成，所以"包根"= "与
  `resources.pri` 同级的目录"。仓库内画廊走的是**松散注册**（`samples/run-ReactorGallery.ps1`
  自己生成 `resources.pri`），布局根就是输出根。

### 7.3 编译期查表（把取值工作从运行期搬到编译期）

XBF 路径要的不只是"加载快"，还有**取语义画刷快**。原先别名阶段每个语义键都要
线性枚举主题子字典（每份 1283~1718 条，逐条跨 WinRT 边界），一次快照 ≈ 187 ms。

现在源生成器把上游 WinUI 2.8 主题文件里的内容在**编译期**解析成有序数组 + 二分查找：

| 表 | 内容 | 用途 |
|---|---|---|
| `__litDefault/Light/HighContrast` | 2549 个 hex 字面 + 1317 个 `{ThemeResource}` 动态项，按键排序 | 取语义画刷的字面值 |
| `__colorKeys` | 三主题的 `<Color>` 键并集 | 画刷 ↔ 颜色配对 |
| `__themeEntryCounts` | `{1718, 1283, 1372}` | **完整性判定** |

**完整性判定**（`ThemeEntryCount(theme)`）是这套查表能安全替代枚举的关键：
主题字典的条目数与编译期记录一致 ⇒ 它就是完整的那一份 ⇒ `TryGetValue` 不会回退到
父/应用作用域、不会按当前主题求值 ⇒ 可以直接 O(1) 取值。

> ⚠ 这个判定必须放在**写别名之前**：别名本身也是往这份字典里写的条目，
> 写第一个别名后条目数就变了（HighContrast 1372 → 1373 → …）。

取值优先级（`ResolveSemanticBrush`）：

1. `lit` — 编译期字面值（Default/Light 恒走这条）。
2. `fast` — 完整字典里 `TryGetValue`（HighContrast 的 `{ThemeResource SystemColor*}`）。
3. `inh` — 本主题没有该键时，回落 Default 的编译期字面值（Light 只存与 Default
   不同的差异键，1283 vs 1718，`SubtleFillColorTransparentBrush` 这类语义键在 Light 里根本没有）。
4. `snap` — 兜底：枚举主题字典自身条目（**必须恒为 0**，出现即回归）。

### 7.4 别名阶段的枚举瓶颈：一次证伪与修正

**先证伪"XBF 一定更快"这个直觉**（改动前，Debug，3 轮）：

```
generated  load=131  alias=93   merge=238
xbf        load=29   alias=187  merge=216
```

XBF 省了 102 ms 的加载，却在别名阶段多花 94 ms —— **净收益≈0**。根因：别名阶段
要枚举 4373 条主题字典条目（每条跨 WinRT 边界），XBF 自带完整 HighContrast（1372 条）
所以更重。把取值搬到编译期查表之后，别名阶段两条路径都是 ~4 ms，XBF 的净收益才
真正兑现（§7.1 的表）。

### 7.5 库侧分发：消费方零配置

预编译产物由库随包分发，消费方不用做任何配置：

| 产物 | 位置 | 作用 |
|---|---|---|
| `ReactorThemeOverrides.xbf` | 包根 `theme/` | 预编译产物本身（257183 B） |
| `Reactor.ThemeXbf.targets` | `build/` + `buildTransitive/` | 注入消费方 |

另有 `src/Reactor/theme/ReactorThemeOverrides.xbf.sha256` —— 它是**仓库内**构建期护栏
（`_VerifyThemeXbfIsCurrent`）的数据源，**不随包分发**：护栏跑在库自己的构建里，
消费方拿到 NuGet 包时库不再重新编译，这个文件对他们没有作用。

`src/Reactor/build/Reactor.ThemeXbf.targets` 做两件事：

1. **`<None>` + `CopyToOutputDirectory/CopyToPublishDirectory`**（`Link`/`TargetPath`
   都写成裸文件名）⇒ 落到**输出根**（= 松散注册布局的包根；publish 布局同理）。
2. **`<Copy>` 到 `$(OutDir)AppX\`** ⇒ 真打包 UWP 应用的**载荷根**。
   目录名归一化与 `Reactor.targets` 的 `ReactorCopyNativeToAppX` 同规则：
   `$(OutDir)` 末尾自带 `win-x64\` 时用 `$(OutDir)AppX\`，否则 `$(OutDir)win-x64\AppX\`。

两条消费路径都验过：

- **仓库内 ProjectReference**（`samples/ReactorGallery`）：根 `Directory.Build.targets`
  导入同一个 targets 文件 ⇒ 布局根出现 `ReactorThemeOverrides.xbf` ⇒ 运行时
  `loaded=xbf:…`，0 崩溃。
- **NuGet 包消费方**（独立临时工程 + 本地源 + `PackageReference Reactor.Uwp`）：
  输出根与 `AppX\` 两处都有 ⇒ `dotnet build -getItem:None` 里能看到
  `Link=ReactorThemeOverrides.xbf` 的条目。

> NuGet **按版本号缓存**包：改了包内容但版本号不变，消费方仍然拿到旧的那份。
> 验证时必须换版本号（例如 `0.1.0-alpha.15-xbf3`）再 `restore --force`。

### 7.6 预编译主题字典（XBF）的再生成

XBF 与源 XAML 是**同一份内容的三种表示之一**（另一份是编译期生成的 C# 字典）。
改了 XAML 却没重新生成 XBF，两条路径会给出**两套不同的颜色值**，而哪一套生效
取决于运行时走的是哪条路径 —— 不是"慢一点"，是"渲染结果取决于加载路径"。

**构建期护栏**（`src/Reactor/Reactor.csproj` 的 `_VerifyThemeXbfIsCurrent`）比对
`src/Reactor/theme/ReactorThemeOverrides.xbf.sha256` 里记的两个 SHA-256：

```
xaml=e3ffb769800ad1f2b76a19fa83de5f28fe96574a56cc7cee48aee0e766b20bb9
xbf=a1cb4338353ae844baaf4dbb97c32d04e0c64e4804eca34e0645ef11779de109
```

XAML 变了 → 构建直接报错并指明去处（已做反向测试：改动 XAML 确实报错，恢复后通过）。

**重新生成 XBF 的步骤**（需要 **VS 的 MSBuild.exe**，即 .NET Framework 的 MSBuild）：

1. 把 `src/Reactor/WinUI3Shims/ThemeResources/WinUI2ThemeOverrides.xaml` 复制成
   `ReactorThemeOverrides.xaml`，放进任一 UWP 应用工程，作为 `<Page>` 项。
2. 用 VS 的 MSBuild 构建该工程（**不能用 `dotnet build`**，见下）。
3. 产物在 `<工程>\obj\...\XamlGeneratedOutputPath\`（或 `bin\` 下），文件名
   `<Page 名>.xbf`；把它复制到 `src/Reactor/theme/ReactorThemeOverrides.xbf`。
4. 更新 `src/Reactor/theme/ReactorThemeOverrides.xbf.sha256` 的两行：
   `xaml=` 是源 XAML 的 SHA-256，`xbf=` 是新产物的 SHA-256。

```powershell
# 步骤 4 的哈希计算
Get-FileHash -Algorithm SHA256 src/Reactor/WinUI3Shims/ThemeResources/WinUI2ThemeOverrides.xaml
Get-FileHash -Algorithm SHA256 src/Reactor/theme/ReactorThemeOverrides.xbf
```

**为什么必须是 VS 的 MSBuild**（本机实测）：

- 承载编译的 `Microsoft.Windows.UI.Xaml.Build.Tasks.dll` 是 **.NET Framework 程序集**，
  引用 `Microsoft.Build.Utilities.v4.0`。Core MSBuild（`dotnet build`）加载它会
  报 `MSB4062: Could not find assembly 'Microsoft.Build.Utilities.v4.0'`。
- 把 v4.0 的 `Microsoft.Build.Utilities.v4.0.dll` 补到任务旁边，MSB4062 消失，
  但撞上**类型标识**问题：任务的基类 `Microsoft.Build.Utilities.Task` 来自 v4.0，
  与 Core 的 `Microsoft.Build.Utilities.Core` 里的同名类型**不是同一个类型**，
  任务无法实例化（`MSB4061: Type must be a type provided by the runtime`）。
  用**类型转发外观程序集**（`[assembly: TypeForwardedTo(...)]`，程序集名
  `Microsoft.Build.Utilities.v4.0`、版本 4.0.0.0、**公钥必须与
  `b03f5f7f11d50a3a` 一致**，否则任务引用解析不到同一个程序集）可以让类型身份统一；
  但 MSBuild 仍判定该任务是 .NET Framework 任务而走进程外执行，
  最终以同一句 MSB4061 收场。**这条路在本机不通，官方路线就是 VS 的 MSBuild。**
- 另有一条旁证：产出 XBF 的原生写出器是 `genxbf.dll`（导出 `Dump` / `Write` /
  `WriteToStreams`），托管侧入口 `Microsoft.Xaml.XBF.XbfGenerator` 是 **internal**
  且签名带 `IStream[]` / `IXamlMetadataProvider`，没有可用的公开调用面（§2）。

### 7.7 这一段的纠正记录（别再踩）

- **"XBF 一定更快"**：**证伪**。改动前 XBF 只是把开销从加载挪到别名阶段，净收益≈0
  （§7.4）。真正兑现收益的是**把取值搬到编译期**，不是"用了 XBF"本身。
- **"完整性判定写在写别名的循环里没事"**：**错，HighContrast 别名整批丢失**
  （`added=45 missing=15`）。别名本身就是往该字典写的条目，写第一个之后计数就变了，
  后续判定全部落空。判定必须提到循环外，且判定失败时**不能 `return null`**，
  要继续落到枚举兜底。
- **"Light 主题的语义画刷都能在 Light 字典里找到"**：**错**。Light 只保存与 Default
  不同的差异键（1283 vs 1718），`SubtleFillColorTransparentBrush` 这类键 Light 里
  没有 —— 需要第 3 条回落路径（`inh`：查 Default 的编译期字面值）。
- **"AppX 目录归一化用 `EndsWith('$(ReactorRidLower)')` 就行"**：**错，会多一层 RID**。
  `$(OutDir)` 末尾自带一个 `\`，要比的是"以 `win-x64\` 结尾"，
  少那个转义反斜杠条件恒为 false，落点变成 `win-x64\win-x64\AppX\`。
- **"A/B 脚本的 Median 取的是中位数"**：**错**。① 正则捕获的是**字符串**，
  `Sort-Object` 按字符串序（`'1051' < '1600' < '868'`）；② `[int](3/2)` 在
  PowerShell 里按**银行家舍入**给 2（向上），于是 n=3 取到了最大值。两处都要修：
  先转 `[double]` 再排序，下标用 `[math]::Floor(n/2)`。
- **"重打包同版本号的 NuGet 包，消费方就能拿到新内容"**：**错**。NuGet 按版本号缓存
  解包后的包目录，同版本号的内容变化不会被消费方看到。

---

## 附：复现命令（可重跑）

```bash
# 0. 工具就位（本机已装）
#    rizin v0.9.1 portable: C:/Users/gold/rizin/rizin-dist/rizin-win-installer-clang_cl-64/bin/
#    (rz-bin.exe 等价 rabin2；rizin.exe 含反汇编 pdf/pdr，pdc 反编译器未编入此 build)

RZB="C:/Users/gold/rizin/rizin-dist/rizin-win-installer-clang_cl-64/bin/rz-bin.exe"
RZ="C:/Users/gold/rizin/rizin-dist/rizin-win-installer-clang_cl-64/bin/rizin.exe"
DLL="C:/Windows/System32/Windows.UI.Xaml.dll"

# 1. 文件信息 + 导出表（确认无公开 XBF API）
"$RZB" -I "$DLL" | grep -iE 'arch|bits|machine|subsys|binsz|canary'
"$RZB" -E "$DLL"            # 仅 20 个内部导出

# 2. 关键字符串（utf16le，证实 XBF/稳定索引/缓存）
"$RZB" -z "$DLL" | grep -iE 'XBF|XamlBinary|LoadComponent|ThemeResource|StableXbf|EnforceXbf'

# 3. 定点反汇编已知导出（类型激活 + 元数据钩子）
"$RZ" -q -c 'e scr.color=0; af @ 0x18018d2c0; s 0x18018d2c0; pdf' "$DLL"   # DllGetActivationFactory
"$RZ" -q -c 'e scr.color=0; af @ 0x180737ad0; s 0x180737ad0; pdr' "$DLL"   # OverrideXamlMetadataProvider

# 4. XAML 编译器（托管层，ilspycmd）
ilspycmd "C:/Program Files (x86)/Windows Kits/10/bin/10.0.28000.0/XamlCompiler/Microsoft.Windows.UI.Xaml.Build.Tasks.dll" -l c
```

---

## 下一步建议（待用户拍板）

- **最划算的一刀（§5 #1）**：把 `WinUI2ThemeOverrides` 从"内嵌文本 + `XamlReader.Load` 每次重解析 467KB"改成"app 工程松散 `.xaml` 编译 XBF + `Source` 合并"，或"xaml→C# 代码生成"（零 xaml 运行时依赖）。改动限定 `WinUI2ThemeResources.cs` + 新增生成器，不动语义。
- **配合 #3**：启动调 `RegisterAllBuiltIns()` 复刻系统稳定索引，消除首帧懒注册税。
- **技术深挖（可选）**：rizin 已就位，可继续对 `LoadComponent` 内部（资源物化 / XBF 流解析）做更深反汇编作为二阶段依据。
