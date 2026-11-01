using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Reactor.Uwp.Hosting;
using Windows.ApplicationModel.Activation;
using Windows.ApplicationModel.Core;
using Windows.Storage;
using Windows.UI;
using Windows.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WindowsUIApplication = Windows.UI.Xaml.Application;

namespace Reactor.Uwp.Hosting;

/// <summary>
/// 纯 C# 的 UWP 应用入口基类：替代 App.xaml + code-behind。
/// 负责 WinUI 2 运行时引导（XAML 元数据提供程序 + 控件资源字典），
/// 然后把根组件挂到当前窗口。
/// </summary>
public abstract partial class ReactorApplication : WindowsUIApplication,
    Windows.UI.Xaml.Markup.IXamlMetadataProvider
{
    /// <summary>
    /// 所有控件库的 XAML 元数据提供程序（按顺序查询，先命中者胜）。
    /// </summary>
    /// <remarks>
    /// <b>每个第三方控件库都必须在这里登记，否则其控件首次布局即原生崩溃。</b>
    /// 有 XAML 编译器时，生成的 App.g.i.cs 会把所有引用库的 Provider 串起来；
    /// 我们纯代码（无 App.xaml）没有这一层，只能自己串。
    /// 漏登记的代价：控件 <c>new</c> 得出来、属性也设得上，但一轮到套用模板 /
    /// 首次 Measure —— 框架按名字向 Application 查 <c>IXamlMetadataProvider</c>
    /// 拿到 null —— 就抛不带托管堆栈的 COMException“未指定的错误”
    /// （0x80004005），进程 fast-fail 退出 0xc000027b，
    /// <c>UnhandledException</c> 里 <c>e.Handled = true</c> 也拦不住。
    /// 症状与"集合投影写错"几乎一样，排查时先看这里。
    /// </remarks>
    private static readonly List<Windows.UI.Xaml.Markup.IXamlMetadataProvider> XamlMetadataProviders =
        new()
        {
            // WinUI 2（MUX）：NavigationView / BreadcrumbBar / RadioButtons / InfoBar …
            new Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider(),

            // CommunityToolkit SettingsControls：SettingsCard / SettingsExpander。
            // 类型名是 CsWinRT 给 WinRT 组件生成的（“Rns” + 下划线命名空间）。
            new CommunityToolkit.WinUI.Controls.SettingsControlsRns
                .CommunityToolkit_WinUI_Controls_SettingsControls_XamlTypeInfo
                .XamlMetaDataProvider(),
        };

    /// <summary>登记额外的控件库元数据提供程序（必须在窗口内容创建前调用）。</summary>
    public static void RegisterXamlMetadataProvider(
        Windows.UI.Xaml.Markup.IXamlMetadataProvider provider)
    {
        if (provider is not null)
        {
            XamlMetadataProviders.Add(provider);
        }
    }

    /// <inheritdoc/>
    public Windows.UI.Xaml.Markup.IXamlType GetXamlType(Type type)
    {
        foreach (var provider in XamlMetadataProviders)
        {
            if (provider.GetXamlType(type) is { } found)
            {
                return found;
            }
        }

        // 返回 null 是有意义的：XAML 用 null 表示"这个 Application 不认识该类型"。
        return null!;
    }

    /// <inheritdoc/>
    public Windows.UI.Xaml.Markup.IXamlType GetXamlType(string fullName)
    {
        foreach (var provider in XamlMetadataProviders)
        {
            if (provider.GetXamlType(fullName) is { } found)
            {
                return found;
            }
        }

        return null!;
    }

    /// <inheritdoc/>
    public Windows.UI.Xaml.Markup.XmlnsDefinition[] GetXmlnsDefinitions() =>
        XamlMetadataProviders
            .SelectMany(provider => provider.GetXmlnsDefinitions() ?? Array.Empty<Windows.UI.Xaml.Markup.XmlnsDefinition>())
            .ToArray();

    /// <summary>创建根组件。</summary>
    protected abstract Component CreateRootComponent();

    /// <summary>全局未处理异常处理器：完整托管堆栈落盘（含递归的 InnerException）。</summary>
    private void OnUnhandledException(object sender, Windows.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        // 先把堆栈同步 flush 落盘，再决定要不要让它按默认流程崩溃退出。
        Trace($"UNHANDLED EXCEPTION 0x{e.Exception.HResult:X8}: " + Flatten(e.Exception));

        // 原生 XAML（布局 / 渲染 / SetTitleBar 等）抛出来的 COMException 常常
        // 不带任何托管堆栈——日志里只有一个 “未指定的错误”，等于没有线索，
        // 而且 UWP 一旦走到未处理异常就直接终止进程（0xc000027b），
        // 一次运行只能暴露一个问题。诊断期间对这类异常先吞掉（去重、限量），
        // 让进程活着，好在同一次运行里收集到后续信息。
        // 诊断期曾在这里吞掉异常（e.Handled = true）以换取同一次运行里多收集一点线索。
        // 崩溃根因已定位（第三方控件库漏登记 XamlMetadataProvider），恢复默认行为：不吞。
        Trace(DumpVisualTree());
    }

    /// <summary>
    /// 诊断用：把窗口可视树打成缩进文本。
    /// 原生异常（典型是“已指定错误的 E_FAIL”，如重复挂载、控件缺模板）
    /// 没有任何托管堆栈，只能靠这棵树定位是哪个控件出的问题。
    /// </summary>
    private static string DumpVisualTree()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("[reactor] 可视树快照:");

        void Walk(Windows.UI.Xaml.DependencyObject? node, int depth, int index)
        {
            if (node is null || depth > 30 || sb.Length > 40000)
            {
                return;
            }

            var name = node.GetType().Name;
            var extra = string.Empty;

            if (node is Windows.UI.Xaml.FrameworkElement fe)
            {
                if (!string.IsNullOrEmpty(fe.Name))
                {
                    name = $"{fe.Name}:{name}";
                }

                if (fe.Visibility != Windows.UI.Xaml.Visibility.Visible)
                {
                    extra = $" <{fe.Visibility}>";
                }
            }

            sb.AppendLine($"  {new string(' ', depth * 2)}[{index}] {name}{extra}");

            try
            {
                var count = Windows.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
                for (var i = 0; i < count; i++)
                {
                    Walk(Windows.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i), depth + 1, i);
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"  {new string(' ', depth * 2)}<遍历中断: {ex.Message}>");
            }
        }

        try
        {
            Walk(Windows.UI.Xaml.Window.Current?.Content, 0, 0);
        }
        catch (Exception ex)
        {
            sb.AppendLine($"<无法遍历: {ex.Message}>");
        }

        return sb.ToString();
    }

    private static string Flatten(Exception? ex)
    {
        var sb = new System.Text.StringBuilder();
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            sb.AppendLine($"  [{cur.GetType().FullName}] {cur.Message}");
            sb.AppendLine(cur.StackTrace);
        }

        return sb.ToString();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 全局兜底：Activate() 之后异步抛出的异常（布局/渲染）不经过下方 try 块，
        // 未处理会 fail-fast（0xc000027b）且不带托管堆栈。这里捕获写盘、临时吞掉以观其变。
        UnhandledException += OnUnhandledException;

        try
        {
            BootstrapWinUi2();

            // 窗口关闭时显式退出进程：纯代码宿主缺少标准 App.xaml 的 PLM 生命周期兜底，
            // 不退出会导致每次运行都残留僵尸进程，日积月累锁死 AppX\clrjit.dll（DEP0500）。
            // 注意：CoreApplication.Exit 不能在激活事件处理器里直接调用，这里是在 Closed 回调里调用。
            Window.Current.Closed += (_, _) => CoreApplication.Exit();

            // 旧 API（ReactorApp.ApplyWindowSpec / AttachPrimaryWindow(host)）在上游
            // 重构后消失：现行架构是 ReactorWindow 构造时自建 ReactorHost，根组件经
            // MountAndActivate(rootFactory) 挂载。语义等价：先有窗口、再 Mount 根，
            // 首帧推后到窗口挂好之后（见 ReactorHost.Mount 的 remarks；标题/初始尺寸/
            // 呈现方式由 ReactorWindow 构造与 ApplyChrome 负责）。
            var spec = Microsoft.UI.Reactor.ReactorApp.BuildInitialWindowSpec(
                Microsoft.UI.Reactor.ReactorApp.Options);

            // 包装 Window.Current 并登记成 PrimaryWindow（幂等）：从这里开始组件里
            // 可以用 UseWindow() 拿到它（尺寸/DPI/可见/激活四条读数与事件都是真接线）。
            var window = Microsoft.UI.Reactor.ReactorApp.PrimaryWindow ??=
                new Microsoft.UI.Reactor.ReactorWindow(spec);

            // UWP 移植：现行 ReactorHost 直接把渲染结果写进 Window.Current.Content
            // （无旧版 Frame 壳），下压内边距暂无挂点——P4 清单（标题栏区域仍延伸、
            // caption 配色照常应用）。
            ExtendIntoTitleBar(null);

            // 窗口就位之后才渲染首帧——顺序反过来就是那条 2026-10-20 的运行期错。
            // ActivateOnOpen 的处理在 MountAndActivate 内部（同上游 Run 链路）。
            window.MountAndActivate(CreateRootComponent, renderFunc: null);

            if (!window.Spec.ActivateOnOpen)
            {
                // 诚实交代：UWP 面上没有窗口级 Show()，所以设了 false 之后
                // 唯一的回头路是应用自己调 Window.Current.Activate()。
                Trace("WindowSpec.ActivateOnOpen=false：宿主未调用 Activate()，需要显示时请自行 Window.Current.Activate()。");
            }
        }
        catch (Exception ex)
        {
            Trace("FATAL: " + ex);
            throw;
        }
    }

    /// <summary>
    /// 让背景材质（Mica / 亚克力）延伸到标题栏区域，否则标题栏会留一条纯色带、
    /// 材质只出现在内容区。做法与 UWP 模板一致：扩展视图进标题栏 +
    /// 把标题栏按钮背景设为透明，再用根 Frame 的 Padding 把内容压回标题栏下方。
    /// </summary>
    private static Windows.UI.Xaml.Controls.Frame? _rootFrame;
    private static bool _ownsTitleBar;

    /// <summary>
    /// 内容当前是否延伸进标题栏。默认 <c>true</c>——本库的 Mica/亚克力要铺满整窗，
    /// 所以宿主默认走"延伸 + 顶部内边距"那条模板同款路径。
    /// <see cref="ApplyContentIntoTitleBar"/> 可以按 <see cref="WindowSpec"/> 显式改它。
    /// </summary>
    private static bool _contentExtended = true;

    /// <summary>
    /// 按 <see cref="WindowSpec.ExtendsContentIntoTitleBar"/> 应用标题栏延伸。
    /// 由 <see cref="ReactorWindow"/> 在建窗口与 <c>Update</c> 时调用。
    /// </summary>
    /// <remarks>
    /// 【平台落点】官方那条写的是 <c>Window.ExtendsContentIntoTitleBar</c>；UWP 的
    /// 等价开关在 <c>CoreApplicationView.TitleBar.ExtendViewIntoTitleBar</c>。
    /// <c>null</c> 表示"沿用宿主默认"（延伸），与官方用 <c>null</c> 表示"由挂载的
    /// TitleBar 元素推断"同形状。<b>推断链现在有了</b>（2026-10-21，W3.1）：
    /// <c>TitleBar(...)</c> 元素挂载时不反过来把 <c>null</c> 翻成 <c>true</c>——
    /// 因为本库宿主<b>默认就是延伸</b>（见 <see cref="_contentExtended"/> 那条注释），
    /// 官方那边默认是不延伸、所以要翻。两边在"作者没写"这一档得到同一个画面，
    /// 走的是两条路；差别只在官方 <c>ReactorHost</c> 裸宿主那种情况下不延伸。
    /// 撤掉延伸时必须同时把顶部内边距归零：内边距是给"内容压在标题栏下面"那套用的，
    /// 留着就是一段无主的空白。
    /// </remarks>
    internal static void ApplyContentIntoTitleBar(bool? extends)
    {
        // 显式 false 要单独记一笔：顶栏元素靠它决定"要不要把自己注册成拖拽区"
        // （官方同一判据，Element.cs:5268-5269）。只把值合算成 bool 就查不回来
        // "null（沿用默认）"与"显式关掉"这两种截然不同的状态。
        _extensionExplicitlyOff = extends == false;

        var value = extends ?? true;
        if (value == _contentExtended)
        {
            return;
        }

        _contentExtended = value;

        try
        {
            CoreApplication.GetCurrentView().TitleBar.ExtendViewIntoTitleBar = value;
        }
        catch (Exception ex)
        {
            Trace("ApplyContentIntoTitleBar failed: " + ex.Message);
        }

        UpdateTitleBarPadding();
    }

    /// <summary>页面声明"我自己管理标题栏"时（根元素上的 .OwnsTitleBar()），
    /// 宿主不再自动下压——否则模板式布局会被下压两次（宿主 32px + 页面 32px）。</summary>
    internal static void SetOwnsTitleBar(bool owns)
    {
        if (_ownsTitleBar == owns)
        {
            return;
        }

        _ownsTitleBar = owns;
        UpdateTitleBarPadding();
    }

    private static void UpdateTitleBarPadding()
    {
        if (_rootFrame is null)
        {
            return;
        }

        try
        {
            // 三种"不需要下压"：页面自己管标题栏、挂了顶栏元素、或者内容没有延伸进标题栏
            // （那时候系统自己画标题栏，内容本来就在它下面）。
            // 顶栏元素那一支是本轮（W3.1）补的：官方 <c>TitleBar(...)</c> 就画在 caption
            // 覆盖的那一行上，宿主再压一次就是"顶栏底下多出一条空白"，
            // 与 <see cref="SetOwnsTitleBar"/> 当年为模板页解决的是同一个双压问题。
            // 两条贡献用 <b>或</b> 合起来而不是互相覆盖：根元素的 .OwnsTitleBar() 每轮都会
            // 被 ReactorHost 重设一遍（ReactorHost.cs:276），谁后写谁赢的话，
            // 顶栏元素的下压权会被一次无关的重渲染抹掉。
            var height = _contentExtended ? CoreApplication.GetCurrentView().TitleBar.Height : 0d;
            var noPadding = _ownsTitleBar || _titleBarElementCount > 0;
            _rootFrame.Padding = noPadding ? new Thickness(0) : new Thickness(0, height, 0, 0);
        }
        catch (Exception ex)
        {
            Trace("UpdateTitleBarPadding failed: " + ex.Message);
        }
    }

    private static void ExtendIntoTitleBar(Windows.UI.Xaml.UIElement? root)
    {
        try
        {
            // UWP 移植：现行 ReactorHost 不再用 Frame 包壳（直接写 Window.Content），
            // 只有调用方显式传 Frame 时才启用下压内边距那条路径。
            _rootFrame = root as Windows.UI.Xaml.Controls.Frame;

            CustomizeTitleBar();

            // Frame 的模板把 Padding 绑到 ContentPresenter，
            // 所以顶栏高度走 Padding：材质仍然铺满整窗，内容被压到标题栏下面。
            UpdateTitleBarPadding();
            CoreApplication.GetCurrentView().TitleBar.LayoutMetricsChanged +=
                (_, _) => UpdateTitleBarPadding();
        }
        catch (Exception ex)
        {
            Trace("ExtendIntoTitleBar failed: " + ex.Message);
        }
    }

    /// <summary>
    /// 标题栏延伸到客户区 + 三个胶囊按钮的配色（对齐模板的
    /// <c>AppThemeManager.CustomizeTitleBar</c>）。
    /// </summary>
    /// <remarks>
    /// 只把按钮<b>背景</b>刷成透明是不够的：前景色还是系统默认的深色，
    /// 应用切到深色主题后就是"深字压深底"，三个按钮几乎看不见。
    /// 所以前景 / 失焦前景 / 悬停 / 按下都要按当前明暗重设——
    /// 主题切换时由 <see cref="ReactorHost"/> 的 <c>ActualThemeChanged</c> 重新调用。
    /// </remarks>
    internal static void CustomizeTitleBar()
    {
        try
        {
            CoreApplication.GetCurrentView().TitleBar.ExtendViewIntoTitleBar = true;
        }
        catch (Exception ex)
        {
            Trace("CustomizeTitleBar(extend) failed: " + ex.Message);
        }

        ApplyCaptionColors(IsDarkTheme());
    }

    /// <summary>
    /// caption 三个按钮的配色，<b>唯一写入点</b>。
    /// </summary>
    /// <remarks>
    /// 从 <see cref="CustomizeTitleBar"/> 里拆出来是因为顶栏元素那族带来了第二个调用者：
    /// <c>TitleBar(...).PreferredTheme(...)</c> 要按<b>作者声明的明暗</b>而不是当前主题上色
    /// （见 <see cref="RefreshTitleBarCaption"/>）。两组颜色只差一个 <c>dark</c> 布尔，
    /// 抄两遍必然一份先过时——这正是本仓一路的"判据收汇到一处"那条规矩。
    /// </remarks>
    private static void ApplyCaptionColors(bool dark)
    {
        try
        {
            var titleBar = Windows.UI.ViewManagement.ApplicationView.GetForCurrentView().TitleBar;

            // 必须把按钮背景刷成透明，否则三个胶囊按钮是不透明色块。
            titleBar.ButtonBackgroundColor = Colors.Transparent;
            titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;

            var foreground = dark ? Colors.White : Colors.Black;

            // 失焦按钮用不透明灰（与 WinUI 3 模板一致，比"半透明前景"稳定）。
            var inactiveForeground = dark
                ? Color.FromArgb(255, 128, 128, 128)
                : Color.FromArgb(255, 160, 160, 160);

            var hoverBackground = dark
                ? Color.FromArgb(20, 255, 255, 255)
                : Color.FromArgb(20, 0, 0, 0);

            titleBar.ButtonForegroundColor = foreground;
            titleBar.ButtonInactiveForegroundColor = inactiveForeground;
            titleBar.ButtonHoverBackgroundColor = hoverBackground;
            titleBar.ButtonHoverForegroundColor = foreground;
            titleBar.ButtonPressedBackgroundColor =
                Color.FromArgb(30, hoverBackground.R, hoverBackground.G, hoverBackground.B);
            titleBar.ButtonPressedForegroundColor = foreground;
        }
        catch (Exception ex)
        {
            Trace("ApplyCaptionColors failed: " + ex.Message);
        }
    }

    // ── 顶栏元素（TitleBar(...)）的窗口侧簿记 ──────────────────────────
    //
    // 【为什么这件事住在宿主、不住在 handler】官方也一样：元素侧的 Imperative 入口
    // （Element.cs:5224-5233）只负责把声明"报"给窗口，真正记账与写 caption 的
    // MarkTitleBarControlPresent / SetElementTitleBarTheme / SetElementTitleBarHeight
    // 全在 ReactorWindow 上（ReactorWindow.cs:2033-2062 / :2173）。UWP 这边窗口的
    // 静态面就挂在本类上（_rootFrame / _contentExtended / UpdateTitleBarPadding 都是这里的），
    // 所以那一半账搬到这里，形状不变。
    //
    // 【_titleBarElementCount 为什么是计数而不是布尔】官方支持多条顶栏同时挂载
    // （"With several declaring title bars mounted, the most recent declaration wins
    // and the others take over as it goes away"，Element.cs:5159-5160）。布尔会在
    // 第二条挂载、第一条卸载时就把窗口侧的效果撤掉。

    /// <summary>当前挂载的 <c>TitleBar(...)</c> 元素条数（&gt;0 时宿主不再自动下压内容）。</summary>
    private static int _titleBarElementCount;

    /// <summary><see cref="WindowSpec.ExtendsContentIntoTitleBar"/> 是否被显式写成 <c>false</c>。</summary>
    private static bool _extensionExplicitlyOff;

    /// <summary>caption 明暗声明链（最后写入者赢，与官方 <c>_titleBarThemeDeclarations</c> 同形状）。</summary>
    private static readonly List<(WeakReference<FrameworkElement> Bar, WindowTitleBarTheme Theme)>
        CaptionThemeDeclarations = new();

    /// <summary>
    /// 顶栏元素挂载：记一条数、刷新下压、登记它声明的 caption 明暗。
    /// 由 <c>Internal/Handlers.TitleBar.cs</c> 的 Mount 调（对应官方
    /// <c>RegisterWindowTitleBar</c> 里那条 mount Imperative）。
    /// </summary>
    internal static void TitleBarElementMounted(FrameworkElement bar, WindowTitleBarTheme? theme)
    {
        _titleBarElementCount++;
        UpdateTitleBarPadding();
        RecordCaptionTheme(bar, theme);
    }

    /// <summary>顶栏元素更新：只重新登记声明（官方 update 侧只做 theme + height，不重设拖拽区）。</summary>
    internal static void TitleBarElementUpdated(FrameworkElement bar, WindowTitleBarTheme? theme) =>
        RecordCaptionTheme(bar, theme);

    /// <summary>顶栏元素卸载：撤自己那条声明与那条数，别把别的顶栏的效果一起带走。</summary>
    internal static void TitleBarElementUnmounted(FrameworkElement bar)
    {
        if (_titleBarElementCount > 0)
        {
            _titleBarElementCount--;
        }

        WithdrawCaptionTheme(bar);
        UpdateTitleBarPadding();
    }

    /// <summary>
    /// 顶栏元素要不要把自己那一行注册成窗口拖拽区。
    /// 官方同判据：<c>ExtendsContentIntoTitleBar</c> 被显式写成 false 时就跳过
    /// <c>SetTitleBar</c>（<c>Element.cs:5268-5269</c>），因为内容没有延伸进标题栏、
    /// 那一行根本不在 caption 覆盖的范围里。
    /// </summary>
    internal static bool ShouldDesignateTitleBarDragRegion => !_extensionExplicitlyOff;

    private static void RecordCaptionTheme(FrameworkElement bar, WindowTitleBarTheme? theme)
    {
        var index = IndexOfCaptionDeclaration(bar);

        // 逐字对齐官方 SetElementTitleBarTheme 的两条早退（:2053-2055）：
        // 值没变不动、"本来就没登记且这次也没声明"更不动——后者是"撤掉一条不存在的声明"
        // 这种空动作，做出来会白刷一次 caption。
        if (index >= 0 && CaptionThemeDeclarations[index].Theme == theme)
        {
            return;
        }

        if (index < 0 && theme is null)
        {
            return;
        }

        if (index >= 0)
        {
            CaptionThemeDeclarations.RemoveAt(index);
        }

        if (theme is { } declared)
        {
            CaptionThemeDeclarations.Add((new WeakReference<FrameworkElement>(bar), declared));
        }

        ApplyCaptionTheme();
    }

    /// <summary>卸载路径：撤掉<b>这一条</b>顶栏自己的声明，然后按剩下的重新上色。</summary>
    private static void WithdrawCaptionTheme(FrameworkElement bar)
    {
        var index = IndexOfCaptionDeclaration(bar);
        if (index < 0)
        {
            return;
        }

        CaptionThemeDeclarations.RemoveAt(index);
        ApplyCaptionTheme();
    }

    private static int IndexOfCaptionDeclaration(FrameworkElement bar)
    {
        for (var i = 0; i < CaptionThemeDeclarations.Count; i++)
        {
            if (CaptionThemeDeclarations[i].Bar.TryGetTarget(out var live) && ReferenceEquals(live, bar))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>最后一条<b>还活着</b>的声明；顺手把死引用清掉（官方 <c>:2033-2042</c> 同处理）。</summary>
    private static WindowTitleBarTheme? CurrentCaptionTheme()
    {
        for (var i = CaptionThemeDeclarations.Count - 1; i >= 0; i--)
        {
            if (CaptionThemeDeclarations[i].Bar.TryGetTarget(out _))
            {
                return CaptionThemeDeclarations[i].Theme;
            }

            CaptionThemeDeclarations.RemoveAt(i);
        }

        return null;
    }

    private static void ApplyCaptionTheme()
    {
        if (CurrentCaptionTheme() is { } declared)
        {
            ApplyCaptionColors(CaptionIsDark(declared));
            return;
        }

        // 没有任何声明：交还给宿主自己那份按当前主题算的颜色。
        // 【与官方的差异要说明】官方那句"交还给 Reactor 第一次写之前 caption 的值"
        // （Element.cs:5158-5159 + ReactorWindow.cs:2087）baseline 是<b>应用或平台</b>设的；
        // 本库宿主在启动时就已经按主题写过一轮 caption 颜色（<see cref="CustomizeTitleBar"/>），
        // 所以这里的 baseline 只能是"宿主那份"，不是"Reactor 之前的系统值"——
        // UWP 那 12 个 Color? 没有"恢复默认"这一档（写进去的就是本地值，清不掉）。
        ApplyCaptionColors(IsDarkTheme());
    }

    /// <summary>
    /// 主题变化时重刷 caption（由 <see cref="ReactorHost"/> 的 <c>ActualThemeChanged</c> 调）。
    /// </summary>
    /// <remarks>
    /// 这里<b>不再</b>重设 <c>ExtendViewIntoTitleBar</c>。改之前主题一变就调
    /// <see cref="CustomizeTitleBar"/>，而那个方法第一句就是把延伸强设回 <c>true</c>——
    /// 于是 <c>WindowSpec.ExtendsContentIntoTitleBar = false</c> 会被"切一次主题"冲掉。
    /// 延伸开关的归属权在 <see cref="ApplyContentIntoTitleBar"/> 那一处，不该被配色路径顺手动。
    /// </remarks>
    internal static void RefreshTitleBarCaption()
    {
        if (CurrentCaptionTheme() is { } declared)
        {
            ApplyCaptionColors(CaptionIsDark(declared));
            return;
        }

        ApplyCaptionColors(IsDarkTheme());
    }

    /// <summary>
    /// 声明的明暗 → 要不要按深色上色。
    /// </summary>
    /// <remarks>
    /// <c>Light</c>/<c>Dark</c> 直读。<c>UseDefaultAppMode</c> 在官方那边是"跟应用模式走"
    /// （<c>AppWindow.TitleBar.PreferredTheme</c> 那个枚举的原话），UWP 这边就是应用的
    /// <c>RequestedTheme</c>；<c>Legacy</c> 是"老样式、跟系统"，落到本库的
    /// <see cref="IsDarkTheme"/> 那条链（当前帧的 ActualTheme → RequestedTheme → 应用主题）。
    /// 【边界】这两条是<b>凑出来的近似</b>：UWP 的 caption 没有"模式开关"，只有一组颜色，
    /// 所以"Legacy 长什么样"在这里只能等于"本库宿主本来会画的那份"。判据表与证据见
    /// <c>docs/parity/api-gap.md</c> §24。
    /// </remarks>
    private static bool CaptionIsDark(WindowTitleBarTheme theme) => theme switch
    {
        WindowTitleBarTheme.Light => false,
        WindowTitleBarTheme.Dark => true,
        WindowTitleBarTheme.UseDefaultAppMode =>
            WindowsUIApplication.Current.RequestedTheme == ApplicationTheme.Dark,
        _ => IsDarkTheme(),
    };


    /// <summary>与 <see cref="ReactorHost"/> 里那份同序的明暗判定（这份是静态的）。</summary>
    private static bool IsDarkTheme()
    {
        var theme = _rootFrame?.ActualTheme ?? ElementTheme.Default;
        if (theme == ElementTheme.Default)
        {
            theme = _rootFrame?.RequestedTheme ?? ElementTheme.Default;
        }

        if (theme == ElementTheme.Default)
        {
            theme = WindowsUIApplication.Current.RequestedTheme == ApplicationTheme.Dark
                ? ElementTheme.Dark
                : ElementTheme.Light;
        }

        return theme == ElementTheme.Dark;
    }

    /// <summary>
    /// 纯代码加载 WinUI 2：
    /// 1) 初始化 XamlControlsXamlMetaDataProvider；
    /// 2) 合并 XamlControlsResources —— 等价于 App.xaml 里的
    ///    &lt;XamlControlsResources/&gt;。
    /// 必须在 OnLaunched（而非构造函数）中执行，且早于任何 WinUI 控件创建。
    /// </summary>
    private void BootstrapWinUi2()
    {
        Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider.Initialize();

        if (!Resources.MergedDictionaries.Any(d => d is XamlControlsResources))
        {
            Resources.MergedDictionaries.Add(new XamlControlsResources());
        }

        // WinUI 2 的原生实现是 MSIX 框架包（不在 AppX 里），而 PackageDependency 只有
        // MinVersion、锁不住上限 —— NuGet 基线版本不等于实际加载的那份。放在这里
        // （WinUI 初始化之后、首帧之前）落一行，排查时一眼能看到"这次跑的是哪一份"，
        // A/B 对照的版本轴才是显式的。详见 RuntimeDiagnostics 的备注。
        ReactorLog.Info(ReactorLogChannel.Host, $"RUNTIME {RuntimeDiagnostics.Report()}");
    }

    /// <summary>
    /// 诊断日志。落到 <c>LocalState\reactor-startup.log</c>。
    /// stowed exception (0xC000027B) 不会带托管堆栈，只能靠落盘定位。
    /// 可在任意线程调用；非 UI 线程访问 <c>ApplicationData</c> 可能失败，此时只留 Debug 输出。
    /// </summary>
    /// <remarks>
    /// <b>本方法只是兼容外壳。</b>框架内部已全部改用 <see cref="ReactorLog"/>（有通道、有级别、
    /// 有内存环形缓冲）；新代码请直接用 <see cref="ReactorLog"/>，别再往这里加前缀约定。
    /// </remarks>
    public static void Trace(string message) =>
        ReactorLog.Write(ReactorLogChannel.Host, ReactorLogLevel.Info, message);
}

/// <summary>
/// 泛型便捷入口：应用只需写
/// <c>sealed class App : ReactorApplication&lt;MyRootComponent&gt; { }</c>。
/// </summary>
public abstract partial class ReactorApplication<TRoot> : ReactorApplication
    where TRoot : Component, new()
{
    protected sealed override Component CreateRootComponent() => new TRoot();
}
