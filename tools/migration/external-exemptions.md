# external 桶豁免表：官方示例引的第三方包 / 非 UWP 依赖（批 2）

> 这张表回答的是迁移探针 `docs/parity/migration-blockers.md` 里 **external 桶**（68 个卡住的
> 调用点、47 个名字）的归属：它们**不是 Reactor.Uwp 的 API 缺口**，而是官方示例工程直接
> 引用的第三方包或非 UWP 平台——官方克隆 `samples/*.csproj` 里有对应的 `PackageReference`，
> 我们的探针工程不引这些包，名字自然解析不到。
>
> **豁免的含义**（三条，缺一不可）：
> 1. 这些名字**不进"搬得动"分子**：卡在它们身上的文件在探针读数里保持"搬不过来"，
>    不算迁移完成度，也不排进补 API 的队列；
> 2. **不改官方 sample 代码绕过**：官方克隆只读，探针的改写副本层
>    （`tools/migration/rewrite-samples.sh`）也刻意不碰这些名字——把 `Microsoft.Data.Sqlite`
>    改成别的、或删掉相关语句，探针会变绿，但那测的就不是"官方示例原样搬"了；
> 3. 豁免是**范围决定**，不是能力判定：如果产品上真要某个示例（如 headtrax 的本地
>    数据库），那是"引入该第三方包"的独立决策，与补 Reactor API 两码事。
>
> 判据来源：external 桶 = 名字在官方 `src/` 未声明、`samples/` 自身未声明、UWP
> UnionMetadata + WinUI 2 winmd 字符串扫描里也没有（见 `run_probe.sh` 分桶段）。
> 本文的"涉及 sample"逐组 grep 官方克隆核实过，不是凭桶表猜的。

## 按包 / 依赖来源分组

### 1. Microsoft.Data.Sqlite（NuGet：`Microsoft.Data.Sqlite`）

- **为什么不提供**：SQLite 的 ADO.NET 提供程序是独立 NuGet 包（.NET 官方数据访问层），
  与 Reactor/UWP 无关；官方示例拿它做本地数据源，探针工程不引该包。
- **涉及 sample**：`apps/headtrax/HeadTrax/DataSources/SqliteDataSource.cs`（`using Microsoft.Data.Sqlite;`）

| 次数 | 名字 |
|---|---|
| 5 | `SqliteParameter` |
| 1 | `SqliteConnection` |

### 2. GitHub Copilot SDK（NuGet：`GitHub.Copilot.SDK`）

- **为什么不提供**：Copilot SDK（代理本机 Copilot CLI 的会话/权限 RPC）是 GitHub 专有
  SDK，`[Experimental]` 面、无 UWP 投影；示例用它做 AI 生成管线。
- **涉及 sample**：`apps/widget-creator/Services/CopilotSdkClient.cs`、
  `apps/widget-creator/Services/AgentPermissionPolicy.cs`（`using GitHub.Copilot[.Rpc];`——
  `GitHub` 这个名字就是命名空间最左段被 CS0234/CS0246 报出来的）

| 次数 | 名字 |
|---|---|
| 4 | `CopilotClient` |
| 4 | `GitHub` |
| 2 | `CopilotSession` |
| 1 | `SessionConfig` |
| 1 | `ResumeSessionConfig` |
| 1 | `PermissionDecision` |
| 1 | `PermissionInvocation` |

### 3. Windows App SDK（NuGet：`Microsoft.WindowsAppSDK`）

- **为什么不提供**：App 生命周期单实例激活（AppLifecycle）、AppNotification 是
  Windows App SDK 的应用模型 API；UWP 有自己的对应物（`CoreApplication`/`ToastNotification`），
  但那要**改写示例代码**才能用——按豁免规则 2 不做。
- **涉及 sample**：
  - `apps/widget-creator/Services/WindowsAppRuntimeCheck.cs`（`using SdkRelease = Microsoft.WindowsAppSDK.Release;` 等别名）
  - `ReactorGallery/DeepLink/GalleryActivation.cs`（`AppInstance`/`AppActivationArguments` 单实例路由）
  - `apps/chat/App/Notifications.cs`（`AppNotificationManager.Default.Show(...)`）

| 次数 | 名字 |
|---|---|
| 3 | `Microsoft.WindowsAppSDK` |
| 3 | `AppActivationArguments` |
| 1 | `AppNotificationManager` |
| 1 | `AppNotificationActivatedEventArgs` |

### 4. Win2D（NuGet：`Microsoft.Graphics.Win2D`）

- **为什么不提供**：Win2D 是 Direct2D 的 GPU 2D 绘图封装（`Microsoft.Graphics.Canvas.*`），
  探针不引该包。注：Win2D 官方有 UWP 风味的包，但那是"示例工程要不要引它"的范围决定，
  不是 Reactor 缺 API。
- **涉及 sample**：`apps/particle-storm/ParticleField.cs`（`using Microsoft.Graphics.Canvas;`）

| 次数 | 名字 |
|---|---|
| 2 | `CanvasDevice` |
| 1 | `Microsoft.Graphics` |
| 1 | `CanvasDrawingSession` |
| 1 | `CanvasRenderTarget` |

### 4b. WebView2（NuGet：`Microsoft.Web.WebView2` + `Microsoft.Web.WebView2.Wpf`/`Core`）

- **为什么不提供**：WebView2 是 Edge/Chromium 嵌入控件（`Microsoft.Web.WebView2.Core`
  命名空间），UWP 侧另有独立包 `Microsoft.UI.Xaml.Controls.WebView2`（WinUI 2 的
  WebView2 包），探针工程不引任何 WebView2 包；monaco-editor 拿它承载 VS Code 编辑器。
- **涉及 sample**：`apps/monaco-editor/Monaco/MonacoEditor.cs:4`（`using Microsoft.Web.WebView2.Core;`）、
  同文件 :23 `private WebView2? _webView;`
- **落桶说明**：这个名字落 **writestyle** 桶而非 external——writestyle 判据是"UWP 面上有
  该字符串"，`WebView2` 在 UWP UnionMetadata 字符串堆里出现过（UWP 自己有
  `Windows.UI.Xaml.Controls.WebView2` 相关 TypeDef 前缀，属字符串扫描撞名），与
  `CommunityToolkit.WinUI.Controls.ColorPicker` 同型。语义上是第三方包，按批 2 规则
  登记豁免、不改 sample 代码绕过（映射表已把 `ColorHelper` 一并标 unmappable）。

| 次数 | 名字 |
|---|---|
| 2 | `WebView2` |
| 1 | `CoreWebView2InitializedEventArgs` |

### 5. CommunityToolkit.WinUI.Controls 族（NuGet：`CommunityToolkit.WinUI.Controls.*`）
- **为什么不提供**：Windows Community Toolkit 自 8.x 起把控件族迁到 **WinUI 3 专用**的
  `CommunityToolkit.WinUI.Controls.*` 包（UWP 侧旧包 `Microsoft.Toolkit.Uwp.UI.Controls`
  已停更）。示例引用的是 WinUI 3 命名空间，UWP 面上没有；换用停更的旧包要改示例代码，
  按豁免规则 2 不做。
- **涉及 sample**：`apps/wct-controls/WctControls.cs`（`[GenerateReactorWrapper(typeof(...))]`
  包装声明）与 `apps/wct-controls/Program.cs`（限定名用法；同族还有 SettingsCard /
  SettingsExpander / CropShape / TabbedCommandBarItem 未响错误，一并豁免）

| 次数 | 名字 | 次数 | 名字 |
|---|---|---|---|
| 3 | `CommunityToolkit.WinUI.Controls.CameraPreview` | 1 | `CommunityToolkit.WinUI.Controls.LayoutTransformControl` |
| 2 | `CommunityToolkit.WinUI.Controls.TabbedCommandBar` | 1 | `CommunityToolkit.WinUI.Controls.MetadataControl` |
| 1 | `CommunityToolkit.WinUI.Controls.ConstrainedBox` | 1 | `CommunityToolkit.WinUI.Controls.MetadataItem` |
| 1 | `CommunityToolkit.WinUI.Controls.ContentSizer` | 1 | `CommunityToolkit.WinUI.Controls.PropertySizer` |
| 1 | `CommunityToolkit.WinUI.Controls.DockPanel` | 1 | `CommunityToolkit.WinUI.Controls.RadialGauge` |
| 1 | `CommunityToolkit.WinUI.Controls.GridSplitter` | 1 | `CommunityToolkit.WinUI.Controls.RangeSelector` |
| 1 | `CommunityToolkit.WinUI.Controls.HeaderedContentControl` | 1 | `CommunityToolkit.WinUI.Controls.RichSuggestBox` |
| 1 | `CommunityToolkit.WinUI.Controls.HeaderedItemsControl` | 1 | `CommunityToolkit.WinUI.Controls.Segmented` |
| 1 | `CommunityToolkit.WinUI.Controls.HeaderedTreeView` | 1 | `CommunityToolkit.WinUI.Controls.StaggeredPanel` |
| 1 | `CommunityToolkit.WinUI.Controls.ImageCropper` | 1 | `CommunityToolkit.WinUI.Controls.SuggestionRequestedEventArgs` |
| 1 | `CommunityToolkit.WinUI.Controls.SwitchPresenter` | 1 | `CommunityToolkit.WinUI.Controls.TokenItemAddingEventArgs` |
| 1 | `CommunityToolkit.WinUI.Controls.TokenizingTextBox` | 1 | `CommunityToolkit.WinUI.Controls.UniformGrid` |
| 1 | `CommunityToolkit.WinUI.Controls.WrapPanel` |  |  |

（25 个名字、28 个调用点：CameraPreview 3、TabbedCommandBar 2，其余各 1）

### 6. WinForms（.NET 桌面，非 UWP）

- **为什么不提供**：`System.Windows.Forms` 是 Windows 桌面 .NET 的 UI 框架；UWP 进程里
  只能经 XAML Islands / WinFormsInterop 桥接（官方自己把它放在 `Reactor.Interop.WinForms`
  包里 = otherpkg 的范围决定），示例的 Designer.cs 文件是 WinForms 设计器生成的。
- **涉及 sample**：`WinFormsInterop/Program.cs`（`using WinForms = System.Windows.Forms;`）、
  `WinFormsInterop/WinFormsOutsideForm.Designer.cs`（`new Splitter()`）

| 次数 | 名字 |
|---|---|
| 1 | `System.Windows.Forms` |
| 1 | `Splitter` |

### 7. WinUI 3 专有平台 API（无包，UWP 对应物要改示例代码）

- **为什么不提供**：这些是 WinUI 3 / Windows App SDK 平台面的类型，不在 UWP 的
  `Windows.*` 投影里（已对 UnionMetadata 与 MUX 2.8 winmd 字符串扫描实证缺失）。
  UWP 有形近对应物（`Windows.UI.Core.CoreCursorShape`、`Windows.System.DispatcherQueue`），
  但换用它们要改示例代码——按豁免规则 2 不做，留在豁免表里。
- **涉及 sample**：`apps/regedit/Components/SplitPanel.cs`（光标形状参数）、
  `InteropFirst/Bridges/RelayCommand.cs` + `ReactorCharting.Gallery/GallerySelfTestRunner.cs`
  等（DispatcherQueue 定时器）

| 次数 | 名字 | 备注 |
|---|---|---|
| 2 | `InputSystemCursorShape` | WinUI 3 的 `Microsoft.UI.Input`；UWP 对应物 `Windows.UI.Core.CoreCursorShape`（换用要改示例签名） |
| 2 | `Microsoft.UI.Dispatching` | UWP 对应物 `Windows.System.DispatcherQueue`；命名空间级前缀替换可后续移出豁免，但本轮映射表刻意不硬改（依据未逐点核完） |
| 1 | `WindowEventArgs` | **疑似元数据扫描盲区**：UWP 其实有 `Windows.UI.Xaml.WindowEventArgs`（`Window.Closed` 事件参数），落 external 大概率是 winmd `#Strings` 堆后缀压缩让字符串扫描漏检；`InteropFirst/MainWindow.xaml.cs:70` 的用法与 UWP 面同形。保守留在豁免表，待下轮用类型级判据复核后再决定是否移入 writestyle |

## 汇总

| 组 | 名字数 | 调用点数 |
|---|---|---|
| 1 Microsoft.Data.Sqlite | 2 | 6 |
| 2 GitHub Copilot SDK | 7 | 14 |
| 3 Windows App SDK | 4 | 8 |
| 4 Win2D | 4 | 5 |
| 5 CommunityToolkit.WinUI.Controls 族 | 25 | 28 |
| 6 WinForms | 2 | 2 |
| 7 WinUI 3 专有平台 API | 3 | 5 |
| **合计** | **47** | **68** |

与探针读数对账：external 桶 = 68 个调用点、47 个名字（旧读数 2026-11-01
`artifacts/p1/sample-probe.json`）。批 1 改写层不触碰这些名字（`Microsoft.UI.Dispatching`
在映射表里是 unmappable 行，只计数不改写）；批 1 之后的重跑中它们可能因坑 6 解除、
方法体绑定恢复而**顶出新的成员级错误**（同名换码型），届时以新读数为准回填本表，
豁免结论不变。
