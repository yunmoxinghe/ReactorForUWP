using System;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.UI.ViewManagement;

namespace UwpLifecycleProbe;

/// <summary>
/// 调试面板按钮的逻辑载体：把"手动触发诊断 / 驱动新桥接的 CoreWindow API"从
/// <see cref="ProbeRoot"/> 的 Render 里抽出来，避免渲染树里塞满 lambda。
/// </summary>
/// <remarks>
/// 每个方法都包了 try/catch：按钮点击在 UI 线程跑（Reactor 的 XAML 按钮），但
/// <see cref="ReactorWindow.Update"/> 等 API 有 <c>ThreadAffinity</c> 断言，一旦不在
/// UI 线程就抛；这里把异常吞进证据日志 + 状态回调，避免点一下把整棵树炸了。
/// 同时每次动作都往 Evidence 写一行，真机抓帧后直接 grep 即可。
/// </remarks>
internal static class ProbeDebug
{
    /// <summary>核心取证：dump 当前 CoreWindow 子 HWND 拓扑 + 全部顶层窗口样式位。</summary>
    internal static void DumpHwnd(Action<string>? status)
    {
        try
        {
            HwndChain.Log("BTN_DUMP");
            status?.Invoke("已 dump HWND 链 → 见 HWND_CHAIN[BTN_DUMP]");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_DUMP_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("dump 失败：" + ex.Message);
        }
    }

    /// <summary>验证标题桥接：走 <c>ApplicationView.Title</c>（不再 SetWindowText 子 HWND）。</summary>
    internal static void SetTitle(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            var title = "改标题@" + DateTime.Now.ToString("HH:mm:ss");
            w.SetTitle(title);
            Evidence.Log($"DBG_TITLE set='{title}'");
            status?.Invoke("SetTitle → " + title);
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_TITLE_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("SetTitle 失败：" + ex.Message);
        }
    }

    /// <summary>验证尺寸桥接：走 <c>ApplicationView.TryResizeView</c>（DIP）。</summary>
    internal static void Resize(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            w.SetSize(640, 480);
            Evidence.Log("DBG_RESIZE 640x480");
            status?.Invoke("SetSize 640×480（TryResizeView）");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_RESIZE_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("Resize 失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证 presenter 桥接：FullScreen → <c>TryEnterFullScreenMode</c>；
    /// CompactOverlay → <c>TryEnterViewModeAsync(CompactOverlay)</c>。
    /// 通过 <see cref="ReactorWindow.Update(WindowSpec)"/> 套一份只改 Presenter 的 spec 触发。
    /// </summary>
    internal static void SetPresenter(PresenterKind kind, Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            var next = w.Spec with { Presenter = kind };
            w.Update(next);
            Evidence.Log($"DBG_PRESENTER kind={kind}");
            status?.Invoke("Update Presenter=" + kind);
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_PRESENTER_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("Presenter 失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证"还原演示者"桥接：<c>Update(Presenter=Overlapped)</c> 必须显式撤销
    /// <c>ExitFullScreenMode</c> / <c>TryEnterViewModeAsync(Default)</c>，
    /// 否则 UWP 会把 FullScreen / CompactOverlay 粘在窗口上。
    /// </summary>
    internal static void RestorePresenter(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            w.Update(w.Spec with { Presenter = PresenterKind.Overlapped });
            Evidence.Log("DBG_RESTORE_PRESENTER kind=Overlapped");
            status?.Invoke("Update Presenter=Overlapped（还原）");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_RESTORE_PRESENTER_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("还原失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证扩展标题栏桥接：走 <c>CoreApplicationViewTitleBar.ExtendViewIntoTitleBar</c>
    /// （不再依赖 Win32 样式位）。参数为 true 时把内容铺进标题栏区域。
    /// </summary>
    internal static void SetExtendTitleBar(bool extend, Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            w.SetExtendViewIntoTitleBar(extend);
            Evidence.Log($"DBG_EXTEND_TITLEBAR extend={extend}");
            status?.Invoke("ExtendViewIntoTitleBar=" + extend);
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_EXTEND_TITLEBAR_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("ExtendTitleBar 失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证标题栏颜色桥接：一次写全 12 个槽（<c>ApplicationViewTitleBar</c>），
    /// 再读回 getter 比对 —— 写不进去或读不回来都会在证据里露出来。
    /// </summary>
    /// <remarks>
    /// 没有单独测 <c>ReactorWindow.SetTitleBar(UIElement)</c>：那个入口由框架
    /// <c>Element.RegisterWithWindow</c> 在挂载 TitleBar 控件时驱动，探针若拿一个
    /// 不在可视化树里的 detached 元素去覆盖，会把真机的拖拽热区弄坏。此处不冒充验证。
    /// </remarks>
    internal static void SetTitleBarColors(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }

            // 12 个槽各用互不相同的、完全不透明的颜色。早先的版本把多个槽都设成
            // White / Transparent —— 一旦 getter 的位置构造或 setter 的命名赋值发生
            // 错位，读回来还是 White，故障会被完全掩盖。这里每槽一个唯一值，
            // 任何交换/漏写/串槽都会逐槽比对露出来。
            // 不用透明色：非扩展态平台会忽略 alpha（微软文档），无法确定读回值。
            static Windows.UI.Color C(byte r, byte g, byte b)
                => Windows.UI.Color.FromArgb(255, r, g, b);
            var expected = new WindowTitleBarColors(
                BackgroundColor: C(0x10, 0x20, 0x30),
                ForegroundColor: C(0x21, 0x31, 0x41),
                ButtonBackgroundColor: C(0x32, 0x42, 0x52),
                ButtonForegroundColor: C(0x43, 0x53, 0x63),
                ButtonHoverBackgroundColor: C(0x54, 0x64, 0x74),
                ButtonHoverForegroundColor: C(0x65, 0x75, 0x85),
                ButtonPressedBackgroundColor: C(0x76, 0x86, 0x96),
                ButtonPressedForegroundColor: C(0x87, 0x97, 0xA7),
                InactiveBackgroundColor: C(0x98, 0xA8, 0xB8),
                InactiveForegroundColor: C(0xA9, 0xB9, 0xC9),
                ButtonInactiveBackgroundColor: C(0xBA, 0xCA, 0xDA),
                ButtonInactiveForegroundColor: C(0xCB, 0xDB, 0xEB));

            w.TitleBarColors = expected;
            var read = w.TitleBarColors;
            var ok = CompareSlots(expected, read, "roundtrip");
            Evidence.Log($"DBG_TITLEBAR_COLORS set=12 readBack matched={ok}/12");
            if (ok != 12) Evidence.Log("DBG_TITLEBAR_COLORS_MISMATCH");
            status?.Invoke($"标题栏 12 色槽逐槽比对 {ok}/12");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_TITLEBAR_COLORS_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("标题栏配色失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证 <c>ResetTitleBarColors</c> 走的是官方还原：UWP 没有 ResetToDefault，
    /// 正确做法是把 12 个颜色属性整组置 <c>null</c>。旧版写回缓存 baseline，
    /// 可能把一套陈旧自定义色重新贴上标题栏，这里直接读平台 12 槽硬断言全 null。
    /// </summary>
    internal static void ResetTitleBarColors(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            w.ResetTitleBarColors();

            // 直接读平台对象，不经过框架 getter。
            var tb = ApplicationView.GetForCurrentView().TitleBar;
            var read = new WindowTitleBarColors(
                tb.BackgroundColor, tb.ForegroundColor,
                tb.ButtonBackgroundColor, tb.ButtonForegroundColor,
                tb.ButtonHoverBackgroundColor, tb.ButtonHoverForegroundColor,
                tb.ButtonPressedBackgroundColor, tb.ButtonPressedForegroundColor,
                tb.InactiveBackgroundColor, tb.InactiveForegroundColor,
                tb.ButtonInactiveBackgroundColor, tb.ButtonInactiveForegroundColor);
            int nulls = 0;
            foreach (var (name, value) in Slots(read))
            {
                if (value is null) nulls++;
                Evidence.Log($"DBG_TITLEBAR_RESET_SLOT slot={name} value={Fmt(value)}");
            }
            Evidence.Log($"DBG_TITLEBAR_COLORS_RESET nulls={nulls}/12 allNull={nulls == 12}");
            status?.Invoke($"标题栏颜色已按官方 API 还原（{nulls}/12 槽为 null）");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_TITLEBAR_COLORS_RESET_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("颜色重置失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证声明式主题 → 12 色槽的翻译表：把 <c>Spec.TitleBarTheme</c> 设成 Dark，
    /// 走真实的 <c>Update → ApplyTitleBarTheme → UwpWindowOps.TitleBarColors.set</c>
    /// 链路，再把读回值与 <c>ForTitleBarTheme(dark:true, extended:false)</c> 的
    /// 预期调色板逐槽比对。这能抓出"翻译表里某个命名实参填错槽"这类错误。
    /// </summary>
    internal static void ProbeTitleBarTheme(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }

            // 主题推导会在应用显式设过颜色时让位（应用选择赢），先交还接管；
            // 同时固定非扩展态，令按钮背景走不透明的 bg 分支，预期值才是确定的。
            w.ResetTitleBarColors();
            w.SetExtendViewIntoTitleBar(false);
            var before = w.Spec.TitleBarTheme;
            var beforeExt = w.Spec.ExtendsContentIntoTitleBar;
            w.Update(w.Spec with { TitleBarTheme = WindowTitleBarTheme.Dark });

            static Windows.UI.Color C(byte v) => Windows.UI.Color.FromArgb(255, v, v, v);
            var expected = new WindowTitleBarColors(
                BackgroundColor: C(32),               // bg
                ForegroundColor: C(243),              // fg
                ButtonBackgroundColor: C(32),         // 非扩展态 = bg（不能用透明）
                ButtonForegroundColor: C(243),        // fg
                ButtonHoverBackgroundColor: C(60),    // hover
                ButtonHoverForegroundColor: C(243),   // fg
                ButtonPressedBackgroundColor: C(80),  // pressed
                ButtonPressedForegroundColor: C(243), // fg
                InactiveBackgroundColor: C(32),       // bg
                InactiveForegroundColor: C(160),      // dim
                ButtonInactiveBackgroundColor: C(32), // 非扩展态 = bg
                ButtonInactiveForegroundColor: C(160)); // dim

            var ok = CompareSlots(expected, w.TitleBarColors, "theme-dark");
            Evidence.Log($"DBG_TITLEBAR_THEME matched={ok}/12");
            if (ok != 12) Evidence.Log("DBG_TITLEBAR_THEME_MISMATCH");

            // 扩展态对照：ExtendViewIntoTitleBar=true 时按钮背景才允许透明。
            // 主题表里只有 ButtonBackgroundColor / ButtonInactiveBackgroundColor
            // 取自 buttonBg；hover/pressed 两个槽故意保持不透明以保留交互反馈。
            // 这一路同时验证 SetExtendViewIntoTitleBar → ApplyTitleBarTheme 的重算。
            w.Update(w.Spec with { ExtendsContentIntoTitleBar = true });
            var extExpected = expected with
            {
                ButtonBackgroundColor = Windows.UI.Colors.Transparent,
                ButtonInactiveBackgroundColor = Windows.UI.Colors.Transparent,
            };
            var extOk = CompareSlots(extExpected, w.TitleBarColors, "theme-dark-extended");
            Evidence.Log($"DBG_TITLEBAR_THEME_EXTENDED matched={extOk}/12");
            if (extOk != 12) Evidence.Log("DBG_TITLEBAR_THEME_EXTENDED_MISMATCH");

            // 还原声明与扩展态，避免把探针留在 Dark + 扩展态下影响后续动作。
            w.Update(w.Spec with
            {
                ExtendsContentIntoTitleBar = beforeExt,
                TitleBarTheme = before,
            });
            w.SetExtendViewIntoTitleBar(false);
            status?.Invoke($"Dark 主题 {ok}/12，扩展态 {extOk}/12");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_TITLEBAR_THEME_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("主题配色验证失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证窗口几何 + 拖拽区布局度量：<c>Window.Bounds</c> /
    /// <c>ApplicationView.VisibleBounds</c> / <c>CoreApplicationViewTitleBar</c> 的
    /// Height、SystemOverlayLeftInset、SystemOverlayRightInset、IsVisible。
    /// </summary>
    internal static void DumpMetrics(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            var m = w.TitleBarMetrics;
            Evidence.Log(
                $"DBG_METRICS bounds={m.Bounds.Width}x{m.Bounds.Height} " +
                $"visibleBounds={m.VisibleBounds.Width}x{m.VisibleBounds.Height} " +
                $"height={m.Height} leftInset={m.SystemOverlayLeftInset} " +
                $"rightInset={m.SystemOverlayRightInset} isVisible={m.IsVisible}");
            status?.Invoke($"几何 {m.Bounds.Width}×{m.Bounds.Height}，标题栏高 {m.Height}");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_METRICS_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("度量失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 延迟复采：挂载瞬间 <c>CoreApplicationViewTitleBar</c> 的布局度量可能还没准备好
    /// （实测 2026-11-04 首采 height=0 / isVisible=False）。1.5s 后再读一次，
    /// 用来区分"API 在此环境不可用"与"只是采样太早"。
    /// </summary>
    internal static void DumpMetricsLate(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            var m = w.TitleBarMetrics;
            // 顺带读回实际视图模式：首采时 FullScreen/CompactOverlay 的异步切换还在途，
            // 只有延迟读数才能判定 RestoreDefaultPresenter 是否真的把窗口还原成 Overlapped。
            string viewMode;
            try
            {
                var av = Windows.UI.ViewManagement.ApplicationView.GetForCurrentView();
                viewMode = $"mode={av.ViewMode} isFullScreen={av.IsFullScreenMode}";
            }
            catch (Exception ex) { viewMode = "mode=THROW " + Evidence.Flatten(ex); }
            Evidence.Log(
                $"DBG_METRICS_LATE bounds={m.Bounds.Width}x{m.Bounds.Height} " +
                $"visibleBounds={m.VisibleBounds.Width}x{m.VisibleBounds.Height} " +
                $"height={m.Height} leftInset={m.SystemOverlayLeftInset} " +
                $"rightInset={m.SystemOverlayRightInset} isVisible={m.IsVisible} {viewMode}");

            // 对照采样：CoreApplicationViewTitleBar 的 Height/inset 在默认态恒为 0，
            // 再在 ExtendViewIntoTitleBar=true 下读一次，区分"该环境本就没有系统覆盖区"
            // 与"Reactor 读错了对象/时机"。读完立刻翻回 false，不改动探针最终状态。
            try
            {
                w.SetExtendViewIntoTitleBar(true);
                var ext = w.TitleBarMetrics;
                Evidence.Log(
                    $"DBG_METRICS_EXTENDED height={ext.Height} " +
                    $"leftInset={ext.SystemOverlayLeftInset} " +
                    $"rightInset={ext.SystemOverlayRightInset} isVisible={ext.IsVisible} " +
                    $"bounds={ext.Bounds.Width}x{ext.Bounds.Height}");
                w.SetExtendViewIntoTitleBar(false);
            }
            catch (Exception ex) { Evidence.Log($"DBG_METRICS_EXTENDED_THROW {Evidence.Flatten(ex)}"); }

            status?.Invoke($"延迟复采：标题栏高 {m.Height}，{viewMode}");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_METRICS_LATE_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("延迟复采失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 订阅 <c>TitleBarLayoutMetricsChanged</c>（底层是
    /// <c>CoreApplicationViewTitleBar.LayoutMetricsChanged</c>）。此处只验证订阅可达；
    /// 事件是否触发取决于用户是否改窗口/DPI，探针不冒充已触发。
    /// </summary>
    internal static void SubscribeMetrics(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            w.TitleBarLayoutMetricsChanged += (_, m) =>
                Evidence.Log($"DBG_METRICS_EVENT height={m.Height} leftInset={m.SystemOverlayLeftInset}");
            Evidence.Log("DBG_METRICS_EVENT_SUBSCRIBED");
            status?.Invoke("已订阅标题栏布局度量变化事件");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_METRICS_EVENT_SUBSCRIBE_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("订阅失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证启动几何：<c>SetPreferredLaunchSize</c> / <c>GetPreferredLaunch</c> /
    /// <c>ResetPreferredLaunch</c> 的往返读写。注意这三个是进程级静态设置，
    /// 只对**下一次**窗口激活生效；窗口已起来时跑只验证读写，不改当前窗口外观。
    /// </summary>
    internal static void ProbePreferredLaunch(Action<string>? status)
    {
        try
        {
            var before = ReactorWindow.GetPreferredLaunch();
            ReactorWindow.SetPreferredLaunchSize(800, 600);
            var after = ReactorWindow.GetPreferredLaunch();
            ReactorWindow.ResetPreferredLaunch();
            var reset = ReactorWindow.GetPreferredLaunch();
            Evidence.Log(
                $"DBG_PREFERRED_LAUNCH before={before.Width}x{before.Height}/{before.Mode} " +
                $"after={after.Width}x{after.Height}/{after.Mode} " +
                $"reset={reset.Width}x{reset.Height}/{reset.Mode}");
            status?.Invoke("启动几何 set/get/reset 往返完成");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_PREFERRED_LAUNCH_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("启动几何失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 把 12 色槽按 <c>WindowTitleBarColors</c> 的声明顺序展开成具名序列。
    /// 顺序即 UWP <c>ApplicationViewTitleBar</c> 的槽位顺序，逐槽比对时
    /// 名字跟值一起写进证据，错位时一眼能看出是哪个槽串了。
    /// </summary>
    private static (string Name, Windows.UI.Color? Value)[] Slots(WindowTitleBarColors c) =>
        new (string, Windows.UI.Color?)[]
        {
            ("BackgroundColor", c.BackgroundColor),
            ("ForegroundColor", c.ForegroundColor),
            ("ButtonBackgroundColor", c.ButtonBackgroundColor),
            ("ButtonForegroundColor", c.ButtonForegroundColor),
            ("ButtonHoverBackgroundColor", c.ButtonHoverBackgroundColor),
            ("ButtonHoverForegroundColor", c.ButtonHoverForegroundColor),
            ("ButtonPressedBackgroundColor", c.ButtonPressedBackgroundColor),
            ("ButtonPressedForegroundColor", c.ButtonPressedForegroundColor),
            ("InactiveBackgroundColor", c.InactiveBackgroundColor),
            ("InactiveForegroundColor", c.InactiveForegroundColor),
            ("ButtonInactiveBackgroundColor", c.ButtonInactiveBackgroundColor),
            ("ButtonInactiveForegroundColor", c.ButtonInactiveForegroundColor),
        };

    private static int CompareSlots(WindowTitleBarColors expected, WindowTitleBarColors actual, string tag)
    {
        var e = Slots(expected);
        var a = Slots(actual);
        int ok = 0;
        for (int i = 0; i < e.Length; i++)
        {
            // 用格式化字符串比较四个字节：WinRT 的 Windows.UI.Color 是投影结构，
            // 不依赖它是否实现 == 运算符。
            var match = Fmt(e[i].Value) == Fmt(a[i].Value);
            if (match) ok++;
            Evidence.Log(
                $"DBG_TITLEBAR_SLOT tag={tag} slot={e[i].Name} " +
                $"expected={Fmt(e[i].Value)} actual={Fmt(a[i].Value)} " +
                $"{(match ? "OK" : "MISMATCH")}");
        }
        Evidence.Log($"DBG_TITLEBAR_SLOTS tag={tag} matched={ok}/{e.Length}");
        return ok;
    }

    /// <summary>
    /// 验证命令式 <c>SetExtendViewIntoTitleBar</c> 的所有权语义：设置之后，一次
    /// 无关字段的 <c>Update</c> 不得把扩展态打回 false。
    /// <c>ApplyChrome</c> 每次用 <c>spec.ExtendsContentIntoTitleBar ?? _titleBarControlMounted</c>
    /// 重放扩展态，所以命令式入口必须同步写回 spec（与 SetTitle 一致）；
    /// 修复前这里会读到 afterSet=True / afterUpdate=False。
    /// </summary>
    internal static void ProbeExtendOwnership(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }

            w.SetExtendViewIntoTitleBar(true);
            var afterSet = w.ExtendsContentIntoTitleBar;
            var specAfterSet = w.Spec.ExtendsContentIntoTitleBar;

            // 只改标题，触发 ApplyChrome 重放 chrome；不该动扩展态。
            var prevTitle = w.Spec.Title;
            w.Update(w.Spec with { Title = prevTitle + " " });
            var afterUpdate = w.ExtendsContentIntoTitleBar;
            var specAfterUpdate = w.Spec.ExtendsContentIntoTitleBar;
            w.Update(w.Spec with { Title = prevTitle });

            var held = afterSet && afterUpdate;
            Evidence.Log(
                $"DBG_EXTEND_OWNERSHIP afterSet={afterSet} specAfterSet={BoolFmt(specAfterSet)} " +
                $"afterUpdate={afterUpdate} specAfterUpdate={BoolFmt(specAfterUpdate)} held={held}");
            w.SetExtendViewIntoTitleBar(false);
            status?.Invoke($"命令式扩展态在 Update 后保持={held}");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_EXTEND_OWNERSHIP_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("扩展态所有权验证失败：" + ex.Message);
        }
    }

    // ── 关闭链取证 ─────────────────────────────────────────────────────────
    private static int s_closingCount;
    private static int s_closedCount;
    private static string s_lastClosingReason = "none";
    private static bool s_closeChainHooked;

    /// <summary>
    /// 验证「关窗 ≠ 杀进程」这条新关闭链，全部从框架公开事件 + 平台 API 侧观测，
    /// 不依赖框架内部日志：
    /// ① 把平台全局 <c>ApplicationView.TerminateAppOnFinalViewClose</c> 打哨兵 false，
    ///    只有 <c>CloseNativeWindowOnce</c> 的主视图 consolidate 分支会按 ShutdownPolicy
    ///    重写它；正式关闭时在 Closed 里读回 true 即证明走的是这条分支，而不是
    ///    <c>Window.Close()</c> 兜底或无条件 RequestEventLoopExit；
    /// ② 用 <see cref="ReactorWindow.Closing"/> 的 Cancel 否决一次程序化 Close()，
    ///    窗口必须仍在（WinUI 3 同语义），且随后 tick 6 的正式关闭仍能成功；
    /// ③ 统计 Closing / Closed 次数与关闭理由：正式关闭后应为 2 / 1（演练 1 + 正式 1），
    ///    理由保持 AppClosed —— Consolidated 不得二次触发 Closing、也不得把理由
    ///    覆写成 UserClosed。
    /// </summary>
    internal static void ProbeCloseChain(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { Evidence.Log("DBG_CLOSE_CHAIN_SKIP primaryWindow=null"); return; }

            var flagBefore = ApplicationView.TerminateAppOnFinalViewClose;
            ApplicationView.TerminateAppOnFinalViewClose = false;

            // 按钮可能被点多次；事件订阅只挂一次，否则计数会翻倍、判据变成假失败。
            if (!s_closeChainHooked)
            {
                s_closeChainHooked = true;
                w.Closing += (_, e) =>
                {
                    s_closingCount++;
                    s_lastClosingReason = e.Reason.ToString();
                };
                w.Closed += (_, _) =>
                {
                    s_closedCount++;
                    // Closed 由 ReactorWindow.OnNativeClosed 在 UnregisterWindow / SafeExit 之前
                    // 触发，此时 HWND 侧状态仍可读、平台开关也已被关闭链写好。
                    Evidence.Log(
                        $"DBG_CLOSE_CHAIN_FINAL closingCount={s_closingCount} closedCount={s_closedCount} " +
                        $"reason={s_lastClosingReason} terminateFlag={ApplicationView.TerminateAppOnFinalViewClose}");
                };

                // 平台用户关闭信号，信息性证据：探针订阅晚于框架构造期订阅，所以这行可能排在
                // DBG_CLOSE_CHAIN_FINAL 之后，不能用它推断框架有没有收到 Consolidated。
                try
                {
                    ApplicationView.GetForCurrentView().Consolidated += (_, _) =>
                        Evidence.Log("EVT_APPVIEW_CONSOLIDATED（平台视图合并信号）");
                }
                catch (Exception ex) { Evidence.Log($"DBG_CLOSE_CHAIN_CONSOLIDATED_HOOK_FAILED {Evidence.Flatten(ex)}"); }
            }

            // 演练：Cancel 不 latch _nativeCloseRequested，正式关闭仍能重试。
            EventHandler<WindowClosingEventArgs> veto = (_, e) => e.Cancel = true;
            w.Closing += veto;
            try
            {
                var windowsBefore = ReactorApp.Windows.Count;
                w.Close();
                var kept = ReferenceEquals(ReactorApp.PrimaryWindow, w)
                           && ReactorApp.Windows.Count == windowsBefore
                           && s_closedCount == 0;
                Evidence.Log(
                    $"DBG_CLOSE_CHAIN_CANCEL fired={s_closingCount} reason={s_lastClosingReason} " +
                    $"keptWindow={kept} closedCount={s_closedCount} terminateFlagBefore={flagBefore}");
                status?.Invoke($"关闭链 Cancel 守住窗口={kept}");
            }
            finally { w.Closing -= veto; }
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_CLOSE_CHAIN_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("关闭链验证失败：" + ex.Message);
        }
    }

    private static int s_windowEventsSubscribed;

    /// <summary>
    /// 平台变更事件（<c>VisibleBoundsChanged</c> / <c>VisibilityChanged</c> /
    /// <c>TitleBarVisibilityChanged</c>）在窗口激活与全屏切换时只发一次，到达时机
    /// 完全由平台决定。原实现在 DebugAuto 末尾的 <see cref="ProbeRemainingWindowApis"/>
    /// 才挂钩：前序动作耗时一变（如材质自检多了两次重渲染），订阅就被推到信号之后，
    /// 出现「subscribed=3/3 但 visibility / titleBarVisible 两行从未落盘」的假 FAIL
    /// （2026-11-05 连续两轮复现）。现在挂载后第一时间订阅，判据不变、不放宽。幂等。
    /// </summary>
    internal static void SubscribeWindowEventsEarly()
    {
        if (s_windowEventsSubscribed != 0) return;
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { Evidence.Log("DBG_WINDOW_APIS_EARLY_SKIP primaryWindow=null"); return; }
            int subs = 0;
            w.VisibleBoundsChanged += (_, m) =>
                Evidence.Log($"DBG_WINDOW_APIS_EVT visibleBounds={m.VisibleBounds.Width}x{m.VisibleBounds.Height}");
            subs++;
            w.VisibilityChanged += (_, visible) =>
                Evidence.Log($"DBG_WINDOW_APIS_EVT visibility={visible}");
            subs++;
            w.TitleBarVisibilityChanged += (_, visible) =>
                Evidence.Log($"DBG_WINDOW_APIS_EVT titleBarVisible={visible}");
            subs++;
            s_windowEventsSubscribed = subs;
            Evidence.Log($"DBG_WINDOW_APIS_EARLY subscribed={subs}/3");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_WINDOW_APIS_EARLY_THROW {Evidence.Flatten(ex)}");
        }
    }

    /// <summary>
    /// 复核「窗口 API 是否全接」：对上一轮遗漏的 <c>ApplicationView</c> /
    /// <c>Window</c> 成员做真实读写往返，而不是只看"日志里有没有这一行"。
    /// <c>SetPreferredMinSize</c> 平台无读侧，只证明调用成功，单独标注
    /// <c>readback=none</c>；三个变更事件由 <see cref="SubscribeWindowEventsEarly"/>
    /// 在挂载后第一时间订阅，判据要求它们的 EVT 行真实落盘。
    /// </summary>
    internal static void ProbeRemainingWindowApis(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }

            // ① 只读状态快照：ApplicationView 的 Id/模式/朝向/边界 + Window.Visible。
            var st = w.ViewState;
            Evidence.Log(
                $"DBG_WINDOW_APIS_STATE id={st.Id} mode={st.ViewMode} fullScreen={st.IsFullScreenMode} " +
                $"orientation={st.Orientation} left={st.AdjacentToLeftDisplayEdge} right={st.AdjacentToRightDisplayEdge} " +
                $"lockScreen={st.IsOnLockScreen} boundsMode={st.DesiredBoundsMode} " +
                $"windowVisible={st.WindowVisible} nativeVisible={w.NativeWindowVisible} " +
                $"capture={st.IsScreenCaptureEnabled} persisted='{st.PersistedStateId}' " +
                $"visibleBounds={st.VisibleBounds.Width}x{st.VisibleBounds.Height}");

            // ② 四个可读写属性：原值 → 写入 → 读回 → 还原 → 读回。
            // 每一项都要求"写后读回等于写入值"且"还原后等于原值"，避免放水。
            var capBefore = w.IsScreenCaptureEnabled;
            w.IsScreenCaptureEnabled = false;
            var capAfter = w.IsScreenCaptureEnabled;
            w.IsScreenCaptureEnabled = capBefore;
            bool capRestored = w.IsScreenCaptureEnabled == capBefore;

            const string pid = "reactor-probe-window-state";
            var pidBefore = w.PersistedStateId;
            w.PersistedStateId = pid;
            var pidAfter = w.PersistedStateId;
            w.PersistedStateId = pidBefore;
            bool pidRestored = w.PersistedStateId == pidBefore;

            var dbBefore = w.DesiredBoundsMode;
            var dbTarget = dbBefore == ApplicationViewBoundsMode.UseCoreWindow
                ? ApplicationViewBoundsMode.UseVisible : ApplicationViewBoundsMode.UseCoreWindow;
            w.DesiredBoundsMode = dbTarget;
            var dbAfter = w.DesiredBoundsMode;
            w.DesiredBoundsMode = dbBefore;
            bool dbRestored = w.DesiredBoundsMode == dbBefore;

            var ovBefore = w.FullScreenSystemOverlayMode;
            var ovTarget = ovBefore == FullScreenSystemOverlayMode.Minimal
                ? FullScreenSystemOverlayMode.Standard : FullScreenSystemOverlayMode.Minimal;
            w.FullScreenSystemOverlayMode = ovTarget;
            var ovAfter = w.FullScreenSystemOverlayMode;
            w.FullScreenSystemOverlayMode = ovBefore;
            bool ovRestored = w.FullScreenSystemOverlayMode == ovBefore;

            Evidence.Log(
                $"DBG_WINDOW_APIS_ROUNDTRIP capture={(!capAfter && capRestored)} " +
                $"capBefore={capBefore} capWritten={capAfter} " +
                $"persisted={(pidAfter == pid && pidRestored)} pidWritten='{pidAfter}' " +
                $"bounds={(dbAfter == dbTarget && dbRestored)} boundsWritten={dbAfter} " +
                $"overlay={(ovAfter == ovTarget && ovRestored)} overlayWritten={ovAfter} " +
                $"restored={capRestored && pidRestored && dbRestored && ovRestored}");

            // ③ 无读侧 API + 能力探测 + 全屏系统 UI。
            w.SetPreferredMinSize(320, 240);
            w.ResetPreferredMinSize();
            var compactSupported = w.IsViewModeSupported(ApplicationViewMode.CompactOverlay);
            var defaultSupported = w.IsViewModeSupported(ApplicationViewMode.Default);
            w.ShowStandardSystemOverlays();
            Evidence.Log(
                $"DBG_WINDOW_APIS_MISC minSizeCalled=True readback=none " +
                $"compactOverlaySupported={compactSupported} defaultSupported={defaultSupported} " +
                $"showStandardSystemOverlaysCalled=True");

            // ④ 三个平台变更事件的钩子已在 DebugAuto 挂载后第一时间挂好
            // （SubscribeWindowEventsEarly）。这里只补一次幂等订阅（调试按钮单独
            // 触发本方法时也能生效）并核对订阅数，不再把订阅时机押在末尾。
            SubscribeWindowEventsEarly();
            Evidence.Log(
                $"DBG_WINDOW_APIS_EVENTS subscribed={s_windowEventsSubscribed}/3 note=see-EVT-lines");
            status?.Invoke("剩余窗口 API 往返复核完成");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_WINDOW_APIS_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("剩余窗口 API 复核失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 标题栏配色检查（重写）。旧版只数框架自报的 <c>ColorSlotWrites</c> /
    /// <c>ColorCommits</c>：这两个计数器由框架写完 12 槽后自己 +1，属于自证，抓不到
    /// 「某个槽值写错 / 漏写 / 还原只写半套 / 没用官方 null 还原」这类错误。
    /// <para>
    /// 现在<b>主判据直接读平台</b>：<c>ApplicationView.GetForCurrentView().TitleBar</c>
    /// 的 12 个原生属性，每个动作之后逐槽与期望终态比对（12/12 才算过），并单独统计
    /// null 槽数验证官方还原。计数器退为辅助，交叉验证「一次逻辑改色 = 一次整组提交
    /// 12 槽」以及全局不变量 <c>writes == 12 * commits</c>：任何分批写、漏写、写错值
    /// 都会让等式或 12/12 读回露馅。
    /// </para>
    /// </summary>
    internal static void ProbeTitleBarColorCommit(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }

            var savedSpec = w.Spec;
            static Windows.UI.Color C(byte v) => Windows.UI.Color.FromArgb(255, v, v, v);
            var probe = new WindowTitleBarColors(
                BackgroundColor: C(0x11),
                ForegroundColor: C(0x22),
                ButtonBackgroundColor: C(0x33),
                ButtonForegroundColor: C(0x44),
                ButtonHoverBackgroundColor: C(0x55),
                ButtonHoverForegroundColor: C(0x66),
                ButtonPressedBackgroundColor: C(0x77),
                ButtonPressedForegroundColor: C(0x88),
                InactiveBackgroundColor: C(0x99),
                InactiveForegroundColor: C(0xAA),
                ButtonInactiveBackgroundColor: C(0xBB),
                ButtonInactiveForegroundColor: C(0xCC));
            // 官方还原目标：12 槽全 null。ApplicationViewTitleBar 没有 ResetToDefault，
            // "Setting a color property to null resets it to the default system color."
            var systemDefault = WindowTitleBarColors.SystemDefault;

            // 不经过 ReactorWindow.TitleBarColors getter：直接读平台对象，
            // 连框架自己的读侧实现错位也能抓出来。
            static WindowTitleBarColors ReadNative()
            {
                var tb = ApplicationView.GetForCurrentView().TitleBar;
                return new WindowTitleBarColors(
                    tb.BackgroundColor, tb.ForegroundColor,
                    tb.ButtonBackgroundColor, tb.ButtonForegroundColor,
                    tb.ButtonHoverBackgroundColor, tb.ButtonHoverForegroundColor,
                    tb.ButtonPressedBackgroundColor, tb.ButtonPressedForegroundColor,
                    tb.InactiveBackgroundColor, tb.InactiveForegroundColor,
                    tb.ButtonInactiveBackgroundColor, tb.ButtonInactiveForegroundColor);
            }

            static int CountNulls(WindowTitleBarColors c)
            {
                int n = 0;
                foreach (var (_, value) in Slots(c)) if (value is null) n++;
                return n;
            }

            void Step(string tag, Action action, WindowTitleBarColors expected)
            {
                long w0 = w.TitleBarColorSlotWrites, c0 = w.TitleBarColorCommits;
                action();
                long writes = w.TitleBarColorSlotWrites - w0;
                long commits = w.TitleBarColorCommits - c0;
                var native = ReadNative();
                int matched = CompareSlots(expected, native, "commit-" + tag);
                Evidence.Log(
                    $"DBG_TB_COMMIT_{tag} matched={matched}/12 nulls={CountNulls(native)}/12 " +
                    $"writes={writes} commits={commits}");
            }

            // 建立确定场景：无声明式主题 + 非扩展态 + 颜色已交回系统默认。
            w.Update(savedSpec with { TitleBarTheme = null, ExtendsContentIntoTitleBar = false });
            w.SetExtendViewIntoTitleBar(false);
            w.ResetTitleBarColors();
            Evidence.Log($"DBG_TB_COMMIT_BASE nulls={CountNulls(ReadNative())}/12");

            Step("SET", () => w.TitleBarColors = probe, probe);            // 12 槽一次全变
            Step("REPEAT", () => w.TitleBarColors = probe, probe);         // 终态相同 → 0 写入
            Step("UPDATE", () => w.Update(w.Spec with { Title = savedSpec.Title + "·t" }), probe);
            Step("RESET", () => w.ResetTitleBarColors(), systemDefault);   // 官方 12 槽全 null

            // 完整还原：先重新铺一套自定义色并打开扩展态，再走 ResetTitleBar()，
            // 这样 FULL_RESET 的 12 次写入是一次真实的整组提交，不是短路出来的 0。
            w.TitleBarColors = probe;
            w.SetExtendViewIntoTitleBar(true);
            Step("FULL_RESET", () => w.ResetTitleBar(), systemDefault);
            var core = Windows.ApplicationModel.Core.CoreApplication.GetCurrentView().TitleBar;
            Evidence.Log(
                $"DBG_TB_COMMIT_FULL_RESET_STATE extend={core.ExtendViewIntoTitleBar} " +
                $"specExtend={w.Spec.ExtendsContentIntoTitleBar?.ToString() ?? "null"} " +
                $"specTheme={w.Spec.TitleBarTheme?.ToString() ?? "null"}");
            // SetTitleBar(null) 没有读侧 API，拖拽区只能由上面三个可观测状态间接证明。

            long totalWrites = w.TitleBarColorSlotWrites;
            long totalCommits = w.TitleBarColorCommits;
            Evidence.Log(
                $"DBG_TB_INVARIANT writes={totalWrites} commits={totalCommits} " +
                $"ratioOk={totalWrites == 12 * totalCommits}");

            w.Update(savedSpec);
            Evidence.Log("DBG_TB_COMMIT_RESTORED");
            status?.Invoke($"标题栏配色：设色/还原 12/12 逐槽读回，writes={totalWrites} commits={totalCommits}");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_TB_COMMIT_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("标题栏配色检查失败：" + ex.Message);
        }
    }

    private static string BoolFmt(bool? value) => value is { } v ? v.ToString() : "null";

    private static string Fmt(Windows.UI.Color? color) =>
        color is { } c ? $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}" : "null";

    /// <summary>
    /// 材质桥接自检：依次应用 Mica / DesktopAcrylic / MicaAlt / None，
    /// 每一步读回窗口内容根、WinUI 2 附加属性、背景画刷类型与 BackgroundSource。
    /// 窗口级材质只允许 Mica 与 HostBackdrop 亚克力；应用内亚克力（Backdrop 源）
    /// 属于 XAML 元素级，若出现在窗口根背景上即判失败。
    /// 只证明「API 真被调用、状态真落上」，不冒充「肉眼看到了材质」——
    /// 合成器是否出图、Win11 / Win10 的视觉差异需真机抓帧复核。
    /// </summary>
    internal static void ProbeBackdrop(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            var win = Windows.UI.Xaml.Window.Current;
            if (w is null || win is null)
            {
                Evidence.Log($"DBG_BACKDROP_SKIP primaryWindow={(w is null ? "null" : "ok")} window={(win is null ? "null" : "ok")}");
                status?.Invoke("材质自检跳过：窗口不可用");
                return;
            }

            var saved = w.Backdrop;
            // 稳定根结构：Window.Content 恒为 ContentControl，内容恒在它的 Content
            // （Border 槽）里。root0 记内容槽，windowRoot0 记窗口根引用，两把尺子
            // 分别验证「内容没丢」和「窗口根没被任何一帧顶掉」。
            var windowRoot0 = win.Content;
            var cc0 = windowRoot0 as Windows.UI.Xaml.Controls.ContentControl;
            var root0 = (cc0?.Content ?? windowRoot0) as Windows.UI.Xaml.FrameworkElement;
            Evidence.Log(
                $"DBG_BACKDROP_BASE root={root0?.GetType().Name ?? "null"} " +
                $"saved={(saved is null ? "null" : saved.Kind?.ToString() ?? "factory")}");
            LogTitleBarMica("BASE");

            var resources = Windows.UI.Xaml.Application.Current?.Resources;
            // 只核实窗口级资源。SystemControlAcrylicElementBrush 是 XAML 元素级画刷，
            // 不再作为窗口材质的合法来源出现在框架里（连枚举项都已删除）。
            string DescribeResource(string key)
            {
                var value = resources is not null && resources.ContainsKey(key) ? resources[key] : null;
                var source = value is Windows.UI.Xaml.Media.AcrylicBrush ab
                    ? ab.BackgroundSource.ToString()
                    : "n/a";
                return $"{value?.GetType().Name ?? "missing"}/src={source}";
            }
            // 透明效果开关与 app 主题决定了亚克力是合成出图还是直接回退纯色
            // （Learn《Acrylic material》: 关透明 / 省电 / 低端硬件 / 窗口失活）。
            string effects;
            try { effects = new Windows.UI.ViewManagement.UISettings().AdvancedEffectsEnabled.ToString(); }
            catch (Exception ex) { effects = "throw:" + ex.GetType().Name; }
            Evidence.Log(
                $"DBG_BACKDROP_RESOURCES window={DescribeResource("SystemControlAcrylicWindowBrush")} " +
                $"enumHasAcrylicThin={Enum.IsDefined(typeof(BackdropKind), "AcrylicThin")} " +
                $"kinds={string.Join(",", Enum.GetNames(typeof(BackdropKind)))} " +
                $"advancedEffectsEnabled={effects} " +
                $"appTheme={Windows.UI.Xaml.Application.Current?.RequestedTheme.ToString() ?? "null"}");

            void Capture(string tag)
            {
                var content = win.Content;
                var cc = content as Windows.UI.Xaml.Controls.ContentControl;
                bool attached = cc is not null
                    && Microsoft.UI.Xaml.Controls.BackdropMaterial.GetApplyToRootOrPageBackground(cc);
                // 窗口根恒为稳定 ContentControl；内容槽恒为 cc.Content（Mica 是否
                // 附加都不改变结构），不能再按 attached 反推内容位置。
                var root = (cc?.Content ?? content) as Windows.UI.Xaml.FrameworkElement;
                // 2026-11-05 所有权修正后：Mica 附加属性与材质画刷都写在宿主
                // ContentControl 上（WinUI 2 接管它的 Background）；内容槽 Border
                // 恒透明。旧实现把画刷写在内容槽，读侧必须跟着改到宿主，否则
                // 会把「材质确实落在宿主」误判成 brush=null。
                Windows.UI.Xaml.Media.Brush? bg = cc?.Background;
                Windows.UI.Xaml.Media.Brush? slotBg = root switch
                {
                    Windows.UI.Xaml.Controls.Border b => b.Background,
                    Windows.UI.Xaml.Controls.Panel p => p.Background,
                    Windows.UI.Xaml.Controls.Control c => c.Background,
                    _ => null,
                };
                var hostBg = bg;
                var acrylic = bg as Windows.UI.Xaml.Media.AcrylicBrush;
                // 负向检查：窗口根背景绝不能是 Backdrop 源（应用内亚克力）。
                bool inAppAcrylicAtWindow = acrylic is not null
                    && acrylic.BackgroundSource == Windows.UI.Xaml.Media.AcrylicBackgroundSource.Backdrop;
                // WinUI 2 的 BackdropMaterial 会按主题/版本/设备状态自行往宿主写
                // 中性色画刷，所以不能只记类型名：把 alpha 与 Opacity 一起落盘，
                // 才能分清「透明占位」和「Win10/省电回退的不透明底色」。
                string hostBgDesc = hostBg switch
                {
                    null => "null",
                    Windows.UI.Xaml.Media.SolidColorBrush s =>
                        $"SolidColorBrush/#{s.Color.A:X2}{s.Color.R:X2}{s.Color.G:X2}{s.Color.B:X2}/op={s.Opacity}",
                    _ => hostBg.GetType().Name,
                };
                // 2026-11-05「亚克力变黑」排查：只记 AcrylicBrush 类型名分不清
                // 「深色主题的正常 tint」和「合成失败回退成纯色」。把平台主题资源
                // 画刷的实际配方与强制回退位一起落盘。WinUI 2 Dark 字典里
                // SystemControlAcrylicWindowBrush = TintColor #FF1C1C1C /
                // TintOpacity 0.8 / FallbackColor 深色（AcrylicBrush_rs3_themeresources.xaml:12-17）。
                string acrylicDesc = acrylic is null ? "n/a" :
                    $"tint=#{acrylic.TintColor.A:X2}{acrylic.TintColor.R:X2}{acrylic.TintColor.G:X2}{acrylic.TintColor.B:X2} " +
                    $"tintOpacity={acrylic.TintOpacity:F2} " +
                    $"lum={acrylic.TintLuminosityOpacity} " +
                    $"fallback=#{acrylic.FallbackColor.A:X2}{acrylic.FallbackColor.R:X2}{acrylic.FallbackColor.G:X2}{acrylic.FallbackColor.B:X2} " +
                    $"alwaysUseFallback={acrylic.AlwaysUseFallback}";
                // 2026-11-06「按 UWP-Blank-Template 修正」的检查点。模板不取平台
                // 共享主题资源 SystemControlAcrylicWindowBrush，而是自建 AcrylicBrush
                // 并显式给 TintColor/TintOpacity=0.8/FallbackColor=TintColor。
                // 平台共享刷是 WinUI 2 Dark 字典的 #FF1C1C1C/0.8/#FF1F1F1F，
                // 既不能改 tint，也不随应用主题重解析。三项逐条读回，别只信类型名。
                Windows.UI.Xaml.Media.Brush? sharedWindowAcrylic = null;
                try
                {
                    var appRes = Windows.UI.Xaml.Application.Current?.Resources;
                    if (appRes is not null && appRes.ContainsKey("SystemControlAcrylicWindowBrush"))
                        sharedWindowAcrylic = appRes["SystemControlAcrylicWindowBrush"] as Windows.UI.Xaml.Media.Brush;
                }
                catch (Exception) { }

                bool SameColor(Windows.UI.Color a, Windows.UI.Color b)
                    => a.A == b.A && a.R == b.R && a.G == b.G && a.B == b.B;

                string ownBrush = acrylic is null
                    ? "n/a"
                    : (!ReferenceEquals(acrylic, sharedWindowAcrylic)).ToString();
                bool templateRecipe = acrylic is not null
                    && acrylic.BackgroundSource == Windows.UI.Xaml.Media.AcrylicBackgroundSource.HostBackdrop
                    // 与 UWP-Blank-Template 一致：TintOpacity=0.8、FallbackColor 与 TintColor 同色。
                    && System.Math.Abs(acrylic.TintOpacity - 0.8) < 0.001
                    && SameColor(acrylic.FallbackColor, acrylic.TintColor);
                bool tintMatchesTheme = false;
                if (acrylic is not null)
                {
                    var rootTheme = cc?.ActualTheme ?? Windows.UI.Xaml.ElementTheme.Default;
                    bool isDark = rootTheme == Windows.UI.Xaml.ElementTheme.Dark
                        || (rootTheme == Windows.UI.Xaml.ElementTheme.Default
                            && Windows.UI.Xaml.Application.Current?.RequestedTheme == Windows.UI.Xaml.ApplicationTheme.Dark);
                    var expected = isDark
                        ? Windows.UI.Color.FromArgb(255, 32, 32, 32)
                        : Windows.UI.Color.FromArgb(255, 243, 243, 243);
                    tintMatchesTheme = SameColor(acrylic.TintColor, expected);
                }

                // 遮挡诊断：BackdropMaterial 若把合成视觉挂成 element child visual，
                // 按 Learn 的语义它是「最后一个 child，在 z 序最上层」，会糊住内容。
                // 同时落盘可视树层数与宿主/内容的实际尺寸，区分「盖住」和「挤没了」。
                string childVisual = "n/a", tree = "n/a", size = "n/a", hit = "n/a";
                if (cc is not null)
                {
                    try
                    {
                        var cv = Windows.UI.Xaml.Hosting.ElementCompositionPreview.GetElementChildVisual(cc);
                        childVisual = cv is null ? "null" : $"{cv.GetType().Name}/size={cv.Size.X:F0}x{cv.Size.Y:F0}";
                        int n = Windows.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(cc);
                        var names = new System.Collections.Generic.List<string>();
                        for (int i = 0; i < n && i < 8; i++)
                            names.Add(Windows.UI.Xaml.Media.VisualTreeHelper.GetChild(cc, i).GetType().Name);
                        tree = $"count={n}[{string.Join(",", names)}]";
                        size = $"host={cc.ActualWidth:F0}x{cc.ActualHeight:F0} root={root?.ActualWidth:F0}x{root?.ActualHeight:F0}";
                        var hits = Windows.UI.Xaml.Media.VisualTreeHelper.FindElementsInHostCoordinates(
                            new Windows.Foundation.Point(cc.ActualWidth / 2, cc.ActualHeight / 2), cc);
                        int k = 0;
                        var hitNames = new System.Collections.Generic.List<string>();
                        foreach (var h in hits)
                        {
                            if (k++ >= 4) break;
                            hitNames.Add(h.GetType().Name);
                        }
                        hit = $"count={k}[{string.Join(",", hitNames)}]";
                    }
                    catch (Exception ex) { childVisual = "throw:" + ex.GetType().Name; }
                }
                Evidence.Log(
                    $"DBG_BACKDROP_{tag} content={content?.GetType().Name ?? "null"} " +
                    $"micaAttached={attached} hostBg={hostBgDesc} " +
                    $"windowStable={ReferenceEquals(content, windowRoot0)} " +
                    $"rootRestored={ReferenceEquals(root, root0)} " +
                    $"brush={bg?.GetType().Name ?? "null"} " +
                    $"slotBg={slotBg?.GetType().Name ?? "null"} " +
                    $"source={(acrylic is null ? "n/a" : acrylic.BackgroundSource.ToString())} " +
                    $"acrylic={acrylicDesc} " +
                    $"inAppAcrylicAtWindow={inAppAcrylicAtWindow} " +
                    $"childVisual={childVisual} tree={tree} size={size} hit={hit} " +
                    $"ownBrush={ownBrush} templateRecipe={templateRecipe} tintMatchesTheme={tintMatchesTheme}");
                if (inAppAcrylicAtWindow)
                    Evidence.Log($"DBG_BACKDROP_VIOLATION_{tag} in-app acrylic must not be used on a window");
            }

            w.Backdrop = BackdropChoice.Of(BackdropKind.Mica);
            Capture("MICA");

            var firstHost = win.Content;
            w.Backdrop = BackdropChoice.Of(BackdropKind.Mica);
            Evidence.Log($"DBG_BACKDROP_MICA_REPEAT hostStable={ReferenceEquals(win.Content, firstHost)}");

            w.Backdrop = BackdropChoice.Of(BackdropKind.DesktopAcrylic);
            Capture("DESKTOP_ACRYLIC");
            // 记下本次的画刷引用，压力段结束后再取一次，验证「切换不重建画刷对象」。
            var acrylicBrush0 = (win.Content as Windows.UI.Xaml.Controls.ContentControl)?.Background;

            w.Backdrop = BackdropChoice.Of(BackdropKind.MicaAlt);
            Capture("MICA_ALT");

            w.Backdrop = null;
            Capture("NONE");

            // 压力段：模拟用户连点材质按钮。Reactor 每次状态更新都会重写
            // Window.Content，宿主所有权一旦错乱，整棵内容树会被吞掉
            // （现场：ArgumentException 0x80070057 @ ContentControl.set_Content）。
            // 这里反复切换后读回真实内容根是否还是启动时的 root0。
            for (int i = 0; i < 3; i++)
            {
                w.Backdrop = BackdropChoice.Of(BackdropKind.Mica);
                w.Backdrop = BackdropChoice.Of(BackdropKind.DesktopAcrylic);
                w.Backdrop = BackdropChoice.Of(BackdropKind.MicaAlt);
                w.Backdrop = null;
            }
            w.Backdrop = BackdropChoice.Of(BackdropKind.Mica);
            Capture("STRESS_MICA");
            w.Backdrop = null;
            Capture("STRESS_NONE");

            // 模板的关键做法：亚克力画刷对象跨任意次材质切换复用，主题变化只改
            // TintColor/FallbackColor。重建画刷对象会让合成效果重新初始化，产生空帧。
            w.Backdrop = BackdropChoice.Of(BackdropKind.DesktopAcrylic);
            var acrylicBrush1 = (win.Content as Windows.UI.Xaml.Controls.ContentControl)?.Background;
            Evidence.Log(
                $"DBG_BACKDROP_BRUSH_REUSE same={ReferenceEquals(acrylicBrush0, acrylicBrush1)} " +
                $"first={acrylicBrush0?.GetType().Name ?? "null"} last={acrylicBrush1?.GetType().Name ?? "null"}");
            w.Backdrop = null;

            w.Backdrop = saved;
            Evidence.Log("DBG_BACKDROP_RESTORED");
            status?.Invoke("材质自检完成（已还原原材质）");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_BACKDROP_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("材质自检失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 读回标题栏 12 槽 / 扩展态 / spec 声明。用于判定「默认云母」是不是被
    /// <c>ApplyTitleBarTheme</c> 写的固定纯色盖住了：平台只有在颜色槽为 null
    /// （系统默认）时才可能在标题栏区域绘制材质。
    /// </summary>
    private static void LogTitleBarMica(string tag)
    {
        try
        {
            var tb = ApplicationView.GetForCurrentView().TitleBar;
            var core = Windows.ApplicationModel.Core.CoreApplication.GetCurrentView().TitleBar;
            var w = ReactorApp.PrimaryWindow;
            string C(Windows.UI.Color? c) => c is { } v ? $"#{v.A:X2}{v.R:X2}{v.G:X2}{v.B:X2}" : "null";
            Evidence.Log(
                $"DBG_TITLEBAR_MICA_{tag} extend={core.ExtendViewIntoTitleBar} " +
                $"bg={C(tb.BackgroundColor)} fg={C(tb.ForegroundColor)} " +
                $"btnBg={C(tb.ButtonBackgroundColor)} btnInactiveBg={C(tb.ButtonInactiveBackgroundColor)} " +
                $"inactiveBg={C(tb.InactiveBackgroundColor)} " +
                $"specTheme={w?.Spec.TitleBarTheme?.ToString() ?? "null"} " +
                $"specBackdrop={(w?.Backdrop is null ? "null" : w.Backdrop.Kind?.ToString() ?? "factory")}");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_TITLEBAR_MICA_{tag}_THROW {Evidence.Flatten(ex)}");
        }
    }

    /// <summary>
    /// 稳健的内容链检查：数可视树里的 Button / TextBlock，并用<b>第一个真实 Button
    /// 的实际中心点</b>做命中测试。旧版固定取窗口中心 —— 640x480 时恰好压在按钮上，
    /// 前面的 resize 探针把窗口放大到 1265x680 后中心落在空白区，于是
    /// <c>hit=count=0</c> 假 FAIL，而 <c>buttons=23</c> 说明内容根本没丢。
    /// 判据不该依赖窗口尺寸和内容排布，改为跟着元素自己走。
    /// </summary>
    private static string InspectContent(Windows.UI.Xaml.UIElement target,
        out int buttons, out int texts, out int total)
    {
        // out 参数不能直接被局部函数捕获（CS1628），先用局部变量统计再一次性写出。
        int nButtons = 0, nTexts = 0, nTotal = 0;
        Windows.UI.Xaml.Controls.Button? first = null;
        void Walk(Windows.UI.Xaml.DependencyObject? node, int depth)
        {
            if (node is null || depth > 24 || nTotal > 400) return;
            nTotal++;
            if (node is Windows.UI.Xaml.Controls.Button b) { nButtons++; first ??= b; }
            if (node is Windows.UI.Xaml.Controls.TextBlock) nTexts++;
            int n = Windows.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
                Walk(Windows.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i), depth + 1);
        }
        Walk(target, 0);
        buttons = nButtons; texts = nTexts; total = nTotal;

        var rootVisual = Windows.UI.Xaml.Window.Current?.Content as Windows.UI.Xaml.UIElement;
        if (first is not { } btn || btn.ActualWidth <= 0 || btn.ActualHeight <= 0 || rootVisual is null)
            return "count=0[]";
        try
        {
            var pt = btn.TransformToVisual(rootVisual).TransformPoint(
                new Windows.Foundation.Point(btn.ActualWidth / 2, btn.ActualHeight / 2));
            var hits = Windows.UI.Xaml.Media.VisualTreeHelper.FindElementsInHostCoordinates(pt, target);
            int k = 0;
            var names = new System.Collections.Generic.List<string>();
            foreach (var h in hits)
            {
                k++;
                if (names.Count < 6) names.Add(h.GetType().Name);
            }
            return $"count={k}[{string.Join(",", names)}]";
        }
        catch (Exception ex) { return "throw:" + ex.GetType().Name; }
    }

    /// <summary>
    /// 一次真实「点击 → 状态更新 → ReactorHost 重渲染」之后的内容链快照。
    /// 统计可视树里的 Button/TextBlock 数量与命中链，用来区分「内容真的没了」
    /// 和「只是换了个根实例」。
    /// </summary>
    private static string DescribeAfterClick(Windows.UI.Xaml.Window win, Windows.UI.Xaml.UIElement? root0)
    {
        var content = win.Content;
        var cc = content as Windows.UI.Xaml.Controls.ContentControl;
        bool attached = cc is not null
            && Microsoft.UI.Xaml.Controls.BackdropMaterial.GetApplyToRootOrPageBackground(cc);
        var inner = cc?.Content as Windows.UI.Xaml.UIElement;
        var target = inner ?? content;

        string hit = InspectContent(target!, out int buttons, out int texts, out int total);
        var fe = target as Windows.UI.Xaml.FrameworkElement;
        return $"content={content?.GetType().Name ?? "null"} attached={attached} " +
               $"inner={inner?.GetType().Name ?? "null"} buttons={buttons} texts={texts} total={total} " +
               $"size={fe?.ActualWidth:F0}x{fe?.ActualHeight:F0} hit={hit} " +
               $"windowStable={ReferenceEquals(content, root0)}";
    }

    /// <summary>
    /// 延迟取样 Mica 的<b>稳定态</b>。Capture() 是同步读数，此时新宿主还没进布局
    /// 周期（tree=count=0、size=0x0），不能作为「内容被盖住 / 没渲染」的证据。
    /// 这里切到 Mica 后等一个布局周期，把可视树、命中链、合成子视觉和尺寸再读一遍，
    /// 随后自动还原，避免污染后续窗口 API 判据。
    /// </summary>
    /// <summary>
    /// 读回亚克力稳定态：宿主 Background 的实际类型 / 配方 / Mica 附加属性状态。
    /// 只用于取证，不写任何状态。
    /// </summary>
    private static string DescribeAcrylicState(Windows.UI.Xaml.Window win)
    {
        var cc = win.Content as Windows.UI.Xaml.Controls.ContentControl;
        var bg = cc?.Background;
        string hostBg = bg switch
        {
            null => "null",
            Windows.UI.Xaml.Media.SolidColorBrush s =>
                $"SolidColorBrush/#{s.Color.A:X2}{s.Color.R:X2}{s.Color.G:X2}{s.Color.B:X2}/op={s.Opacity}",
            _ => bg!.GetType().Name,
        };
        var ab = bg as Windows.UI.Xaml.Media.AcrylicBrush;
        string recipe = ab is null ? "n/a" :
            $"tint=#{ab.TintColor.A:X2}{ab.TintColor.R:X2}{ab.TintColor.G:X2}{ab.TintColor.B:X2} " +
            $"tintOpacity={ab.TintOpacity:F2} " +
            $"fallback=#{ab.FallbackColor.A:X2}{ab.FallbackColor.R:X2}{ab.FallbackColor.G:X2}{ab.FallbackColor.B:X2} " +
            $"alwaysUseFallback={ab.AlwaysUseFallback}";
        bool attached = cc is not null
            && Microsoft.UI.Xaml.Controls.BackdropMaterial.GetApplyToRootOrPageBackground(cc);
        // 稳态读回也要能区分「模板自建配方」和「平台共享资源 / 被 WinUI 覆盖」。
        bool recipeOk = ab is not null
            && ab.BackgroundSource == Windows.UI.Xaml.Media.AcrylicBackgroundSource.HostBackdrop
            // 2026-11-06 四次修正：配方已从 0.8 深 tint 改为 0.5 + 显式 TintLuminosityOpacity。
            && System.Math.Abs(ab.TintOpacity - 0.5) < 0.001
            && ab.TintLuminosityOpacity is { } lum && System.Math.Abs(lum - 0.15) < 0.001
            && ab.FallbackColor.A == ab.TintColor.A
            && ab.FallbackColor.R == ab.TintColor.R
            && ab.FallbackColor.G == ab.TintColor.G
            && ab.FallbackColor.B == ab.TintColor.B;
        return $"hostBg={hostBg} micaAttached={attached} acrylic={recipe} recipeOk={recipeOk}";
    }

    internal static void ProbeMicaSteady(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            var win = Windows.UI.Xaml.Window.Current;
            if (w is null || win is null)
            {
                Evidence.Log("DBG_BACKDROP_STEADY_SKIP");
                return;
            }

            var saved = w.Backdrop;
            var root0 = win.Content;
            w.Backdrop = BackdropChoice.Of(BackdropKind.Mica);
            LogTitleBarMica("MICA");
            Windows.UI.Xaml.DispatcherTimer? timer = null;
            timer = new Windows.UI.Xaml.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (_, _) =>
            {
                timer!.Stop();
                try
                {
                    var cc = win.Content as Windows.UI.Xaml.Controls.ContentControl;
                    var root = (cc?.Content ?? win.Content) as Windows.UI.Xaml.FrameworkElement;
                    string childVisual = "n/a", tree = "n/a", size = "n/a", hit = "n/a";
                    int buttons = 0, texts = 0, total = 0;
                    if (cc is not null)
                    {
                        var cv = Windows.UI.Xaml.Hosting.ElementCompositionPreview.GetElementChildVisual(cc);
                        childVisual = cv is null ? "null" : $"{cv.GetType().Name}/size={cv.Size.X:F0}x{cv.Size.Y:F0}";
                        int n = Windows.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(cc);
                        var names = new System.Collections.Generic.List<string>();
                        for (int i = 0; i < n && i < 8; i++)
                            names.Add(Windows.UI.Xaml.Media.VisualTreeHelper.GetChild(cc, i).GetType().Name);
                        tree = $"count={n}[{string.Join(",", names)}]";
                        size = $"host={cc.ActualWidth:F0}x{cc.ActualHeight:F0} root={root?.ActualWidth:F0}x{root?.ActualHeight:F0}";
                        // 跟第一个真实按钮走，不再固定取窗口中心（resize 后中心会是空白区）。
                        hit = InspectContent((root as Windows.UI.Xaml.UIElement) ?? cc,
                            out buttons, out texts, out total);
                    }
                    Evidence.Log(
                        $"DBG_BACKDROP_STEADY content={win.Content?.GetType().Name ?? "null"} " +
                        $"childVisual={childVisual} tree={tree} size={size} " +
                        $"buttons={buttons} texts={texts} total={total} hit={hit}");

                    // 复现用户反馈的「点一下内容就没了」：调试按钮的 onClick 写 debugStatus
                    // → 状态更新 → ReactorHost 重渲染 → 重写 Window.Content。等一个布局
                    // 周期后再读一次内容链，才能证明材质宿主扛得住真实点击。
                    Evidence.Log("DBG_BACKDROP_CLICK_TRIGGER");
                    ProbeRoot.ForceStateChange?.Invoke();
                    var after = new Windows.UI.Xaml.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                    after.Tick += (_, _) =>
                    {
                        after.Stop();
                        try { Evidence.Log("DBG_BACKDROP_CLICK " + DescribeAfterClick(win, root0)); }
                        catch (Exception ex) { Evidence.Log($"DBG_BACKDROP_CLICK_THROW {Evidence.Flatten(ex)}"); }
                        finally
                        {
                            if (ProbeRoot.StayOpen)
                                Evidence.Log("DBG_BACKDROP_STEADY_HELD stayopen");
                            else
                            {
                                // 2026-11-05「亚克力变黑」排查：Capture() 是切换后同步
                                // 读数，看不到 WinUI 2 BackdropMaterialState 经
                                // ColorValuesChanged / ActualThemeChanged 异步回写
                                // target.Background 的结果（Dispose 不还原、且回调用
                                // get_strong() 保活 state）。保持亚克力态再等一个短
                                // 周期，读回宿主 Background 是否已被不透明回退刷
                                // (#FF202020 = MicaController.sc_darkThemeColor) 覆盖。
                                w.Backdrop = BackdropChoice.Of(BackdropKind.DesktopAcrylic);
                                var settled = new Windows.UI.Xaml.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                                settled.Tick += (_, _) =>
                                {
                                    settled.Stop();
                                    try { Evidence.Log("DBG_BACKDROP_ACRYLIC_SETTLED " + DescribeAcrylicState(win)); }
                                    catch (Exception ex) { Evidence.Log($"DBG_BACKDROP_ACRYLIC_SETTLED_THROW {Evidence.Flatten(ex)}"); }
                                    finally
                                    {
                                        w.Backdrop = saved;
                                        Evidence.Log("DBG_BACKDROP_STEADY_RESTORED");
                                    }
                                };
                                settled.Start();
                            }
                        }
                    };
                    after.Start();
                }
                catch (Exception ex)
                {
                    Evidence.Log($"DBG_BACKDROP_STEADY_THROW {Evidence.Flatten(ex)}");
                    if (!ProbeRoot.StayOpen)
                    {
                        w.Backdrop = saved;
                        Evidence.Log("DBG_BACKDROP_STEADY_RESTORED");
                    }
                }
            };
            timer.Start();
            status?.Invoke("Mica 稳态取样已排队");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_BACKDROP_STEADY_SETUP_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("稳态取样排队失败：" + ex.Message);
        }
    }

    /// <summary>调试面板：手动切到指定材质。</summary>
    internal static void SetBackdrop(BackdropKind kind, Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            w.Backdrop = BackdropChoice.Of(kind);
            Evidence.Log($"DBG_BACKDROP_MANUAL kind={kind}");
            status?.Invoke($"已切到 {kind}");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_BACKDROP_MANUAL_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("切换材质失败：" + ex.Message);
        }
    }

    /// <summary>调试面板：清除材质。</summary>
    internal static void ClearBackdrop(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            w.Backdrop = null;
            Evidence.Log("DBG_BACKDROP_MANUAL kind=None");
            status?.Invoke("材质已清除");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_BACKDROP_MANUAL_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("清除材质失败：" + ex.Message);
        }
    }
}
