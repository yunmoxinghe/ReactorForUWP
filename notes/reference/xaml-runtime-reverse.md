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
