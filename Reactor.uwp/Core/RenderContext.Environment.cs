// ============================================================
// 环境钩子一族：主题 / 无障碍显示 / 窗口度量。
//
// 对标官方 src/Reactor/Core/RenderContext.cs 的三段（1290-1560 色彩与无障碍、
// 1877-1954 响应式度量、2131-2155 与 2356-2375 DPI 与断点），
// 以及 src/Reactor/Core/Component.cs 上对应的那组 protected 转发。
// 算法照官方搬，**只在三处平台落点上换实现**，每一处都在下面写了为什么。
//
// 这一族**不是**"官方有名字、我们补个空壳"——每条都读真值、订阅真事件、
// 状态变了真的请求重渲染。探针（tools/migration/run_probe.sh）报的六个钩子缺口里，
// UseColorScheme / UseIsDarkTheme / UseReducedMotion / UseWindowSize 四条在这一批关掉，
// UseWindow 于 2026-10-20 随窗口宿主层落地（成员面只是官方的一小截，见文件末①）；
// 只剩 UseWindowPosition 一条**故意不做**，理由记在文件末的②里。
// ============================================================

using System;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Core;

public sealed partial class RenderContext
{
    // ════════════════════════════════════════════════════════════════
    //  色彩方案（官方 RenderContext.cs:1294-1334）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 返回应用全局的 <see cref="ColorScheme"/>（<see cref="ColorScheme.Light"/> 或
    /// <see cref="ColorScheme.Dark"/>，读自 <c>Application.Current.RequestedTheme</c>）。
    /// <para>
    /// 每次渲染重新取值：主题变了由宿主触发重渲染，这个钩子自然拿到新值。
    /// 官方那一条也是这样，且**不消耗 hook 槽位**——所以本框架也不消耗，
    /// 官方组件里的 hook 顺序搬过来才不会被我们改动。
    /// </para>
    /// <para>
    /// 与 <c>.RequestedTheme(...)</c> 修饰符无关：这条钩子看的是应用，不是调用方在树里的位置，
    /// 所以处在 <c>.RequestedTheme(Dark)</c> 子树里的组件仍然报告应用主题。
    /// 运行中的应用里它也不会返回 <see cref="ColorScheme.HighContrast"/>——
    /// 强制颜色模式请用 <see cref="UseHighContrast"/>。
    /// </para>
    /// </summary>
    public ColorScheme UseColorScheme()
    {
        // 只看应用全局。Application.Current.RequestedTheme 只有 Light / Dark 两值，
        // 所以 FromActualTheme 走不到 ElementTheme.Default 那条臂（也就报不出 HighContrast），
        // 除非 Application.Current 为 null（在非 UI 线程上调用）。
        // 改成读调用方 FrameworkElement.ActualTheme 会让它变成"子树感知"，
        // 但 RenderContext 在钩子时点上没有元素引用——官方同理，两边形状保持一致。
        var theme = global::Windows.UI.Xaml.Application.Current?.RequestedTheme;
        var elementTheme = theme switch
        {
            global::Windows.UI.Xaml.ApplicationTheme.Dark => ElementTheme.Dark,
            global::Windows.UI.Xaml.ApplicationTheme.Light => ElementTheme.Light,
            _ => ElementTheme.Default,
        };
        return ColorSchemeContext.FromActualTheme(elementTheme);
    }

    /// <summary>
    /// 便捷包装——应用全局色彩方案是 <see cref="ColorScheme.Dark"/> 时返回 <c>true</c>。
    /// 就是 <c>UseColorScheme() == ColorScheme.Dark</c>，所以继承那条钩子的全部语义：
    /// 它不观察元素级的 <c>RequestedTheme</c> 覆盖。
    /// </summary>
    public bool UseIsDarkTheme() => UseColorScheme() == ColorScheme.Dark;

    // ════════════════════════════════════════════════════════════════
    //  高对比度 / 无障碍显示面（官方 RenderContext.cs:1336-1440）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 系统处于高对比度（强制颜色）主题时返回 <c>true</c>；切换时自动重渲染本组件。
    /// <para>
    /// 用途：对写死颜色的自定义样式做条件覆盖（背景、前景、边框）。用 ThemeResource
    /// 画笔的控件自己会跟着主题走，这条钩子是给那些直接给出色值的组件用的。
    /// </para>
    /// </summary>
    /// <remarks>
    /// 必须与 <see cref="UseHighContrastScheme"/> **二选一**调用，不能两个都用：
    /// 它们消耗的是同一组 hook 槽位，两个都调会让第二轮渲染的 hook 数对不上。
    /// </remarks>
    public bool UseHighContrast() => UseHighContrastState().IsHighContrast;

    /// <summary>
    /// 返回高对比度方案名（例如 <c>"Enhanced Contrast"</c>），不在高对比度模式时返回 <c>null</c>；
    /// 方案变了自动重渲染本组件。与 <see cref="UseHighContrast"/> 消耗同一组槽位，二选一。
    /// </summary>
    public string? UseHighContrastScheme() => UseHighContrastState().HighContrastScheme;

    private HighContrastState UseHighContrastState()
    {
        var (state, _) = UseState(new HighContrastState());

        // 在渲染期间播种，而不是在下那个 effect 里。effect 要等首次渲染提交后才跑，
        // 那时读到的值对用户真正看到的那一帧已经晚了：每一帧都会带着
        // IsHighContrast=false 画出来，而一直不重渲染的组件就把这个错值永久留住。
        // 对无障碍钩子来说这是最坏的方向。加守卫是为了每组件构造一次设置对象，不是每帧一次。
        if (!state.Seeded)
        {
            try
            {
                state.A11ySettings ??= new global::Windows.UI.ViewManagement.AccessibilitySettings();
                state.IsHighContrast = state.A11ySettings.HighContrast;
                state.HighContrastScheme = state.A11ySettings.HighContrast ? state.A11ySettings.HighContrastScheme : null;
            }
            catch (global::System.Exception) { state.A11ySettings = null; }
            state.Seeded = true;
        }

        // 【平台落点 1 / 与官方的一处刻意不一致，先说明白】
        // 官方订阅的是 UISettings.ColorValuesChanged，不是 AccessibilitySettings.HighContrastChanged，
        // 理由写在官方 RenderContext.cs:1386-1389：WinUI 3 桌面应用里 HighContrastChanged 要求
        // 一个 CoreWindow，拿不到就抛 ERROR_NOT_FOUND（0x80070490）。
        // UWP 这边是有 CoreWindow 的，HighContrastChanged 存在也用得动——本框架仍然照官方
        // 只订 ColorValuesChanged：两边跑同一个算法，才谈得上"官方那份源码搬过来就编得过、跑得一样"。
        // 代价是通知来源比官方那条更宽（改主题、改强调色都会响），而回调里读的是当前值，
        // 所以宽出来的是"多刷一次"，不是错值。
        UseEffect(() =>
        {
            try
            {
                state.A11ySettings ??= new global::Windows.UI.ViewManagement.AccessibilitySettings();
                state.UiSettings ??= new global::Windows.UI.ViewManagement.UISettings();
            }
            catch (global::System.Exception) { state.UiSettings = null; }

            // 拿不到设置对象（没有对应投影）：报默认值并跳过订阅，
            // 而不是把异常抛出 effect 刷写——那一段是包在 try/finally 里的，异常会往上跑。
            if (state.A11ySettings is not { } a11ySettings || state.UiSettings is not { } uiSettings)
                return () => { };

            var rerender = _requestRerender;

            void OnColorValuesChanged(global::Windows.UI.ViewManagement.UISettings sender, object args)
            {
                state.IsHighContrast = a11ySettings.HighContrast;
                state.HighContrastScheme = a11ySettings.HighContrast ? a11ySettings.HighContrastScheme : null;
                rerender?.Invoke();
            }

            uiSettings.ColorValuesChanged += OnColorValuesChanged;

            // 订阅之后再读一次：从上面播种到这一行订阅之间那段窗口没有监听者，
            // 期间发生的切换否则会一直留到下一次无关的主题通知才被看见。
            var hc = a11ySettings.HighContrast;
            var scheme = hc ? a11ySettings.HighContrastScheme : null;
            if (hc != state.IsHighContrast || scheme != state.HighContrastScheme)
            {
                state.IsHighContrast = hc;
                state.HighContrastScheme = scheme;
                rerender?.Invoke();
            }
            return () => uiSettings.ColorValuesChanged -= OnColorValuesChanged;
        });

        return state;
    }

    private sealed class HighContrastState
    {
        public global::Windows.UI.ViewManagement.AccessibilitySettings? A11ySettings;
        public global::Windows.UI.ViewManagement.UISettings? UiSettings;
        public bool IsHighContrast;
        public string? HighContrastScheme;
        public bool Seeded;
    }

    // ════════════════════════════════════════════════════════════════
    //  减少动效（官方 RenderContext.cs:1442-1560）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 用户或系统偏好减少动效时返回 <c>true</c>（即"显示动画效果"关掉了，
    /// 读的是 <c>UISettings.AnimationsEnabled</c> 取反）；偏好变了自动重渲染本组件。
    /// <para>
    /// 用途：跳过入场/退场动画、关掉平移惯性、只做不超过 150 ms 的淡入淡出（WCAG 2.3.3）。
    /// </para>
    /// </summary>
    /// <remarks>
    /// 值在首次渲染期间播种，之后靠 <c>UISettings.AnimationsEnabledChanged</c> 实时跟踪。
    /// 那个事件要 Windows 10 2004（19041）；更早的系统上退化成"主题/调色板一变就重读"，
    /// 于是要等下一次那样的通知才追得上，不是立刻。能力探测用的是既有的
    /// <see cref="UiSettingsCapabilities.HasAnimationsEnabledChanged"/>——本框架此前它没有订阅方，
    /// 这一条钩子是第一个。
    /// <para>
    /// 与 <c>Navigation.TransitionEngine.AnimationsEnabled</c> 是两个口径，不是重复实现：
    /// 那一条是导航过渡内部按需读的静态值（还带一个测试用的覆写作用域），
    /// 这一条是组件级钩子，自己播种、自己订阅、自己请求重渲染。
    /// 两者读的是同一个系统设置，所以正常机器上结论一致。
    /// </para>
    /// </remarks>
    public bool UseReducedMotion() => UseReducedMotionState().IsReducedMotion;

    private ReducedMotionState UseReducedMotionState()
    {
        var (state, _) = UseState(new ReducedMotionState());

        // 播种放在渲染期间而不是下面的 effect 里：effect 要等首次渲染提交后才跑，
        // 在它里面读到的值对用户看到的那一帧是晚的——每一帧都会以
        // IsReducedMotion=false 画出来，从不重渲染的组件会把这个值永久留住。
        // 对无障碍钩子这是最坏的方向：第一帧正好给那些明确要求别动的人动了。
        //
        // 构造 WinRT 设置对象是可能失败的——官方同一处也为此加了守卫，因为宿主可能没有对应投影。
        // 在渲染期间播种把这个"可能失败" widened 到了更多时点（effect 只在活着的协调器下跑），
        // 所以取默认值降级、不失败掉这一帧，且两条路都把 Seeded 置上，
        // 免得提供不了的宿主每渲染一次抛一次。try 的范围只有互操作与赋值，
        // 不圈任何应用逻辑，所以 catch 写得宽不会盖住真正的 bug。
        if (!state.Seeded)
        {
            try
            {
                state.Settings ??= new global::Windows.UI.ViewManagement.UISettings();
                state.IsReducedMotion = !state.Settings.AnimationsEnabled;
            }
            catch (global::System.Exception) { state.Settings = null; }
            state.Seeded = true;
        }

        UseEffect(() =>
        {
            try { state.Settings ??= new global::Windows.UI.ViewManagement.UISettings(); }
            catch (global::System.Exception) { state.Settings = null; }

            if (state.Settings is not { } settings) return () => { };

            var rerender = _requestRerender;
            void OnChanged(global::Windows.UI.ViewManagement.UISettings sender, object args)
            {
                var value = !sender.AnimationsEnabled;
                if (value == state.IsReducedMotion) return;
                state.IsReducedMotion = value;
                rerender?.Invoke();
            }

            // AnimationsEnabledChanged 是这个偏好唯一会响的事件。ColorValuesChanged 不会——
            // 官方在真实机器上同时订两条、来回切"设置 > 辅助功能 > 视觉效果 > 动画效果"实测过，
            // 后者一次都没响。它留在这里是因为 OnChanged 读的是当前值，
            // 于是 19041 之前的系统上，任何主题/调色板变化都会顺带把一个漏掉的动画开关补上。
            settings.ColorValuesChanged += OnChanged;
            if (UiSettingsCapabilities.HasAnimationsEnabledChanged)
                settings.AnimationsEnabledChanged += OnChanged;

            // 订阅之后再读一次：播种到订阅之间那段窗口没有监听者，
            // 偏好在那一刻翻转会一直看不见到下一次无关通知碰巧到达。
            var current = !settings.AnimationsEnabled;
            if (current != state.IsReducedMotion)
            {
                state.IsReducedMotion = current;
                rerender?.Invoke();
            }
            return () =>
            {
                settings.ColorValuesChanged -= OnChanged;
                // 这里调的是"再判一次"而不是把判定结果捕获进闭包：
                // CA1416 的流分析不会把守卫的结论带过闭包边界。
                if (UiSettingsCapabilities.HasAnimationsEnabledChanged)
                    settings.AnimationsEnabledChanged -= OnChanged;
            };
        });

        return state;
    }

    private sealed class ReducedMotionState
    {
        public global::Windows.UI.ViewManagement.UISettings? Settings;
        public bool IsReducedMotion;
        public bool Seeded;
    }

    // ════════════════════════════════════════════════════════════════
    //  响应式度量：窗口尺寸 / 断点 / DPI（官方 1877-1921、2356-2375、2131-2155）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 返回给定窗口的 <c>(宽, 高)</c>（DIP），窗口改变尺寸时重渲染。
    /// </summary>
    /// <remarks>
    /// 【平台落点 2】官方那条订的是 <c>Microsoft.UI.Xaml.Window</c> 的 <c>Bounds</c> 与
    /// <c>SizeChanged</c>；UWP 这边 <c>Windows.UI.Xaml.Window</c> 同样有
    /// <c>Bounds</c>（有效像素=DIP）与 <c>SizeChanged</c>，所以这一条是原形状直搬，只换命名空间。
    /// 一处搬的时候必须注意的写法差（SDK 元数据现读，编译器抓过一次）：
    /// UWP 的 <c>Window.SizeChanged</c> 用的是 <c>Windows.UI.Xaml.WindowSizeChangedEventHandler</c>，
    /// 它第二个参数的类型是 <c>Windows.UI.Core.WindowSizeChangedEventArgs</c>（带 <c>Size</c>），
    /// 不在 <c>Windows.UI.Xaml</c> 下；<c>Windows.UI.Xaml.SizeChangedEventArgs</c>（带
    /// <c>NewSize</c>/<c>PreviousSize</c>）是 <c>UIElement.SizeChanged</c> 那条，两者别混。
    /// 需要换成 <c>CoreWindow.Bounds</c> 的话单位是原始像素，语义就变了——没有走那条路。
    /// </remarks>
    public (double Width, double Height) UseWindowSize(Window window)
    {
        var (size, setSize) = UseState((window.Bounds.Width, window.Bounds.Height));

        UseEffect(() =>
        {
            void handler(object sender, global::Windows.UI.Core.WindowSizeChangedEventArgs args)
            {
                setSize((args.Size.Width, args.Size.Height));
            }
            window.SizeChanged += handler;
            return () => window.SizeChanged -= handler;
        }, window);

        return size;
    }

    /// <summary>
    /// 无参重载——解析当前宿主窗口，窗口改变尺寸时重渲染。
    /// 拿不到窗口（例如不在 UI 线程上）时返回 <c>(0, 0)</c>，不会隐式回退到别的东西。
    /// </summary>
    /// <remarks>
    /// 【平台落点 3】官方要经 <c>ReactorApp.ActiveHost.OwningWindow.NativeWindow</c> 这层间接，
    /// 因为它一个应用可以开多个窗口、还得区分"哪个宿主正在渲染"；
    /// UWP 的模型是一个应用一个 <c>Window.Current</c>，所以这里直接读它，
    /// 语义等价于官方的"当前宿主的窗口"。
    /// </remarks>
    public (double Width, double Height) UseWindowSize()
    {
        var hostWindow = CurrentWindowOrNull();
        if (hostWindow is null)
        {
            // 与活动分支占用同一组 hook 槽位（UseState + UseEffect），且用同样形状的元组状态，
            // 这样"没窗口 → 有窗口"跨过去的那次渲染不会撞上 hook 状态类型检查。
            _ = UseState((0.0, 0.0));
            UseEffect(() => { }, this);
            return (0, 0);
        }

        return UseWindowSize(hostWindow);
    }

    /// <summary>给定窗口的宽度 &gt;= <paramref name="minWidth"/> 时为 <c>true</c>；跨过这条断点时重渲染。</summary>
    public bool UseBreakpoint(Window window, double minWidth)
    {
        var (width, _) = UseWindowSize(window);
        return width >= minWidth;
    }

    /// <summary>
    /// 推断窗口的那条重载：只给 <paramref name="minWidth"/>，窗口由当前宿主解析。
    /// 拿不到窗口时返回 <c>false</c>。
    /// </summary>
    public bool UseBreakpoint(double minWidth)
    {
        var (width, _) = UseWindowSize();
        return width >= minWidth;
    }

    /// <summary>
    /// 返回当前 DPI 并随 DPI 变化重渲染；拿不到窗口时返回系统 DPI（失败则 96）。
    /// </summary>
    /// <remarks>
    /// 【平台落点 4】官方读的是<b>逐窗口</b> DPI（<c>ReactorWindow.Dpi</c> +
    /// <c>DpiChanged</c>），而那个属性现读是 <c>NativeDpi.GetDpiForWindow(hwnd)</c>
    /// （<c>ReactorWindow.cs:556</c>）——也就是<b>缩放 DPI</b>：100%→96、125%→120、150%→144。
    /// UWP 一个应用一个视图，"逐窗口"与"逐显示器"在这个模型里是同一件事，
    /// 所以这里读 <c>DisplayInformation.LogicalDpi</c>、订 <c>DpiChanged</c>；
    /// 兜底不能 P/Invoke user32（UWP 包不允许），官方那条兜底失败时也是回 96，数值一致，只是来源不同。
    /// <para>
    /// <b>为什么不是 <c>RawDpiY</c>（2026-10-20 真机实测纠正）</b>：这一条原来写的是读
    /// <c>RawDpiY</c>，源码、SDK 元数据、编译全都过得去，<b>但取的是物理面板 dpi，不是缩放 dpi</b>。
    /// 实验室页把三个数一起摆出来现读了一次（<c>UwpApp/LabPages.cs</c> 的 <c>RawDiagnostics()</c>，
    /// 证据在 <c>LocalState\env-hooks.ndjson</c>）：
    /// <c>rawY=158.0</c>、<c>logicalDpi=144.0</c>、<c>scale=Scale150Percent</c>，
    /// 而同一台机器注册表 <c>HKCU\Control Panel\Desktop!LogPixels=144</c>、物理分辨率 1920×1080。
    /// 三个口径互相印证：<b>144 才是官方那个数</b>（注册表 <c>LogPixels</c> 与 <c>LogicalDpi</c> 同号，
    /// 且 <c>ResolutionScale=Scale150Percent</c> 也对得上），而 <c>158</c> 不在缩放档的任一档上
    /// （缩放档只有 96 / 120 / 144 / 160 / 192…这一族整数），它是这块面板的真实像素密度。
    /// 拿 158 出去，官方组件里 <c>dpi &gt; 120</c> 这类分支会在一台 150% 的机器上走到和官方不同的臂上——
    /// 这正是"名字对上、语义没对上"的那一类，只有跑起来才看得见。
    /// </para>
    /// </summary>
    public uint UseDpi()
    {
        var window = CurrentWindowOrNull();
        if (window is null)
        {
            _ = UseState((uint)0);
            return SystemDpiSafe();
        }

        var (dpi, setDpi) = UseState(CurrentDpiSafe());

        UseEffect(() =>
        {
            global::Windows.Graphics.Display.DisplayInformation? info = null;
            try { info = global::Windows.Graphics.Display.DisplayInformation.GetForCurrentView(); }
            catch (global::System.Exception) { info = null; }

            if (info is not { } display) return () => { };

            void handler(global::Windows.Graphics.Display.DisplayInformation sender, object args)
                => setDpi((uint)sender.LogicalDpi);

            display.DpiChanged += handler;

            // 订阅之后再读一次：播种到订阅这段窗口没有监听者，期间翻转的 DPI 会一直看不见。
            var current = (uint)display.LogicalDpi;
            if (current != 0 && current != dpi) setDpi(current);

            return () => display.DpiChanged -= handler;
        }, this);

        return dpi == 0 ? CurrentDpiSafe() : dpi;
    }

    /// <summary>
    /// 返回承载当前组件的窗口；还没挂上窗口时返回 <c>null</c>（无头环境、
    /// 或在宿主 <c>OnLaunched</c> 之前渲染）。
    /// </summary>
    /// <remarks>
    /// 官方 <c>RenderContext.cs:1928-1929</c> 的整个方法体是
    /// <c>ReactorApp.ActiveHostInternal?.OwningWindow</c>——一次纯读，
    /// <b>不订阅、不占 hook 槽位</b>（§22.5 那条纪律，本条同判）。
    /// <para>
    /// 【平台落点 5】官方要走"当前宿主 → 它的窗口"这层间接，因为它一个进程里可以有
    /// N 个窗口，必须区分是哪一个在渲染；UWP 的结构是一个应用、一个视图、一个窗口
    /// （第二窗口要靠 <c>CoreWindow.CreateCurrentView()</c>，而它已从本 SDK 投影里删除，
    /// 见 §23），所以这里直接取 <c>ReactorApp.PrimaryWindow</c>，语义等价于
    /// "当前宿主的窗口"——并且它和 <c>Host.OwningWindow</c> 是同一个对象，
    /// 不是第二条来源。
    /// </para>
    /// <para>
    /// 拿到的是本库的 <see cref="ReactorWindow"/>：它的成员面只有官方那一个的
    /// 一小截（<c>Dpi</c>/<c>DipScale</c>/<c>IsVisible</c>/<c>IsActive</c>/<c>Spec</c>/
    /// <c>SizeChanged</c>/<c>DpiChanged</c>/<c>Activated</c>/<c>Deactivated</c>/<c>Closed</c>/
    /// <c>Activate</c>/<c>Close</c>/<c>SetSize</c>/<c>Update</c>）。
    /// <b>官方还有 <c>Position</c>/<c>State</c>/<c>TaskbarItem</c>/<c>SetOpacity</c> 那一整层，
    /// 本库不声明</b>，所以引用它们的代码照样编译不过——这是"做不到就明说没修"，
    /// 不是这一族齐了。
    /// </para>
    /// </remarks>
    public ReactorWindow? UseWindow()
        => Microsoft.UI.Reactor.ReactorApp.PrimaryWindow;

    // ── 这一族用到的两个小工具 ────────────────────────────────────

    /// <summary>当前 UWP 窗口；取不到（非 UI 线程等）返回 null，不抛。</summary>
    private static Window? CurrentWindowOrNull()
    {
        try { return Window.Current; }
        catch (global::System.Exception) { return null; }
    }

    private static uint CurrentDpiSafe()
    {
        try
        {
            // LogicalDpi 在投影里是 single（96.0 / 120.0 / 144.0 这一族），
            // 官方那条钩子的返回类型是 uint，所以这里取整一次。
            // 取的是**缩放** dpi：与官方 NativeDpi.GetDpiForWindow 同号。
            // 别换回 RawDpiY——那是面板物理密度（真机实测 150% 下一边 144、一边 158），
            // 换回去名字还是"DPI"，值却和官方不在同一口径上。
            var dpi = (uint)global::Windows.Graphics.Display.DisplayInformation
                .GetForCurrentView().LogicalDpi;
            return dpi == 0 ? 96 : dpi;
        }
        catch (global::System.Exception) { return 96; }
    }

    /// <summary>
    /// 兜底不能 P/Invoke user32（UWP 包不允许），所以直接回 96——
    /// 官方 <c>DpiHelpers.GetSystemDpiSafe()</c> 在失败时也是回 96，数值一致，只是来源不同。
    /// </summary>
    private static uint SystemDpiSafe() => 96;

    // ════════════════════════════════════════════════════════════════
    //  窗口钩子这一族的进度与仍然亮着的红灯（2026-10-20 更新）
    // ════════════════════════════════════════════════════════════════
    //
    //  ① UseWindow() → ReactorWindow?：**已落**（本文件上面那条），返回的是
    //     Reactor.Uwp/Hosting/ReactorWindow.cs 那个真包 Window.Current 的类型。
    //     但它只兑现官方成员面的一小截：官方那 3,704 行里 74 处 hwnd、22 个
    //     user32 P/Invoke 撑起来的 Spec 之外的层（Position / State / TaskbarItem /
    //     SetOpacity / CenterOnScreen / BeginDragMove / Closing 可取消 …）
    //     在本库**一个都没声明**——不是漏搬，是 UWP 面上没有句柄可拿
    //     （NativeWindowHandle 在 winmd 与 SDK.NET 投影里均 0 命中，§23 取证）。
    //     当初"造一个空壳 ReactorWindow 把成员写成装饰"那条路仍然禁止。
    //
    //  ② UseWindowPosition() → (double X, double Y)：**仍然不做**。官方的值来自
    //     win.Position + PositionChanged。UWP 的 Window/ApplicationView 面上没有可读的
    //     窗口位置，也没有位置变化事件——VisibleBoundsChanged 报的是"可视区变了"，
    //     不是"窗口被挪了"，拿它冒充位置会产生错值。所以不做，本类型也不声明 Position。
    //
    //  另外这一族里官方还有 UseWindowState / UseIsCovered / UseIsActive / UseDisplays /
    //  UseClosingGuard / UseOpenWindow / UseTrayIcon / UseWindowDragMove /
    //  UseWindowAspectRatio：全部挂在同一层窗口对象上，同一批另账。
}
