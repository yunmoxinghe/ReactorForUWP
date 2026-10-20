// ============================================================
// WindowSpec 的 UWP 真子集（对标官方 src/Reactor/Hosting/WindowSpec.cs，453 行 37 个字段）。
//
// 口径来自用户 2026-10-20 的决定：<b>能接到 CoreWindow/ApplicationView 上的才声明，
// 接不到的字段一条都不声明</b>——让写它们的调用点在编译期原样报错（CS0117），
// 而不是声明成空转字段骗过探针。后者就是 §21.3 / §22.6 判过的"假旋钮"。
//
// 逐条分档（官方 37 个字段里，这里只留 8 个）：
//
//   已声明（UWP 面上真有对应 API，且语义是同一件事）
//     Title                        → ApplicationView.Title
//     Width / Height               → 启动期 PreferredLaunchViewSize；运行期 TryResizeView
//     MinWidth / MinHeight         → ApplicationView.SetPreferredMinSize
//     Presenter                    → TryEnterFullScreenMode / TryEnterViewModeAsync(CompactOverlay)
//     ExtendsContentIntoTitleBar   → CoreApplicationView.TitleBar.ExtendViewIntoTitleBar
//     ActivateOnOpen               → Window.Current.Activate()
//
//   未声明·平台没有对应 API（29 条，全部现读 SDK 与官方源码定过性；8 + 29 = 官方那 37 个字段）
//     MaxWidth / MaxHeight         UWP 只有最小尺寸，没有最大尺寸 API
//     SizeToContent                内容自适应尺寸要 WM_GETMINMAXINFO 消息泵
//     StartPosition / ManualPosition / PersistenceFallback
//                               没有窗口位置：ApplicationView 无 Bounds/Position，
//                               且 NativeWindowHandle 在本 SDK 投影里 0 命中（§23 取证）
//     Style / ResizeMode / IsMinimizable / IsMaximizable / ShowInSwitcher / ShowInTaskbar
//                               系统标题栏与图章由 shell 拥有，改它要 GWL_STYLE
//     CornerStyle                  DWM 属性，要 DwmSetWindowAttribute(hwnd,...)
//     Level                        置顶要 SetWindowPos(hwnd, HWND_TOPMOST)
//     AspectRatio / AspectRatioBasis  交互式缩放锁要 WM_SIZING 消息泵
//     Icon                         要 WM_SETICON / AppWindow.SetIcon(路径)
//     Owner / Embed                要 SetOwner(hwnd,hwnd) / 跨进程宿主 PID
//     Opacity                      要 WS_EX_LAYERED + SetLayeredWindowAttributes
//     NoActivate / IgnorePointerInput / IsMovableByBackground
//                               要 WS_EX_NOACTIVATE / WS_EX_TRANSPARENT；
//                               IsMovableByBackground 只有近似物（SetTitleBar 指元素），
//                               近似不等于同义，所以也不声明
//     Backdrop                     官方那条是窗口级系统材质（DWM），UWP 的
//                               BackdropMaterial 挂在控件上，语义不同（本库另账）
//     TitleBarHeight               CoreApplicationView.TitleBar.Height 是<b>只读</b>
//                               （SDK 现读：get-only），系统标题栏高度改不了
//     TitleBarTheme                没有首选项开关，只能凑一组 ApplicationViewTitleBar 颜色
//     PersistenceId / PersistPlacement  placement 含位置，位置存不了也恢复不了
//     Key                          只有单窗口时注册表没有意义（OpenWindow 未实现）
//
//   Validate() 的交叉不变式随之只留与已声明字段有关的那三条。
// ============================================================

using System;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 顶层窗口的不可变（init-only）声明。<b>这里声明的是官方 <c>WindowSpec</c> 在 UWP 上
/// 真能兑现的那 8 个字段</b>；官方另有 29 个字段依赖 Win32 句柄与 AppWindow，
/// 本类型不声明它们（文件头逐条记了原因）。
/// </summary>
/// <remarks>
/// <para>与官方同形处：单位一律 DIP（spec 036 §4.1）、<c>null</c> 表示"不设/交给系统"、
/// 由宿主在挂窗口前调 <see cref="Validate"/>。</para>
/// <para>与官方不同处：UWP 的窗口是框架在建应用时就创建好的，本类型只能描述
/// <b>那一个</b>窗口；<c>ReactorApp.OpenWindow</c> 那一族因此同样缺席。</para>
/// </remarks>
public sealed record WindowSpec
{
    /// <summary>窗口标题。默认 <c>"Reactor App"</c>（与官方同值）。</summary>
    public string Title { get; init; } = "Reactor App";

    /// <summary>
    /// 初始宽度（DIP）。设了就必须为正且有限；<c>null</c>（默认）表示不覆盖，
    /// 由系统决定——此时框架一次 resize 都不发（官方同语义）。
    /// </summary>
    public double? Width { get; init; }

    /// <summary>初始高度（DIP）。语义同 <see cref="Width"/>。</summary>
    public double? Height { get; init; }

    /// <summary>
    /// 最小宽度（DIP）。<c>null</c> 表示这一轴交回系统默认最小值。
    /// </summary>
    /// <remarks>
    /// 【平台落点】官方逐轴约束（MinWidth 只管宽、不影响高）。UWP 只有
    /// <c>SetPreferredMinSize(Size)</c> 这一个<b>两轴一起给</b>的入口：
    /// 所以未声明的那一轴传 <c>0</c>，其平台语义是"回到系统默认最小值"，
    /// <b>不是</b>"这一轴无约束"。这一条差异是真机可验的，挂在 §23 的账上。
    /// </remarks>
    public double? MinWidth { get; init; }

    /// <summary>最小高度（DIP）。语义与逐轴差异同 <see cref="MinWidth"/>。</summary>
    public double? MinHeight { get; init; }

    /// <summary>
    /// 粗粒度呈现方式：普通 / 全屏 / 紧凑悬浮。
    /// </summary>
    /// <remarks>
    /// 【平台落点】官方走 <c>AppWindow.SetPresenter</c>（同步、必成）。UWP 分两个入口：
    /// 全屏是 <c>TryEnterFullScreenMode()</c> / <c>ExitFullScreenMode()</c>（<b>返回 false 表示被拒</b>），
    /// 紧凑悬浮是 <c>TryEnterViewModeAsync(CompactOverlay)</c>（<b>异步</b>、要先过
    /// <c>IsViewModeSupported</c>）。真机实测本机桌面 <c>TryEnterFullScreenMode()</c> 返回
    /// <c>False</c>（§22.9），所以这里被拒不抛、只记诊断日志——静默假装成功才是假旋钮。
    /// </remarks>
    public PresenterKind Presenter { get; init; } = PresenterKind.Overlapped;

    /// <summary>
    /// 内容是否延伸进标题栏区域。<c>null</c> 表示沿用宿主默认（本库默认是"延伸"，
    /// 因为 Mica/亚克力要铺满整窗，见 <c>ReactorApplication.ExtendIntoTitleBar</c>）。
    /// </summary>
    public bool? ExtendsContentIntoTitleBar { get; init; }

    /// <summary>内容挂上后是否自动激活窗口。默认 <c>true</c>（与官方同值）。</summary>
    public bool ActivateOnOpen { get; init; } = true;

    /// <summary>构造时的校验入口，由宿主在挂窗口与每次 <c>Update</c> 之前调用。</summary>
    public void Validate() => ValidateThrowing();

    /// <summary>
    /// 只保留与已声明字段有关的那三条交叉不变式，判据逐字照官方
    /// <c>WindowSpec.ValidateThrowing()</c>（含它特意写开的 <c>!(x &gt; 0)</c>
    /// 与非有限值拒绝——<c>+Infinity</c> 投给平台尺寸会落成垃圾整数）。
    /// </summary>
    /// <remarks>
    /// 官方另有 8 组不变式分别涉及 Max 两轴、ManualPosition/StartPosition、AspectRatio、
    /// PersistPlacement、Embed、Opacity、IgnorePointerInput；它们管的字段本类型不声明，
    /// 所以这些不变式也随之缺席（不是漏搬）。官方 <c>Validate()</c> 的第二半
    /// <c>WarnOnSuspiciousCombinations()</c> 判的是 <c>Style == None</c> 且不可拖拽，
    /// 两个字段都不在子集里，同样不搬。
    /// </remarks>
    internal void ValidateThrowing()
    {
        if (Width is { } w && (w <= 0 || !double.IsFinite(w)))
            throw new ArgumentException("WindowSpec.Width must be positive and finite when set.", nameof(Width));
        if (Height is { } h && (h <= 0 || !double.IsFinite(h)))
            throw new ArgumentException("WindowSpec.Height must be positive and finite when set.", nameof(Height));

        if (MinWidth is { } minW && (minW <= 0 || !double.IsFinite(minW)))
            throw new ArgumentException("WindowSpec.MinWidth must be positive and finite when set.", nameof(MinWidth));
        if (MinHeight is { } minH && (minH <= 0 || !double.IsFinite(minH)))
            throw new ArgumentException("WindowSpec.MinHeight must be positive and finite when set.", nameof(MinHeight));
    }
}
