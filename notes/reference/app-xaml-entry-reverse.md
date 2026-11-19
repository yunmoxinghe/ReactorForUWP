# UWP `App.xaml` / `App.xaml.cs` 完整入口封装代码还原

- 日期：2026-11-12
- 对象：`28AE62C8.FurryXiyi.UWPTemplate_4.0.1.0_x64__x6xj4k7rkz5f4`（已安装 MSIX）
- 目的：把「标准 UWP XAML 应用入口」的**全部封装代码**还原出来，作为 Reactor 入口对齐的权威依据
- 性质：只读还原 + 实读生成代码，不改目标包

---

## 0. 结论（先说清楚）

1. **目标包不是 .NET Native**。`UWPTemplate.exe` 里的字符串有 `Windows.UI.Xaml for .NET 8`、
   `CSWINRT_USE_WINDOWS_UI_XAML_PROJECTIONS`、`WinRT.Runtime.dll`、
   `Microsoft.Windows.SDK.NET.dll`、`System.Private.CoreLib.dll`、
   `10.0.26100.55 / 7e1ba99b2f0c1ea5...`。它是 **.NET（CsWinRT）+ Native AOT 的 UWP 应用**，
   与本仓 `ReactorGallery -p:ReactorAot=true` 是**同一技术栈**，因此启动速度可直接对比。
2. 它是**真 XAML 应用**：`UWPTemplate.pri` 里实读有 `App.xbf`、`MainPage.xbf`、
   `Pages/HomePage.xbf`、`Pages/SettingsPage.xbf`、`Dialogs/ExternalOpenDialog.xbf`、
   `CommunityToolkit.WinUI.Controls.SettingsControls/**.xbf`（全部 `EmbeddedData`）。
   exe 里还有 `UWPTemplate_XamlTypeInfo`、`XamlTypeInfoProvider`、`InitializeComponent`、
   `Activate_0_XamlControlsResources`、`Activate_35_MainPage` 等 XAML 编译器生成物。
3. **AOT 单文件里没有 IL**，`ilspycmd` 反编译不了应用本身。所以下面的"完整封装代码"来自
   三个更权威的源头，三者交叉验证逐字一致：
   - ① **XAML 编译器本身**：`ilspycmd Microsoft.Windows.UI.Xaml.Build.Tasks.dll -t ...CSharpAppPass1`
     拿到生成 `App.g.i.cs` 的 `TransformText()` 模板；同法拿到 `CSharpTypeInfoPass2`、
     `CSharpPagePass1`。
   - ② **编译器实际输出**：本机 `%TEMP%\startup-bench\P1\obj\x64\Release\...\win-x64\`
     下留着真实构建产出的 `App.g.cs`、`App.g.i.cs`、`XamlTypeInfo.g.cs`、
     `MainPage.g.cs`、`MainPage.g.i.cs`、`App.xbf`（470 B）、`MainPage.xbf`（827 B）。
   - ③ **VS 2026 官方模板**：`Common7\IDE\ProjectTemplates\CSharp\Windows UAP\2052\
     Windows_UAP_NET_BlankXamlApplication\` 的 `App.xaml` / `App.xaml.cs` / `Application.csproj`。
4. 速度实测见 §6：**热启动 455–703 ms，5 次均值 820 ms（含首次冷启 1788 ms）**。
   历史同机三层基准（§6.2）证明：差距**不在入口形状**，而在
   **声明式 XBF 资源 vs 程序化资源合并**。

---

## 1. 包结构与清单

```
28AE62C8.FurryXiyi.UWPTemplate_4.0.1.0_x64__x6xj4k7rkz5f4/
├─ AppxManifest.xml                    Identity / EntryPoint
├─ AppxBlockMap.xml, AppxSignature.p7x
├─ resources.pri                       (53,040 B)
├─ Microsoft.UI.Xaml.winmd             (WinUI 2 契约)
├─ Microsoft.Web.WebView2.Core.dll/.winmd
├─ Assets/                             (Logo / SplashScreen，多 scale)
└─ UWPTemplate/
   ├─ UWPTemplate.exe                  (8,739,328 B — AOT 单文件)
   ├─ UWPTemplate.pri                  (44,048 B — 内嵌全部 XBF)
   ├─ Microsoft.Web.WebView2.Core.dll
   └─ WebView2Loader.dll
```

`AppxManifest.xml` 关键行（实读）：

```xml
<Identity Name="28AE62C8.FurryXiyi.UWPTemplate" Version="4.0.1.0" ProcessorArchitecture="x64" />
<PackageDependency Name="Microsoft.UI.Xaml.2.8" MinVersion="8.2501.31001.0" ... />
<PackageDependency Name="Microsoft.VCLibs.140.00.UWPDesktop" MinVersion="14.0.33728.0" ... />
<Application Id="App"
             Executable="UWPTemplate\UWPTemplate.exe"
             EntryPoint="UWPTemplate.App">
  <uap:VisualElements ...>
    <uap:SplashScreen Image="Assets\SplashScreen.png" uap5:Optional="true" />
  </uap:VisualElements>
</Application>
<build:Item Name="TargetFrameworkMoniker" Value=".NETFramework,Version=v4.5.1" />
```

> `TargetFrameworkMoniker=.NETFramework,v4.5.1` 是 **UWP 清单的固定占位值**，不是真实运行时；
> 真实运行时由 exe 内的 `.NET 8` / `WinRT.Runtime.dll` / `System.Private.CoreLib.dll` 判定。

`makepri dump /if UWPTemplate.pri /of template-pri.xml` 实读的资源清单（节选）：

```xml
<ResourceMap name="UWPTemplate" version="1.0" primary="true">
  <ResourceMapSubtree name="Files">
    <NamedResource name="App.xbf" uri="ms-resource://UWPTemplate/Files/App.xbf">
      <Candidate type="EmbeddedData"><Base64Value>[Embedded Binary Data]</Base64Value></Candidate>
    </NamedResource>
    <NamedResource name="MainPage.xbf" .../>
    <NamedResource name="Dialogs/ExternalOpenDialog.xbf" .../>
    <NamedResource name="Pages/HomePage.xbf" .../>
    <NamedResource name="Pages/SettingsPage.xbf" .../>
    <NamedResource name="CommunityToolkit.WinUI.Controls.SettingsControls/SettingsCard/SettingsCard.xbf" .../>
    <NamedResource name=".../SettingsExpander/SettingsExpander.xbf" .../>
    <NamedResource name=".../Themes/Generic.xbf" .../>
  </ResourceMapSubtree>
</ResourceMap>
```

**全部 XBF 都嵌在一个 44 KB 的 PRI 里** —— 这是"零文本解析"的物理证据。

---

## 2. `App.xaml`（完整）

### 2.1 VS 2026 官方模板（空资源）

```xml
<Application
    x:Class="$safeprojectname$.App"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:local="using:$safeprojectname$">

</Application>
```

### 2.2 带 WinUI 2 资源的等价形式（本仓 `%TEMP%\startup-bench\P2\App.xaml`，实读）

```xml
<Application
    x:Class="P2.App"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:local="using:P2">

    <Application.Resources>
        <XamlControlsResources xmlns="using:Microsoft.UI.Xaml.Controls" />
    </Application.Resources>

</Application>
```

> 目标包属于 2.2 形态（exe 里有 `Activate_0_XamlControlsResources`，PRI 里有 App.xbf）。
> 这就是 P2 基准比 P1 只贵 0.23 s 的原因：**资源是编译期 XBF，不是运行时 `XamlReader.Load`**。

---

## 3. `App.xaml.cs`（完整，VS 2026 官方模板 `Windows_UAP_NET_BlankXamlApplication`）

```csharp
using System;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace $safeprojectname$;

/// <summary>
/// Provides application-specific behavior to supplement the default <see cref="Application"/> class.
/// </summary>
public sealed partial class App : Application
{
    /// <summary>
    /// Initializes the singleton application object. This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        InitializeComponent();

        Suspending += OnSuspending;
    }

    /// <inheritdoc/>
    protected override void OnLaunched(LaunchActivatedEventArgs e)
    {
        // Do not repeat app initialization when the Window already has content,
        // just ensure that the window is active.
        if (Window.Current.Content is not Frame rootFrame)
        {
            // Create a Frame to act as the navigation context and navigate to the first page
            rootFrame = new Frame();
            rootFrame.NavigationFailed += OnNavigationFailed;

            if (e.PreviousExecutionState == ApplicationExecutionState.Terminated)
            {
                // TODO: Load state from previously suspended application
            }

            // Place the frame in the current Window
            Window.Current.Content = rootFrame;
        }

        if (e.PrelaunchActivated == false)
        {
            if (rootFrame.Content == null)
            {
                // When the navigation stack isn't restored navigate to the first page, configuring
                // the new page by passing required information as a navigation parameter.
                rootFrame.Navigate(typeof(MainPage), e.Arguments);
            }

            // Ensure the current window is active
            Window.Current.Activate();
        }
    }

    /// <summary>
    /// Invoked when Navigation to a certain page fails.
    /// </summary>
    private void OnNavigationFailed(object sender, NavigationFailedEventArgs e)
    {
        throw new Exception($"Failed to load page '{e.SourcePageType.FullName}'.");
    }

    /// <summary>
    /// Invoked when application execution is being suspended. Application state is saved
    /// without knowing whether the application will be terminated or resumed with the contents
    /// of memory still intact.
    /// </summary>
    private void OnSuspending(object sender, SuspendingEventArgs e)
    {
        SuspendingDeferral deferral = e.SuspendingOperation.GetDeferral();

        // TODO: Save application state and stop any background activity
        deferral.Complete();
    }
}
```

配套的 `Application.csproj`（官方模板，实读）：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0-windows$targetplatformversion$</TargetFramework>
    <TargetPlatformMinVersion>$targetplatformminversion$</TargetPlatformMinVersion>
    <Nullable>enable</Nullable>
    <UseUwp>true</UseUwp>
    <Platforms>x86;x64;arm64</Platforms>
    <RuntimeIdentifiers>win-x86;win-x64;win-arm64</RuntimeIdentifiers>
    <DefaultLanguage>$currentuiculturename$</DefaultLanguage>
    <PublishAot>true</PublishAot>
    <PublishProfile>win-$(Platform).pubxml</PublishProfile>
    <DisableRuntimeMarshalling>true</DisableRuntimeMarshalling>
    <EnableMsixTooling>true</EnableMsixTooling>
  </PropertyGroup>
</Project>
```

`win-x64.pubxml`：`PublishProtocol=FileSystem` / `RuntimeIdentifier=win-x64` /
`SelfContained=true` / `PublishDir=bin\$(Configuration)\$(TargetFramework)\$(RuntimeIdentifier)\publish\`。

---

## 4. XAML 编译器生成的「完整封装代码」

### 4.1 `App.g.cs`（真实产物，`startup-bench/P1/obj/x64/Release/.../win-x64/App.g.cs`）

```csharp
#pragma checksum "...\P1\App.xaml" "{8829d00f-11b8-4213-878b-770e8597ac16}" "36D877EB..."
//------------------------------------------------------------------------------
// <auto-generated>
//     This code was generated by a tool.
//
//     Changes to this file may cause incorrect behavior and will be lost if
//     the code is regenerated.
// </auto-generated>
//------------------------------------------------------------------------------

namespace P1
{
    partial class App : global::Windows.UI.Xaml.Application
    {
    }
}
```

> 注意：App 的 `App.g.cs` **只声明 partial 类 + 基类**，没有任何加载逻辑。

### 4.2 `App.g.i.cs`（真实产物 —— 这就是「App.xaml 的完整封装代码」）

```csharp
#pragma checksum "...\P1\App.xaml" "{8829d00f-11b8-4213-878b-770e8597ac16}" "36D877EB..."
//------------------------------------------------------------------------------
// <auto-generated>
//     This code was generated by a tool.
// </auto-generated>
//------------------------------------------------------------------------------

namespace P1
{
#if !DISABLE_XAML_GENERATED_MAIN
    /// <summary>
    /// Program class
    /// </summary>
    public static class Program
    {
        [global::System.CodeDom.Compiler.GeneratedCodeAttribute("Microsoft.Windows.UI.Xaml.Build.Tasks"," 10.0.26100.9457")]
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute()]
        static void Main(string[] args)
        {
            global::Windows.UI.Xaml.Application.Start((p) =>
            {
                var context = new global::Windows.System.DispatcherQueueSynchronizationContext(global::Windows.System.DispatcherQueue.GetForCurrentThread());
                global::System.Threading.SynchronizationContext.SetSynchronizationContext(context);
                new App();
            });
        }
    }
#endif

    partial class App : global::Windows.UI.Xaml.Application
    {
        [global::System.CodeDom.Compiler.GeneratedCodeAttribute("Microsoft.Windows.UI.Xaml.Build.Tasks"," 10.0.26100.9457")]
        private bool _contentLoaded;
        /// <summary>
        /// InitializeComponent()
        /// </summary>
        [global::System.CodeDom.Compiler.GeneratedCodeAttribute("Microsoft.Windows.UI.Xaml.Build.Tasks"," 10.0.26100.9457")]
        [global::System.Diagnostics.DebuggerNonUserCodeAttribute()]
        public void InitializeComponent()
        {
            if (_contentLoaded)
                return;

            _contentLoaded = true;
#if DEBUG && !DISABLE_XAML_GENERATED_BINDING_DEBUG_OUTPUT
            DebugSettings.BindingFailed += (sender, args) =>
            {
                global::System.Diagnostics.Debug.WriteLine(args.Message);
            };
#endif
#if DEBUG && !DISABLE_XAML_GENERATED_BREAK_ON_UNHANDLED_EXCEPTION
            UnhandledException += (sender, e) =>
            {
                if (global::System.Diagnostics.Debugger.IsAttached) global::System.Diagnostics.Debugger.Break();
            };
#endif
        }
    }
}
```

**两个决定性事实**：

- `Main` 是 XAML 编译器自动生成的，App 作者**不写 Main**；它只做
  `Application.Start` + `DispatcherQueueSynchronizationContext` + `new App()`。
- `InitializeComponent()` 里 **没有 `Application.LoadComponent`**。App.xbf 由 XAML 框架在
  ctor 返回后、首个 DispatcherQueue 回调之前内部物化（构造期 `Resources` 仍不可读，
  实测 `COMException 0x8000FFFF`）。这与 Page 的 `InitializeComponent` 完全不同。

### 4.3 生成器源码（反编译，`Microsoft.Windows.UI.Xaml.Build.Tasks.dll`）

`ilspycmd ... -t Microsoft.Xaml.XamlCompiler.CodeGenerators.CSharpAppPass1` 实读，
`TransformText()` 就是上面 4.2 的**字面模板**（节选关键分支）：

```csharp
[GeneratedCode("Microsoft.VisualStudio.TextTemplating", "16.0.0.0")]
internal class CSharpAppPass1 : CSharp_CodeGenerator<PageDefinition>
{
    public override string TransformText()
    {
        ... Write("#if !DISABLE_XAML_GENERATED_MAIN\r\n ... public static class Program ...\r\n");
        Write("        static void Main(string[] args)\r\n        {\r\n"
            + "            global::Windows.UI.Xaml.Application.Start((p) =>\r\n            {\r\n");
        if (ProjectInfo.UsingCsWinRT)
        {
            Write("                var context = new global::Windows.System.DispatcherQueueSynchronizationContext("
                + "global::Windows.System.DispatcherQueue.GetForCurrentThread());\r\n"
                + "                global::System.Threading.SynchronizationContext.SetSynchronizationContext(context);\r\n");
        }
        Write("                new ");
        Write(ToStringHelper.ToStringWithCulture(Model.CodeInfo.ClassName.ShortName));
        Write("();\r\n            });\r\n        }\r\n    }\r\n#endif\r\n\r\n    partial class ");
        ...
        Write("        public void InitializeComponent()\r\n        {\r\n"
            + "            if (_contentLoaded)\r\n                return;\r\n\r\n"
            + "            _contentLoaded = true;\r\n"
            + "#if DEBUG && !DISABLE_XAML_GENERATED_BINDING_DEBUG_OUTPUT ... #endif\r\n"
            + "#if DEBUG && !DISABLE_XAML_GENERATED_BREAK_ON_UNHANDLED_EXCEPTION ... #endif\r\n"
            + "        }\r\n    }\r\n}\r\n");
        return GenerationEnvironment.ToString();
    }
}
```

`DISABLE_XAML_GENERATED_MAIN` 是唯一的官方开关：定义它，App 作者就得自己写 `Main`。

### 4.4 `XamlTypeInfo.g.cs` 中挂到 `App` 上的部分（真实产物 `RtProbeA`）

```csharp
namespace RtProbeA
{
    public partial class App : global::Windows.UI.Xaml.Markup.IXamlMetadataProvider
    {
        [GeneratedCode("Microsoft.Windows.UI.Xaml.Build.Tasks"," 10.0.26100.9457")]
        private global::RtProbeA.RtProbeA_XamlTypeInfo.XamlMetaDataProvider __appProvider;

        [GeneratedCode(...)] [DebuggerNonUserCode()]
        private global::RtProbeA.RtProbeA_XamlTypeInfo.XamlMetaDataProvider _AppProvider
        {
            get
            {
                if (__appProvider == null)
                    __appProvider = new global::RtProbeA.RtProbeA_XamlTypeInfo.XamlMetaDataProvider();
                return __appProvider;
            }
        }

        [GeneratedCode(...)] [DebuggerNonUserCode()]
        public global::Windows.UI.Xaml.Markup.IXamlType GetXamlType(global::System.Type type)
            => _AppProvider.GetXamlType(type);

        [GeneratedCode(...)] [DebuggerNonUserCode()]
        public global::Windows.UI.Xaml.Markup.IXamlType GetXamlType(string fullName)
            => _AppProvider.GetXamlType(fullName);

        [GeneratedCode(...)] [DebuggerNonUserCode()]
        public global::Windows.UI.Xaml.Markup.XmlnsDefinition[] GetXmlnsDefinitions()
            => _AppProvider.GetXmlnsDefinitions();
    }
}

namespace RtProbeA.RtProbeA_XamlTypeInfo
{
    [GeneratedCode(...)] [DebuggerNonUserCode()]
    public sealed partial class XamlMetaDataProvider : global::Windows.UI.Xaml.Markup.IXamlMetadataProvider
    { /* Provider / GetXamlTypeByType / GetXamlTypeByName / CreateXamlType / 类型索引表 */ }
}
```

生成器是 `CSharpTypeInfoPass2`（同样已反编译）。它用**编译期整数类型索引表**
（`LookupTypeIndexByName` → `CreateXamlType(typeIndex)`）+ 双缓存，运行时零反射。
目标包 exe 里的 `UWPTemplate_XamlTypeInfo` / `Activate_0_XamlControlsResources` /
`Activate_35_MainPage` 就是这套 `CreateXamlType` / `Activate_*` 工厂。

### 4.5 Page 侧对照：`MainPage.g.i.cs`（真实产物）

```csharp
namespace P1
{
    partial class MainPage : global::Windows.UI.Xaml.Controls.Page
    {
        [GeneratedCode(...)] private bool _contentLoaded;

        [GeneratedCode(...)] [DebuggerNonUserCode()]
        public void InitializeComponent()
        {
            if (_contentLoaded)
                return;

            _contentLoaded = true;

            global::System.Uri resourceLocator = new global::System.Uri("ms-appx:///MainPage.xaml");
            global::Windows.UI.Xaml.Application.LoadComponent(this, resourceLocator,
                global::Windows.UI.Xaml.Controls.Primitives.ComponentResourceLocation.Application);
        }

        partial void UnloadObject(global::Windows.UI.Xaml.DependencyObject unloadableObject);
    }
}
```

> **App 与 Page 的分工**：Page 走 `Application.LoadComponent`（托管→原生 XBF 读取器的交接点，
> 自带结果缓存）；App 不走，由框架内部物化 `App.xbf`。

---

## 5. 完整启动时序（还原）

```
PE 入口 = XAML 编译器生成的 Program.Main
  └─ Application.Start(ApplicationInitializationCallback)
       └─ [回调内] DispatcherQueueSynchronizationContext + SetSynchronizationContext
       └─ [回调内] new App()
            └─ App.xaml.cs: App()
                 ├─ InitializeComponent()          ← App.g.i.cs，只置 _contentLoaded + DEBUG 钩子
                 └─ Suspending += OnSuspending
       ── 回调返回后、首个 DispatcherQueue 回调之前 ──
       └─ XAML 框架内部物化 App.xbf → 反序列化 Application.Resources
            （此时 <XamlControlsResources/> 已是编译期 XBF，零文本解析）
       └─ Application.OnLaunched(LaunchActivatedEventArgs)
            ├─ if (Window.Current.Content is not Frame rootFrame) → new Frame(); Content = rootFrame
            ├─ if (!e.PrelaunchActivated) → rootFrame.Navigate(typeof(MainPage), e.Arguments)
            │    └─ MainPage.InitializeComponent() → Application.LoadComponent("ms-appx:///MainPage.xaml")
            │         → MainPage.xbf（XBF 快路径 + LoadComponent 缓存）
            └─ Window.Current.Activate()
```

---

## 6. 速度实测

### 6.1 本次（2026-11-12，同机、同口径）

口径与 `samples/run-ReactorGallery.ps1` 的 `END_TO_END` 一致：
`IApplicationActivationManager.ActivateApplication` 调用前 → `EnumWindows` 找到属于该 pid
的可见顶层窗口。脚本 `tools/measure-app-startup.ps1`（5 次，每次先杀进程）。

```
run 1: 1788 ms  (首次冷启)
run 2:  703 ms
run 3:  624 ms
run 4:  455 ms
run 5:  528 ms
均值 820 ms / 最小 455 / 最大 1788
窗口类 = Windows.UI.Core.CoreWindow，标题 "UWP 模板"
```

对照：本仓 ReactorGallery Native AOT 同口径最近三次 **1046 / 1068 / 1385 ms**。
即模板热态约 **0.46–0.70 s**，我们约 **1.05–1.39 s**，差 **约 0.5–0.8 s**。

> `ActivateApplication` 是同步阻塞的：实测 `call=` 与 `activate->visible` 几乎相等
> （如 455 / 449 ms），所以该数字就是用户感知的"点开到看见窗口"。

### 6.2 历史同机三层基准（`%TEMP%\startup-bench\results\STARTUP-BENCH-REPORT.md`）

`ActivateApplication` → 窗口可见，Release 热启动中位数（n=5）：

| 层 | 中位数 | 区间 | 说明 |
|---|---|---|---|
| P1 纯 UWP XAML 模板（空 App.xaml） | **536 ms** | 502–637 | 声明式、无 WinUI 2 |
| P2 = P1 + `<XamlControlsResources/>` | **767 ms** | 668–953 | **声明式** WinUI 2 资源，仅 +0.23 s |
| P3 = P2 + Reactor（单 TextBlock） | **3123 ms** | 2433–4598 | Reactor **程序化**资源引导 |

完整矩阵（ms）：

| 工程 | Debug Warm | Debug Cold | Release Warm | Release Cold | AOT Warm | AOT Cold |
|---|---|---|---|---|---|---|
| P1 | 553 | 835 | 536 | 918 | 851 | 378 |
| P2 | 680 | 937 | 767 | 959 | 811 | 433 |
| P3 | 3774 | 3475 | 3123 | 3682 | 3148 | 2229 |

**归因（报告 §5）**：P2→P3 的 +2.36 s 是 Reactor 框架的资源引导
（程序化 `new XamlControlsResources()` + `XamlReader.Load` 大字典 + 合并），
**与页面内容无关**（P3 只有一个 TextBlock）。

### 6.3 本次同脚本、同会话 A/B（`tools/measure-app-startup.ps1`，各 5 次）

| | 模板 | ReactorGallery（已装 Native AOT） |
|---|---|---|
| run 1..5 (ms) | 891 / 620 / 537 / 574 / 507 | 3669 / 1726 / 1439 / 1506 / 2323 |
| 均值 / 最小 / 最大 | **626 / 507 / 891** | **2133 / 1439 / 3669** |
| `ActivateApplication` 调用耗时 | 501–724 ms | **73–379 ms** |
| 窗口类 / 标题 | `Windows.UI.Core.CoreWindow` / `UWP 模板` | `WinUIDesktopWin32WindowClass` / `WinUI Gallery (Reactor)` |

**本次额外发现（此前没记录过）**：两者 `ActivateApplication` 的返回时机完全不同。

- 模板：`call` 与 `activate->visible` 几乎相等（如 501 / 507 ms）——**窗口在激活调用
  返回时就已经可见**，即框架在 `Application.Start` 阶段就把主视图/CoreWindow 建好了，
  `App.xaml.cs` 只是往现成的 `Window.Current` 里塞 `Frame` 再 `Activate()`。
- 画廊：`call` 只有 73–379 ms，窗口却要到 1439–3669 ms 才出现 —— 激活早就返回，
  **窗口被我们自己的启动链拖住了**。链路是
  `OnLaunched → StartPrimaryUi → BootstrapWinUi2Resources（程序化资源）→
  OpenWindowCore → new ReactorWindow → MountAndActivate`。
  也就是说 Reactor 把「建窗」放在了资源引导之后，而官方模板把窗口交给框架在
  `Application.Start` 时先建好。这是 §7 里此前没有列出的一项入口差异，
  也是用户感知"慢"最直接的一段（窗口空白期）。

> 口径提醒：本轮画廊测量紧接一次 3m41s 的 Release 构建之后，run 1 的 3669 ms
> 含冷文件效应；热态 1439 / 1506 / 1726 ms 与历史 AOT 读数 1046–1385 ms 同量级。

---

## 7. 与 Reactor 现有入口的逐项差异

| # | 标准模板 | Reactor 现状（`src/Reactor/Hosting/ReactorApp.cs`） | 影响 |
|---|---|---|---|
| 1 | `App.xaml` → `App.xbf`，框架原生物化 `Application.Resources` | 无 App.xaml（csproj 明确 xaml-free，全仓不生成 .xbf） | **最大**：P3 vs P2 +2.36 s 的根 |
| 2 | 生成 `Program.Main`：`Application.Start` + `SynchronizationContext` + `new App()` | 顶级语句 `Program.cs` → `ReactorApp.Run` → `StartApplication<TApp>` → `Application.Start`，回调内容**已逐字一致** | 无 |
| 3 | `App.InitializeComponent()`（`_contentLoaded` + DEBUG 钩子） | 库内**没有** `InitializeComponent()`；构造期只 `DispatcherQueue.TryEnqueue(BootstrapWinUi2Resources)` | 形状不一致 |
| 4 | `App.xaml.cs` 构造里挂 `Suspending` | `ReactorApplication` 构造里挂 `Suspending`/`Resuming`/`EnteredBackground`/`LeavingBackground` + `UnhandledException` | 超集，语义等价 |
| 5 | `OnLaunched`：`Frame` → `Navigate` → `Window.Current.Activate()` | `OnLaunched`：`PrelaunchActivated` 守卫 → `StartPrimaryUi` → `OpenWindowCore`（Reactor 自有窗口，无 Frame） | 平台语义等价，UI 模型不同 |
| 6 | `IXamlMetadataProvider` 由 `XamlTypeInfo.g.cs` 编译期生成 | `ReactorApplication` 手写实现 + 反射发现消费方 provider | AOT 下多一次程序集扫描 |
| 7 | 额外进程初始化：无 | `InitProcess()`：DPI awareness + `WinRT.ComWrappersSupport.InitializeComWrappers()` | Reactor/CsWinRT 必需，不可省 |
| 8 | 主视图/CoreWindow 由框架在 `Application.Start` 阶段创建；`OnLaunched` 只填内容并 `Window.Current.Activate()` | `OnLaunched → StartPrimaryUi → BootstrapWinUi2Resources → OpenWindowCore → new ReactorWindow → MountAndActivate`，建窗排在资源引导之后 | **窗口可见被推迟**（§6.3 实测：激活调用 73–379 ms 返回，窗口 1439–3669 ms 才出现） |

**结论**：第 2、4、5 项已经等价；第 3、6 项是形状差异；**第 1、8 项是性能鸿沟**，
也是"和 App.xaml/App.xaml.cs 完全一致的入口"真正要补的部分。

---

## 8. 补第 1 项的硬约束（不能踩）

- `notes/reference/xaml-runtime-reverse.md` §6 / B-021：**框架库里的 XBF 编不进消费方应用**
  （会编进包自身资源索引，无法并入消费方 `resources.pri`；`_PackReactorApplicationXbf`
  实测让 `dotnet pack` 失败）。所以 `App.xaml` 必须落在**消费方 app 工程**，
  库只能通过 `buildTransitive` 的 `.targets` 把 XAML 源注入消费方工程。
- 构造期 `Application.Resources` 不可读（B-024 六种探针全为 `0x8000FFFF`）；
  App.xbf 物化发生在 ctor 返回后、首个 DispatcherQueue 回调之前。
- 若消费方引入 XAML 编译，`XamlTypeInfo.g.cs` 会再给 `App` 生成一次
  `IXamlMetadataProvider` 实现；基类 `ReactorApplication` 已实现该接口，
  需要处理成员隐藏 / 改 `virtual`（否则 CS0108 / 接口实现冲突）。
- 生成 `Main` 与现有顶级语句 `Program.cs` 会撞出 CS0017（多个入口点）；
  要么删 `Program.cs` 让生成 Main 接管，要么定义 `DISABLE_XAML_GENERATED_MAIN`
  自写 `Main`（后者就不是"完全一致"了）。

---

## 9. 本轮已落地的「入口对齐」封装

以下改动**只对齐入口形状，不改变资源加载方式**，因此对启动耗时无影响（这是刻意的，
不是遗漏——速度差的根在 §7 第 1 项，见 §10）。

| 文件 | 改动 | 对齐的差异项 |
|---|---|---|
| `src/Reactor/Hosting/ReactorApplication.AppXaml.cs`（新增） | `ReactorApplication.InitializeComponent()`：`_contentLoaded` 守卫 + 两个 DEBUG 钩子，与 `App.g.i.cs` 逐字等价；不调 `LoadComponent` | §7 #3 |
| `src/Reactor/Hosting/ReactorApp.cs` | 抽出 `StartXamlApplication<TApp>()`，`Application.Start` 回调与 `CSharpAppPass1` 生成的 `Program.Main` 逐字等价；`StartApplication<TApp>` 改为调它 | §7 #2 |
| `samples/ReactorGallery/App.cs` | **（已回退）** 曾加 `InitializeComponent()` 调用，但因声明式 App.xaml 在本构建形态下被阻断（§11），该调用无对应生成物、且改 `EntryPoint` 会动运行时激活入口，故回退到原始 baseline；等价的 `InitializeComponent()` 形状由 `ReactorApplication.AppXaml.cs` 提供 | §7 #3 |
| `tools/measure-app-startup.ps1`（新增） | 参数化的 `activate→visible` 测速，模板/画廊同一脚本同口径 | §6 |

`InitProcess()`（DPI awareness + `InitializeComWrappers`）是 CsWinRT 必需、模板没有的，
保留在 `Application.Start` 之前，不污染回调本身。

验证：`dotnet build samples/ReactorGallery/ReactorGallery.csproj -c Release
-p:Platform=x64 -p:RuntimeIdentifier=win-x64` → **0 错误 / 3 个既存警告**
（`WindowsBase` 版本冲突 ×1、`GalleryShell.cs` 可空性 ×2），与改动前一致。

---

## 10. 要真正追平模板速度：落地清单（需单独一轮验证）

目标：把 §7 #1 消掉，让 `Application.Resources` 由 `App.xbf` 编译期物化，
Reactor 不再在启动期程序化构造 `XamlControlsResources` + 合并 467KB 覆盖字典。
历史实测可期待的收益：P3(3123 ms) → P2(767 ms) 量级，即 **约 2.3 s**（Release 热启）；
换算到 AOT 端到端约 **0.5–0.8 s**（本次模板 vs 画廊的差）。

必须在**消费方 app 工程**落地，库的 NuGet 包带不动 XBF（§8）。具体改动：

1. `samples/ReactorGallery/App.xaml`（新增，§2.2 形态）：
   `x:Class="WinUIGalleryReactor.App"`，`<Application.Resources><XamlControlsResources/></...>`。
   把 `WinUI2ThemeOverrides.xaml` 等资源字典也用 `<ResourceDictionary Source="..."/>` 声明，
   让它们一并编译成 XBF（这是把 467KB 文本解析彻底搬出启动期的关键）。
2. `App.cs` → `App.xaml.cs`，类移入 `WinUIGalleryReactor` 命名空间；
   `Package.appxmanifest` 的 `EntryPoint` 改成 `WinUIGalleryReactor.App`，
   `ReactorApp.Run<GalleryShell, App>` 里的类型引用随之改。
3. 入口二选一：
   - **A（完全照抄模板）**：删掉 `Program.cs` 顶级语句，让 `App.g.i.cs` 生成的 `Main` 接管；
     新增 `ReactorApp.Configure(...)`（只设 `Options`、不启动），在 `App()` 里
     先 `Configure` 后 `InitializeComponent()`；诊断/协议注册从 `Program.cs` 移到 `App()`。
   - **B（改动小）**：定义 `DISABLE_XAML_GENERATED_MAIN`（官方开关），保留现有
     `Program.cs` 的 `ReactorApp.Run`。XBF 收益一样，只是 Main 由应用自写。
4. `ReactorApplication` 构造函数：检测 `Resources` 里已存在 `XamlControlsResources`
   时跳过 `BootstrapWinUi2Resources` 中的对应步骤，只补 Reactor 特有覆盖层，
   避免重复合并。
4b. **把建窗提前**（对应 §7 #8 / §6.3）：官方模板的窗口由框架在 `Application.Start`
   阶段建好，`OnLaunched` 只填内容 + `Window.Current.Activate()`。Reactor 现在把
   `OpenWindowCore` 排在 `BootstrapWinUi2Resources` 之后。若走 XBF，资源引导不再
   是重活，这一步自然消失；若暂不走 XBF，也可考虑先 `Window.Current.Activate()`
   让窗口可见、再把资源引导排到首个空闲回调，但**这会改变"控件创建前资源必须就绪"的
   既有约束**（`0xc000027b` 风险），必须单独实测。
5. **必须处理的冲突**：`XamlTypeInfo.g.cs` 会给 `App` 再生成一次
   `IXamlMetadataProvider` 实现，而 `ReactorApplication` 已实现该接口（非 virtual）。
   接口映射会转向派生类，可能绕过 Reactor 的 provider 链导致主题资源解析失败。
   需把基类三个方法改 `virtual` 并让生成代码能覆盖，或在 `App.xaml.cs` 里
   显式把派生实现转发回 `base.GetXamlType(...)`。**这一条必须实测**。
6. `resources.pri`：确认 XAML 编译器产出的 `App.xbf` / `*.xbf` 被拷进 publish 布局，
   且 `makepri new /pr <layout>` 把它们编进索引；`run-ReactorGallery.ps1` 的
   `makepri` 步骤要复核（缺 PRI 会 `0xc000027b`）。
7. 验证链：普通 build → `dotnet publish -p:ReactorAot=true` → 松散注册 →
   `startup.log` 看 `loaded=generated...` / 别名 / HC 延迟 → 同口径测速 ≥5 次 →
   对照本文件 §6 的模板基线。

> 这一步会动消费方工程、清单、入口、元数据 provider 和 PRI 生成链，
> 属于结构性改造，不建议与入口封装混在一轮里做。

---

## 11. 工具链约束：声明式 `App.xaml` 在本构建形态下被阻断（2026-11-13 实测）

§10 的落地清单（消费方 `App.xaml` → `App.xbf` 由框架物化）在**本仓 `dotnet build`
构建形态下不可行**。这不是代码写法问题，是构建管线与工具链的硬约束。

### 11.1 实测结论（逐条可复现）

1. `.NET 10 SDK`（`10.0.403`）本身**不 import** `Microsoft.Windows.UI.Xaml.Common.targets`
   （`grep -rl` 整个 SDK 树无引用）。`UseUwp=true` + `UseUwpTools=true` 只拉到
   `Windows.UI.Xaml` 的 **C# 投影**，不拉 UWP 的 **XAML 编译管线**（`MarkupCompilePass1` /
   `CompileXaml` 目标在普通 `dotnet build` 下根本不存在，报 MSB4057）。
2. 手动 `<Import>` Windows SDK 的 `…\XamlCompiler\Microsoft.Windows.UI.Xaml.Common.targets`
   后，目标确实出现了，但 `CompileXaml` 任务**加载失败**：
   `error MSB4062 … 未能从 Microsoft.Windows.UI.Xaml.Build.Tasks.dll 加载任务 CompileXaml。
   Could not find assembly 'Microsoft.Build.Utilities.v4.0, Version=4.0.0.0'`。
   → 该任务是 **.NET Framework 4.x** 程序集，`dotnet build` 跑在 Core CLR 上无法加载它。
3. `Microsoft.UI.Xaml` 2.8.7 NuGet 的 `build/` + `buildTransitive/` 只处理
   `Microsoft.UI.Xaml.winmd` 的 AppX 打包（`XamlWinmd` / `_FixWinmdCopyLocal`），
   **不提供任何 .NET 兼容的 XAML 编译器目标**。WinUI 2（UWP）没有 WinUI 3 / WinAppSDK
   那种随包分发的 .NET 版 XAML 编译器。
4. `Runtime="CLR4"` 的 `UsingTask` 覆盖**不生效**：导入文件自己注册了 Core 版
   `UsingTask`，调用时仍以当前（Core）运行时注册为准；要真正强制 CLR4，需要把目标复制成
   本地副本并把 `UsingTask` 改成 `Runtime="CLR4"`，且本机**必须有 Framework 任务宿主**
   （即 VS 的 `msbuild.exe` 路径）——这正是官方 UWP 模板的构建方式，与本仓
   `dotnet build` + 松散注册 + AOT 的形态不兼容。
5. `$(ProgramFiles(x86))` 在 MSBuild 里解析为**空**（环境变量名带括号被 sanitize）；
   须改用 `$(WindowsSdkDir)`（已验证解析为 `C:\Program Files (x86)\Windows Kits\10\`）。

### 11.2 含义

- **§7 #1 / §10 的"声明式 App.xbf"对齐，在本构建模型下无法落地。** 真正能编译 App.xaml
  的是 Visual Studio 的 Framework `msbuild.exe`（或 WinUI 3 / WinAppSDK 的 .NET 版
  XAML 编译器），两者都不在 `dotnet build` / `dotnet publish` 路径上；而本仓的 Native AOT
  必须走 `dotnet publish`，更不可能用 Framework msbuild。
- 因此 **Reactor 当前的程序化资源引导不是缺陷，而是该构建形态下的唯一可行路径**。
  之前把它当成"与官方模板的差距"是误判——官方模板之所以能声明式，是因为它用 VS
  Framework msbuild 构建；我们改用 `dotnet build` 做松散注册 + AOT 时，这条路就被
  工具链关上了。
- 这也解释了 `samples/UWPTemplate/` 那套基准为何能声明式：它是用 VS 构建、内嵌 XBF 的
  标准 UWP 包，与本仓"dotnet build + 松散注册"不是同一种构建形态，不能直接照搬其入口。

### 11.3 对半秒目标的修正（关键）

§10 估计的"P3→P2 约 2.3 s / AOT 端到端 0.5–0.8 s"收益，**已过期**：那是基于 P3 早期
"程序化 new XamlControlsResources + XamlReader.Load 大字典"的基线。本仓随后已把主题加载
从 119 ms 砍到 **22 ms**（XBF 快路径 + 别名零枚举，见 `WinUI2ThemeResources` /
`Reactor.ThemeXbf.targets`），程序化路径本身已不再是热点。

**剩下的半秒鸿沟不在资源编译，而在框架冷启动与窗口时序：**
- MAIN→THEME_APPLY 框架冷启动段约 **515 ms**（早期 profiling，Activation / CsWinRT /
  WinUI2 运行时首次触达），这是 .NET UWP + CsWinRT 的固有开销，App.xaml 对齐动不了它。
- §7 #8 / §6.3：**窗口创建被排在资源引导之后**——实测 `ActivateApplication` 73–379 ms
  就返回，窗口却到 1439–3669 ms 才可见。这段空白是 Reactor 启动链
  `OnLaunched → StartPrimaryUi → BootstrapWinUi2Resources → OpenWindowCore →
  new ReactorWindow → MountAndActivate` 的顺序造成的，与是否声明式加载资源无关。
- 首帧渲染（主题/控件默认样式首次真正解析 `ms-appx:///`）。

所以"把 appxaml 逆向出来"**不会带来半秒**，因为它只替换了现在只占 22 ms 的那一步；
真正要打的是 MAIN→THEME_APPLY 的 515 ms 与 §7 #8 的窗口时序。这两项是**代码/启动链
层面的优化**（例如把 `OpenWindowCore` / `Window.Activate()` 提前到资源引导之前或并行，
且须守住"控件创建前资源已就绪"的既有约束以免 `0xc000027b`），而不是 XAML 编译层面的对齐。

### 11.4 本仓已保留的可落地部分

- §9 的**入口形状对齐**仍有效、`dotnet build` 绿灯：`ReactorApp.cs` 的
  `StartXamlApplication<TApp>()`（`Application.Start` 回调与官方生成 `Main` 逐字一致）、
  `ReactorApplication.AppXaml.cs` 的 `InitializeComponent()` 等价封装（仅 `_contentLoaded`
  + DEBUG 钩子）。这部分不依赖 XAML 编译器，是纯代码层面的正确性对齐。
- 消费方 `App.xaml` / `EntryPoint` 改写 / `DISABLE_XAML_GENERATED_MAIN` 等"声明式资源"
  改动已**回退**：它们是 §10 的产物，在 `dotnet build` 下 inert（App.xaml 被当普通文件
  忽略、不产出 `App.g.i.cs`/`App.xbf`），且改 `EntryPoint="WinUIGalleryReactor.App"` 还会
  动到运行时激活入口，存在风险。回退后仓库恢复为已知可运行的基线。

### 11.5 将来的可行路径（若仍要声明式 App.xaml）

| 路径 | 做法 | 代价 |
|---|---|---|
| A. 切到 VS Framework `msbuild.exe` 构建本 sample | 用 `msbuild.exe` 代替 `dotnet build` 编译 XAML（Framework 任务可加载） | 与 `dotnet publish` + AOT 冲突；本仓运行/测速脚本都要改；且 AOT 仍需 `dotnet publish` |
| B. 把 sample 迁到 WinUI 3 / WinAppSDK | 那里随包分发 .NET 兼容 XAML 编译器，App.xaml 是一等公民 | 平台从 UWP 变 WinUI 3（桌面），与"UWP 移植"前提冲突，偏离目标 |
| C. 接受程序化引导，转攻框架冷启动 + 窗口时序 | 保持现状，优化 MAIN→THEME_APPLY 与 §7 #8 | 推荐：不碰构建形态即可推进，且正是半秒鸿沟所在 |

---

## 12. 复现命令

```bash
# 0. 包与 PRI
makepri.exe dump /if "...\UWPTemplate\UWPTemplate.pri" /of template-pri.xml /o

# 1. 反编译 XAML 编译器的代码生成模板（权威源头）
D="C:\Program Files (x86)\Windows Kits\10\bin\10.0.28000.0\XamlCompiler\Microsoft.Windows.UI.Xaml.Build.Tasks.dll"
ilspycmd "$D" -t Microsoft.Xaml.XamlCompiler.CodeGenerators.CSharpAppPass1
ilspycmd "$D" -t Microsoft.Xaml.XamlCompiler.CodeGenerators.CSharpPagePass1
ilspycmd "$D" -t Microsoft.Xaml.XamlCompiler.CodeGenerators.CSharpTypeInfoPass2

# 2. 真实生成代码（本机已有构建产物）
cat "$TEMP\startup-bench\P1\obj\x64\Release\net10.0-windows10.0.26100.0\win-x64\App.g.i.cs"

# 3. 端到端测速
powershell -ExecutionPolicy Bypass -File tools/measure-app-startup.ps1 -Runs 5
```

---

## 13. 纯 Reactor 模板 A/B（把模板 xaml 换成纯 Reactor，比速度）

### 13.1 动机与做法
用户要求「UWPTemplate 进仓库，把 xaml 换成纯 reactor，比速度」。目标不是把模板 App.xaml 塞进
Reactor（那条路被 Framework 4.x XAML 编译器墙挡死，见 §11），而是**用纯 Reactor 重写同一份极简
UWP 模板 Surface**，跑 Reactor 的启动链 + `BootstrapWinUi2Resources`，再和两份基线同口径比。

- 仓库里 `samples/UWPTemplate/` 只是官方模板的松散资源桩（Assets/Strings，**没有任何 .cs/.xaml**），
  真正的 `UWPTemplate.exe`（508ms 基线）当初是 VS 构建的声明式 XBF MSIX。
- 新建 `samples/UWPTemplate.Reactor/`：纯 Reactor 工程，**无 App.xaml、无 XAML 编译器**，
  UI 全用 Reactor 的 C# DSL 写在 `ReactorTemplateRoot : Component`（`VStack` + 两段 `TextBlock`）。
  入口沿用 ReactorGallery 形状：`Program.cs` 顶级语句 `ReactorApp.Run<ReactorTemplateRoot, App>(...)`，
  `App : ReactorApplication`（global 命名空间）。注册脚本 `samples/run-UWPTemplate.Reactor.ps1`
  照搬 `run-ReactorGallery.ps1` 的清单补全 + 资源拷贝 + `makepri` + `Add-AppxPackage -Register`。
- 关键：该工程用 **UWP Application 入口**（`EntryPoint="App"`），与原模板同激活模型；而 ReactorGallery
  用的是 **FullTrustApplication（Win32）入口**——这点差异决定了下面 `call` 指标的含义不同。

### 13.2 同口径测速（tools/measure-app-startup.ps1，activate→可见，各 4 次，2026-11-13）

| 应用 | 配置 / 入口 | activate→可见 均值 | call（激活返回） | call≈可见？ |
|---|---|---|---|---|
| 原 UWPTemplate（控制组） | **AOT** / UWP App | **508ms**（400–610） | 391–602ms | ✅ 同步 |
| **纯 Reactor UWPTemplate（新）** | **AOT** / UWP App | **706ms**（377–1359） | 373–1179ms | ✅ 同步 |
| ReactorGallery | Release JIT / FullTrust | 2546ms（1952–4034） | 94–478ms | ❌ 差 ~2.3s |

Debug/JIT 与 Release/JIT 也测过（均值 1219 / 1842ms），但因原模板与画廊基线分别是 AOT / Release，
最终以 **同为 AOT** 的「原模板 vs 纯 Reactor 模板」为公平对照。

### 13.3 读数
- **纯 Reactor 极简模板（AOT）热态 525/562/377ms，与原模板 400–610ms 几乎相等**；均值 706 被
  run1 冷启 1359 拉高。即**同样极简 UI 下，纯 Reactor 启动链只比声明式模板慢 ~0–200ms**——
  Reactor 的「xaml/资源引导」开销可忽略（资源引导本身仅 22ms，§资源优化）。
- 纯 Reactor 模板 `call≈可见`（同步，无间隙）；而画廊 `call` 94–478ms 就返回、窗口却再等 2.3s——
  这是 §7#8 的**窗口时序差**，根因是画廊的 **FullTrust 激活模型把建窗推到激活返回之后**。
  纯 Reactor 模板用 UWP App 入口（建窗在激活内同步完成），**不出现该间隙**。

### 13.4 结论
「把 xaml 换成纯 reactor 比速度」的答案：**Reactor 启动机制本身没问题**（极简 UI 下 ≈ 声明式模板）。
画廊的 2.5s 不是 xaml/资源引导，而是（1）它自己的重 UI 内容（NavigationView + 121 个控制页）+
（2）§7#8 的 FullTrust 窗口时序差。三个变量——Reactor 机制 / UI 重量 / 窗口模型——被干净分开。

### 13.5 后续
真正的杠杆在 §7#8：让画廊的建窗在激活内同步完成（对齐纯 Reactor 模板的 UWP App 入口形态），
预计能把画廊从 2.5s 拉近到「纯 Reactor 模板(706ms) + 重 UI 增量」量级。这是下一阶段优化目标，
不在本 A/B 范围内。

### 13.6 资源/配置原样迁移（修图标模糊，2026-11-13）
初版纯 Reactor 模板图标模糊：当初只拷了 `*.scale-100.png` 一套，且 manifest 引用时带了
`.scale-100` 后缀。高 DPI（scale-200）屏找不到对应尺度，只能把 scale-100 放大 → 糊。
修复（与已安装原 UWPTemplate 安装包 `28AE62C8.FurryXiyi.UWPTemplate_4.0.1.0` 原样对齐）：
- `Assets/` 整套从原安装包拷入（52 文件，含 scale-100/125/150/200/400 及 SmallTile/LargeTile/
  SplashScreen 全变体），替换此前残缺的 stub 资源。
- manifest 引用名**去掉 `.scale-100` 后缀**（`Assets\Square150x150Logo.png` 等），由 makepri
  按屏选最匹配尺度 → 锐利。
- 补原模板配置：`Capabilities` 加 `internetClient`；`Resources` 加 `ZH-CN`（与 EN-US 并列）；
  `VisualElements` 补齐 `DefaultTile` 的 `Square71x71Logo=SmallTile.png` / `Square310x310Logo=LargeTile.png`，
  与原模板视觉元素一致。
- csproj 资源包含由逐条 `scale-100` 改为 `Assets\**\*`，避免增量构建缓存旧列表（已 `rm bin/obj` 强制重估）。
- 注：注册脚本 `run-UWPTemplate.Reactor.ps1` 本就从**工程源 Assets** 拷资源进布局再 makepri，
  故发布布局缺 Assets 属正常，无需改动脚本。
- 重注册验证：包状态 Ok，1 次冷启 activate→visible=1702ms（首跑冷效应，热态仍 ~500ms），无 0xc000027b。

**XAML 页面（Pages/Ui/Dialogs）的页面内容**已在 §13.7 用 Reactor C# DSL 完整复刻——不是「原样」
搬 .xaml（本工程故意不带 XAML 编译器，§11 的 Framework 4.x 墙；且仓库里那份是空桩），而是逐一
对照参考仓库的 XAML 源码，按控件 / 文案 / 交互 / 主题逻辑等价重写为纯 C# 组件。

### 13.7 UI 完全对齐 + 决定性对照（2026-11-13）

#### 13.7.1 源码来源
原模板 UI 源码不在本仓、也不在已安装 MSIX（UI 编进程序集），最终在
`C:\Users\gold\source\repos\UWP-Blank-Template\UWPTemplate\` 找到全套：
`App.xaml(.cs)` / `MainPage.xaml(.cs)` / `Pages/HomePage.xaml(.cs)` /
`Pages/SettingsPage.xaml(.cs)` / `Dialogs/ExternalOpenDialog.xaml(.cs)`，
以及 `UWPTemplate.Package/Strings/{en-US,zh-CN}/Resources.resw`（真实文案）。

#### 13.7.2 落地：6 个纯 C# 文件，零 XAML
| 文件 | 对应原模板 | 内容 |
|---|---|---|
| `TemplateState.cs` | `App.xaml.cs` | `SettingsManager`（JSON 文件持久化，**AOT 安全**：`[JsonSerializable]` 源生成上下文 `AppSettingsJsonContext`）+ 主题/材质/导航位置/声音状态 + `Changed` 广播 |
| `AppShell.cs` | `MainPage.xaml(.cs)` | 标题栏（图标+名称、`ExtendViewIntoTitleBar`、`SetTitleBar`、`CustomizeTitleBar` 按主题设按钮色）+ `NavigationView`（Home 项 + `IsSettingsVisible` 内置 Settings + 左/顶 `PaneDisplayMode`）+ 内容切换 + `ContentDialog` 外部链接确认（`Primary=No`/`Secondary=Yes`→`Launcher.LaunchUriAsync`）+ 根元素 `RequestedTheme`/`Backdrop(Mica\|DesktopAcrylic)` |
| `HomeComponent.cs` | `HomePage.xaml` | 欢迎语 `Welcome to the homepage, this is a UWP template app` + `Join on GitHub` 按钮→外部链接确认 |
| `SettingsComponent.cs` | `SettingsPage.xaml` | Appearance（主题 / 材质 / 导航位置）、Sound（控制声音开关）、About（版本 / 版权 / QQ Group / Discord Channel / Send Feedback）——CommunityToolkit 的 `SettingsExpander`/`SettingsCard` Reactor 无对应控件，用 `Expander` + `Border` 卡片等价复刻 |
| `App.cs` / `Program.cs` | `App.xaml` 入口 | `App()` 里 `TemplateState.Load()`；`ReactorApp.Run<AppShell, App>(...)` |

写法沿用画廊范式：`Component`/`Component<T,TProps>`（`Props` 取参传 `Action<string> OpenExternal`）、
`UseState`/`UseEffect`（订阅 `TemplateState.Changed` 重渲染）、`with { ... }` 设 `with` 属性。
踩过的编译坑（均已修）：`Grid(columns, rows, children)` 是**位置参数**、命名参数顺序会触发 CS8323；
`Color` 需 `Windows.UI.Color`；`Package.Current.Logo` 须在 `OnMount` 里转 `BitmapImage` 才显示。

#### 13.7.3 构建 / 注册 / 启动验证
- `dotnet build -c Debug`：0 错误。
- `dotnet publish -c Release -p:ReactorAot=true`：**EXIT=0**（唯一 `IL2036` 是关于
  `XamlMetaDataProvider` 的 `DynamicDependency`，本工程无 XAML 编译器，良性，见 §11）。
- `run-UWPTemplate.Reactor.ps1 -Aot`：makepri + 松散注册，包状态 **Ok**。
- 单次启动：`VISIBLE`、`hr=0x00000000`、标题 `UWP Template (Reactor)`、**无 0xc000027b**，
  2145ms（刚重注册的冷启首跑）。完整 UI（`NavigationView`/`ContentDialog`/Mica/文件 IO/AOT JSON）
  全部正常挂载。

#### 13.7.4 决定性对照：完整 UI 对完整 UI（同为 AOT、同为 UWP App 入口）
`tools/measure-app-startup.ps1`，activate→可见，各 4 次，2026-11-13 同机同脚本：

| # | 应用 | UI | 配置 / 入口 | 均值 | 热态 | call≈可见？ |
|---|---|---|---|---|---|---|
| 1 | 原 UWPTemplate | **完整** | AOT / UWP App | **508ms** | 400–610 | ✅ 同步 |
| 2 | 纯 Reactor 模板（§13.2，占位 UI） | 2 行文字 | AOT / UWP App | 706ms | 377–562 | ✅ 同步 |
| 3 | **纯 Reactor 模板（本轮，完整 UI）** | **完整** | AOT / UWP App | **943ms** | **743–897** | ✅ 同步（8–9ms） |
| 4 | ReactorGallery | 121 控制页 | Release JIT / **FullTrust** | 2546ms | 1952–4034 | ❌ 差 ~2.3s |

本轮 4 次原始值：1241 / 891 / 897 / 743（call 1067 / 883 / 889 / 734）。

#### 13.7.5 读数（修正 §13.4，把「重 UI」从推测变成量化）
1. **UI 重量的真实代价 ≈ +240ms**：#2（占位 UI）706ms → #3（完整 UI）943ms，均值 +237ms；
   热态中位数 ~500 → ~870，约 +200–370ms。这就是 `NavigationView` + 设置页 + 对话框 +
   主题/材质 + 设置文件 IO 的运行时构造成本，是**本轮新测出的第三个变量**。
2. **公平对照 #1 vs #3**：完整 UI 对完整 UI，纯 Reactor 均值慢 ~435ms；但 #1 是长期预热的
   已安装包、#3 是刚重注册（run1 冷启 1241 拉高均值），**稳态热态差约 150–300ms**
   （400–610 vs 743–897）。这部分更接近「运行时用 C# 构造控件树」对「框架装载预编译 XBF」
   的差 + §13.3 的固定引导税，**不是资源引导（22ms）**。
3. **最关键：#3 依然 `call≈可见` 同步**（热态 3 次仅差 8–9ms）。UI 已经做到和原模板一样
   丰富，却**完全没有画廊那 ~2.3s 的空白**。这直接排除了「Reactor UI 太少/太轻所以才显得快」
   以及「UI 一多就会拖出间隙」两种解释——画廊 2546ms 的唯一主因仍是 **§7#8 的 FullTrust
   窗口模型**（建窗被推到激活返回之后）。
4. **三个变量彻底分离**：Reactor 固定引导税 ~0–200ms（§13.3）+ UI 重量 ~240ms（本轮）+
   FullTrust 窗口时序差 ~2s（§7#8）。前两项加起来撑不起画廊的 ~2s 空白。

#### 13.7.6 结论
用户要求的「把 UI 也完全对齐」已落地：外观（全套多尺度图标 + 清单配置，§13.6）、
页面内容（本轮 6 个 C# 文件复刻全部 XAML 页面）、交互（导航 / 主题 / 材质 / 设置 / 外部链接
确认）均与原模板一致，且 **AOT + 松散注册下启动可见、无 `0xc000027b`**。
同时这组对照把 §13.4 的结论坐实并量化：Reactor 机制与 UI 重量的代价是**有界的百毫秒级**，
画廊 2.5s 的杠杆只剩 §7#8 窗口时序——下一阶段应让画廊改用 UWP App 入口形态（在激活内
同步建窗），而非继续在资源/UI 上做文章。

> **§13.7.4 / 13.7.5 的速度数字已作废**：那两轮测量跑在下面 §14 发现的「角色别名重复计算」之上，
> 943ms 里含约 270–370ms 的纯冗余。修复后的同口径数字见 §14.4。

---

## 14. 启动链分解：迟钝的真因与「半秒」达成（2026-11-14）

### 14.1 问题与做法
用户回到启动速度问题：「为什么还是这么迟钝」「为什么行为不和 App.xaml 完全对齐」。
此前只有端到端墙钟（activate→窗口可见），无法归因。本轮在框架启动链里加一层
**零侵入分阶段计时**，把 600~1100ms 拆开，而不是继续猜。

新增 `src/Reactor/Hosting/StartupTiming.cs`：

- `Mark(name)` 只做一次 `Stopwatch.GetTimestamp` + 一次 `StringBuilder` 追加（微秒级）；
  全部调用点用 try/catch 包住，计时器本身不能把启动带崩。
- 文件 IO 只在 `Window.Activate()` 之后**异步做一次**（`ThreadPool`），写包私有
  `LocalState/startup-timing.log`，每次启动覆盖。`REACTOR_STARTUP_TIMING=0` 可整条关闭。
- 首行 `PROCESS_AGE_MS` 用 `Process.StartTime` 估算「OS 建进程 → 托管第一行」。
- 埋点覆盖：`MAIN_RunOnSta` → `InitProcess` → `Application.Start` 回调 →
  `ReactorApplication` ctor → `BootstrapWinUi2Resources` 四个子段 → `OnLaunched` →
  `StartPrimaryUi` → `OpenWindowCore` → `ReactorWindow` ctor 四段 →
  `MountAndActivate` → `RENDER_LOOP` → `WINDOW_ACTIVATED`。

### 14.2 优化前的分解（Native AOT Release，热态，t 为进程内相对毫秒）

| 段 | dt | 说明 |
|---|---|---|
| PROCESS_AGE | 30–50 ms | OS 建进程 → 托管入口，平台固有 |
| `Options_built` → `AppStart_callback_enter` | 47–73 ms | `Application.Start` 内部（XAML 框架初始化） |
| `BOOTSTRAP_xamlTypeInfo_initialized` | 9–13 ms | |
| `BOOTSTRAP_xamlControlsResources_merged` | 30–78 ms | 合并 WinUI 2 平台字典 |
| `BOOTSTRAP_themeResources_installed` | 6–10 ms | 主题覆盖字典（§7 的 22ms 快路径） |
| **`NS_aliases_done`** | **271–310 ms（负载高时 372）** | **角色别名层，头号热点** |
| `NS_probe_done` | 28–37 ms | 纯诊断探针 |
| `NS_subtle_done` / 两个 TitleBar | 4–8 / 1–8 ms | `XamlReader.Load` 文本解析，不是大头 |
| `BOOTSTRAP_namedStyles_done` → `ONLAUNCHED_enter` | 82–116 ms | 平台内部（首个控件样式解析），非本仓代码 |
| `RW_CTOR` | ~20 ms | 建窗 |
| `RENDER` | 55–90 ms | 首帧控件树 |
| `WINDOW_ACTIVATED` | t ≈ 521–598 ms | 与外部墙钟吻合（差 ~80ms 是合成器显示） |

**§7 记的「资源引导 22ms」口径不完整**：那只算了 `WinUI2ThemeResources.Install` 的
load/alias/merge，没有把紧随其后的 `SelfContainedNamedStyles.EnsureRegistered` 算进去。
后者才是当时最大的单项开销。

### 14.3 根因：同一批别名在启动期算了两遍（与 XAML 管线无关）

- `WinUI2ThemeResources.AddRoleAliases` 已把 **20 个角色别名 × 3 主题**解析完，写入
  `overrides.ThemeDictionaries[theme]` 并合并进 `Application.Resources`
  （走编译期字面值 / O(1) 快路径，`snap:0`，只花 ~8ms）。
- `SelfContainedNamedStyles` 里另有一份**逐字相同**的别名表
  （`SubtleAliases` 12 条 + `TitleBarAliases` 8 条），却又从头
  `FindThemeBrush` 把这 60 个画刷重算一遍：每次都递归遍历整棵
  `MergedDictionaries` 资源树，并为每份主题子字典建一次自身条目快照
  （1283–1718 条逐条跨 WinRT 边界）。
- 这正是「没和官方 App.xaml 对齐」的**可观测代价**：官方把这一层编译进 XBF，
  启动期零计算；我们缺编译产物，只能用 C# 重做编译器的活，**还做了两遍**。
- 另有 `ProbeAnimatedIcon`：7 次 `XamlReader.Load` + 多个控件实例化的只读探针，
  结果只被画廊 Debug 自检读取，Release/AOT 启动也照跑。

### 14.4 修复（三处，均不改视觉语义）

1. `WinUI2ThemeResources` 新增托管 `ConcurrentDictionary<(theme, alias), Brush>`；
   `AddRoleAliases` 写入资源树的同时登记**同一个 Brush 实例**（高对比度延迟补装覆盖
   HighContrast 组）。公开 `TryGetResolvedRoleBrush` 供下游复用，纯托管查表、零 WinRT 跨界。
2. `SelfContainedNamedStyles.EnsureRegistered` 的别名层改为优先复用该表；仅当某主题
   因高对比度延迟补装暂缺别名、或 `Install` 失败时，才回落到原资源树查找，并按
   `(theme, semantic)` 批次内记忆化避免重复递归。`reuse/recomputed` 计数写进诊断键与计时日志。
3. `ProbeAnimatedIcon` 移出 Release 启动路径（DEBUG 或
   `REACTOR_ANIMATED_ICON_PROBE=1` 才执行），结果键写 `skipped(...)`。

> bundle 的 20×3 个别名键、三套 ThemeDictionaries、Style 层结构**全部保持不变**，
> 只是值改用资源树里已合并的同一批画刷实例 —— 与 XAML 里 `StaticResource` 别名
> 指向同一实例的语义一致，比原先各自新建副本更贴近官方。

### 14.5 同机同脚本 A/B（`tools/measure-app-startup.ps1`，activate→可见，AOT，各 5 轮）

| | 配置 | 热态原始值 | 热态均值 |
|---|---|---|---|
| 优化前 Reactor 模板 | AOT / UWP App / 完整 UI | 932 / 975 / 1076 / 1120 / 1135 ms | ~1050 ms |
| **优化后 Reactor 模板（A2 组）** | 同上 | **435 / 441 / 462 / 491 / 511 ms** | **468 ms** |
| 原声明式 UWPTemplate（B 组，同时段） | AOT / UWP App / 完整 UI | 390 / 413 / 433 / 465 / 626 ms | **465 ms** |

刚重注册的 A 组首跑仍有 1718–2159ms 冷启效应（与 §13.2 一致），**稳态看 A2/B 两组**。

优化后计时日志（末轮，t 为进程内相对毫秒）：

```
# PROCESS_AGE_MS=32.85
t199.02 NS_enter
t199.51 dt0.49 NS_aliases_done(reuse=60/recomputed=0)   ← 原 271~310ms
t212.19 BOOTSTRAP_namedStyles_done                       ← 探针 0.12ms（原 28~37ms）
t299.30 dt87.11 ONLAUNCHED_enter                         ← 平台内部段
t374.14 dt51.08 RENDER_done
t374.18 WINDOW_ACTIVATED
```

`reuse=60/recomputed=0` 是零回退的硬证明：60 次查找全部命中复用表。

### 14.6 结论

- 「迟钝」不是 XAML 编译、不是窗口时序、也不是首帧 UI 重量，**是我们自己在启动期把
  同一批角色别名算了两遍**。删掉第二遍后，稳态端到端从 ~1050ms 降到 ~468ms，
  与声明式原模板 465ms **基本持平**，半秒目标达成。
- 剩余 ~374ms 托管段里：`Application.Start` 前 62ms、平台字典合并 33ms、
  `BOOTSTRAP→ONLAUNCHED` 87ms、首帧 RENDER 51ms、建窗 ~20ms —— 官方模板同样要付
  平台与首帧成本，继续抠这些段的边际收益很小。
- 「和 App.xaml 完全对齐」的准确边界：入口回调已逐字对齐（§11.4），**资源物化**
  仍不等价 —— 官方由框架原生物化 `App.xbf`，不经过托管 `Resources` getter；本仓缺
  该编译产物，只能在 UI 队列里程序化合并（构造期读 `Resources` 实测 0x8000FFFF →
  `0xc000027b`）。要 100% 对齐必须换构建形态（VS Framework MSBuild 或 WinUI 3），
  与 `dotnet publish` + Native AOT 冲突，本轮按用户要求不动。当前做法是
  **行为等价 + 把重复劳动删干净**，而非宣称完全对齐。
- 验证范围：AOT publish 0 错误、`ReactorGallery` Release 0 错误、松散注册包状态 Ok、
  15 次激活全部 `hr=0x00000000` + `VISIBLE`、无 `0xc000027b`。
  **未做截图级视觉复核**；复用的是已合并进资源树的同一批画刷实例。

### 14.7 复现

```bash
dotnet publish samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Release \
  -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:ReactorAot=true
powershell -ExecutionPolicy Bypass -File samples/run-UWPTemplate.Reactor.ps1 -Aot
powershell -ExecutionPolicy Bypass -File tools/measure-app-startup.ps1 -Runs 5 \
  -PackageName Microsoft.UI.Reactor.UwpTemplate -ProcessName UwpTemplateReactor
# 计时日志：%LOCALAPPDATA%\Packages\Microsoft.UI.Reactor.UwpTemplate_*\LocalState\startup-timing.log
# 关闭计时：REACTOR_STARTUP_TIMING=0
```

## 15. 还能优化吗：无 XAML 编译管线下的天花板（2026-11-14）

### 15.1 问题与方法

§14 追平后继续问「还能不能再快」。做法是把 §14 的埋点再拆细
（`RENDER_phase(tree/reconcile/effects)`、`XamlControlsResources` 构造与 Add 分离、
`BOOTSTRAP_exit`），并用**受控延迟实验**判定启动链上哪些段是真正的关键路径。

> 传参坑：UWP 进程不继承调用方 shell 的环境变量。`$env:XXX` 与 `setx` 都传不进
> 松散注册的应用，实验改为读写应用私有 `LocalState/startup-delay.txt` 才生效。
> 同理，`StartupTiming` 文档里的 `REACTOR_STARTUP_TIMING=0` 在这种激活形态下
> 也不生效（需要改成读文件或编译期开关才能真正关闭）。

### 15.2 受控延迟实验：引导回调在关键路径上

在引导回调末尾人为 `Thread.Sleep` 0 / 80 / 160 / 240ms，观察 `ONLAUNCHED_enter`：

| delay | BOOTSTRAP_exit | ONLAUNCHED_enter | 间隔 |
|---|---|---|---|
| 0 | t209.23 | t308.23 | 99.0ms |
| 80 | t271.62 | t345.04 | 73.4ms |
| 160 | t470.62 | t589.86 | 119.2ms |
| 240 | t436.88 | t537.14 | 100.3ms |

结论：`ONLAUNCHED ≈ BOOTSTRAP_exit + ~100ms`，引导回调**不是藏在平台准备期里的
免费预算**，它的每一毫秒都等量推后 OnLaunched。所以压引导内部有收益；但把工作
从引导挪到 OnLaunched 之后只是等量后移，净收益为零（据此否掉了这一类方案）。

### 15.3 优化后的完整分解（Native AOT 热态，t 为进程内相对毫秒）

| 段 | 耗时 | 归属 |
|---|---|---|
| OS 建进程 → 托管入口 | 27–51ms | 平台共同 |
| `Application.Start` 内部 | 39–75ms | 平台共同 |
| 引导回调前的 UI 队列等待 | 32–54ms | 平台共同 |
| 元数据 provider `Initialize` | ~9ms → **0.02ms** | 已提前（唯一保留的净收益） |
| `new XamlControlsResources()` | 30–44ms | 无编译产物时必须运行时构造 |
| `MergedDictionaries.Add` | 0.25–16ms | 波动大，多数轮次 <1ms |
| `WinUI2ThemeResources.Install` | 6–8ms | 主题覆盖字典（XBF 快路径） |
| 命名样式 3 次 `XamlReader.Load` | 12–18ms | 样式别名的运行时解析 |
| **BOOTSTRAP_exit → ONLAUNCHED** | **73–157ms** | 平台共同，不可重叠 |
| 建窗 `ReactorWindow` ctor | 12–22ms | 框架 |
| 首帧 tree build | 2–7ms | 框架 |
| **首帧 reconcile** | **31–87ms** | 控件树运行时物化，结构性代价 |
| effects / `Window.Activate()` | ~0ms | — |

### 15.4 三条候选路径的实测结论（两条被平台否决）

1. **控件资源字典预热到 `Application.Start` 之前** —— `XamlControlsXamlMetaDataProvider
   .Initialize()` 成功（纯托管静态注册），但 `new XamlControlsResources()` 抛
   `COMException`（XAML 运行时尚未物化 App，与 §11 的 `E_UNEXPECTED` 同源）。
   失败路径还倒贴 33.5ms；`BOOTSTRAP` 里构造仍要 43.9ms。**只保留 Initialize 提前**，
   日志硬证据 `BOOTSTRAP_xamlTypeInfo_initialized dt0.02`，净省约 9ms；其余回退。
   把构造挪进 `Application.Start` 回调同样无收益：回调时长等量推后 `BOOTSTRAP_enter`。
2. **在引导回调内提前建窗**（重叠平台那 ~100ms）—— 探测到
   `BOOTSTRAP_windowCurrent=present`，看起来可行；但 6 次激活全部
   `hr=0x80040905 / TIMEOUT / pid=0`，计时日志不更新，平台不接受 OnLaunched 之前的
   窗口激活。关掉开关后首轮仍有 15s 残留超时、第二轮才恢复。**已回退**。
   这条路同时会破坏 `PrelaunchActivated` 与 `LaunchActivatedEventArgs`，即使能跑也
   不再与官方模板对齐。
3. **把工作从引导回调挪到 OnLaunched 之后** —— 由 §15.2 直接证伪，净收益 0。

### 15.5 保留的改动

- `ReactorApp.StartApplication`：`TryPrewarmXamlTypeInfo()` 在 `Application.Start`
  之前完成 provider 静态注册；失败时引导路径自动重做，行为不变。
- 细分埋点：`PREWARM_typeInfo_ok`、`BOOTSTRAP_xamlControlsResources_ctor_done/add_done`、
  `BOOTSTRAP_exit`、`RENDER_phase(tree/reconcile/effects)`。
- 删除：失败的 `XamlControlsResources` 预热、`startup-delay.txt` / `startup-early.txt`
  实验开关、提前建窗原型、`BOOTSTRAP_windowCurrent` 探测。

### 15.6 最终同机交错 A/B（`activate→可见`，AOT，各 10 轮）

| | 均值 | 范围 | 热态典型 |
|---|---|---|---|
| A1 Reactor 模板 | 377ms | 305–515 | 305–355ms |
| B 声明式原模板 | 372ms | 302–463 | 302–415ms |
| A2 Reactor 模板 | 409ms | 331–627 | 331–390ms（末轮 627 为离群） |

30 次激活全部 `hr=0x00000000` + `VISIBLE`，无崩溃日志。机器整体比 §14.5 那轮快
（当时 468 / 465ms），**同口径下仍是持平**，§14.5 的绝对数字不应跨会话比较。

### 15.7 天花板判断

在「无 XAML 编译产物」+「保持官方激活语义与完整首帧 UI」两个约束下，剩余可抠的
只有 **10–30ms 量级**：合并 3 次 `XamlReader.Load`（约 10ms）、精简 `ApplyChrome`
（约 12ms）、裁剪首帧元素（约 20ms 但会改变首帧内容）。这些收益已小于本机的
轮次波动（±100ms），投入产出比很低。

要再往前跨一大步，只有三条路，每条都突破上述约束之一：

- **引入编译产物**（`App.xbf` / 预编译控件树）：被 §11 的工具链结论封死
  （Core MSBuild 加载不了 Framework 4.x `CompileXaml`），且与 Native AOT 冲突。
- **改窗口呈现模型**：先 `Activate()` 一个占位/骨架窗口再填内容，可把"可见"提前
  上百毫秒，但那是感知速度数字游戏，且 §15.4-2 已证明 OnLaunched 之前激活不被
  平台接受；只能改成 OnLaunched 内先激活占位根，行为不再对齐官方。
- **重做首帧物化**：现在 reconcile 31–87ms 是"运行时逐元素造控件"相对
  "XBF 二进制装载"的结构性差距，本质就是缺编译产物的代价。

**结论：已追平，剩余空间是几十毫秒级；再要数量级提升，本质上仍是要 XAML 管线
或改变行为对齐——这正是用户本轮要求跳过/保留的边界。**

---

## 16. 上游仓库调研 + 官方 XAML 入口完整反编译（2026-11-14）

### 16.1 上游仓库现状（联网实读）

`https://github.com/Furry-Xiyi/UWP-Blank-Template`，默认分支 `master`，HEAD
`08de8a6 同上`。浅克隆后源码只有 2 个工程、12 个源文件；近 15 个提交都是
标题栏高度/亚克力颜色修正，**没有专门的启动性能提交**。

- `README.md` 只有一句「一款有基础页面和主题逻辑的UWP WinUI2.8.7模板」。
- 本地副本 `C:/Users/gold/source/repos/UWP-Blank-Template` 的 remote 指向
  `yunmoxinghe/UWP-Blank-Template`，比上游多出 `QUICK-REFERENCE.md` 与
  `.kiro/steering/*.md`，且 7 个 XAML/CS 文件与上游有差异（标题栏/材质逻辑）。
- `QUICK-REFERENCE.md` 的「🚀 性能优化」只有三条：列表虚拟化（`ListView`/
  `GridView` 而非 StackPanel 循环）、**`x:Load="False"` 延迟加载 ContentDialog**、
  异步操作禁用 `.Result` / `.Wait()`；`winui-code-quality.md:106` 同样要求 `x:Load`。
- **上游源码自己没有用 `x:Load`**：`MainPage.xaml` 的 `BreadcrumbPanel` 只是
  `Visibility="Collapsed"`，BreadcrumbBar + DataTemplate 仍在首帧被创建。
  也没有 `EnablePrelaunch` / `PrelaunchActivated` / `NavigationCacheMode`。
- `UWPTemplate.csproj`：`PublishAot=True`、`DisableRuntimeMarshalling=true`、
  `UseUwp=true`、`net10.0-windows10.0.26100.0`、`Microsoft.UI.Xaml 2.8.7`、
  `CommunityToolkit.Uwp.Controls.SettingsControls 8.2.251219`，并用
  `[JsonSerializable(typeof(AppSettings))]` 源生成上下文保证 AOT 安全。
- `App.xaml.cs`：`App()` 只有 `InitializeComponent()`；`OnLaunched` 里复用
  `Window.Current.Content as Frame`，**只在 rootFrame == null 时** 调
  `LoadSettings()/ApplyTheme()/ApplyMaterial()`，再 `Navigate(typeof(MainPage))`
  + `Window.Current.Activate()`。没有 Prelaunch 守卫（因为从未 opt-in）。

### 16.2 反编译方法与实际产物

`makepri dump` 的 `Basic` 只给 `[Embedded Binary Data]` 占位；**`/dt Detailed`
会输出真实的 Base64Value**。用它拿到包内全部 8 个 XBF 的原始字节：

```powershell
makepri dump /if "...\UWPTemplate\UWPTemplate.pri" /of pri-Detailed.xml /dt Detailed /o
# 解码每个 <NamedResource name="*.xbf"><Candidate><Base64Value>
```

XBF 二进制布局（实读）：`58 42 46 00` = `XBF\0`，其后是大小/版本（ver=2）、
段偏移表（8 字节一项），再是「int32 字符数 + UTF-16LE」的字符串表，最后是
节点流 opcode。所有 8 个 XBF 均为 `XBF\0` / ver=2。

| XBF | 字节 | 说明 |
|---|---|---|
| `App.xbf` | 593 | 字符串表**只有 4 条**：两个 xmlns、`using:Microsoft.UI.Xaml.Controls`、`XamlControlsResources`；节点流尾部另有 `UWPTemplate.App` |
| `MainPage.xbf` | 1821 | 字符串表含 `TitleBarArea` / `ImgAppIcon` / `TitleBarAppName` / `NavView` / `PaneDisplayMode` / `MenuItems` / `NavigationViewItem` / `HomeItem` / `BreadcrumbPanel` / `BreadcrumbBar` / `BreadcrumbNav` / `SubtitleTextBlockStyle` / `ItemTemplate` / `ContentFrame` |
| 其余 6 个 | 670–20942 | HomePage / SettingsPage / ExternalOpenDialog + SettingsCard / SettingsExpander / Generic |

**结论：`App.xbf` 里没有任何控件树**，只有一个「实例化 `XamlControlsResources`
并挂到 Application.Resources」的资源字典节点。

AOT 单文件 `UWPTemplate.exe`（8.7 MB）里没有 IL，但字符串扫描能拿到 XAML
编译器生成的本机方法符号（节选）：

```
Activate_0_XamlControlsResources     Activate_35_MainPage
Activate_40_HomePage                 Activate_49_SettingsPage
Activate_8_ExternalOpenDialog        Activate_11_NavigationView
Activate_34_BreadcrumbBar            Activate_0_SettingsCard
Activate_26_SettingsExpander         Activate_30_Expander
```

结合 §4.2 的真实 `App.g.i.cs`、§4.3 反编译的 `CSharpAppPass1` 生成模板和
§3 的 `App.xaml.cs`，**官方入口的完整行为**是：

```
PE 入口 = XAML 编译器生成的 Program.Main
  └─ Application.Start(p => { DispatcherQueueSynchronizationContext; new App(); })
       └─ App() : InitializeComponent()  ← 只置 _contentLoaded + DEBUG 钩子，无 LoadComponent
  ── 回调返回后、首个 DispatcherQueue 回调之前 ──
       └─ XAML 框架内部物化 App.xbf → 反序列化 Application.Resources
            （唯一节点 = XamlControlsResources；对应 Activate_0_XamlControlsResources）
       └─ OnLaunched：Frame 复用 → 首次建 Frame 时 LoadSettings/ApplyTheme/ApplyMaterial
            → Navigate(MainPage) → 装载 MainPage.xbf（编译期对象图）
            → Window.Current.Activate()
```

### 16.3 反编译后修正的两个判断

1. **§10 里「把 467KB 文本解析搬出启动期能省一大截」的推测不成立**。
   `App.xbf` 只有 593B、一个 `XamlControlsResources` 节点；我们实测的
   `new XamlControlsResources()` 32–45ms 来自 WinUI2 包自身 Generic.xbf 的装载与
   资源索引，**官方同样要付**。把等价 XBF 塞进我们的 PRI 也省不掉这 40ms。
2. **真正的结构性差距是首帧物化**：官方 `MainPage.xbf` 是编译期对象图 +
   `Activate_*` 本机方法；我们 `reconcile` 74–85ms 是运行时逐元素造控件。
   这与 §15.7 的天花板判断一致，且不靠 XAML 编译管线无法消除。

另外两条行为差异：官方构造期不读磁盘（OnLaunched 里才 LoadSettings）；
官方未 opt-in 预启动，所以不需要 `PrelaunchActivated` 守卫——本仓已有守卫，
补上 opt-in 是安全的。

### 16.4 本轮落地（全部不依赖 XAML 编译管线）

| 改动 | 文件 | 依据 |
|---|---|---|
| `DisableRuntimeMarshalling=true` | `UWPTemplate.Reactor.csproj` | 上游 csproj 原样配置，关闭 CsWinRT 运行时封送层 |
| `CoreApplication.EnablePrelaunch(true)`（`Application.Start` 之前） | `Program.cs` | 微软《Handle app prelaunch》推荐；`OnLaunched` 已有 `PrelaunchActivated` 守卫，预启动阶段不建窗。仅 Store 安装 + 系统启发式时生效，**松散注册/测速脚本测不到** |
| `TemplateState.EnsureLoaded()` 从 `App()` 构造移到 `AppShell()` 构造 | `App.cs` / `AppShell.cs` / `TemplateState.cs` | 对齐官方「OnLaunched 首次建 Frame 时 LoadSettings」；幂等，既不占 `Application.Start` 回调也不占首帧 tree |
| ContentDialog 首帧不创建，第一次打开才挂载并保持，`IsOpen` 上升/下降沿驱动 | `AppShell.cs` | 上游文档的 `x:Load="False"` 建议 + 官方 `ExternalOpenDialog` 按需 new；避免卸载与 `ShowAsync` 收尾竞态 |
| `NS_variants(...)` 埋点 | `SelfContainedNamedStyles.cs` | 用于判断样式探测是否有可省的失败尝试 |

### 16.5 评估后否决（有证据）

- **合并 3 次 `XamlReader.Load` 成一个 `ResourceDictionary`**：三个 Style 模板都含
  `x:Name='CommonStates'` / `x:Name='Normal'` 等重名，合并进同一 XAML 文档有
  namescope 冲突风险；fallback 失败尝试还会倒贴解析时间。收益 ~10ms，风险不值。
- **缓存成功变体**：最终计时日志
  `NS_variants(subtle=winui3-setter,back=inline-source,pane=inline-source,attempts=winui3-setter:OK)`
  证明三者**首个变体即成功**，没有失败探测可省，缓存收益为 0。
- 控件资源字典预热 / 提前建窗：§15.4 已实测被平台否决（COMException /
  `0x80040905`）；OnLaunched 内提前 Activate 占位窗口会破坏「首帧即完整 UI」的对齐。

### 16.6 同机测速与验证

**本机负载本轮显著升高**（`PROCESS_AGE_MS` 从上轮 25–30ms 涨到 145ms，原模板
热态由 ~341ms 涨到 637–674ms），绝对数字不可跨会话比较，只看同轮相对关系：

| 组 | Reactor 优化版 | 原声明式模板 |
|---|---|---|
| 最终 A/B 各 5 轮 | 686ms（640–771） | 637ms（507–817） |
| 交错 A1/B1/A2/B2 各 4 轮 | 726 / 742ms | 793 / 659ms（四组均值 734 / 726） |

相对关系仍是**持平或略慢几十毫秒**，与 §15 结论一致；本轮四项改动都是行为/配置
对齐，单项收益在 ±100ms 的轮次噪声内，**不宣称端到端提速**。

最终版进程内计时：`NS_aliases 0.60ms (reuse=60/recomputed=0)`、
`BOOTSTRAP_exit → ONLAUNCHED 130ms`（平台共同段）、`RENDER tree=4.6 /
reconcile=74.3ms`、`WINDOW_ACTIVATED t=538.8ms`。

验证：AOT publish 0 error（仅既有的 `IL2036` 未解析 `DynamicDependency` 警告）、
`ReactorGallery` Release 0 error（2 个既有 nullable 警告）、松散注册包状态 Ok、
全部轮次 `hr=0x00000000` + `VISIBLE`、无崩溃日志。
**未做截图级视觉复核**；ContentDialog 按需挂载只改变首帧是否创建占位元素，
点击打开/再次打开的交互未做自动验证。

### 16.7 复现

```powershell
# 上游源码
git clone --depth 30 https://github.com/Furry-Xiyi/UWP-Blank-Template.git $env:TEMP\uwpt-upstream
# 官方包 XBF
makepri dump /if "$env:ProgramFiles\WindowsApps\28AE62C8.FurryXiyi.UWPTemplate_4.0.1.0_x64__x6xj4k7rkz5f4\UWPTemplate\UWPTemplate.pri" /of pri-Detailed.xml /dt Detailed /o
# AOT 发布 / 注册 / 测速
dotnet publish samples\UWPTemplate.Reactor\UWPTemplate.Reactor.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:ReactorAot=true
.\samples\run-UWPTemplate.Reactor.ps1 -Aot
.\tools\measure-app-startup.ps1 -Runs 5 -PackageName Microsoft.UI.Reactor.UwpTemplate -ProcessName UwpTemplateReactor
# 计时日志
Get-Content "$env:LOCALAPPDATA\Packages\Microsoft.UI.Reactor.UwpTemplate_y0tg80em3rma2\LocalState\startup-timing.log"
```

## 17. 「为什么一直慢 / 是不是少了东西」——入口逐段对照与队列回调 A/B

### 17.1 结论先行

不是漏了某个优化开关或配置。**少的是编译产物**（§16 反编译坐实：官方首页对象图在编译期
变成 `MainPage.xbf` + `Activate_35_MainPage` 本机方法），**多的是一整层运行时物化**。
但本轮 A/B 证明：这层"多出来的"资源引导几乎不占端到端预算 —— 它填进了平台
**固定约 200ms** 的 `Application.Start` 回调返回 → `OnLaunched` 准备期，本来就要空等。
真正剩下的 Reactor 独有开销只有首帧 `reconcile` 74ms 左右。

### 17.2 与官方 App.xaml 入口的逐段对照（AOT 热态，进程内）

| 段 | 官方 | 本仓 | 差额归属 |
|---|---|---|---|
| OS 建进程 → 托管入口 | 共同 | 共同（`PROCESS_AGE` 这轮 85~211ms，机器负载高） | 平台 |
| `Application.Start` 回调 | `new App()` + `InitializeComponent()`（只置 `_contentLoaded`） | 逐字同形，额外 `TryEnqueue(BootstrapWinUi2Resources)` | ~0 |
| 回调返回 → `OnLaunched` | 框架内部物化 593B `App.xbf`（零托管代码） | 平台固定等待 ~200ms，其中跑 80ms 托管引导 | **≈0，见 17.3** |
| 引导内部 | 无 | `XamlControlsResources` ctor 32ms、主题覆盖 7ms、3 次 `XamlReader.Load` 31ms、别名 0.6ms | 落在上一行的等待里 |
| `OnLaunched` → `Activate` | `Frame` + `Navigate` 装载编译期 `MainPage.xbf` | `ReactorWindow` ctor 15ms + `RENDER reconcile` 74ms 逐元素造控件 | **结构性 +60~80ms** |
| 激活 → 外部可见 | 共同 | 共同（外部比 `WINDOW_ACTIVATED` 多 150~250ms） | 平台 / 探测 |

### 17.3 交错 A/B：取消队列回调反而更慢

实验用应用私有目录哨兵文件传参（UWP 不继承 shell 环境变量，§15 已记）；三组交错各 3 轮，
读 `WINDOW_ACTIVATED` 进程内时间点，避开 OS 可见探测噪声：

| 组 | 做法 | `WINDOW_ACTIVATED` 三次 | 均值 |
|---|---|---|---|
| A | 默认（构造期 enqueue 引导） | 425.6 / 577.7 / 400.0 | **467.8ms** |
| B | `startup-sync.txt`：不 enqueue，由 `StartPrimaryUi` 兜底在 `OnLaunched` 内同步引导 | 473.2 / 483.0 / 478.0 | 478.0ms |
| C | B + 跳过 metadata 预热 | 547.2 / 511.6 / 427.5 | 495.4ms |

关键时序证据（B 组）：`APP_CTOR_exit ≈ 110ms` → `ONLAUNCHED_enter ≈ 280~342ms`，
即**平台准备期照样空等 170~230ms**；引导只是被搬到 `OnLaunched` 之后再原样付一遍
（44~50ms），`WINDOW_ACTIVATED` 反而推后。默认组则是
`BOOTSTRAP_exit → ONLAUNCHED_enter ≈ 100~130ms`，引导与平台准备期重叠。

**结论：§15 那句「引导每多 1ms 就等量推后 OnLaunched」是误读**——真正固定的是平台准备期，
引导回调是在这段预算内"搭便车"，不是排在它前面。现有 `TryEnqueue` 设计是优的，
**不改**（实验代码已全部回退，`grep StartupFlag|startup-sync|startup-noprewarm` 无残留）。

> **2026-11-14 复测修正（§19）**：本段结论只在很小一部分上成立。受控延迟 A/B 证明
> 在引导末尾多花 60ms，`ONLAUNCHED` 仍推后约 54ms、`WINDOW_ACTIVATED` 推后约 45ms，
> 平台准备期只吸收约 15ms。引导约 90% 仍在关键路径上，"搭便车 / 免费预算 / 还剩
> 120ms 空闲"的说法作废；`TryEnqueue` 设计仍保留（同步引导实测确实更慢），但理由
> 改为「与平台准备期部分重叠」，而非「完全免费」。

> C 组还暴露一个测量陷阱：哨兵文件读取在 `RunOnSta` 早期首次触碰
> `ApplicationData.Current.LocalFolder.Path`，本身花 18~43ms，因此 C 组的 +17ms
> 不能当作"预热有用"的证据；预热结论仍以 §15.4 为准。

### 17.4 剩下的可动块与天花板

- `reconcile` 74ms：运行时逐元素造控件 vs 编译期对象图，无 XAML 编译产物不可消除（§16.6）。
- `XamlControlsResources` ctor 32ms：WinUI2 包自身 `Generic.xbf` 装载，官方同样要付。
- 3 次 `XamlReader.Load` 31ms：三个 Style 模板共用 `x:Name='CommonStates'`，同一文档
  namescope 冲突，无法合并；变体日志 `attempts=winui3-setter:OK` 说明首个即成功、缓存零收益。
- **唯一新方向（未实施）**：平台准备期约 200ms 里引导只占 80ms，还剩 ~120ms 空闲。理论上可
  把部分首帧控件构造提前塞进去。但 §15.4 已实测「在 `OnLaunched` 之前建窗」被平台拒绝
  （6 次 `0x80040905 / TIMEOUT`）；「只构造控件、不建窗」尚未验证，且会破坏
  `PrelaunchActivated` 与激活参数语义，需先确认可行性。

### 17.5 口径提醒

本轮机器负载明显偏高（`PROCESS_AGE` 85~211ms，正常 25~50ms；冷启首跑 1548ms），
外部 `activate→visible` 561~833ms 全部被整体抬高，**不能与 §15 空闲时段的 300~470ms 跨轮比**。
同机交错只支持相对关系：三组仍在 ±100ms 噪声内，仍是"持平/略慢几十毫秒"。

### 17.6 复现（实验代码已回退，仅保留日志判据）

```powershell
# 默认组日志关键行
Select-String "$env:LOCALAPPDATA\Packages\Microsoft.UI.Reactor.UwpTemplate_y0tg80em3rma2\LocalState\startup-timing.log" `
  -Pattern 'APP_CTOR_exit|BOOTSTRAP_exit|ONLAUNCHED_enter|RENDER_phase|WINDOW_ACTIVATED'
```

## 18. 「.NET 不支持自定义构建流程吗 / 我们正确封装所有行为了吗」

### 18.1 先更正措辞：支持，而且本仓已有三处

之前多轮说的「工具链堵死」**说窄了**。被堵的只是一种具体形态：**把微软现成的
`CompileXaml` 任务（.NET Framework 4.x 程序集）加载进 Core MSBuild 进程**。
§7.6 记录的三条死因是 `MSB4062 (Microsoft.Build.Utilities.v4.0)` → 类型标识
`MSB4061` → 补类型转发外观后仍被判定为 Framework 任务走进程外执行、同一句
`MSB4061`。这**不等于 .NET 不能自定义构建流程**。本仓正在用的：

| 机制 | 位置 |
|---|---|
| 自定义 MSBuild target 注入构建产物 + NuGet `buildTransitive` | `src/Reactor/build/Reactor.ThemeXbf.targets`，由根 `Directory.Build.targets` 导入 |
| Roslyn 源生成器把 XAML 编译成 C# 字典 | `Reactor.ThemeOverrides.Generator`（`Reactor.csproj` 以 Analyzer 挂载） |
| 构建期同源护栏（SHA-256 不符直接 fail build） | `_VerifyThemeXbfIsCurrent` + `theme/*.xbf.sha256` |
| 打包输出钩子 | `TargetsForTfmSpecificBuildOutput` → `_BundleWrappersAbstractions` |

`dotnet build` 里加 `<Target AfterTargets=...><Exec .../></Target>` 去调 VS 的
Framework MSBuild 作为**独立子进程**编 XAML、再把 XBF 拷回，同样属于自定义构建流程，
之前从没试过（§11 试的是把官方 targets **import 进 Core 进程**，方向不同）。
§7.6 的「重新生成 XBF 步骤」本来就是这个流程的手工版本，只是没自动化。

### 18.2 封装缺口清单（逐条核对官方 App.xaml 入口）

| 官方行为 | 本仓 | 状态 |
|---|---|---|
| `Program.Main` → `Application.Start(p => { SyncContext; new App(); })` | `StartXamlApplication<TApp>` | ✅ 逐字 |
| `App.g.i.cs`：`_contentLoaded` 守卫 + 两个 DEBUG 钩子 | `ReactorApplication.AppXaml.cs` | ✅ 等价 |
| `IXamlMetadataProvider` 编译器生成的完整类型表 | `ReactorApplication` 手工转发到 WinUI2 / Core / HostApp provider | ⚠️ 够用，非逐字 |
| 框架在 ctor 返回后**原生物化 App.xbf**，`Application.Resources` 由 XAML 运行时内部装载 | 无编译产物 → 构造期 `Resources` getter 抛 `0x8000FFFF`，只能 `TryEnqueue` 用 C# 重建 80ms | ❌ **核心缺口** |
| `Frame.Navigate` 装载 `MainPage.xbf` + `Activate_35_MainPage` 本机方法 | `reconcile` 74~88ms 逐元素造控件 | ❌ 结构性 |
| `OnLaunched` / `PrelaunchActivated` / 非 Launch 激活 / `Window.Activate` / 生命周期事件 | `OnLaunched` + `HandleActivation` + `StartPrimaryUi` | ✅ |

> **一处易混**：`src/Reactor/obj/Debug/.../ReactorApplication.g.i.cs` 里生成的
> `InitializeComponent()` **带** `Application.LoadComponent(this, "ms-appx:///Reactor/Hosting/ReactorApplication.xaml", Nested)`，
> 而我们手写的等价封装把它删了。这不矛盾：那是**库项目里 XAML 组件的 Nested 形状**，
> 官方**应用项目 App.xaml** 的 Application 形状确实不调 LoadComponent（框架自己物化）。
> 我们删掉它是对的；真正缺的是「让框架有东西可物化」这份编译产物。

### 18.3 探针：编译产物能进包，但装载时机由框架定

把 §16 反编译出的官方 `App.xbf`（**593 B**，字符串表 4 条：两个 xmlns、
`using:Microsoft.UI.Xaml.Controls`、`XamlControlsResources`；零控件树）作为一份
`<None CopyToPublishDirectory>` 注入布局根，URI 用 `ms-appx:///ReactorApp.xaml`：

1. **自定义构建流程这一段是通的**：`makepri new` 自动索引
   `<NamedResource name="ReactorApp.xbf" uri="ms-resource://.../Files/ReactorApp.xbf">`，
   与 `ReactorThemeOverrides.xbf` 完全同机制。
2. **构造期** `Application.LoadComponent(this, uri, Application)`：两次 + 前一轮三次
   全部 `COMException 0x8000FFFF (E_UNEXPECTED)`，与构造期读 `Resources` getter 同 HRESULT。
   → 不是缺文件，是该时机 XAML 运行时不允许应用侧触发 Application 级物化。
3. **引导回调里**（ctor 返回之后、UI 队列中）同样的调用：两次 `LOADCOMPONENT_boot_ok`，
   耗时 31.7 / 34.3 ms，进程不崩、`VISIBLE`。→ 时机窗口确实存在，官方框架正是在这里物化。

**代价**：成功装载后 `hasXamlControlsResources=False` 仍成立，`new XamlControlsResources()`
30 ms 照样付，等于白花 32 ms；外部 404 / 444 ms 与 base 360 ms 无收益。所以
「只补一个只含 `<XamlControlsResources/>` 的 App.xbf」是**行为对齐、性能零收益**。

### 18.4 顺带修掉一个真实封装缺陷

`BootstrapWinUi2Resources` 原来只遍历 `Resources.MergedDictionaries` 判断控件资源是否已存在。
但官方 XBF 的 `<Application.Resources><XamlControlsResources/>` 是把该实例**直接设为
`Application.Resources` 本身**（`XamlControlsResources : ResourceDictionary`），
`MergedDictionaries` 此时为空。探针 3 成功后若继续走原逻辑，会**再叠加一整套控件样式**。
已改为先判 `Resources is XamlControlsResources`，再回退遍历；默认路径下
`Resources` 是普通字典，行为零变化。

### 18.5 真正值得做的自定义构建流程（未实施，需拍板）

把**整套 App 资源层**预编译成一份 XBF，在引导回调里一次 `LoadComponent` 取代 80 ms C# 引导：

```xml
<!-- ReactorAppResources.xaml（草案） -->
<Application.Resources>
  <ResourceDictionary>
    <ResourceDictionary.MergedDictionaries>
      <XamlControlsResources xmlns="using:Microsoft.UI.Xaml.Controls"
                             ControlsResourcesVersion="Version2" />
      <!-- 主题覆盖（已有 WinUI2ThemeOverrides.xaml / 257 KB XBF） -->
      <!-- 20×3 角色别名（编译期字面值，取代 Install 的运行时查表） -->
      <!-- 3 个命名 Style（取代 3 次 XamlReader.Load 的 31 ms） -->
    </ResourceDictionary.MergedDictionaries>
  </ResourceDictionary>
</Application.Resources>
```

生成路径三选一：① `dotnet build` 里 `<Exec>` 调 VS 的 Framework MSBuild 编一份 UWP 临时工程
（§7.6 手工流程自动化，最贴近官方）；② [XbfKit 0.4.0](https://www.nuget.org/packages/XbfKit)
纯托管生成（第三方、需先验证产物能被 UWP `LoadComponent` 装载）；③ 按 §16 已解析的
XBF 二进制格式自己写（593 B 结构清楚，但 257 KB 主题字典不现实）。

预期：80 ms → 约 30~40 ms（其中 `XamlControlsResources` 触发的 WinUI2 `Generic.xbf`
装载 30 ms 免不掉），净省 40 ms 左右；**不会**碰 `reconcile` 74 ms 那块结构性差距。
代价是引入 VS/Windows SDK 构建期依赖或第三方包，且需要把 `WinUI2ThemeResources.Install`
的 C# 逻辑翻译成 XAML 字面值，须配 §7.6 同源护栏防止两套颜色值漂移。

### 18.6 复现 / 验证状态

```powershell
# 提取官方 App.xbf（§16）
makepri dump /if "$env:ProgramFiles\WindowsApps\...\UWPTemplate.pri" /of pri.xml /dt Detailed /o
# 把 <Base64Value> 解成 *.xbf 放布局根，URI ms-appx:///ReactorApp.xaml
```

实验代码（两段哨兵开关、`<None>` 项、593 B 产物）**已全部回退**，
`grep LOADCOMPONENT|startup-loadcomponent|ReactorApp.xbf` 无残留；
`hasXamlControlsResources` 检测修复保留。AOT publish 0 error，探针期间
所有轮次 `hr=0x00000000`、无崩溃日志、无 dump。

---

## 19. 引导期空闲到底能不能占用：受控延迟 + 控件预热 A/B（2026-11-14）

### 19.1 动机

§17.3 说资源引导落在平台固定准备期里"搭便车"、只占 80/200ms，还剩约 120ms 空闲，
§17.4 据此把「只构造控件、不建窗」列为唯一未验证的新方向；§15.2 却说引导每 1ms
都等量推后 `OnLaunched`。两者互斥，且直接决定把首帧构造提前有没有净收益。
本轮用同一份 AOT publish / 同一份松散注册、哨兵开关、交错各 3 轮复测。

### 19.2 实验设计

- 临时 `StartupProbe.cs`：在 `RunOnSta` 开头读 `LocalState/startup-probe.txt` 缓存模式
  （**所有组**都付一次 `ApplicationData` 首次触碰，避免 §17.3 里 18~43ms 的哨兵读取
  污染组间差值）；在 `BOOTSTRAP_exit` 之前按模式注入工作。
- `base`：不注入。`delay60`：`Thread.Sleep(60)` 纯等待，用来判定那段"空闲"是否真的
  免费。`warm`：资源就绪后构造 13 个首帧会用到的控件并保持强引用，用来判定
  `reconcile` 的大头是不是 WinRT 类型首次激活。
- 交错 `base/delay60/warm` × 3 轮 + 1 轮冷启预热（不计）。进程内主判据取
  `WINDOW_ACTIVATED`，外部同时记 `activate→visible`。

### 19.3 数据（进程内 t，ms）

| 组 | `BOOTSTRAP_exit` | `ONLAUNCHED` | 间隔 | `reconcile` | `WINDOW_ACTIVATED` |
|---|---|---|---|---|---|
| base | 140.0 / 132.6 / 133.1（**135.2**） | 221.3 / 210.1 / 216.8（**216.1**） | 81.3 / 77.5 / 83.7（**80.8**） | 52.6 / 58.7 / 55.9（**55.7**） | 288.8 / 289.2 / 286.3（**288.1**） |
| delay60 | 205.0 / 198.4 / 210.0（**204.5**） | 261.4 / 272.5 / 275.6（**269.8**） | 56.4 / 74.1 / 65.6（**65.4**） | 44.4 / 55.2 / 51.6（**50.4**） | 317.9 / 343.0 / 339.9（**333.6**） |
| warm | 142.1 / 139.9 / 146.6（**142.9**） | 214.4 / 212.0 / 224.1（**216.8**） | 72.3 / 72.2 / 77.5（**74.0**） | 45.3 / 48.4 / 59.6（**51.1**） | 273.9 / 274.4 / 299.8（**282.7**） |

外部 `activate→visible`：base 480 / 351 / 350，delay60 406 / 446 / 432，
warm 375 / 371 / 377（首轮冷态偏高，探测噪声大于组间差，只作旁证）。

`delay60` 相对 base：引导多花 69.3ms → `ONLAUNCHED` 推后 **53.7ms**、
`WINDOW_ACTIVATED` 推后 **45.5ms**，`BOOTSTRAP_exit → ONLAUNCHED` 间隔只缩小 15.4ms。
即平台准备期**只吸收约 15ms / 60ms**，其余约 90% 等量推后关键路径。

### 19.4 `warm` 组单轮明细（首帧相关控件构造耗时）

```
WARM_Grid 0.28      WARM_Border 0.21       WARM_TextBlock 0.25    WARM_Image 0.21
WARM_Button 0.19    WARM_ContentControl 0.16  WARM_ScrollViewer 0.27  WARM_ContentDialog 0.18
WARM_NavigationView 2.38  WARM_NavigationViewItem 1.01  WARM_BreadcrumbBar 0.94
WARM_BitmapIcon 0.25  WARM_FontIcon 0.27   →  合计 6.6ms
```

全部控件一次性构造只要 **5.5~6.9ms**，而 `reconcile` 仍在 45~60ms。
`warm` 组 `reconcile` 55.7 → 51.1（-4.6ms）、`WINDOW_ACTIVATED` 288.1 → 282.7
（-5.4ms），**都在轮次噪声内**（单组极差分别 14.3ms / 25.9ms）。

### 19.5 结论

1. **修正 §17.3**：平台准备期不是 200ms 固定预算，引导也不是"免费搭便车"。
   §15.2 的方向正确、幅度高估（实测斜率约 0.9 而不是 1.0）。`TryEnqueue` 保留，
   但理由改为「与平台准备期部分重叠 ~15ms」。
2. **§17.4 的预热方向零收益**：50~60ms 的 `reconcile` 不是"WinRT 类型首次激活 /
   程序集加载"，逐类型激活只值 6.6ms；成本在逐元素属性设置、资源键解析与挂树。
   预热打不中目标，已否决。
3. **提前构造整棵首帧树也不值得**：按 19.3 的斜率，把 55ms 的 `reconcile` 搬进
   引导回调会让 `OnLaunched` 推后约 50ms，即使能完整复用预构造树（§15.4 已证明
   OnLaunched 前建窗被平台拒绝，只构造不建窗又需缓存整份 host/reconciler 状态），
   净收益也只有 **5~15ms**，还要破坏 `PrelaunchActivated` 与激活参数语义。
   投入产出比不成立，不实施。
4. **§15.7 的天花板判断成立且更硬**：无 XAML 编译产物 + 保持官方激活语义 +
   完整首帧 UI 三个约束下，剩余空间是 **10~15ms 量级**，小于本机轮次噪声。
5. **对 §18.5 的反向影响（重要）**：既然引导约 90% 在关键路径上，压引导就有约
   0.9 倍的净收益——这与 §17.3 的"免费预算"结论相反，反而**重新支持**了
   「整套 App 资源层 XBF 化」的价值（预计净省 30~40ms）。它是目前唯一还有
   几十毫秒量级收益的方向，但需要自定义构建流程（`<Exec>` 调 VS Framework
   MSBuild 子进程 / XbfKit）与同源护栏，属于用户已明确跳过的 XAML 管线范畴，
   **未实施，需拍板**。

### 19.6 回退与验证状态

- 临时 `src/Reactor/Hosting/StartupProbe.cs` 已删除；`ReactorApp.cs` 两处注入
  （`ReadMode()` / `ApplyAtBootstrapEnd()`）已撤销；`grep StartupProbe|startup-probe`
  在 `src/ samples/ tools/` 无残留（命中的 `PREWARM_typeInfo_*` 是既有埋点）。
- 哨兵文件 `LocalState/startup-probe.txt` 与应用私有日志保留在包目录，不参与构建。
- 回退后重新 AOT publish + 松散注册，确保运行中的包不含探针代码。
  第一次重发因残留进程锁住 `publish\UwpTemplateReactor.exe` 报 `MSB3027`，
  `Stop-Process` 后重发 0 error；最终验证 2 轮全部 `hr=0x00000000` + `VISIBLE`，
  计时日志里没有 `PROBE_mode` / `WARM_*`（命中的 `PREWARM_typeInfo_ok` 与
  `NS_probe_done` 是既有埋点），包状态 Ok。实验 9 轮同样全部 VISIBLE，
  无崩溃日志、无 dump。
- 复现：把 §19.2 的探针按上述形状临时注入，`Set-Content LocalState/startup-probe.txt`
  切模式，用 `tools/measure-app-startup.ps1 -Runs 1` 交错跑，读
  `LocalState/startup-timing.log` 的 `BOOTSTRAP_exit / ONLAUNCHED_enter /
  RENDER_phase / WINDOW_ACTIVATED`。

---

## 20. 把纯 .NET 降为兼容实现、打通 VS XAML 编译管线（2026-11-14）

### 20.1 本轮指令与结论先行

用户要求：纯 .NET 路径定位为兼容实现并在**编译时警告没有 XAML 管线**，主线转向
VS 编译管线（本机有 XAML 编译器），追平官方速度。

**已落地**：兼容实现警告（`REACTOR001`）+ 一条可复现的 VS Framework MSBuild
XBF 生成管线，实测产出 `AppResources.xbf`。
**仍未消除**：首帧 `reconcile` 55~74ms。原因不是工具链，是**XAML 编译器编的是
XAML 文件，而 Reactor 首帧是 C# DSL 在运行时构造的 Element tree**——把编译器
接进来不会自动把它变成编译产物。要真正追平必须把首帧静态骨架写成 XAML 页，
这是架构变更，需用户点头（见 20.5）。

### 20.2 环境实测（推翻 §11 的「VS 路线与 AOT 冲突」）

| 项 | 位置 / 值 |
|---|---|
| VS | `C:\Program Files\Microsoft Visual Studio\18\Community`，Framework MSBuild `18.11.1.51303` |
| Framework MSBuild | `…\MSBuild\Current\Bin\MSBuild.exe`（CL R4，能加载 Framework 任务） |
| UWP XAML targets | VS `MSBuild\Microsoft\WindowsXaml\v18.0\8.21\`（含 `…CSharp.ModernNET.Targets`） |
| SDK XAML 编译器 | `Windows Kits\10\bin\10.0.26100.0\XamlCompiler\`：`Microsoft.Windows.UI.Xaml.Common.targets`、`Microsoft.Windows.UI.Xaml.Build.Tasks.dll`、`x64\genxbf.dll` |
| 关键开关 | VS 的 `Microsoft.Common.Targets\ImportBefore/ImportAfter\Microsoft.Windows.UI.Xaml.CSharp.ModernNET.*.targets` |

`ModernNET.ImportAfter.targets` 明确写着：SDK 风格（modern .NET）UWP 项目只要
`UseUwpTools=true` 就**自动导入** XAML 编译器 targets（`EnableCsWinRTXamlCompilerGeneration`、
`ReduceGeneratedXamlTypeStaticInitializers`、`DisableXamlRootsLogGeneration` 都是为
ILC/ILLink 准备的）。这些 ImportBefore/ImportAfter 只存在于 VS 的 MSBuild 目录里，
`dotnet build` 根本看不到 —— 这就是两条路径的分界，判据用 `MSBuildRuntimeType`
（`Full` vs `Core`）即可。

**§11.5 路径 A「切到 VS Framework MSBuild 与 AOT 冲突」要修正**：那说的是用 VS
MSBuild 编**整个应用**。本轮用 `<Exec>` 让 `dotnet build` 把 VS MSBuild 作为
**独立子进程**只编 XAML 宿主工程，Framework 任务在 CLR4 宿主里跑，最终 exe 仍由
`dotnet publish` + ILC 产出，两者不冲突。§18.1 说的「`<Exec>` 子进程没试过」，
本轮试通了。

### 20.3 已落地的文件

| 文件 | 作用 |
|---|---|
| `src/Reactor/build/Reactor.XamlPipeline.targets`（新） | ① `_ReactorDetectXamlPipeline`：按 `MSBuildRuntimeType=Full` + `XamlCompilerTaskPath` 判模式，兼容路径发 `REACTOR001` 警告；② `_ReactorBuildXbfHost`：`-p:ReactorBuildXbfHost=true` 时 `<Exec>` 调 VS Framework MSBuild 编宿主工程 |
| `Directory.Build.targets` | 导入上面的 targets（带 `_ReactorXamlPipelineTargetsLoaded` 哨兵） |
| `tools/xbf-host/XbfHost.csproj`（新） | SDK 风格 UWP 类库，`UseUwp`/`UseUwpTools`，引用 `Microsoft.UI.Xaml 2.8.7`，`AppResources.xaml` 作 `<Page>` |
| `tools/xbf-host/AppResources.xaml`（新） | 最小冒烟字典：`<muxc:XamlControlsResources ControlsResourcesVersion="Version2"/>` + 一个画刷 |

手动覆盖：`ReactorXamlPipeline=compatible|xbf`、
`ReactorSuppressXamlPipelineWarning=true`、`ReactorVsToolExe=<路径>`。

### 20.4 验证数据

| 实验 | 结果 |
|---|---|
| `dotnet build`（默认） | 0 error，发 `REACTOR001`：`MSBuildRuntimeType=Core，XamlCompilerTaskPath 为空`，明确回退到纯 .NET 兼容实现 |
| `<Exec>` 调 VS MSBuild `-version` | `18.11.1.51303`，子进程可启动 |
| VS MSBuild 编 SDK 风格 UWP 宿主 | 成功，`XbfHost.dll`；触发 `Microsoft.AppXPackage.Targets`（`APPX1901` 仅语言回退警告） |
| 纯 `ResourceDictionary` XBF | `466 B` + `AppResources.g.cs` + `XamlTypeInfo.g.cs` |
| 加入 `XamlControlsResources` | `718 B` + `XamlTypeInfo.g.cs` **44,857 B**（完整类型表），WinUI2 控件类型可进 XBF |
| 正式 `-p:ReactorBuildXbfHost=true` | 0 error，产物 `tools\xbf-host\obj\x64\Release\net10.0-windows10.0.26100.0\win-x64\AppResources.xbf` |

成本：该目标默认关闭；开启时 `/restore` + AppxPackage targets 让一次 build 约
9 分钟，故只作为**产物生成步骤**，不是每次 build 都跑。

### 20.5 剩下两步与边界（需拍板）

1. **资源层 XBF 化（原估净省约 30ms）**：把 `XamlControlsResources`、主题覆盖
   （`WinUI2ThemeOverrides.xaml` / 已有 257KB XBF）、60 个角色别名、3 个命名 Style
   全部写进 `AppResources.xaml`，编成一份 XBF；运行时一次
   `Application.LoadComponent` 取代 `BootstrapWinUi2Resources` 的 C# 引导
   （§19 已证明引导约 90% 在关键路径，所以这 30ms 是净收益）。需配同源护栏，
   防止 XAML 字面值与 `WinUI2ThemeResources.Install` 的 C# 逻辑漂移。
   **已在 §21 实施并实测：估计过于乐观。编译产物做出来了，但引导段反而慢
   14~19ms，省下的是首帧 `reconcile` 的 17~26ms，端到端持平。**
   另外 `XamlControlsResources` 不能编进 XBF（见 §21.3）。
2. **首帧（55~74ms，结构性）**：XAML 编译器无法编译 C# DSL。要追平只有把首帧
   静态骨架写成 `MainPage.xaml` 由 XBF 装载、Reactor 只挂动态内容 —— 这会让
   「纯 Reactor 首帧」不再成立，且之前几轮对齐好的 UI 要用 XAML 重写。
   **架构变更，等用户拍板**。

换句话说：VS 编译管线已经打通，但「有编译器」≠「首帧变成编译产物」；
这一步不解决，`activate→visible` 仍是持平而非严格追平。

### 20.6 复现

```powershell
# 兼容路径（默认，会发 REACTOR001）
dotnet build samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64
# VS XAML 编译管线（生成 XBF）
dotnet build samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:ReactorBuildXbfHost=true
# 产物
Get-ChildItem tools/xbf-host/obj/x64/Release/net10.0-windows10.0.26100.0/win-x64/*.xbf
```

---

## 21. App 资源层 XBF 化：做成了，但没有净加速（2026-11-14）

承接 §20：用户拍板「把纯 .NET 降为兼容实现、编译时警告没有 XAML 管线，
用 VS 的 XAML 编译器做到一致速度」。编译产物确实做出来了、跑起来了，
**但 A/B 实测端到端持平，不宣称追平**。

### 21.1 落地的东西

| 文件 | 作用 |
|---|---|
| `src/Reactor/build/Reactor.XamlPipeline.targets` | `REACTOR001` 兼容路径警告、`ReactorAppResources.xbf` 注入布局根、同源护栏、`-p:ReactorBuildXbfHost=true` 拉起 VS Framework MSBuild 子进程 |
| `tools/xbf-host/XbfHost.csproj` | XAML 编译器宿主工程（只产 XBF，不产最终应用） |
| `tools/gen-appresources-xaml.ps1` | 从**同源输入**生成 `AppResources.xaml`（约 490 KB） |
| `tools/xbf-host/NamedStyles.xaml` | 3 个命名样式的编译期版本 |
| `tools/xbf-host/AppResources.xaml.sha256` | `xaml= / aliases= / styles= / output= / xbf=` 五行哈希护栏 |
| `src/Reactor/theme/ReactorAppResources.xbf` | 入库编译产物 246 655 B（VS 18.11.1.51303 编出） |
| `src/Reactor/Hosting/ReactorApp.cs` | `TryBootstrapCompiledResources()`，失败静默回退 C# 引导 |
| `samples/run-UWPTemplate.Reactor.ps1` | `-SkipAppResourcesXbf`（A/B 切兼容）、`-PriOnly`（只重扫 PRI） |
| `tools/ab-appresources-xbf.ps1` | 交错 A/B 测速 |

**同源保证**：三套主题字典条目直接搬 `WinUI2ThemeOverrides.xaml`；20 条角色别名表
从 `SelfContainedNamedStyles.cs` 的两个数组正则解析；别名的值在构建期把「同主题
语义画刷」节点深拷贝一份、只换 `x:Key`（本主题缺键就回落 Default，与 C#
`AddRoleAliases` 的 path=4 一致），所以颜色零漂移、HighContrast 的
`{ThemeResource SystemColor*}` 动态链保留。构建期 `_ReactorVerifyAppResourcesXbf`
比对源 XAML 与入库 XBF 的 SHA-256，任一漂移直接报错。

产物形状（UTF-16 字符串表核对）：三主题 1718 / 1283 / 1372 条 + 60 条别名 +
`SubtleButtonStyle` / `TitleBarBackButtonStyle` / `TitleBarPaneToggleButtonStyle`，
`XamlTypeInfo.g.cs` 里生成了 `Activate_16_AnimatedGlobalNavigationButtonVisualSource`
等本机方法 —— 与官方 `App.xbf` 的形态一致。

### 21.2 两次失败与修复（用户报的崩溃）

**(a) `XamlControlsResources` 不能编进 XBF。** 第一版把
`<muxc:XamlControlsResources ControlsResourcesVersion="Version2"/>` 也编进 XBF，
装载成功、资源键普通查找也命中（`ccrInApp=True`），但首帧 reconcile 抛：

```
COMException 0x800F1000: Cannot find a Resource with the Name/Key ControlCornerRadius
  at ABI.Windows.UI.Xaml.IFrameworkElement2Methods.set_RequestedTheme(...)
  at Microsoft.UI.Reactor.Core.Reconciler.ApplyModifiers(...)
```

日志对照：XBF 路径**没有** `RENDER_phase`，兼容路径有完整
`RENDER_phase(tree=...,reconcile=...,effects=...)`。原因是 XAML 编译器的
`Activate_0_XamlControlsResources()` 只是 `new`，其 `ThemeDictionaries` 不像
C# `new XamlControlsResources()` + `ControlsResourcesVersion=Version2` 那样完整
装载；元素级 `RequestedTheme` 求值 ThemeResource 时走的是主题字典链，不是普通
查找链，于是报缺键。**修法**：XBF 只承载纯数据，控件资源仍由 C# 构造（官方模板
也要付同样的 ~40 ms，这一层本来就不可能省）。

**(b) XBF 必须自含，样式不能引用平台键。** 去掉控件资源后，XBF 装载能过但
`Style` 条目被静默丢弃（`BOOTSTRAP_xbf_reject(missing=subtle,back,pane)`）：
UWP 的 `{ThemeResource}` 在 **XBF 装载期**就会求值（不是纯延迟绑定，§7 已记过），
`ControlCornerRadius` / `ButtonBorderThemeThickness` /
`ContentControlThemeFontFamily` / `ControlContentThemeFontSize` 解析不到，
整个 Style 就废了。**修法**：这些平台引用换成本来就等价的字面值
（`4` / `1` / `Segoe UI` / `14`，`Padding=11,5,11,6`、
`UseSystemFocusVisuals=True`），XBF 里只剩指向自有别名的 ThemeResource。
修完 `BOOTSTRAP_xbf_ok(ms=60.5 themes=3 ccr=True/pad=True)` 且
`RENDER_phase` 完整出现，UI 恢复正常。

### 21.3 最终运行时形状

```
Resources.MergedDictionaries =
  [ XamlControlsResources (C# new, Version2),        ← 官方也付 ~40ms
    compiled (LoadComponent from ReactorAppResources.xbf: 三主题字典 + 60 别名 + 3 Style) ]
```

`Application.LoadComponent` 在构造函数排队的 DispatcherQueue 回调里执行（构造期读
`Resources` 会 0x8000FFFF，§18）。完整性检查（三主题字典 + 三个 Style 均为
`Style`）不过就返回 false 回落到原来的 C# 引导，装载只作用于临时字典，不留残骸。

### 21.4 A/B 数据（Native AOT，同一松散注册，交错切 PRI）

`tools/ab-appresources-xbf.ps1`：每轮停进程 → 从入库产物覆盖/删除布局根 XBF →
重新 makepri → 激活一次 → 读 `startup-timing.log`。中位数：

| 轮次 | 模式 | n | activate→visible | BOOTSTRAP | ONLAUNCHED | WINDOW_ACTIVATED | reconcile | PROCESS_AGE |
|---|---|---|---|---|---|---|---|---|
| 第 1 组 | xbf | 4 | 540.5 | **82.3** | 311.8 | **416.6** | **61.0** | 62.8 |
| 第 1 组 | compat | 4 | 605.5 | **68.5** | 333.8 | **456.5** | **86.8** | 73.6 |
| 第 2 组 | xbf | 6 | 515.5 | **87.8** | 304.9 | **405.8** | **65.8** | 56.5 |
| 第 2 组 | compat | 6 | 495.5 | **68.4** | 284.4 | **409.0** | **82.6** | 50.4 |

两组里稳定成立的两条：

- **引导段 XBF 反而慢 13.8 / 19.4 ms**。247 KB XBF 装载实测 45~68 ms，
  再加 C# 构造 `XamlControlsResources`；而兼容路径的 C# 引导已经很省
  （`Install` 7 ms 走已有的 257 KB XBF 快路径、别名复用 0.5 ms、Style 20 ms）。
- **首帧 `reconcile` XBF 快 25.8 / 16.8 ms**。XBF 路径的合并字典只有 2 份
  （兼容路径是 3 份，且 bundle 里还有一份重复的别名 ThemeDictionaries），
  首帧大量 ThemeResource 查找的树更浅。

**端到端两组互相矛盾**（`WINDOW_ACTIVATED` -39.9 / +3.2 ms，
`activate→visible` -65 / +20 ms），且 `PROCESS_AGE` 也有偏差 —— 落在轮次噪声里。
所以结论是：**成本只是从引导段搬到了首帧，总量基本守恒，没有净加速**。
§20.5 那句「净省约 30ms」被实测证伪。

### 21.5 为什么补不上，以及已知差异

- `XamlControlsResources` 的 ~40 ms 是控件资源层自身加载 `Generic.xbf`，官方
  模板同样要付；编译期把它展开成 XBF 也绕不过去（21.2a 还证明了编进去会坏）。
- 首帧 55~74 ms 是 **C# Reactor DSL 逐元素物化**：属性设置、资源键解析、挂树。
  XAML 编译器编的是 XAML 文件，不编 C# DSL。要消掉它只有把静态骨架写成
  `MainPage.xaml` 由 XBF 装载（架构变更，用户此前未选）。
- 已知差异：XBF 路径不写 C# 引导的那些诊断资源键
  （`Reactor.WinUI2ThemeResources`、`Reactor.SelfContainedNamedStyles.*`），
  Gallery 的 Debug 自检页会显示为空；不影响渲染，UWPTemplate.Reactor 不读它们。
- 样式里 5 个平台 ThemeResource 换成等价字面值（21.2b），系统字体缩放 /
  高对比度下语义基本等价，但不是逐字等价。

### 21.6 复现

```powershell
# 纯 .NET 兼容路径（无 XBF）：构建时发 REACTOR001
dotnet build samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:ReactorSuppressAppResourcesXbf=true
# 生成/重编 XBF（VS Framework MSBuild 子进程 + 同源护栏）
dotnet publish samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:ReactorAot=true -p:ReactorBuildXbfHost=true
# 注册 + 交错 A/B
powershell -ExecutionPolicy Bypass -File samples/run-UWPTemplate.Reactor.ps1 -Aot
powershell -ExecutionPolicy Bypass -File tools/ab-appresources-xbf.ps1 -Rounds 3
# 单轮切回兼容路径
powershell -ExecutionPolicy Bypass -File samples/run-UWPTemplate.Reactor.ps1 -Aot -PriOnly -SkipAppResourcesXbf
```

## 22. 窗口标题为什么是「UWP 模板 - UWP 模板」（2026-11-14）

### 22.1 现象与对照

用户报告应用显示为「UWP模板-UWP 模板」。实测（松散注册启动后读
`ApplicationFrameHost.MainWindowTitle`）：

| 应用 | 系统窗口文本 |
|---|---|
| 官方 `28AE62C8.FurryXiyi.UWPTemplate` | `UWP 模板` |
| 修复前 `Microsoft.UI.Reactor.UwpTemplate` | `UWP 模板 ‎- UWP 模板`（含 U+200E LRM） |
| 修复后 | `UWP 模板` |

官方清单的 `Package/Applications/Application/uap:VisualElements@DisplayName`
是 `ms-resource:AppDisplayName`（zh-CN=`UWP 模板`），且官方代码**从不写**
`ApplicationView.Title`。我们的清单也把 DisplayName 硬编码成 `UWP 模板`。

### 22.2 根因：UWP 的视图标题不是完整窗口标题

UWP 窗口由 ApplicationFrameHost 承载，系统把窗口文本拼成
`<ApplicationView.Title> - <清单 DisplayName>`；`ApplicationView.Title` 的语义是
「视图/文档标题」，默认空，此时系统只显示一次应用名。

而 `Program.cs` 把 `Strings.AppDisplayName` 传给
`ReactorApp.Run<AppShell, App>(...)` → `WindowSpec.Title` →
`ReactorWindow` 的 `av.Title = spec.Title`（构造、`ApplyChrome`、`SetTitle` 三处）。
传进去的值恰好等于清单显示名，于是系统拼出「UWP 模板 - UWP 模板」。
`ReactorGallery` 同样把 `WinUI Gallery (Reactor)` 当窗口标题传，有同一问题；
`WindowSpec.Title` 的默认占位 `Reactor App` 也会让未声明标题的应用出现
「Reactor App - <应用名>」。这不是启动速度问题，是 UWP 平台语义没对齐。

### 22.3 修复

`ReactorWindow.ResolveUwpViewTitle(string?)`：标题为空、等于
`Package.Current.DisplayName`、或等于框架默认 `Reactor App` 时返回 `null`，
表示「保持平台默认、不要写 ApplicationView.Title」；其余自定义标题照写
（UWP 正常的「文档标题 - 应用名」语义）。三处写入统一走它：

- 构造 / `ApplyChrome`：`if (... && ResolveUwpViewTitle(spec.Title) is { } t) av.Title = t;`
- `SetTitle`：`av.Title = ResolveUwpViewTitle(value) ?? string.Empty;`（写空串清掉先前自定义标题）

**只规范化写进平台属性的值，不改 `WindowSpec.Title`**，`devtools` / `Validate` /
spec 自检语义不变。`Program.cs` 保留传显示名的写法（表达意图），补注释说明由框架规范化。
自定义 `TitleBar(Package.Current.DisplayName)` 不受影响，仍只显示一次应用名。

### 22.4 验证

非 AOT 构建 0 error；重新松散注册后启动，
`ApplicationFrameHost.MainWindowTitle='UWP 模板'`，测速脚本仍输出
`[Windows.UI.Core.CoreWindow | UWP 模板]`（按 pid 匹配窗口，不依赖标题文本）。
AOT 包重发后复验同样结果，`BOOTSTRAP_xbf_ok` + `RENDER_phase` 完整。

## 23. 反编译 MainPage.xaml / MainPage.xbf：官方首帧为什么快（2026-11-14）

### 23.1 还原的 MainPage.xaml

源码来自本地上游副本 `C:/Users/gold/source/repos/UWP-Blank-Template/UWPTemplate/MainPage.xaml`
与浅克隆 `/tmp/uwpt-upstream/UWPTemplate/MainPage.xaml`（两者有 9 行差异：
`Height=32` / `CaptionTextBlockStyle` / `PaneDisplayMode=Auto|Left` /
`AutomationProperties.*` / `Subtitle|TitleTextBlockStyle` / `x:Bind` 形式）。
以**已安装包 4.0.1.0 的 XBF 字符串表**为准校订：含 `PaneDisplayMode`=`Left`、
`SubtitleTextBlockStyle` 等，是两份源码之间的版本。注意 XBF 不保存类型名与
属性名（见 23.2），数值/附加属性按整数成员索引编码，**无法逐字反推**；
下面是源码骨架 + 可核对字符串的重建版，不是逐字节还原。

```xml
<Page x:Class="UWPTemplate.MainPage"
      xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
      xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
      xmlns:controls="using:Microsoft.UI.Xaml.Controls">
  <Grid>
    <Grid x:Name="TitleBarArea" Height="32" Background="Transparent" VerticalAlignment="Top">
      <StackPanel Orientation="Horizontal" VerticalAlignment="Center" Margin="16,0,16,0">
        <Image x:Name="ImgAppIcon" Width="16" Height="16" VerticalAlignment="Center" Margin="0,0,12,0"/>
        <TextBlock x:Name="TitleBarAppName" VerticalAlignment="Center"
                   Style="{StaticResource SubtitleTextBlockStyle}"/>
      </StackPanel>
    </Grid>
    <Grid Margin="0,32,0,0">
      <controls:NavigationView x:Name="NavView" PaneDisplayMode="Left"
                               IsSettingsVisible="True" IsBackButtonVisible="Visible"
                               BackRequested="NavView_BackRequested" ItemInvoked="NavView_ItemInvoked">
        <controls:NavigationView.MenuItems>
          <controls:NavigationViewItem x:Uid="HomeItem" Tag="home">
            <controls:NavigationViewItem.Icon><FontIcon Glyph="&#xE80F;"/></controls:NavigationViewItem.Icon>
          </controls:NavigationViewItem>
        </controls:NavigationView.MenuItems>
        <Grid>
          <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/></Grid.RowDefinitions>
          <StackPanel x:Name="BreadcrumbPanel" Grid.Row="0" Orientation="Horizontal" Spacing="4"
                      Padding="20,16,20,0" VerticalAlignment="Center" Visibility="Collapsed">
            <controls:BreadcrumbBar x:Name="BreadcrumbNav"
                                    ItemsSource="{x:Bind BreadcrumbItems, Mode=OneWay}">
              <controls:BreadcrumbBar.ItemTemplate>
                <DataTemplate>
                  <TextBlock Text="{Binding}" FontSize="28" VerticalAlignment="Center"
                             Style="{StaticResource SubtitleTextBlockStyle}"/>
                </DataTemplate>
              </controls:BreadcrumbBar.ItemTemplate>
            </controls:BreadcrumbBar>
          </StackPanel>
          <Frame x:Name="ContentFrame" Grid.Row="1"/>
        </Grid>
      </controls:NavigationView>
    </Grid>
  </Grid>
</Page>
```

`MainPage.xaml.cs` 的构造函数（同样实读）：`InitializeComponent()` → 设
`TitleBarAppName.Text = Package.Current.DisplayName`、`ImgAppIcon.Source = new BitmapImage(Package.Current.Logo)`、
`ExtendViewIntoTitleBar`、`Window.Current.SetTitleBar(TitleBarArea)`、
`NavView.SelectedItem = MenuItems[0]`、`ContentFrame.Navigate(typeof(HomePage))`、
订阅 Loaded / Navigated / Activated。**这些动态工作我们 AppShell 也做**，差别只在
`InitializeComponent()` 的实现。

### 23.2 XBF 二进制实读

从官方 `UWPTemplate.pri` 用 `makepri dump /dt Detailed` 的 Base64Value 解出
`MainPage.xbf`（1821 B，临时文件 `/tmp/official-MainPage.xbf`）：

```
58 42 46 00 | 9e 04 00 00 | 73 02 00 00 | 02 00 00 00   XBF\0 ver=2
01 00 00 00 | 78 00 00 00 | 段偏移表 8 项 (0x412/0x416/0x41a/0x442/0x48e ...)
0x44..0x63  32 字节 ASCII 编译校验 GUID
0x88..0x41b 字符串表：int32 字符数 + UTF-16LE，共 25 条
0x4c0..end  节点流
```

字符串表实际内容（分类）：

| 类别 | 条目 |
|---|---|
| xmlns（3） | `.../2006/xaml/presentation`、`.../2006/xaml`、`using:Microsoft.UI.Xaml.Controls` |
| 名称/属性（20） | `TitleBarArea` `ImgAppIcon` `TitleBarAppName` `NavigationView` `NavView` `PaneDisplayMode` `Left` `IsSettingsVisible` `IsBackButtonVisible` `Visible` `MenuItems` `NavigationViewItem` `HomeItem` `home` `Icon` `BreadcrumbPanel` `BreadcrumbBar` `BreadcrumbNav` `ItemTemplate` `ContentFrame` |
| 资源键 | `SubtitleTextBlockStyle` |

**三类东西故意不在字符串表里**，这是关键：

1. **控件类型名**（`Grid` / `StackPanel` / `Image` / `TextBlock` / `FontIcon` /
   `DataTemplate` / `RowDefinition` / `Frame` / `NavigationViewItem` 的对象类型）——
   节点流用 `0c 04 <int32 typeIndex>` 编码，运行时由编译期生成的
   `LookupTypeIndexByName` / `CreateXamlType(typeIndex)` / `Activate_*` 本机工厂直接构造，
   零类型名解析、零反射。
2. **事件处理器名**（`NavView_BackRequested` / `NavView_ItemInvoked`）与 **x:Bind 表达式**——
   编译成 `IComponentConnector.Connect(connectionId, target)` 的整数 id 和强类型绑定代码，
   运行时不做字符串查找。探针工程生成的 `MainPage.g.cs` 里 `Connect()` /
   `GetBindingConnector()` 就是这套入口。
3. **数值字面值**——节点流里是二进制 `float32`（实测 `16.0`=`00 00 80 41`、
   `32.0`=`00 00 00 42`、`12.0`=`00 00 40 41`、`1.0`=`00 00 80 3f`、
   `20.0`=`00 00 a0 41` 等），不是 "16" / "32" 文本，**没有 XML 解析和类型转换**。

节点流另内联根类型全名 `UWPTemplate.MainPage`（UTF-16）与命名空间前缀 `controls`。
可识别的节点模式：`0c 04 <int32>` 起对象、`0d 05 <int16>` 起成员、
`13 88 82` / `21 08 02` 结束标记；完整 opcode 表在本机 `genxbf.dll` 里——
反编译出的 `XbfGenerator.cs` 只加载该 DLL 并传 `IXbfMetadataProvider` schema
（`XbfXamlType` / `XbfXamlMember` 提供编译期类型与成员信息），托管侧看不到编码表。

### 23.3 运行时装载路径与首帧实际读取量

```
OnLaunched → rootFrame.Navigate(typeof(MainPage))
  → new MainPage() → InitializeComponent()                 [MainPage.g.i.cs]
      → Application.LoadComponent(this, "ms-appx:///MainPage.xaml", Application)
          → PRI 查 MainPage.xbf (1821 B) → 原生 XBF 读取器
          → 按节点流：Activate_*/typeIndex 造对象、二进制常量写属性、
            Connect(id, target) 连 x:Name 字段与事件、注册 namescope
  → code-behind 动态部分：标题栏 / BitmapImage / 选中项
      → ContentFrame.Navigate(HomePage) → HomePage.xbf (815 B)
  → Window.Current.Activate()
```

`MainPage.g.i.cs`（探针实产物）里 `InitializeComponent()` 就是一次
`Application.LoadComponent`（自带结果缓存）；`XamlTypeInfo.g.cs` 用
`LookupTypeIndexByName` → `CreateXamlType(typeIndex)` → `Activate_0_MainPage()`
加双缓存，全程零反射。官方 AOT exe 字符串表里的 `Activate_35_MainPage` 就是这类工厂。

官方 PRI 里 8 个 XBF 共 42 645 B：

| XBF | 字节 | 首帧是否读取 |
|---|---|---|
| `App.xbf` | 593 | 是（资源层，框架物化） |
| `MainPage.xbf` | 1821 | 是 |
| `Pages/HomePage.xbf` | 815 | 是（ContentFrame 同步 Navigate） |
| `Pages/SettingsPage.xbf` | 3551 | 否 |
| `Dialogs/ExternalOpenDialog.xbf` | 670 | 否 |
| `SettingsCard.xbf` / `SettingsExpander.xbf` | 20 942 / 13 437 | 否（控件模板，按需） |
| `Generic.xbf` | 816 | 否（WinUI2 控件模板，按需） |

**首帧应用自有编译产物只有约 3.2 KB**；NavigationView 等控件模板来自 WinUI2 包自身
PRI，官方与我们都要付（§16.3 已证明 `XamlControlsResources` 的 30~45ms 两边同付）。

### 23.4 官方并没有做「特别优化」

- `BreadcrumbPanel` 虽然 `Visibility="Collapsed"` 且只在设置页显示，**对象和
  DataTemplate 仍在首帧物化**（源码无 `x:Load`）；上游 `QUICK-REFERENCE.md` 建议的
  `x:Load="False"` 只用在 ContentDialog，且其实也没写进 XAML。
- `HomePage.xaml` 用经典 `{Binding ActualWidth, ElementName=HomeRootGrid}`，运行时解析。
- 没有 `EnablePrelaunch`、没有 `PrelaunchActivated` 守卫、没有 `NavigationCacheMode`、
  没有列表虚拟化；§16.1 上游近 15 个提交全是标题栏/亚克力修正，**无性能提交**。
- 构造函数里还有标题栏、BitmapImage、事件订阅、Frame 导航等运行时工作。

所以「快」不是技巧，而是**对象图在编译期就变成了二进制 + 本机工厂**。

### 23.5 与 Reactor 的逐段对照

| 阶段 | 官方 XBF | Reactor（纯 C# DSL） |
|---|---|---|
| 类型解析 | 编译期 typeIndex → `Activate_*` 本机工厂 | 运行时 `new` WinRT 类型（§19 预热证明类型首次激活仅 ~0.2ms，不是大头） |
| 属性写入 | 节点流二进制常量 / 资源键索引，原生批量写 | C# 逐属性 setter + `ThemeResource`/`StaticResource` 查找树 |
| 树构建 | 节点流顺序即树，无中间表示 | `Element` tree（`tree=5~6ms`）+ reconciler 遍历/diff/挂树 |
| 事件与字段 | 整数 `connectionId` → `Connect()` | C# 委托闭包 / wrapper |
| 文本解析 | 无（PRI 直接给 1.8KB） | 无，但 DSL 声明在运行时逐条执行 |
| 实测耗时 | 无进程内埋点；3.2KB 原生物化 | `reconcile` 稳定 **62.7 / 63.3 / 63.9ms**（本轮 3 次） |

### 23.6 当轮交错实测（只作旁证，不作结论）

同机交错各 3 轮 `activate->visible`：官方 `912 / 507 / 1093ms`，
Reactor `870 / 422 / 507ms`；Reactor 的 `reconcile` 分别为 `63.9 / 63.3 / 62.7ms`。
**本轮负载漂移极大（官方自身跨度 586ms）**，不据此宣称谁更快；历史
§16.6 / §19 / §21 多轮交错结论仍是「持平或几十毫秒差，落在噪声里」。
能稳定归因的结构性差异，只有 Reactor 那 55~76ms 的 `reconcile`。

### 23.7 结论

官方首帧把**元素树、属性常量、类型索引、事件挂接、绑定**全部在编译期编码进
1.8KB XBF + 生成代码；运行时一次 `Application.LoadComponent` 由原生读取器批量物化，
C# 只剩少量动态逻辑。我们多付的是 `tree` 5~6ms + `reconcile` 55~76ms 的运行时
逐元素物化。这与 §21 的证伪结论一致：资源层 XBF 化只能把成本搬家，
**唯一能消掉这几十毫秒的是把静态骨架写成 `MainPage.xaml` 交给 VS 管线**
（架构变更，用户此前未选）。自研「Element 树序列化」最多省掉 tree 与部分查找，
属性 setter 仍要 C# 逐个调用，收益预计只有 10~20ms 且工程量等同重写 XAML 编译器。

### 23.8 复现

```powershell
makepri dump /if "$env:ProgramFiles\WindowsApps\28AE62C8.FurryXiyi.UWPTemplate_4.0.1.0_x64__x6xj4k7rkz5f4\UWPTemplate\UWPTemplate.pri" /of $env:TEMP\pri-Detailed.xml /dt Detailed /o
# 从 <NamedResource name="MainPage.xbf"> 的 <Base64Value> 解码；源码对照
git clone --depth 30 https://github.com/Furry-Xiyi/UWP-Blank-Template.git $env:TEMP\uwpt-upstream
# 生成代码形状（本机探针工程）
Get-Content $env:TEMP\startup-bench\P1\obj\x64\Release\net10.0-windows10.0.26100.0\win-x64\MainPage.g.cs
Get-Content $env:TEMP\startup-bench\P1\obj\x64\Release\net10.0-windows10.0.26100.0\win-x64\XamlTypeInfo.g.cs
```

## 24. 「批量造对象的 API」我们能不能用（2026-11-14）

### 24.1 公开 API 边界（Microsoft Learn 核实）

| API | 输入 | 能不能喂节点流 |
|---|---|---|
| `Windows.UI.Xaml.Application.LoadComponent(Object, Uri)` | PRI 里 `.xaml` URI → 同资源名的 `.xbf` | ❌ 只有 Uri 重载，**没有 Stream / byte[] / 节点流重载** |
| `Application.LoadComponent(Object, Uri, ComponentResourceLocation)` | 同上，多一个资源位置枚举 | ❌ 同上 |
| `Windows.UI.Xaml.Markup.XamlReader.Load(String)` | XAML **文本**字符串 | ❌ 只吃字符串 |
| `XamlReader.LoadWithInitialTemplateValidation(String)` | XAML 文本（额外校验模板） | ❌ 只吃字符串 |

`component` 参数文档原文：*"An object of the same type as the root element of
the XAML content to be loaded."* —— 即**目标对象由调用方先 new 好**，
`LoadComponent` 只负责把 XBF 节点流批量写进去。生成代码里 `this` 是
Page/UserControl，但类型本身不受限（我们早已用 `new ResourceDictionary()` 装载，
见 `WinUI2ThemeResources.TryLoadXbfOverrides` 与 `TryBootstrapCompiledResources`）。

**原生 XBF 节点流读取器 / ObjectWriter 不是公开 WinRT API**：它在
`Windows.UI.Xaml.dll` 内部，由 `genxbf.dll` 写、由框架读，opcode 表也不在托管侧
（§23.3 反编译 `XbfGenerator.cs` 只见 schema 传递）。第三方唯一能触达它的入口就是
「把 XBF 放进 PRI + 调 `LoadComponent`」。文档对常规场景的建议反而是用
`XamlReader.Load`，并明确它**不能** `x:Class`、不能挂事件、不能与 code-behind 集成。

### 24.2 我们其实已经在用

| 位置 | 装载什么 | 实测 |
|---|---|---|
| `WinUI2ThemeResources.TryLoadXbfOverrides` | 257 KB 主题字典 XBF | 20–28 ms |
| `ReactorApp.TryBootstrapCompiledResources` | 246 655 B App 资源层 XBF | 45–68 ms（§21：反而比 C# 引导慢 14–19 ms，端到端无净收益） |
| `SelfContainedNamedStyles` / `Reconciler` / `IconResolver` | `XamlReader.Load` 造 Style / DataTemplate / Path / Icon | 启动 20 ms 级（3 个 Style 变体） |

所以答案不是「能不能」，而是**已经用了，且 §21 证明它不自动带来净加速**。

### 24.3 新验证：`LoadComponent` 能批量物化任意 UIElement 树（不必是 Page）

在 `tools/xbf-host` 临时加了一份 **Grid 根**的静态骨架 XAML（含
`NavigationView` / `NavigationViewItem` / Border / StackPanel / TextBlock / Button，
16 个逻辑节点），VS XAML 编译器顺利产出 `FirstFrameProbe.xbf` **1700 B**
（官方 `MainPage.xbf` 1821 B，同量级）。运行时：

```csharp
var root = new Grid();
Application.LoadComponent(root,
    new Uri("ms-appx:///FirstFrameProbe.xaml"),
    ComponentResourceLocation.Application);
```

**成功**：`FFPROBE nodes=16 children=2`，没有 Page / UserControl / `x:Class` /
code-behind / `IComponentConnector`。XAML 里带 `x:Name="Nav"` 也不影响装载。

同一份 XAML 另存为文本文件放进布局根，用 `XamlReader.Load(text)` 对照。
非 AOT Release、连续 4 轮热态（每次新进程，哨兵文件开关，计时埋点在
`BOOTSTRAP_exit` 前）：

| 轮 | `LoadComponent` 首次 | 同进程第 2/3 次 | `XamlReader.Load` 第 1/2 次 |
|---|---|---|---|
| 1 | 36.9 | 2.4 / 2.4 | 6.0 / 3.4 |
| 2 | 35.3 | 1.8 / 1.4 | 6.2 / 2.6 |
| 3 | 31.5 | 1.6 / 1.2 | 4.4 / 1.9 |
| 4 | 31.8 | 1.8 / 1.4 | 6.1 / 2.5 |
| 5 | 29.4 | 2.3 / 2.2 | 4.2 / 1.8 |

（另一轮冷启动哨兵测得 `xbf0=20.2ms`；数字随进程年龄 / 机器负载漂移。）

**三条结论**：

1. **原生批量物化本身极便宜**：稳态 16 节点只要 **1.2–2.4 ms**，比
   `XamlReader.Load` 稳态 1.8–3.4 ms 略快但同一量级。对这么小的树，
   XML 文本解析成本几乎可忽略 —— **二进制格式本身不是速度的主要来源**。
2. **进程内首次装载要付 29–37 ms 固定成本**：PRI 查资源 + 节点流首次解析 +
   `NavigationView` 等控件类型/模板首次激活。第 2 次起走缓存/热表。
   启动只有一个首帧，**这 30 ms 逃不掉**，官方也一样要付（只是它的
   `App.xbf` 阶段已把控件资源与类型表热好，Page 装载是增量）。
3. 官方快在「编译期定型 + 没有 C# 逐属性 setter / diff / Element tree」，
   不在「存在一个更快的批量 API」。把 API 换过来，若动态部分仍由
   reconciler 挂，省下的只是静态骨架那一段。

### 24.4 由此多出一个比 §23 更轻的台阶

§23 说「唯一出路是把静态骨架写成 `MainPage.xaml`」—— 那需要改 Page 类型、
导航栈与 code-behind。本轮证明**不必**：写一份 Grid 根的
`FirstFrame.xaml` → VS 管线编成 XBF → 运行时 `new Grid()` +
`LoadComponent` 一次物化静态骨架 → 挂进 window → Reactor 只 reconcile 动态子节点。
不动 Page / 导航 / 生命周期，纯 Reactor DSL 只在静态骨架上退化。

粗算：省掉静态骨架对应的 `reconcile` 部分（整段 55–76 ms 里的一部分），
先付首次装载 ~30 ms，净收益预计 **20–40 ms**，仍小于机器噪声；且要处理
§21 那个坑 —— XBF 装载期会即时求值 `{ThemeResource}`，骨架里的平台资源键
必须换字面值或保证资源树已就绪。是否落地属于架构选择，**未实施**。

自研「Element 树 → XBF 字节流 → PRI → LoadComponent」也可行（格式可由
`genxbf.dll` + 反编译 schema 推出），但等于重写 XAML 编译器前端，且同样要付
首次 30 ms；§23.7 的 10–20 ms 上限判断不变。

### 24.5 复现与回退

```powershell
# 1) 在 tools/xbf-host/XbfHost.csproj 临时加 <Page Include="FirstFrameProbe.xaml" />
dotnet build samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Release `
  -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:ReactorBuildXbfHost=true
# 2) 把 obj/.../FirstFrameProbe.xbf 与源 XAML(另存 .txt) 拷进布局根，重新松散注册
# 3) LocalState/ff-probe.txt 写 1 作哨兵，读 startup-timing.log 的 FFPROBE 行
```

探针代码（`RunFirstFrameProbe` / `CountProbeNodes`）、两处调用、宿主工程里的
临时 `<Page>` 项、`FirstFrameProbe.xaml`、布局根两个文件与哨兵文件
**已全部删除**；`grep FirstFrameProbe|FFPROBE|ff-probe` 无残留。
笔记 §21 / §23 的结论均不受影响。


