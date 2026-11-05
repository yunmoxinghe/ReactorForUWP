namespace Microsoft.UI.Reactor;

/// <summary>
/// Initial placement strategy for a <see cref="ReactorWindow"/> when it opens.
/// (spec 036 §3.2 / §4.1)
/// </summary>
public enum WindowStartPosition
{
    /// <summary>WinUI default placement — the OS picks based on prior windows.</summary>
    Default = 0,

    /// <summary>Center the window on the primary monitor.</summary>
    CenterOnPrimary = 1,

    /// <summary>Center the window on its <see cref="WindowSpec.Owner"/>'s monitor.</summary>
    CenterOnOwner = 2,

    /// <summary>Place at <see cref="WindowSpec.ManualPosition"/>. Both must be set together.</summary>
    Manual = 4,

    /// <summary>Center on the monitor nearest the current cursor position.</summary>
    CenterOnCurrent = 5,
}

/// <summary>
/// Coarse classifier for the WinUI <see cref="Microsoft.UI.Windowing.AppWindowPresenterKind"/>
/// presenter applied to a window. (spec 036 §3.2 / §4.1)
/// </summary>
public enum WindowStyle
{
    /// <summary>Standard overlapped window chrome.</summary>
    Default,

    /// <summary>No border, caption, or system menu.</summary>
    None,

    /// <summary>Tool-window chrome; hidden from the taskbar unless explicitly overridden.</summary>
    ToolWindow,
}

public enum WindowCornerStyle
{
    /// <summary>Let the OS choose the default corner style.</summary>
    Default,

    /// <summary>Request square window corners.</summary>
    Square,

    /// <summary>Request rounded window corners.</summary>
    Rounded,

    /// <summary>Request small rounded window corners.</summary>
    RoundedSmall,
}

public enum WindowLevel
{
    /// <summary>Normal z-order behavior.</summary>
    Normal,

    /// <summary>Keep above other Reactor app windows when they activate.</summary>
    Floating,

    /// <summary>Use the Win32 topmost tier.</summary>
    AlwaysOnTop,
}

public enum WindowSizeToContent
{
    /// <summary>Window size is controlled manually or by the OS default.</summary>
    Manual,

    /// <summary>Window width tracks content desired width; height stays unchanged.</summary>
    Width,

    /// <summary>Window height tracks content desired height; width stays unchanged.</summary>
    Height,

    /// <summary>Window width and height both track content desired size.</summary>
    WidthAndHeight,
}

public enum WindowResizeMode
{
    /// <summary>User can drag borders; minimize and maximize buttons are enabled subject to the spec masks.</summary>
    CanResize,

    /// <summary>User cannot drag borders; minimize and maximize buttons are disabled subject to the spec masks.</summary>
    NoResize,

    /// <summary>User cannot drag borders, but the minimize button stays enabled subject to the spec mask.</summary>
    CanMinimize,
}

/// <summary>
/// Whether <see cref="WindowSpec.AspectRatio"/> applies to the outer window
/// rectangle (caption + borders included) or to the client (content) area.
/// </summary>
/// <remarks>
/// <para><see cref="Window"/> is the simpler / cheaper mode and matches the
/// raw shape of the OS <c>WM_SIZING</c> contract — the framework just
/// enforces a ratio on the rect the OS hands us.</para>
/// <para><see cref="Client"/> is what most media/game/canvas apps want
/// (a 1:1 client area for a square video player, a 16:9 client area for a
/// game viewport). The framework computes the chrome inset via
/// <c>AdjustWindowRectExForDpi</c> at the current window style + DPI, so
/// the ratio stays accurate across DPI changes and across
/// <see cref="WindowStyle"/> flips. Has no effect when
/// <see cref="WindowSpec.AspectRatio"/> is null.</para>
/// </remarks>
public enum AspectRatioBasis
{
    /// <summary>Ratio applies to the outer window rect, including caption and borders. Default.</summary>
    Window,

    /// <summary>Ratio applies to the client area. The framework auto-accounts for chrome.</summary>
    Client,
}

public enum PresenterKind
{
    /// <summary>Standard chrome with caption and a system menu.</summary>
    Overlapped,

    /// <summary>Borderless full-screen presentation.</summary>
    FullScreen,

    /// <summary>Compact-overlay (PIP-style) presentation.</summary>
    CompactOverlay,
}

/// <summary>
/// Lifecycle/state of a <see cref="ReactorWindow"/>. Exposed via
/// <see cref="ReactorWindow.State"/> and the <c>UseWindowState</c> hook.
/// (spec 036 §3.2)
/// </summary>
public enum WindowState
{
    /// <summary>Not minimized, not maximized — the default.</summary>
    Normal,

    /// <summary>Minimized to the taskbar.</summary>
    Minimized,

    /// <summary>Maximized to fill the work area.</summary>
    Maximized,

    /// <summary>Borderless full-screen presentation.</summary>
    FullScreen,

    /// <summary>Compact-overlay presentation.</summary>
    CompactOverlay,
}

/// <summary>
/// Why the window is closing. Carried on
/// <see cref="WindowClosingEventArgs.Reason"/>. (spec 036 §4.2)
/// </summary>
public enum WindowCloseReason
{
    /// <summary>The user closed the window via the system menu, caption button, or Alt+F4.</summary>
    UserClosed,

    /// <summary>App code called <see cref="ReactorWindow.Close"/> or <see cref="ReactorApp.Exit"/>.</summary>
    AppClosed,

    /// <summary>The window's owner closed and is cascading to its owned windows.</summary>
    OwnerClosed,
}

/// <summary>
/// Process-shutdown policy. Evaluated whenever a window or tray icon closes.
/// (spec 036 §6.2)
/// </summary>
public enum ShutdownPolicy
{
    /// <summary>Default. Closing the primary window exits the process.</summary>
    OnPrimaryWindowClosed,

    /// <summary>Exit when the last window AND the last tray icon have closed.</summary>
    OnLastSurfaceClosed,

    /// <summary>Surfaces close, but the process keeps running until <see cref="ReactorApp.Exit"/> is called.</summary>
    Explicit,
}

/// <summary>
/// UWP 系统标题栏 12 个颜色槽的快照，对应
/// <c>Windows.UI.ViewManagement.ApplicationViewTitleBar</c>（WinUI 3
/// <c>AppWindow.TitleBar</c> 各颜色属性的 UWP 等价物）。
/// </summary>
/// <remarks>
/// <para>每个槽都是可空的：<c>null</c> 表示"交回系统默认颜色"——这正是 UWP 的
/// 重置方式（属性底层是 <c>IReference&lt;Color&gt;</c>，写 null 即恢复默认）。</para>
/// <para>微软文档建议：只要设置了任一颜色，就把 12 个槽全部设一遍，否则用户
/// 自定义的强调色会和未设置的槽拼出意外组合。因此本类型按"整组读写"设计：
/// <see cref="ReactorWindow.TitleBarColors"/> 的 setter 一次提交写齐 12 槽
/// （整组终态与当前完全相同时短路不写），见 <c>UwpWindowOps.TitleBarColors.set</c>。</para>
/// <para>关闭按钮的 hover/pressed 背景由系统强制接管，写进去也不会生效。
/// 只有 4 个按钮背景槽（<c>ButtonBackgroundColor</c> / <c>ButtonHoverBackgroundColor</c> /
/// <c>ButtonPressedBackgroundColor</c> / <c>ButtonInactiveBackgroundColor</c>）在
/// <c>ExtendViewIntoTitleBar=true</c> 时支持透明（alpha 被保留）；其余槽（含全部前景槽）
/// 一律忽略 alpha，且扩展态为 false 时所有槽的 alpha 都会被忽略。
/// 依据：Microsoft Learn《Title bar customization - UWP applications》。</para>
/// </remarks>
public readonly record struct WindowTitleBarColors(
    global::Windows.UI.Color? BackgroundColor = null,
    global::Windows.UI.Color? ForegroundColor = null,
    global::Windows.UI.Color? ButtonBackgroundColor = null,
    global::Windows.UI.Color? ButtonForegroundColor = null,
    global::Windows.UI.Color? ButtonHoverBackgroundColor = null,
    global::Windows.UI.Color? ButtonHoverForegroundColor = null,
    global::Windows.UI.Color? ButtonPressedBackgroundColor = null,
    global::Windows.UI.Color? ButtonPressedForegroundColor = null,
    global::Windows.UI.Color? InactiveBackgroundColor = null,
    global::Windows.UI.Color? InactiveForegroundColor = null,
    global::Windows.UI.Color? ButtonInactiveBackgroundColor = null,
    global::Windows.UI.Color? ButtonInactiveForegroundColor = null)
{
    /// <summary>
    /// 全部槽为 <c>null</c>：把标题栏颜色交回系统默认。
    /// 这是 UWP 的<b>官方还原 API</b> —— Microsoft Learn《Title bar customization》
    /// "Setting a color property to <c>null</c> resets it to the default system color."
    /// <c>ApplicationViewTitleBar</c> 没有任何方法（无 <c>ResetToDefault</c>），因此
    /// 还原只能是把 12 个属性整组置 null，见 <c>ReactorWindow.ResetTitleBarColors</c>。
    /// </summary>
    public static WindowTitleBarColors SystemDefault => default;
}

/// <summary>
/// UWP 窗口几何 + 标题栏拖拽区布局度量的一次性快照。
/// </summary>
/// <remarks>
/// <para><see cref="Bounds"/> 来自 <c>Windows.UI.Xaml.Window.Bounds</c>：
/// 窗口<b>客户区</b>矩形（DIP，原点在客户区左上），语义接近 Win32
/// <c>GetClientRect</c>；不含系统标题栏与边框，因此<b>不是</b>
/// <c>GetWindowRect</c> 的等价物。</para>
/// <para><see cref="VisibleBounds"/> 来自 <c>ApplicationView.VisibleBounds</c>：
/// 客户区中未被系统 UI 遮挡的可见部分，Win32 无直接等价物。</para>
/// <para>UWP 没有 <c>GetWindowRect</c>（含非客户区、屏幕坐标）的等价 API，
/// 该缺口见 BLOCKERS B-004；不要拿 <see cref="Bounds"/> 当窗口外框用。</para>
/// <para><see cref="Height"/> / <see cref="SystemOverlayLeftInset"/> /
/// <see cref="SystemOverlayRightInset"/> / <see cref="IsVisible"/> 来自
/// <c>CoreApplicationViewTitleBar</c>（WinUI 3 <c>AppWindowTitleBar.Height</c> /
/// <c>LeftInset</c> / <c>RightInset</c> 的 UWP 等价物）。扩展标题栏后，自定义
/// 拖拽区必须避开这两个 inset，否则会被系统Caption按钮区域吞掉输入。</para>
/// </remarks>
public readonly record struct WindowTitleBarMetrics(
    double Height = 0,
    double SystemOverlayLeftInset = 0,
    double SystemOverlayRightInset = 0,
    bool IsVisible = false,
    global::Windows.Foundation.Rect Bounds = default,
    global::Windows.Foundation.Rect VisibleBounds = default);

/// <summary>
/// UWP 窗口级只读状态的一次性快照（<c>ApplicationView</c> + <c>Windows.UI.Xaml.Window.Visible</c>）。
/// WinUI 3 侧这些信息散在 <c>AppWindow.Id</c> / <c>AppWindow.Presenter</c> /
/// <c>AppWindow.IsVisible</c> / <c>AppWindow.Changed</c> 上，UWP 没有统一的
/// <c>Changed</c> 事件，所以由框架在需要时主动取一次快照。
/// </summary>
/// <remarks>
/// <para><see cref="IsScreenCaptureEnabled"/> 是 UWP <c>ApplicationView</c> 独有开关
/// （WinUI 3 <c>AppWindow</c> 无对应属性），不是"桥接"而是平台能力暴露。</para>
/// <para><see cref="DesiredBoundsMode"/> 决定框架用 <c>UseVisible</c>（可见区，默认）
/// 还是 <c>UseCoreWindow</c>（整个客户区）做布局边界。</para>
/// </remarks>
public readonly record struct WindowViewState(
    int Id = 0,
    global::Windows.UI.ViewManagement.ApplicationViewMode ViewMode = default,
    bool IsFullScreenMode = false,
    global::Windows.UI.ViewManagement.ApplicationViewOrientation Orientation = default,
    bool AdjacentToLeftDisplayEdge = false,
    bool AdjacentToRightDisplayEdge = false,
    bool IsOnLockScreen = false,
    global::Windows.UI.ViewManagement.ApplicationViewBoundsMode DesiredBoundsMode = default,
    bool WindowVisible = false,
    bool IsScreenCaptureEnabled = true,
    string PersistedStateId = "",
    global::Windows.Foundation.Rect VisibleBounds = default);
