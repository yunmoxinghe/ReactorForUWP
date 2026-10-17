namespace Microsoft.UI.Reactor;

// 说明（"做不到就明说没修"）：以下枚举是官方 src/Reactor/Hosting/WindowEnums.cs 里的
// **纯数据模型**成员，逐个对齐成员名与成员顺序照搬过来，让引用它们的调用点在 UWP 侧能编过、
// 且写死的枚举字面量一致。承载这些枚举的 WindowSpec / ReactorWindow / AppWindow 主机层
// 依赖 WinUI 3 的 Microsoft.UI.Windowing.AppWindow 与窗口消息泵，在 UWP（Windows.UI.Xaml）上
// 没有等价实现，因此那两个类型仍然缺席——本文件只补齐"值语义"，不假装窗口宿主已经接通。

/// <summary>
/// <see cref="WindowSpec"/> 打开时的初始摆放策略（官方 spec 036 §3.2 / §4.1）。
/// </summary>
/// <remarks>枚举本身可移植；<c>WindowSpec</c> 尚未在 UWP 侧实现。</remarks>
public enum WindowStartPosition
{
    /// <summary>WinUI 默认摆放——由系统依据既有窗口决定。</summary>
    Default = 0,

    /// <summary>在主显示器上居中。</summary>
    CenterOnPrimary = 1,

    /// <summary>在其 Owner 所在显示器上居中。</summary>
    CenterOnOwner = 2,

    /// <summary>放置到手动坐标；需与 <c>ManualPosition</c> 一起设置。</summary>
    Manual = 4,

    /// <summary>在离当前光标最近的显示器上居中。</summary>
    CenterOnCurrent = 5,
}

/// <summary>
/// 对施加到窗口的 AppWindow presenter 的粗分类（官方 spec 036 §3.2 / §4.1）。
/// </summary>
public enum WindowStyle
{
    /// <summary>标准重叠窗口边框。</summary>
    Default,

    /// <summary>无边框、无标题栏、无系统菜单。</summary>
    None,

    /// <summary>工具窗口边框；除非显式覆盖，否则不出现在任务栏。</summary>
    ToolWindow,
}

/// <summary>窗口圆角策略。</summary>
public enum WindowCornerStyle
{
    /// <summary>交由系统选择默认圆角样式。</summary>
    Default,

    /// <summary>请求直角窗口。</summary>
    Square,

    /// <summary>请求圆角窗口。</summary>
    Rounded,

    /// <summary>请求小圆角窗口。</summary>
    RoundedSmall,
}

/// <summary>窗口 z-order 层级。</summary>
public enum WindowLevel
{
    /// <summary>普通 z-order 行为。</summary>
    Normal,

    /// <summary>在激活时保持在同应用其它窗口之上。</summary>
    Floating,

    /// <summary>使用 Win32 置顶层。</summary>
    AlwaysOnTop,
}

/// <summary>窗口尺寸是否随内容自适应。</summary>
public enum WindowSizeToContent
{
    /// <summary>尺寸由手动或系统默认控制。</summary>
    Manual,

    /// <summary>宽度跟踪内容期望宽度；高度不变。</summary>
    Width,

    /// <summary>高度跟踪内容期望高度；宽度不变。</summary>
    Height,

    /// <summary>宽高都跟踪内容期望尺寸。</summary>
    WidthAndHeight,
}

/// <summary>窗口可调整尺寸的模式。</summary>
public enum WindowResizeMode
{
    /// <summary>用户可拖拽边框；最小化与最大化按钮按掩码启用。</summary>
    CanResize,

    /// <summary>用户不能拖拽边框；最小化与最大化按钮按掩码禁用。</summary>
    NoResize,

    /// <summary>用户不能拖拽边框，但最小化按钮按掩码保持启用。</summary>
    CanMinimize,
}

/// <summary>窗口的呈现方式。</summary>
public enum PresenterKind
{
    /// <summary>带标题栏与系统菜单的标准边框。</summary>
    Overlapped,

    /// <summary>无边框全屏呈现。</summary>
    FullScreen,

    /// <summary>紧凑叠层（画中画式）呈现。</summary>
    CompactOverlay,
}

/// <summary>
/// 窗口生命周期/状态，对应官方 <c>ReactorWindow.State</c> 与 <c>UseWindowState</c> 钩子
/// （官方 spec 036 §3.2）。
/// </summary>
public enum WindowState
{
    /// <summary>既非最小化也非最大化——默认。</summary>
    Normal,

    /// <summary>最小化到任务栏。</summary>
    Minimized,

    /// <summary>最大化填满工作区。</summary>
    Maximized,

    /// <summary>无边框全屏呈现。</summary>
    FullScreen,

    /// <summary>紧凑叠层呈现。</summary>
    CompactOverlay,
}

/// <summary>窗口关闭的原因（官方 spec 036 §4.2）。</summary>
public enum WindowCloseReason
{
    /// <summary>用户经系统菜单、标题栏按钮或 Alt+F4 关闭。</summary>
    UserClosed,

    /// <summary>应用代码调用了 Close 或 ReactorApp.Exit。</summary>
    AppClosed,

    /// <summary>窗口的 Owner 关闭并向其从属窗口级联。</summary>
    OwnerClosed,
}

/// <summary>进程退出策略（官方 spec 036 §6.2）。</summary>
public enum ShutdownPolicy
{
    /// <summary>默认。关闭主窗口即退出进程。</summary>
    OnPrimaryWindowClosed,

    /// <summary>最后一个窗口与最后一个托盘图标都关闭时退出。</summary>
    OnLastSurfaceClosed,

    /// <summary>面关闭但进程持续运行，直到显式调用 Exit。</summary>
    Explicit,
}
