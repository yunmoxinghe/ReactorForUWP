// 纯 Reactor 版 UWP 模板入口（顶级语句）。与 ReactorGallery 同形：
// 应用侧不写 App.xaml、不写 Main、不调用 Application.Start / 不读 Application.Resources。
// 资源初始化、窗口托管、沉浸式标题栏全部在库内 ReactorApplication/ReactorWindow 完成；
// UI 用 Reactor 的 C# DSL 写在 AppShell + 三个页面组件里（无 XAML 编译器参与）。
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Hosting;
using UwpTemplateReactor;

// CommunityToolkit SettingsCard/SettingsExpander 的模板来自类库 Themes/Generic.xbf。
// 该 XBF 里的 local: 类型由类库自带的 XAML 编译器生成 provider 解析；Native AOT 下
// ReactorApp.TryRegisterControlAssembly() 的 GetTypes() 反射发现可能拿不到它（类型被裁剪），
// 于是导航到设置页加载模板时 XAML 按名查类型失败 → COMException 0x80004005 /
// 0xc000027b。这里静态 new 一次，既把 provider 及其类型表钉进 AOT 图，也显式注册。
Microsoft.UI.Reactor.ReactorApp.RegisterControlAssembly(
    new CommunityToolkit.WinUI.Controls.SettingsControlsRns
        .CommunityToolkit_WinUI_Controls_SettingsControls_XamlTypeInfo.XamlMetaDataProvider());

// 微软官方《Handle app prelaunch》推荐：在 Application.Start 之前 opt-in，让系统在
// 空闲时预启动本应用并挂起；用户真正点击时走 resume，冷启动成本被提前摊销。
// 上游模板没有这一步（它也没有 PrelaunchActivated 守卫）。本框架 OnLaunched 已有
// `if (args.PrelaunchActivated) return;`，预启动阶段不会建窗/不置 _startupInvoked，
// 语义是安全的。注意：仅 Store 安装 + 系统资源/使用频率启发式允许时生效，
// 松散注册（run-*.ps1 / measure-app-startup.ps1）不会触发，测速脚本测不到它。
Windows.ApplicationModel.Core.CoreApplication.EnablePrelaunch(true);


// 官方模板从不设置 ApplicationView.Title：UWP 的 ApplicationFrameHost 会自动用清单里的
// uap:VisualElements DisplayName（原模板为 ms-resource:AppDisplayName）作为窗口标题。
// 这里传显示名只为表达「用应用名做标题」的意图，ReactorWindow 会把它规范化掉，
// 不会写进 ApplicationView.Title，否则系统会拼成「UWP 模板 - UWP 模板」。尺寸交给 OS。
// 诊断臂（LocalFolder 标记切换，默认关闭）：
//   root-handbuilt.on → 手写 WinRT 树（测「原生装配成本」，与 legacy 差值 = 声明式税）
//   root-textonly.on  → 最小根（测「资源引导 + 宿主」的固定成本）
//   xaml-prefab.on    → XAML 骨架首帧（已在 AppShell 内部判分支）
if (RootProbe.Handbuilt)
    ReactorApp.Run<HandbuiltRoot, App>(Strings.AppDisplayName, configure: RootProbe.ApplyStartupBackground);
else if (RootProbe.TextOnly)
    ReactorApp.Run<TextOnlyRoot, App>(Strings.AppDisplayName, configure: RootProbe.ApplyStartupBackground);
else
    ReactorApp.Run<AppShell, App>(Strings.AppDisplayName, configure: RootProbe.ApplyStartupBackground);
