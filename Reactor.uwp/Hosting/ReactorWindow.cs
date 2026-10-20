// ============================================================
// 单窗口宿主：把官方 ReactorWindow 的名字与语义接到 UWP 那一个真窗口上。
//
// 对标官方 src/Reactor/Hosting/ReactorWindow.cs（3,704 行）。这一族的分档口径见
// WindowSpec.cs 文件头与 docs/parity/api-gap.md §23；一句话：<b>凡是靠窗口句柄
// （HWND）才做得到的成员，本类一条都不声明</b>，因为本 SDK 投影里
// NativeWindowHandle 0 命中（winmd 10.0.26100.0 / 10.0.28000.0 与
// Microsoft.Windows.SDK.NET.dll 10.0.26100.57 三处现读，控制组同批命中）。
//
// 官方那 3,704 行里 74 处 hwnd、22 个 [DllImport("user32.dll")]、
// DWM 圆角、SetWindowPos 置顶、WM_SETICON、GetDpiForWindow、窗口消息泵全在这条腿上；
// 那条腿在 UWP 上没有入口。所以本类是"同一个名字、真行为、小得多的成员面"，
// 不是空壳——每个成员都读真值、写平台、订真事件。
//
// 【成员账】官方 ReactorWindow 的 public 面现读是 44 条声明行、43 个不同名字
// （Mount 有两个重载，算两个名字）；判据见哨兵 WindowHostTests。本类声明 17 个名字，
// **剩下 27 条声明行 / 26 个名字一条都不声明**。未声明的按"缺哪块平台"分四组（按名字数）：
//   靠窗口句柄才做得到（14）：NativeWindow / AppWindow / TaskbarItem / Progress / Overlay /
//                             SetThumbnailToolbar / ClearThumbnailToolbar /
//                             SetPosition / SetAspectRatio / BeginDragMove / SetOpacity /
//                             SetNoActivate / SetIgnorePointerInput / CenterOnScreen
//   靠位置或 z 序读数（3）：   Position / PositionChanged / ZOrderChanged
//   UWP 结构上没有那个东西（7）：Hide / Show（无窗口显隐 API）、State / StateChanged
//                             （没有最小化/最大化态）、Closing（UWP 的 Closed 不可取消）、
//                             PersistedScope / SavePlacement（跨进程状态存储与位置存档，
//                             位置本身存不了）
//   另账（2）：               Mount（2 条声明行 = "给已存在的窗口换根"，UWP 这一层的根由
//                             ReactorHost 构造时接走，没有换根入口）、
//                             Key（多窗口注册表的键；只有一个窗口时它没有承载者）。
// 合计 14 + 3 + 7 + 2 = 26 个名字、27 条声明行，与"44 − 17"对上；哨兵逐条钉这个数。
// 注一：`AddClosingGuard` / `CloseIfUnlock` / `Displays` **都不是官方 ReactorWindow 的成员**
// （三条全仓 0 命中，2026-10-20 现读）。关闭守卫在官方那边是 internal
// `RegisterClosingGuard`（<c>ReactorWindow.cs:2442</c>），由钩子 `UseClosingGuard` 走；
// `UseDisplays` 那条钩子在官方 RenderContext 上，与本类无关，本库两族都另账。
// 注二：上一批的注释里把上面这几条错名当成"官方有而咱们没做"，那是抄旧结论没现读——
// 本文件与 §23 现在按官方源码逐字重核过。
//
// 另一处结构差：官方一个进程可以有 N 个窗口（ReactorApp.OpenWindow 造新的），
// UWP 面上第二窗口要 CoreWindow.CreateCurrentView()，而它已从投影里删除
// （同批现读，控制组命中）⇒ PrimaryWindow 恒指框架建的那一个。
// ============================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel.Core;
using Windows.Foundation;
using Windows.Graphics.Display;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor;

/// <summary>
/// UWP 上的宿主窗口：<see cref="Window.Current"/> 加它的
/// <see cref="CoreApplicationView"/> 与 <see cref="ApplicationView"/>。
/// </summary>
/// <remarks>
/// <para>与官方同名的类型相比，这里只兑现 <see cref="WindowSpec"/> 声明的那 8 个字段
/// 与"尺寸 / DPI / 可见 / 激活"这四类读数。官方其余成员一律不声明——
/// 声明了不做就是本仓库判据里的假旋钮（§21.3、§22.6）。</para>
/// <para>生命周期：由宿主在 <c>OnLaunched</c> 里 <see cref="AttachPrimary"/> 挂一次，
/// 挂上即订阅平台事件，<c>Window.Closed</c> 时自动 <see cref="Dispose"/>。</para>
/// </remarks>
public sealed class ReactorWindow : IDisposable
{
    private static int s_nextId;

    private readonly Window? _window;
    private readonly global::Reactor.Uwp.Hosting.ReactorHost _host;
    private readonly string _id;

    private WindowSpec _spec;
    private DisplayInformation? _display;
    private uint _dpi;
    private int _isVisibleFlag;
    private int _isActiveFlag;
    private bool _disposed;

    /// <summary>用规格与宿主构造。<b>不</b>公开：UWP 上的窗口由框架创建，只能由宿主挂载。</summary>
    /// <remarks>
    /// 【平台落点】官方这条是 <c>new Window()</c> + <c>AppWindow</c> + 抓句柄，
    /// 因为 WinUI 3 的窗口由框架自己造；UWP 的 <c>Window.Current</c> 在
    /// <c>OnLaunched</c> 之前就已经由平台建好，本类只做"包上去"这一件事。
    /// </remarks>
    internal ReactorWindow(WindowSpec spec, global::Reactor.Uwp.Hosting.ReactorHost host)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(host);
        spec.Validate();

        _id = $"win-{Interlocked.Increment(ref s_nextId)}";
        _spec = spec;
        _host = host;
        _host.OwningWindow = this;

        try { _window = Window.Current; }
        catch (Exception) { _window = null; }   // 非 UI 线程 / 无窗口：下面每条读数各自退让

        // 播种 DPI 与可见/激活态，都在订阅之前——官方同序（先快照再订，
        // 否则订阅与播种之间翻过去的那次变化永远看不见）。
        _dpi = QueryDpiForCurrentView();
        if (_window is { } window)
        {
            _isVisibleFlag = window.Visible ? 1 : 0;
            _isActiveFlag = CurrentActivationMode() == CoreWindowActivationMode.ActivatedInForeground ? 1 : 0;
        }

        WireEvents();

        // 建好之后一次性把可后设的那几条写下去（标题 / 最小尺寸 / 呈现方式 / 标题栏延伸）。
        // 启动期的初始宽高不在这里：那条走 PreferredLaunchViewSize，必须在 Activate 之前
        // 由 ReactorApp.ApplyWindowSpec 设（UWP 没有"造窗口时给尺寸"这一步）。
        try { ApplyChrome(_spec); }
        catch (Exception ex)
        {
            global::Reactor.Uwp.Hosting.ReactorLog.Warn(
                global::Reactor.Uwp.Hosting.ReactorLogChannel.Host,
                $"ReactorWindow.ApplyChrome 失败（窗口仍可用，spec 未生效）：{ex.Message}");
        }
    }

    // ── 读数（官方同名成员里 UWP 兑现得了的那四条）──────────────────

    /// <summary>本窗口实例的稳定标识（<c>win-N</c>），与官方同形状。</summary>
    public string Id => _id;

    /// <summary>当前生效的规格。官方用 <c>Volatile.Read</c>，这里同形。</summary>
    public WindowSpec Spec => Volatile.Read(ref _spec);

    /// <summary>本窗口的宿主。官方类型在 <c>Microsoft.UI.Reactor.Hosting</c>，
    /// 本库的同类型历史命名空间是 <c>Reactor.Uwp.Hosting</c>——类型同名、命名空间不同。</summary>
    public global::Reactor.Uwp.Hosting.ReactorHost Host => _host;

    /// <summary>
    /// 缩放 DPI（96 / 120 / 144 / 192…），不是面板物理密度。
    /// </summary>
    /// <remarks>
    /// 【平台落点】官方现读是 <c>NativeDpi.GetDpiForWindow(hwnd)</c>
    /// （<c>ReactorWindow.cs:556</c>），失败兜 <c>96</c>。UWP 没有句柄，
    /// 取 <c>DisplayInformation.LogicalDpi</c>——2026-10-20 真机实测同一台 150% 机器上
    /// <c>logicalDpi=144</c> 与注册表 <c>HKCU\Control Panel\Desktop!LogPixels</c> 同号，
    /// 而 <c>RawDpiY=158</c> 是面板物理密度、<b>不许</b>用在这里（§22.9 那轮现读纠正的正是这条）。
    /// UWP 一应用一视图，"逐窗口"与"逐显示器"在这一点上同一件事；跨屏拖动的语义差仍挂真机账。
    /// </remarks>
    public uint Dpi => Volatile.Read(ref _dpi);

    /// <summary>DIP 缩放系数（<c>Dpi / 96</c>）。</summary>
    public double DipScale => Dpi / 96.0;

    /// <summary>窗口当前是否可见（与官方同形状：自记标志 + 平台事件置位，<b>不是</b>随问随答的现读）。</summary>
    /// <remarks>
    /// 【平台落点·这一条是四条读数里最弱的一个，且本仓原先把官方那一侧写错了】
    /// 现读官方 <c>ReactorWindow.cs</c>：<c>IsVisible</c>（<c>:400-403</c>）读的也是
    /// <c>Volatile.Read(ref _isVisibleFlag)</c>，写它的只有五处——<c>WM_SHOWWINDOW</c>
    /// （<c>:1454/1457</c>）、激活回调无条件置 true（<c>:1773</c>）、<c>Activate</c>（<c>:2713</c>）、
    /// <c>Hide</c>（<c>:2727</c>）、<c>Show</c>（<c>:2741</c>）。
    /// <c>IsWindowVisible(hwnd)</c> 在官方 src 里 <b>0 命中</b>（本仓此前记成它，已纠正，见 §23.5）。
    /// 我们这边同形状、少两个写入者：<c>Activate()</c> 置 true + <c>Window.VisibilityChanged</c> 落值，
    /// <c>Show</c>/<c>Hide</c> 没有落点、不声明（§23.7）。
    /// <para>语义差因此换了位置但仍然存在——信号源不同。2026-10-20 07:23 那轮无人值守实测
    /// （取证面见 §23.5，本机 1920×1080 / 150%）：6 帧里 <c>isVisible</c> <b>全为 false</b>，
    /// 而同帧的对照读数——直接读平台 <c>Window.Current.Visible</c>——<b>也是 false</b>
    /// ⇒ 停住的原因不是"我们少订了一个事件"，换成每次现读也一样给 false。</para>
    /// <para>标志为什么从 true 翻回 false：本轮只有两个写入者，<c>Activate()</c> 已在
    /// <c>win_activated seq=1</c> 那步置过 true，之后翻回 false 的只能是
    /// <c>VisibilityChanged(false)</c>（到达时刻与进全屏那次 <c>SizeChanged</c> 同帧），
    /// 退出全屏之后再没有第二条事件。这条是<b>由写入者集合推出来的</b>——
    /// 可见性事件没有单独记行（<c>events</c> 只计 size/dpi/act/deact），不算现读到的事件计数。</para>
    /// <para>所以：<b>别把这条当"窗口在不在屏幕上"的判据用</b>。
    /// 官方那侧有两个会把标志拉回 true 的源（<c>WM_SHOWWINDOW</c> 与激活回调），我们只有
    /// <c>VisibilityChanged</c> 一个，它不回就没有第二条——这条差异是真实的，但"官方在同一步不会停"
    /// 是从那五处写入者推的，不是 Win32 侧实测。本机可靠的替代读数是
    /// <see cref="IsActive"/> 与尺寸读数。
    /// 连带教训记 §23.5：<b>"官方怎么做"必须现读</b>，不能从"这大概是 Win32 现读"推。</para>
    /// </remarks>
    public bool IsVisible
    {
        get => Volatile.Read(ref _isVisibleFlag) != 0;
        internal set => Volatile.Write(ref _isVisibleFlag, value ? 1 : 0);
    }

    /// <summary>窗口当前是否持有前台激活（读 <c>CoreWindow.ActivationMode</c>）。</summary>
    public bool IsActive
    {
        get => Volatile.Read(ref _isActiveFlag) != 0;
        internal set => Volatile.Write(ref _isActiveFlag, value ? 1 : 0);
    }

    // ── 事件（官方有的六条里，UWP 能真报的这五条）───────────────────

    /// <summary>窗口 DIP 尺寸变化。UWP 的 <c>Bounds</c> 本就是有效像素，不做换算。</summary>
    public event EventHandler<WindowDipSizeChangedEventArgs>? SizeChanged;

    /// <summary>缩放 DPI 变化，参数是新 DPI。</summary>
    public event EventHandler<uint>? DpiChanged;

    /// <summary>窗口取得激活。</summary>
    public event EventHandler? Activated;

    /// <summary>窗口失去激活。</summary>
    public event EventHandler? Deactivated;

    /// <summary>窗口关闭之后（宿主随即释放本实例的事件接线）。</summary>
    public event EventHandler? Closed;

    // ── 变更（官方同名方法里 UWP 兑现得了的那五条）───────────────────

    /// <summary>显示并聚焦本窗口。</summary>
    public void Activate()
    {
        if (_disposed) return;
        try
        {
            _window?.Activate();
            IsVisible = true;
        }
        catch (Exception ex)
        {
            LogSwallowed("ReactorWindow.Activate", ex);
        }
    }

    /// <summary>
    /// 关闭本窗口。<b>不可取消</b>：UWP 面上 <c>Window</c> 没有关闭前回调，
    /// 官方 <c>Closing</c>/<c>Cancel</c> 那半套因此不声明。
    /// </summary>
    public void Close()
    {
        if (_disposed) return;
        try { _window?.Close(); }
        catch (Exception ex) { LogSwallowed("ReactorWindow.Close", ex); }
    }

    /// <summary>
    /// 把窗口尺寸设为 <paramref name="width"/> × <paramref name="height"/>（DIP）。
    /// </summary>
    /// <remarks>
    /// 【平台落点】官方是 <c>AppWindow.Resize(DIP→物理)</c>，必成；UWP 是
    /// <c>ApplicationView.TryResizeView(有效像素)</c>，<b>会被拒</b>——真机实测
    /// 请求超出工作区的 1000×700 返回 <c>False</c>（§22.9）。
    /// 被拒时这里<b>不抛、不改状态</b>，只记诊断：抛出去是另一种谎（调用方以为改成了），
    /// 静默当成改成了更是谎。返回的 bool 与请求值一起进日志，真机一查就在。
    /// </remarks>
    public void SetSize(double width, double height)
    {
        if (_disposed) return;
        if (!(width > 0) || !(height > 0))
            throw new ArgumentOutOfRangeException(nameof(width), "Width and height must be positive.");

        try
        {
            var view = ApplicationView.GetForCurrentView();
            var accepted = view.TryResizeView(new Size(width, height));
            if (!accepted)
            {
                global::Reactor.Uwp.Hosting.ReactorLog.Warn(
                    global::Reactor.Uwp.Hosting.ReactorLogChannel.Host,
                    $"TryResizeView({width:0.#}×{height:0.#}) 被系统拒绝（工作区放不下或当前呈现方式不允许）");
            }
        }
        catch (Exception ex) { LogSwallowed("ReactorWindow.SetSize", ex); }
    }

    /// <summary>
    /// 与 <paramref name="next"/> 做记录相等判定，只把变了的那几条写下去。
    /// </summary>
    /// <remarks>形状照官方 <c>Update</c>：先 <c>ValidateThrowing()</c>（不变式每次都要成立），
    /// 再换 <c>_spec</c>，再按 <c>!Equals(prev, next)</c> 决定是否走 chrome。
    /// 官方在这一步之后还要重算宽高比与背景默认，两条都涉及未声明字段，所以没有对应分支。</remarks>
    public void Update(WindowSpec next)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (_disposed) throw new ObjectDisposedException(nameof(ReactorWindow));

        next.ValidateThrowing();

        var prev = _spec;
        Volatile.Write(ref _spec, next);
        if (Equals(prev, next)) return;

        try { ApplyChrome(next); }
        catch (Exception ex) { LogSwallowed("ReactorWindow.Update", ex); }
    }

    /// <summary>退订全部平台事件。由 <c>Window.Closed</c> 自动触发，也可显式调用；幂等。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnwireEvents();
    }

    // ── 内部：把已声明的字段落到平台 ────────────────────────────────

    private void ApplyChrome(WindowSpec spec)
    {
        var view = ApplicationViewSafe();

        if (view is { } av)
        {
            try { av.Title = spec.Title; }
            catch (Exception ex) { LogSwallowed("ReactorWindow.Title.set", ex); }

            // 最小尺寸：UWP 只有两轴一起给的 SetPreferredMinSize，
            // 未声明的那一轴给 0 = "回到系统默认最小值"（不是无约束，见 WindowSpec 注释）。
            try { av.SetPreferredMinSize(new Size(spec.MinWidth ?? 0d, spec.MinHeight ?? 0d)); }
            catch (Exception ex) { LogSwallowed("ReactorWindow.SetPreferredMinSize", ex); }
        }

        ApplyPresenter(spec.Presenter);
        ApplyContentExtension(spec.ExtendsContentIntoTitleBar);
    }

    /// <summary>
    /// 呈现方式：全屏走 <c>TryEnterFullScreenMode</c>（同步、可被拒），
    /// 紧凑悬浮走 <c>TryEnterViewModeAsync</c>（异步、要先问支持不支持），普通态把两者都退掉。
    /// </summary>
    private static void ApplyPresenter(PresenterKind presenter)
    {
        var view = ApplicationViewSafe();
        if (view is not { } av) return;

        try
        {
            switch (presenter)
            {
                case PresenterKind.FullScreen:
                    if (!av.IsFullScreenMode && !av.TryEnterFullScreenMode())
                    {
                        global::Reactor.Uwp.Hosting.ReactorLog.Warn(
                            global::Reactor.Uwp.Hosting.ReactorLogChannel.Host,
                            "TryEnterFullScreenMode() 返回 False：当前平台/视图不允许全屏。");
                    }
                    break;

                case PresenterKind.CompactOverlay:
                    if (av.ViewMode != ApplicationViewMode.CompactOverlay
                        && av.IsViewModeSupported(ApplicationViewMode.CompactOverlay))
                    {
                        // 官方那条是同步必成，UWP 这条是异步可被拒。这里发出请求后立刻返回，
                        // 结果进日志——把它 await 成同步就是在假装官方的形状。
                        _ = av.TryEnterViewModeAsync(ApplicationViewMode.CompactOverlay)
                            .AsTask()
                            .ContinueWith(t => global::Reactor.Uwp.Hosting.ReactorLog.Info(
                                global::Reactor.Uwp.Hosting.ReactorLogChannel.Host,
                                $"TryEnterViewModeAsync(CompactOverlay) → {(t.IsCompletedSuccessfully ? t.Result.ToString() : "faulted")}"),
                                System.Threading.CancellationToken.None,
                                TaskContinuationOptions.None,
                                TaskScheduler.Default);
                    }
                    break;

                default:
                    if (av.IsFullScreenMode) av.ExitFullScreenMode();
                    if (av.ViewMode == ApplicationViewMode.CompactOverlay)
                    {
                        _ = av.TryEnterViewModeAsync(ApplicationViewMode.Default);
                    }
                    break;
            }
        }
        catch (Exception ex) { LogSwallowed("ReactorWindow.Presenter.apply", ex); }
    }

    /// <summary>
    /// 内容延伸进标题栏：<c>null</c> 沿用宿主默认（延伸，为的是 Mica 铺满整窗），
    /// 显式 <c>false</c> 把系统标题栏还给系统、同时把宿主自己加的那段顶部内边距撤掉。
    /// </summary>
    private static void ApplyContentExtension(bool? extends)
        => global::Reactor.Uwp.Hosting.ReactorApplication.ApplyContentIntoTitleBar(extends);

    // ── 内部：平台事件接线 ─────────────────────────────────────────

    private void WireEvents()
    {
        if (_window is not { } window) return;

        window.SizeChanged += OnNativeSizeChanged;
        window.Activated += OnNativeActivated;
        window.VisibilityChanged += OnNativeVisibilityChanged;
        window.Closed += OnNativeClosed;

        try { _display = DisplayInformation.GetForCurrentView(); }
        catch (Exception) { _display = null; }

        if (_display is { } display) display.DpiChanged += OnNativeDpiChanged;
    }

    private void UnwireEvents()
    {
        if (_window is { } window)
        {
            window.SizeChanged -= OnNativeSizeChanged;
            window.Activated -= OnNativeActivated;
            window.VisibilityChanged -= OnNativeVisibilityChanged;
            window.Closed -= OnNativeClosed;
        }

        if (_display is { } display) display.DpiChanged -= OnNativeDpiChanged;
        _display = null;
    }

    private void OnNativeSizeChanged(object sender, Windows.UI.Core.WindowSizeChangedEventArgs args)
        // 注意这条的第二个参数类型在 Windows.UI.Core 下（属性叫 Size），
        // 不是 UIElement.SizeChanged 那条 Windows.UI.Xaml.SizeChangedEventArgs（叫 NewSize）。
        // 混了就是 CS0234 + CS0123，编译器抓过一次。
        => SizeChanged?.Invoke(this, new WindowDipSizeChangedEventArgs((args.Size.Width, args.Size.Height), args));

    private void OnNativeActivated(object sender, WindowActivatedEventArgs args)
    {
        var active = args.WindowActivationState != CoreWindowActivationState.Deactivated;
        IsActive = active;
        if (active) Activated?.Invoke(this, EventArgs.Empty);
        else Deactivated?.Invoke(this, EventArgs.Empty);
    }

    private void OnNativeVisibilityChanged(object sender, VisibilityChangedEventArgs args)
        => IsVisible = args.Visible;

    private void OnNativeClosed(object sender, CoreWindowEventArgs args)
    {
        Closed?.Invoke(this, EventArgs.Empty);
        Dispose();
    }

    private void OnNativeDpiChanged(DisplayInformation sender, object args)
    {
        var dpi = (uint)sender.LogicalDpi;
        Volatile.Write(ref _dpi, dpi == 0 ? 96 : dpi);
        DpiChanged?.Invoke(this, _dpi);
    }

    // ── 小工具 ─────────────────────────────────────────────────────

    /// <summary>
    /// 当前视图的缩放 DPI；取不到回 <c>96</c>。
    /// 官方同位置是 <c>GetDpiForWindow(hwnd)</c> 失败再退 <c>GetDpiForSystem()</c>，
    /// 两条兜底最后都是 96。P/Invoke 那条在打包应用里用不了（§22.3 现读）。
    /// </summary>
    internal static uint QueryDpiForCurrentView()
    {
        try
        {
            // 只认 LogicalDpi（缩放档）。别换回 RawDpiY —— 那是面板物理密度，
            // 名字还叫 DPI，值却和官方不在同一口径（真机 150%：144 vs 158）。
            var dpi = (uint)DisplayInformation.GetForCurrentView().LogicalDpi;
            return dpi == 0 ? 96 : dpi;
        }
        catch (Exception) { return 96; }
    }

    private static ApplicationView? ApplicationViewSafe()
    {
        try { return ApplicationView.GetForCurrentView(); }
        catch (Exception) { return null; }
    }

    /// <summary>当前前台激活态；取不到回 <c>Deactivated</c>（该枚举没有 <c>NotActivated</c>，编译器现读定过）。</summary>
    private static CoreWindowActivationMode CurrentActivationMode()
    {
        try { return CoreApplication.GetCurrentView().CoreWindow?.ActivationMode ?? CoreWindowActivationMode.Deactivated; }
        catch (Exception) { return CoreWindowActivationMode.Deactivated; }
    }

    private static void LogSwallowed(string site, Exception ex)
        => global::Reactor.Uwp.Hosting.ReactorLog.Warn(
            global::Reactor.Uwp.Hosting.ReactorLogChannel.Host, $"{site} 抛异常已吞：{ex.Message}");
}
