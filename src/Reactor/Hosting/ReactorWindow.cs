using System.Runtime.InteropServices;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Core.Diagnostics;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Hosting.Messaging;
using Microsoft.UI.Reactor.Hosting.Persistence;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor;

/// <summary>
/// Owns one OS top-level Window and one <see cref="ReactorHost"/>. Created via
/// <see cref="ReactorApp.OpenWindow(WindowSpec, Func{Component}, Action{ReactorHost})"/>.
/// (spec 036 §3.2 / §4.2)
/// </summary>
/// <remarks>
/// <para>Public mutators (<see cref="Activate"/>, <see cref="Hide"/>,
/// <see cref="Show"/>, <see cref="Close"/>, <see cref="Update"/>,
/// <see cref="SetSize"/>, <see cref="SetPosition"/>, <see cref="CenterOnScreen"/>,
/// <see cref="Mount(Component)"/>) must be called on the UI thread captured by
/// <see cref="ReactorApp.UIDispatcher"/>. Read-only properties
/// (<see cref="Spec"/>, <see cref="Dpi"/>, <see cref="Position"/>,
/// <see cref="State"/>, <see cref="IsVisible"/>, <see cref="IsActive"/>)
/// snapshot a <c>Volatile.Read</c> field and are safe from any thread.</para>
/// <para>Disposal is idempotent — a second <see cref="Close"/> or
/// <see cref="Dispose"/> is a no-op, not an exception.</para>
/// </remarks>
public sealed partial class ReactorWindow : IDisposable
{
    // Spec 044 §6.7 catch-shape conventions used throughout this file:
    //
    //   §6.7.2 WinUI API narrow catch:
    //     `catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))`
    //     for AppWindow / Window / Win32 calls that can throw the well-known
    //     proxy-disconnect / handle-gone HRESULTs during teardown, DPI flux,
    //     and presenter transitions. Anything outside that HR set propagates
    //     as a real bug.
    //
    //   §6.7.3 iteration sibling-independence:
    //     Broad `catch (Exception)` is kept ONLY where one slot/iteration
    //     failure must not block forward progress on its siblings (closing
    //     guards, owned-window cascade, effect-flush loops in RenderContext).
    //     Each such site has an inline comment naming the contract.
    //
    //   try / finally for cleanup ordering:
    //     User-callback invocations followed by framework cleanup use
    //     try { Handler?.Invoke(...); } finally { ... }. The user's exception
    //     propagates (the developer sees their bug); the framework cleanup
    //     still runs (no stale references in the limp-along case where the
    //     app catches via Application.UnhandledException).
    //
    //   Purely-advisory user callbacks (SizeChanged, StateChanged, Closing,
    //   Closed) have NO try/catch — a throwing handler propagates to the
    //   dispatcher. Swallowing those just hides the developer's bug.
    private static int s_nextId;

    // 已被 ReactorWindow 绑定的原生窗口 HWND 表。UWP 的 Window.Current 是 per-view 的：
    // 同一线程连续开窗只会拿到同一个 Window 对象，不拦的话第二个 ReactorWindow 会把
    // 同一个原生窗口再包一层（标题/关闭流水线/消息监视器全部双份互踩）。真第二窗口
    // 必须走 ReactorApp.OpenWindowAsync（CreateNewView + 新视图线程）。
    private static readonly global::System.Collections.Concurrent.ConcurrentDictionary<nint, byte> s_boundHwnds = new();

#pragma warning disable CS0649 // Assigned by test code via InternalsVisibleTo.
    internal static bool SuppressDragMoveTimerForTests;
#pragma warning restore CS0649
    internal static int BeginDragMovePostCountForTests;

    // 记录已上报一次的"UWP 不支持"操作，避免每次调用刷屏（见 BLOCKERS.md）。
    private static readonly global::System.Collections.Generic.HashSet<string> _uwpUnsupportedReported = new();
    private static void ReportUwpUnsupported(string op)
    {
        if (_uwpUnsupportedReported.Add(op))
            DiagnosticLog.Warning(LogCategory.Hosting, "ReactorWindow.UwpUnsupported",
                $"{op}: UWP 无 CoreWindow/ApplicationView 等价 API，已降级为 no-op（见 BLOCKERS.md）。");
    }

    private readonly string _id;
    private readonly Window _window;
    // UWP 移植：WinUI 3 AppWindow 在 UWP 不存在。UwpWindowOps 是标准
    // ApplicationView / CoreWindow / Xaml.Window API 的桥接层（只有位置与尺寸的
    // 读侧还用只读 Win32 调用）；无等价物的操作在其中降级为 no-op，保持既有
    // 调用点形状不变。
    private readonly UwpWindowOps _appWindow;
    // 暴露桥接层，供探针/调试入口直接驱动 UWP 等价 API（扩展标题栏、关闭等）。
    internal UwpWindowOps WindowOps => _appWindow;
    // UWP 桥接：窗口级标准 API 句柄。标题/尺寸/演示者改走它，不再碰 CoreWindow 子 HWND 的样式位。
    private readonly ApplicationView? _appView;
    private readonly ReactorHost _host;
    private readonly nint _hwnd;
    // 该窗口所属视图的 UI 队列（多视图下每个窗口一条）；跨视图调用要排回这条线程。
    private readonly Windows.System.DispatcherQueue? _viewQueue;
    private readonly WindowMessageMonitor _messageMonitor;
    private readonly EmbedHostWatchdog? _embedWatchdog;
    private readonly Core.WindowPersistedScope _persistedScope = new();
    // HICON loaded by TryApplyExeIconFallback. We hold it for the window's
    // lifetime and DestroyIcon in Dispose — Microsoft.UI.Win32Interop
    // .GetIconIdFromIcon is a thin Windows.Graphics.IconId factory and does
    // not transfer HICON ownership (per
    // learn.microsoft.com/.../Microsoft.UI.Win32Interop.GetIconIdFromIcon —
    // "the caller is responsible for the lifetime of the icon handle"). The
    // AppWindow already holds its own reference internally by the time
    // SetIcon returns, so destruction at window-close is safe and avoids
    // leaking one HICON per window.
    private nint _exeFallbackHIcon;

    // Set once the fallback has looked for an icon, whether or not it found one, so a
    // window with no icon source anywhere does not re-probe on every chrome update.
    private bool _exeFallbackAttempted;

    // True once Reactor has put an icon on this window (declared or fallback). Gates
    // ClearWindowIcon so Reactor only ever takes down an icon it applied itself.
    private bool _reactorAppliedIcon;

    /// <summary>
    /// Whether the last <c>ApplyChrome</c> saw <see cref="WindowSpec.Icon"/> actually
    /// reach the window, or fall through to the convention/PE fallback.
    /// <c>null</c> until chrome has been applied once.
    /// </summary>
    /// <remarks>
    /// Read by the <c>TitleBar</c> icon default so the two surfaces agree on which
    /// <em>source</em> won, not merely on which file a declaration names.
    /// <c>WindowIcon.Apply</c> is <c>TryResolvePath</c> plus a catch-wrapped
    /// <c>AppWindow.SetIcon</c>, so a declared file that exists but is not a loadable icon
    /// resolves fine and is then rejected — leaving the window on its fallback. Without
    /// this the title bar would keep projecting the rejected file and render nothing.
    /// <para>Tri-state on purpose. <c>null</c> means "no decision yet", under which the
    /// projection stays optimistic and honours the declaration, so a title bar that
    /// mounts before the first <c>ApplyChrome</c> behaves exactly as it did before this
    /// flag existed. <c>SyncTitleBarIcon</c> runs at the end of the same <c>ApplyChrome</c>
    /// that sets it, so the authoritative answer lands immediately afterwards.</para>
    /// </remarks>
    internal bool? DeclaredIconApplied { get; private set; }

    /// <summary>
    /// The <c>Assets\AppIcon.ico</c> the window's fallback probed but did <b>not</b> end
    /// up displaying, or <c>null</c> when there was no such file or the window adopted it.
    /// </summary>
    /// <remarks>
    /// Read by the <c>TitleBar</c> icon default for the same reason as
    /// <see cref="DeclaredIconApplied"/>: the asset existing is not evidence the window
    /// adopted it. Two things can go wrong after <c>File.Exists</c> succeeds —
    /// <c>LoadImageW</c> can refuse to decode the file, and the
    /// <c>GetIconIdFromIcon</c>/<c>SetIcon</c> boundary can throw — and in both cases the
    /// window ends up showing something else.
    /// <para>Recorded <b>pessimistically</b>: set as soon as a candidate file is found and
    /// cleared only after <c>SetIcon</c> has returned, so neither failure path can leave it
    /// claiming an adoption that did not happen. A PE icon adopted after the convention
    /// asset failed to load does not clear it either — the convention really was not
    /// adopted, and the title bar cannot project a PE resource.</para>
    /// <para>A <b>path</b> rather than a <c>bool</c>, deliberately. The title bar must act
    /// on this verdict only when it is a verdict about <em>the same file</em> the title bar
    /// resolved. The two probe roots are independent (the title bar's is redirectable for
    /// tests; this one is always <see cref="AppContext.BaseDirectory"/>, because
    /// redirecting the window's native icon load is not something a test should do), so a
    /// bare boolean could make the title bar blank itself over a file it never looked at.
    /// Comparing paths is not deriving the same fact twice — it is checking that two facts
    /// refer to the same object before combining them.</para>
    /// </remarks>
    internal string? UnloadableConventionIconPath { get; private set; }
    // Lazy-init shell wrappers — apps that never read these never instantiate
    // them, keeping the cold-start budget clean (spec 036 §0.7 / §11.7).
    private TaskbarProgress? _taskbarProgress;
    private TaskbarOverlay? _taskbarOverlay;
    private TaskbarItem? _taskbarItem;
    private Hosting.Shell.ThumbnailToolbarState? _thumbnailToolbar;
    private readonly Lock _shellLock = new();
    // Owned windows (this window's children). Copy-on-write so the cascade
    // path can iterate without holding a lock during user-supplied close
    // handlers / guards.
    private ReactorWindow[] _ownedWindows = global::System.Array.Empty<ReactorWindow>();
    private readonly Lock _ownedLock = new();
    private WindowSpec _spec;
    private uint _dpi = 96;
    private DipPositionSnapshot _position = new(0, 0);
    private int _stateValue; // backing storage for State (cast WindowState <-> int)
    private bool _disposed;
    // Issue #647 — latched the first time the native Window.Close() is requested
    // for this window, on any path (programmatic Close, the owner-close cascade,
    // or ReactorApp exit). A second native close on an already-closing/closed
    // window re-enters native teardown and faults with an ACCESS_VIOLATION
    // (0xC0000005), poisoning later windows in the same process. All native
    // closes route through CloseNativeWindowOnce so the underlying Window.Close()
    // happens at most once.
    private bool _nativeCloseRequested;
    private bool _userResized; // Phase 2: once true we no longer overwrite size on DPI events.
    private bool _firstDpiApplied;
    private bool _persistenceRestoreAttempted;
    private WindowCloseReason _closingReason = WindowCloseReason.UserClosed;
    // Issue #537 — the WinUI Windows.UI.Xaml.Controls.TitleBar control corrupts
    // the heap (STATUS_HEAP_CORRUPTION) during its teardown when the window's
    // ExtendsContentIntoTitleBar is false. The control is built for the
    // content-extended (custom title bar) mode and only releases its
    // caption-button / AppWindow interop cleanly in that mode. Reactor lets an
    // app keep ExtendsContentIntoTitleBar=false while still rendering a
    // TitleBar(...) element (Reactor then skips SetTitleBar), so the control can
    // reach the unsafe teardown on close. We record that such a control is
    // mounted and flip the window back into the content-extended mode just before
    // the native close (see PrepareTitleBarForClose) so the control tears down
    // via its safe path while the HWND/AppWindow are still alive.
    //
    // NOTE: _titleBarControlPresent is an "ever mounted" latch and is deliberately
    // never cleared — teardown safety wants the conservative answer, since a
    // control that was mounted at any point may still be mid-teardown. Anything
    // that needs "is one mounted right now" must use _titleBarControlMounted.
    private bool _titleBarControlPresent;
    private bool _titleBarTeardownPrepared;
    // Current mount state, cleared on TitleBar unmount. Drives the
    // ExtendsContentIntoTitleBar inference, which must be withdrawable: a window
    // that merely *used to* host a TitleBar should not stay content-extended
    // forever on a spec that leaves the flag unset. (issue #917)
    private bool _titleBarControlMounted;

    // Issue #917 — declarative caption height. The spec value wins; a mounted
    // TitleBar(...) element supplies the fallback. _appliedTitleBarHeight tracks
    // what Reactor last wrote so removing the declaration resets to Standard
    // instead of stranding the previous value.
    private WindowTitleBarHeight? _specTitleBarHeight;
    private WindowTitleBarHeight? _elementTitleBarHeight;
    private WindowTitleBarHeight? _appliedTitleBarHeight;
    // The height Reactor last actually wrote to the caption (Standard when the
    // declaration was removed, or when the window is not content-extended and
    // the write was skipped). The mounted TitleBar control is sized to *this*,
    // not to the declaration, so the two halves never disagree.
    private WindowTitleBarHeight? _effectiveTitleBarHeight;

    // Issue #1297 — declarative caption theme (AppWindow.TitleBar.PreferredTheme).
    // Same precedence as the height: the spec value wins, a mounted TitleBar(...)
    // element supplies the fallback. _appliedTitleBarTheme records what Reactor
    // last declared so removing the declaration falls back to the platform default
    // theme. (UWP 移植：原生基线捕获依赖 WinUI3 的 Microsoft.UI.Windowing.TitleBarTheme，
    // 在 UWP 不存在，故 _titleBarThemeBaseline 字段已移除，仅保留状态簿记。)
    private WindowTitleBarTheme? _specTitleBarTheme;
    // One entry per mounted TitleBar that declares a theme, in declaration order; the
    // most recent live one supplies the element fallback. Per-control, so unmounting
    // one declaring bar hands the caption to another that still declares, instead of
    // dropping every element declaration.
    private readonly List<(WeakReference<FrameworkElement> Control, WindowTitleBarTheme Theme)> _titleBarThemeDeclarations = new();
    private WindowTitleBarTheme? _appliedTitleBarTheme;
    // False until MountAndActivate: the ctor's ApplyChrome runs before the app's
    // `configure:` callback, and writing (or capturing the baseline) then would let
    // that callback silently overwrite a declared theme and be lost on withdrawal.
    private bool _titleBarThemeReady;
    private WeakReference<FrameworkElement>? _titleBarControl;

    /// <summary>
    /// Every mounted WinUI <c>TitleBar</c> in this window's content, for the inherited-icon
    /// push. A list rather than a single reference: multiple title bars in one window are a
    /// supported shape — <c>samples/ReactorGallery</c> mounts the shell's own bar plus
    /// three previews on its TitleBar page — and holding only the most recent one would
    /// leave every other bar showing a stale icon after a <see cref="WindowSpec.Icon"/>
    /// change.
    /// </summary>
    /// <remarks>
    /// <b>Strong</b> references, removed at explicit unmount. A <c>WeakReference</c> here
    /// would track the managed RCW rather than the native control: the wrapper can be
    /// collected while XAML still owns the element, after which the entry is pruned and the
    /// visible title bar silently stops following the window icon. Holding the wrapper also
    /// keeps the <c>TitleBarIconDefault</c> record — which is keyed on it — reachable and
    /// consistent, so the push and the record can never end up on different wrappers for
    /// one native element. That duplicate-RCW hazard is documented in
    /// <c>Reconciler.cs</c>'s <c>ReactorAttached.StateProperty</c> notes, where it caused a
    /// real event-subscription bug.
    /// <para>Released on unmount by <see cref="ClearTitleBarControl"/>, and unconditionally
    /// in <see cref="Dispose"/> — the close path does not unmount the root tree, so
    /// without that a retained closed window would keep every wrapper alive.</para>
    /// </remarks>
    private readonly List<Windows.UI.Xaml.Controls.TitleBar> _titleBarIconControls = new();

    /// <summary>Test hook: how many mounted title bars this window is holding.</summary>
    internal int TitleBarIconControlCountForTests => _titleBarIconControls.Count;
    private bool _titleBarControlExplicitHeight;
    private bool _titleBarControlHeightOwned;
    private RECT _lastSizingRect;
    private readonly Lock _aspectRatioOverrideLock = new();
    private AspectRatioOverride[] _aspectRatioOverrides = global::System.Array.Empty<AspectRatioOverride>();
    private int _nextAspectRatioOverrideId;
    private UIElement? _backgroundDragRoot;
    internal UIElement? BackgroundDragRootForTests => _backgroundDragRoot;
    private PointerEventHandler? _backgroundDragHandler;
    private FrameworkElement? _sizeToContentRoot;
    private SizeChangedEventHandler? _sizeToContentSizeChangedHandler;
    private EventHandler<object>? _sizeToContentLayoutUpdatedHandler;
    private bool _sizeToContentApplying;
    // Edge-trigger for the "ignored while maximized" warning. ApplySizeToContent
    // runs off LayoutUpdated, i.e. every layout pass, so this tracks whether the
    // warning has already been emitted for the current maximized spell.
    private bool _sizeToContentMaximizedWarned;
    // Edge-trigger for WindowSpec's no-drag-affordance warning. Update validates
    // ahead of its own equality check, so without this an app holding that
    // configuration would emit one warning per spec change, indefinitely.
    private bool _warnedNoDragAffordance;
    internal int SizeToContentApplyCountForTests;

    /// <summary>Stable id, e.g. <c>"win-3"</c>. Allocated monotonically per process.</summary>
    public string Id => _id;

    /// <summary>Optional stable identity (from <see cref="WindowSpec.Key"/>).</summary>
    public WindowKey? Key => Volatile.Read(ref _spec).Key;

    /// <summary>The underlying WinUI <see cref="Windows.UI.Xaml.Window"/>.</summary>
    public Window NativeWindow => _window;

    private global::Windows.ApplicationModel.Core.CoreApplicationViewTitleBar? _coreTitleBar;
    // 框架是否已经往 ApplicationViewTitleBar 写过颜色。只用于「声明撤回时按官方
    // API 还原」：无声明且框架从未写过时不插手，保留应用自己设的颜色所有权。
    // 不再缓存 baseline —— UWP 的颜色还原没有"读回旧值再写回"的 API，官方语义是
    // 把每个颜色属性置 null（见 ResetTitleBarColors 注释）。
    private bool _titleBarColorsOwnedByReactor;
    // 应用显式调过 TitleBarColors setter 后，主题推导不再覆盖应用的选择。
    private bool _titleBarColorsExplicit;
    // CoreApplicationViewTitleBar 的两个事件（LayoutMetricsChanged /
    // IsVisibleChanged）是否已挂上，Dispose 时按需退订。
    private bool _titleBarMetricsSubscribed;
    // ApplicationView.Consolidated 订阅标记。UWP 里"用户点 X / Alt+F4"的关闭信号是
    // 这个事件（视图从 shell 隐藏），不是 Window.Closed —— 后者只在 Window 实例真的
    // 销毁时触发；典型 UWP 主视图点 X 只是 consolidate，Window 实例一直活着。
    private bool _appViewConsolidatedSubscribed;
    // 关闭链幂等：Consolidated 与 Window.Closed 可能双双到达（或平台拒绝关闭后我们
    // 主动补链），用户的 Closing / Closed 处理器都只能跑一次。
    private bool _closeChainStarted;

    /// <summary>
    /// 当前视图的 <c>CoreApplicationViewTitleBar</c>。UWP 里这个类型没有
    /// <c>GetForCurrentView</c>（winmd 实证），唯一入口是
    /// <c>CoreApplication.GetCurrentView().TitleBar</c>；非打包/设计时环境取不到时
    /// 返回 null，所有桥接点按 no-op 降级。
    /// </summary>
    private global::Windows.ApplicationModel.Core.CoreApplicationViewTitleBar? CoreTitleBar
    {
        get
        {
            if (_coreTitleBar is not null) return _coreTitleBar;
            try
            {
                _coreTitleBar = global::Windows.ApplicationModel.Core
                    .CoreApplication.GetCurrentView().TitleBar;
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.CoreTitleBar", ex);
                return null;
            }
            return _coreTitleBar;
        }
    }

    /// <summary>
    /// UWP 移植：Window.ExtendsContentIntoTitleBar（WinUI 专属）对应
    /// CoreApplicationViewTitleBar.ExtendViewIntoTitleBar（仅当前主视图可用，
    /// 非打包/设计时环境取不到时恒 false）。
    /// </summary>
    /// <remarks>
    /// 对外只读（WinUI 3 <c>AppWindow.TitleBar.ExtendsContentIntoTitleBar</c> 的读侧）；
    /// 写入统一走 <see cref="SetExtendViewIntoTitleBar"/>，它会同步写回
    /// <see cref="Spec"/>，避免命令式设置被后续 <c>Update</c> 重放覆盖。
    /// setter 保持私有，内部路径（ApplyChrome / #537 关闭前翻转）仍可直接写。
    /// </remarks>
    public bool ExtendsContentIntoTitleBar
    {
        get
        {
            try { return CoreTitleBar?.ExtendViewIntoTitleBar ?? false; }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ExtendsContentIntoTitleBar.get", ex);
                return false;
            }
        }
        private set
        {
            try
            {
                // 无变化短路：ApplyChrome 对任何 spec 变化都会重放一次扩展态，而
                // ExtendViewIntoTitleBar 的写入会让平台重建标题栏布局（系统覆盖层
                // 显隐 + LayoutMetricsChanged），即使值没变也可能抖一帧。读侧是
                // 纯 WinRT get，用它挡掉无谓写入。
                if (CoreTitleBar is { } ctb && ctb.ExtendViewIntoTitleBar != value)
                    ctb.ExtendViewIntoTitleBar = value;
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ExtendsContentIntoTitleBar.set", ex);
            }
        }
    }

    internal WindowMessageMonitor MessageMonitor => _messageMonitor;

    internal nint Hwnd => _hwnd;

    /// <summary>
    /// The type name <c>ReactorEventSource.WindowOpened</c> reported for this window, so the
    /// matching <c>WindowClosed</c> names it the same way; <c>null</c> until the open is
    /// reported and again once the close is.
    /// </summary>
    internal string? DiagnosticWindowType { get; set; }

    // True once teardown has started. The host is disposed first on a native close (its
    // Window.Closed handler runs before this window's), and this window first on a direct
    // Dispose(); component cleanups run during either, so both flags are needed.
    internal bool IsClosingOrDisposed => _disposed || _host.IsDisposed;

    /// <summary>
    /// When <c>true</c>, this window is an auxiliary surface (e.g. a docking
    /// tear-off floating window) that must never be elected the application's
    /// <see cref="ReactorApp.PrimaryWindow"/> and so never drives the
    /// <see cref="ShutdownPolicy.OnPrimaryWindowClosed"/> shutdown when it
    /// closes. Set once at open time. (issue #647)
    /// </summary>
    internal bool ExcludeFromShutdownPolicy { get; set; }

    /// <summary>The <see cref="ReactorHost"/> driving this window's render loop.</summary>
    public ReactorHost Host => _host;

    /// <summary>
    /// Per-window persisted-state scope. Bounded by this window's lifetime —
    /// disposed when the window closes. Used by
    /// <see cref="RenderContext.UsePersisted{T}(string, T, PersistedScope)"/>
    /// when <see cref="PersistedScope.Window"/> is requested. (spec 036 §3.4 /
    /// §4.4)
    /// </summary>
    public Core.WindowPersistedScope PersistedScope => _persistedScope;

    /// <summary>Last applied <see cref="WindowSpec"/> snapshot.</summary>
    public WindowSpec Spec => Volatile.Read(ref _spec);

    /// <summary>Grouped taskbar features for this window. Lazily allocated.</summary>
    public TaskbarItem TaskbarItem
    {
        get
        {
            var existing = Volatile.Read(ref _taskbarItem);
            if (existing is not null) return existing;
            lock (_shellLock)
            {
                if (_taskbarItem is not null) return _taskbarItem;
                _taskbarItem = new TaskbarItem(this, _hwnd);
                return _taskbarItem;
            }
        }
    }

    /// <summary>
    /// Taskbar progress indicator for this window. Lazily allocated on first
    /// read; apps that never touch it pay no shell-COM init cost. Shortcut kept
    /// for compatibility; equivalent to <c>TaskbarItem.Progress</c>.
    /// (spec 036 §11.1)
    /// </summary>
    public TaskbarProgress Progress
    {
        get
        {
            var existing = Volatile.Read(ref _taskbarProgress);
            if (existing is not null) return existing;
            lock (_shellLock)
            {
                if (_taskbarProgress is not null) return _taskbarProgress;
                _taskbarProgress = new TaskbarProgress(_hwnd, () => _disposed);
                return _taskbarProgress;
            }
        }
    }

    /// <summary>
    /// Taskbar overlay icon ("badge"). Lazily allocated. Shortcut kept for
    /// compatibility; equivalent to <c>TaskbarItem.Overlay</c>. (spec 036 §11.2)
    /// </summary>
    public TaskbarOverlay Overlay
    {
        get
        {
            var existing = Volatile.Read(ref _taskbarOverlay);
            if (existing is not null) return existing;
            lock (_shellLock)
            {
                if (_taskbarOverlay is not null) return _taskbarOverlay;
                _taskbarOverlay = new TaskbarOverlay(_hwnd, () => _disposed);
                return _taskbarOverlay;
            }
        }
    }

    /// <summary>Per-window DPI in raw units (96, 120, 144, 192, ...). Phase 2 makes this observable.</summary>
    public uint Dpi
    {
        get => Volatile.Read(ref _dpi);
        internal set => Volatile.Write(ref _dpi, value);
    }

    /// <summary>DIP scale factor (Dpi / 96). 1.0 at 100%, 1.5 at 150%, 2.0 at 200%.</summary>
    public double DipScale => Dpi / 96.0;

    /// <summary>DIP top-left position of the window, rounded to the nearest DIP.</summary>
    public (double X, double Y) Position
    {
        get
        {
            var snapshot = Volatile.Read(ref _position);
            return (snapshot.X, snapshot.Y);
        }
    }

    /// <summary>Coarse window state.</summary>
    public WindowState State
    {
        get => (WindowState)Volatile.Read(ref _stateValue);
        internal set => Volatile.Write(ref _stateValue, (int)value);
    }

    /// <summary>Whether the window is currently shown (post <see cref="Activate"/> / pre <see cref="Hide"/>).</summary>
    public bool IsVisible
    {
        get => Volatile.Read(ref _isVisibleFlag) != 0;
        internal set => Volatile.Write(ref _isVisibleFlag, value ? 1 : 0);
    }
    private int _isVisibleFlag;

    /// <summary>Whether the window currently holds activation.</summary>
    public bool IsActive
    {
        get => Volatile.Read(ref _isActiveFlag) != 0;
        internal set => Volatile.Write(ref _isActiveFlag, value ? 1 : 0);
    }
    private int _isActiveFlag;

    private sealed record DipPositionSnapshot(double X, double Y);

    // ── events ─────────────────────────────────────────────────────────
    // Phase 1 wires Activated / Deactivated / Closed; Phases 2-3 add the rest.
#pragma warning disable CS0067 // event declared in Phase 1 surface; raisers land in Phases 2-3.

    /// <summary>Fires on the UI thread when the window's DIP size changes. (Phase 3)</summary>
    public event EventHandler<WindowDipSizeChangedEventArgs>? SizeChanged;

    /// <summary>Fires on the UI thread when per-window DPI changes. (Phase 2)</summary>
    public event EventHandler<uint>? DpiChanged;

    /// <summary>Fires on the UI thread when <see cref="State"/> changes. (Phase 3)</summary>
    public event EventHandler<WindowState>? StateChanged;

    /// <summary>
    /// Fires on the UI thread before the window closes. Set
    /// <see cref="WindowClosingEventArgs.Cancel"/> to abort. Synchronous —
    /// see <c>UseClosingGuard</c> for the async pattern. (Phase 3)
    /// </summary>
    public event EventHandler<WindowClosingEventArgs>? Closing;

#pragma warning restore CS0067

    /// <summary>Fires on the UI thread when the window gains activation.</summary>
    public event EventHandler? Activated;

    /// <summary>Fires on the UI thread when the window loses activation.</summary>
    public event EventHandler? Deactivated;

    /// <summary>Fires on the UI thread after the window closes and the host disposes.</summary>
    public event EventHandler? Closed;

    /// <summary>Fires on the UI thread when the window's DIP top-left position changes.</summary>
    public event EventHandler<WindowDipPositionChangedEventArgs>? PositionChanged;

    /// <summary>
    /// Fires on the UI thread when Win32 reports a z-order transition. <see cref="WindowZOrderChangedEventArgs.IsCovered"/>
    /// is a covered hint based on HWND insertion order, not a pixel-accurate occlusion guarantee.
    /// </summary>
    public event EventHandler<WindowZOrderChangedEventArgs>? ZOrderChanged;

    /// <summary>
    /// UWP 桥接：当前视图标题栏布局度量变化时触发（<c>CoreApplicationViewTitleBar.LayoutMetricsChanged</c>，
    /// 最常见触发是窗口移到不同 DPI 的显示器）。参数里同时带上窗口几何，
    /// 订阅者可据此重新计算自定义拖拽区该避开的系统 inset。
    /// 这是 WinUI 3 <c>AppWindowTitleBar</c> 的 LeftInset/RightInset/Height 的 UWP 等价通知。
    /// </summary>
    public event EventHandler<WindowTitleBarMetrics>? TitleBarLayoutMetricsChanged;

    /// <summary>
    /// UWP 桥接：<c>CoreApplicationViewTitleBar.IsVisibleChanged</c>。系统标题栏本身
    /// 的显隐变化时转发，参数取 <c>CoreApplicationViewTitleBar.IsVisible</c> 的真值。
    /// 官方《Title bar customization》Full customization 示例明确订阅此事件（例如
    /// 全屏模式下系统标题栏被唤出时），用于让自定义标题栏重排。
    /// 注意与 <see cref="VisibilityChanged"/> 区分：那个是**窗口**的可见性，
    /// 这个是**标题栏**的可见性，两者不是一回事。
    /// </summary>
    public event EventHandler<bool>? TitleBarVisibilityChanged;

    /// <summary>
    /// UWP 桥接：<c>ApplicationView.VisibleBoundsChanged</c>。系统 UI（状态栏/应用栏）
    /// 显隐导致可见区变化时转发，参数带当前几何快照。WinUI 3 侧对应
    /// <c>AppWindow.Changed</c> 里的几何变更通知。
    /// </summary>
    public event EventHandler<WindowTitleBarMetrics>? VisibleBoundsChanged;

    /// <summary>
    /// UWP 桥接：<c>Windows.UI.Xaml.Window.VisibilityChanged</c>。参数是平台给出的
    /// 可见性真值。注意：框架的 <see cref="IsVisible"/> 仍由 Activate/Hide/Show 与
    /// 窗口消息驱动（UWP 的 Hide/Show 是 no-op），这里提供的是平台权威信号，
    /// 不覆写框架簿记，避免把"请求隐藏"和"平台真的隐藏了"混为一谈。
    /// </summary>
    public event EventHandler<bool>? VisibilityChanged;

    // 构造期订阅标记，Dispose 时按标记退订（WinRT 事件源会强引用订阅者）。
    private bool _appViewVisibleBoundsSubscribed;
    private bool _windowVisibilitySubscribed;

    // ── construction ──────────────────────────────────────────────────

    /// <summary>
    /// Construct from a spec. Phase 1 — chrome / host are set up here; the
    /// caller invokes <see cref="MountAndActivate"/> after any pre-mount
    /// configuration (the legacy <c>Run&lt;TRoot&gt;.configure</c> hook).
    /// </summary>
    internal ReactorWindow(WindowSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        spec.Validate();
        // Validate() warned if the spec needs it; record that so Update doesn't
        // repeat it for the same unchanged condition.
        _warnedNoDragAffordance = spec.HasNoDragAffordance;

        _id = $"win-{Interlocked.Increment(ref s_nextId)}";
        _spec = spec;

        // UWP 移植：UWP Window 无公开构造（仅 Activate/Close/SetTitleBar），窗口对象只能
        // 取自「当前线程所属视图」的 Window.Current —— 它是 per-view（每视图一个 ASTA），
        // 不是 per-process。因此问题不在平台只允许一个窗口，而在本线程只有一个：
        // 同一线程连续 OpenWindow 两次会拿到同一个 Window 对象。真正的第二个窗口要先
        // CoreApplication.CreateNewView，再在该视图的 Dispatcher 上建 ReactorWindow
        // （该桥已接：ReactorApp.OpenWindowAsync）。同一 HWND 第二次绑定在此拦下。
        _window = Window.Current
            ?? throw new InvalidOperationException(
                "ReactorWindow 需要带 Window.Current 的 XAML 视图线程；新视图请在该视图的 Dispatcher 上创建。");
        // UWP 没有 IWindowNative：HWND 只能从 CoreWindow 的 ICoreWindowInterop 取，
        // 见 UwpWindowInterop 的注释（WinUI 3 的 WindowNative 在这里必抛 InvalidCastException）。
        _hwnd = UwpWindowInterop.GetHwnd(_window);
        // UWP 桥接：捕获本视图 ApplicationView，标题/尺寸/演示者改走它而非 CoreWindow 子 HWND 的样式位。
        try { _appView = ApplicationView.GetForCurrentView(); }
        catch (Exception ex)
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ApplicationView", ex);
            _appView = null;
        }
        if (!s_boundHwnds.TryAdd(_hwnd, 0))
        {
            throw new InvalidOperationException(
                $"同一线程的 Window.Current 已被 ReactorWindow 绑定（hwnd=0x{_hwnd:X}）。" +
                "同步 OpenWindow 在同一视图上只能得到同一个原生窗口；" +
                "真第二窗口请用 ReactorApp.OpenWindowAsync（CreateNewView + 新视图线程）。");
        }
        // 该窗口所属视图的 DispatcherQueue：跨视图调用（Close / 后续窗口操作）要先排回
        // 这条线程。多视图下每个窗口一条，主视图那条即 ReactorApp.UIDispatcher。
        _viewQueue = Windows.System.DispatcherQueue.GetForCurrentThread();
        // UWP 移植：WinUI3 AppWindow → UWP 标准 API 桥接层（见 UwpWindowOps）。
        _appWindow = new UwpWindowOps(this, _hwnd, _appView);
        // UWP Window 无 Title 属性：标题走 ApplicationView.Title（不再用 Win32 SetWindowText 改子 HWND）。
        // 显示名由系统自动追加，见 ResolveUwpViewTitle。
        if (_appView is { } av && ResolveUwpViewTitle(spec.Title) is { } initialTitle)
            av.Title = initialTitle;

        if (spec.Embed is { } embed)
        {
            VerifyEmbedDpiAwareness(embed.Style);
            ApplyEmbedInitialStyles(embed.Style);
            _embedWatchdog = new EmbedHostWatchdog();
            _embedWatchdog.Start(embed.HostPid, () =>
            {
                try { NativeShell.SetParent(_hwnd, 0); } catch { }
                Environment.Exit(0);
            });
        }

        // Snapshot initial per-window DPI before applying spec sizing so the
        // DIP -> physical conversion is correct on the first Resize call.
        _dpi = QueryDpiForWindow(_hwnd);

        ApplyChrome(spec, isInitial: true);

        _host = new ReactorHost(_window);
        _host.OwningWindow = this;
        // Seed the window-level backdrop default so the first render sees it
        // even if the root tree doesn't carry a BackdropChoice modifier.
        // (spec 036 §3.3)
        _host.BackdropApplier.SetWindowDefault(spec.Backdrop);
        // UWP 移植：Window.Content 只允许一个所有者。这里在首次 render 之前把窗口根
        // 固定成「ContentControl(Mica 宿主) → Border(内容槽)」，并把 Border 交给
        // ReactorHost.ContentTarget；此后每帧只写 Border.Child，材质切换只改属性。
        // 避免 ReactorHost 每帧重写 Window.Content 与 Mica 宿主互抢（点击丢内容树）。
        _host.BackdropApplier.InstallStableRoot(b => _host.ContentTarget = b);
        // Issue #1291 — seed the per-host error handler before the first render.
        _host.RenderErrorHandler = spec.RenderErrorHandler;

        // Subscribe before Activate() so WM_SHOWWINDOW / WM_DPICHANGED routed
        // during the first paint reach our handlers. The monitor is per-window
        // and disposed in our Dispose().
        _messageMonitor = new WindowMessageMonitor(_hwnd);
        _messageMonitor.MessageReceived += OnWindowMessage;

        _window.Activated += OnNativeActivated;
        _window.SizeChanged += OnNativeSizeChanged;
        // UWP 移植：WinUI 3 的 AppWindow.Changed / AppWindow.Closing 在 UWP 不存在，
        // 但平台仍有对应的分散信号 —— Window.VisibilityChanged / Window.Activated /
        // Window.SizeChanged、ApplicationView.VisibleBoundsChanged / Consolidated，
        // 下面逐个订阅并转发；位置/状态变化另由 WM_WINDOWPOSCHANGED 驱动
        // （见 OnWindowPosChanged）。
        // 用户点 X 的关闭信号来自 ApplicationView.Consolidated（"用户执行关闭手势"
        // 或从最近使用列表移除时触发），不是 Window.Closed：主视图点 X 只是被平台
        // 隐藏(consolidate)，Window 实例并未销毁，Window.Closed 不会为此触发。
        _window.Closed += OnNativeClosed;
        try
        {
            if (_appView is { } viewForClose)
            {
                viewForClose.Consolidated += OnAppViewConsolidated;
                _appViewConsolidatedSubscribed = true;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ApplicationView.Consolidated.subscribe", ex);
        }

        // UWP 桥接：把 CoreApplicationViewTitleBar.LayoutMetricsChanged 转出来，
        // 供自定义标题栏按系统 inset 调整拖拽区（WinUI 3 里对应 AppWindowTitleBar
        // 的 LeftInset/RightInset/Height）。构造期订阅（UI 线程、窗口仍存活），Dispose 退订。
        try
        {
            if (CoreTitleBar is { } ctb)
            {
                ctb.LayoutMetricsChanged += OnTitleBarLayoutMetricsChanged;
                // 官方《Title bar customization》Full customization 示例明确订阅：
                // 全屏等场景下系统标题栏被唤出/隐藏时 IsVisible 会变，自定义标题栏
                // 需据此重排。此前全仓零引用，是上一轮窗口 API 盘点的漏网项。
                ctb.IsVisibleChanged += OnTitleBarVisibilityChanged;
                _titleBarMetricsSubscribed = true;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.LayoutMetricsChanged.subscribe", ex);
        }

        // UWP 桥接：VisibleBoundsChanged（系统 UI 显隐改变可见区）与
        // Window.VisibilityChanged（平台可见性真值）。两者都是构造期订阅、
        // Dispose 退订，否则 WinRT 事件源会一直强引用已释放的 ReactorWindow。
        try
        {
            if (_appView is { } viewForBounds)
            {
                viewForBounds.VisibleBoundsChanged += OnAppViewVisibleBoundsChanged;
                _appViewVisibleBoundsSubscribed = true;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ApplicationView.VisibleBoundsChanged.subscribe", ex);
        }
        try
        {
            _window.VisibilityChanged += OnNativeVisibilityChanged;
            _windowVisibilitySubscribed = true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Window.VisibilityChanged.subscribe", ex);
        }

        // Snapshot initial state and position from the realized presenter.
        _stateValue = (int)ResolveCurrentState();
        TryUpdatePositionCache(raiseEvent: false);
        _lastSizingRect = GetCurrentWindowRect();
    }

    private WindowState ResolveCurrentState()
    {
        if (NativeShell.IsIconic(_hwnd)) return Microsoft.UI.Reactor.WindowState.Minimized;
        if (NativeShell.IsZoomed(_hwnd)) return Microsoft.UI.Reactor.WindowState.Maximized;

        // UWP 移植：AppWindow Presenter（FullScreen/CompactOverlay）在 UWP 不存在，
        // 这两种状态在 UWP 永不出现，统一归 Normal。
        return Microsoft.UI.Reactor.WindowState.Normal;
    }

    private static uint QueryDpiForWindow(nint hwnd)
    {
        // P/Invoke on nint cannot throw at the marshal layer; both
        // GetDpiForWindow and GetDpiForSystem signal failure via a 0
        // return value, handled inline. No try/catch needed.
        uint dpi = NativeDpi.GetDpiForWindow(hwnd);
        if (dpi == 0)
            dpi = NativeDpi.GetDpiForSystemFallback();
        return dpi == 0 ? 96 : dpi;
    }

    private bool TryUpdatePositionCache(bool raiseEvent)
    {
        try
        {
            var pos = _appWindow.Position;
            uint dpi = QueryDpiForWindow(_hwnd);
            double scale = dpi / 96.0;
            var next = new DipPositionSnapshot(
                RoundDip(pos.X / scale),
                RoundDip(pos.Y / scale));
            var prev = Volatile.Read(ref _position);
            // RoundDip produces integer-valued doubles, so == would be safe in
            // practice — but use an epsilon comparison for defense-in-depth
            // (and to satisfy CodeQL's floating-point-equality rule).
            const double positionEpsilonDip = 1e-6;
            if (Math.Abs(prev.X - next.X) < positionEpsilonDip
                && Math.Abs(prev.Y - next.Y) < positionEpsilonDip) return false;

            Volatile.Write(ref _position, next);
            if (raiseEvent)
                PositionChanged?.Invoke(this, new WindowDipPositionChangedEventArgs((next.X, next.Y)));
            return true;
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Position.snapshot", ex);
            return false;
        }
    }

    private static double RoundDip(double value)
        => Math.Round(value, 0, MidpointRounding.AwayFromZero);

    private static class NativeDpi
    {
        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(nint hwnd);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForSystem();

        public static uint GetDpiForSystemFallback() => GetDpiForSystem();
    }

    /// <summary>
    /// Mount the supplied root and (optionally) activate the window. Pass
    /// exactly one of <paramref name="rootFactory"/> / <paramref name="renderFunc"/>.
    /// </summary>
    internal void MountAndActivate(
        Func<Component>? rootFactory,
        Func<RenderContext, Element>? renderFunc,
        Core.SourceLocation? mountSite = null)
    {
        if ((rootFactory is null) == (renderFunc is null))
            throw new ArgumentException(
                "Exactly one of rootFactory / renderFunc must be supplied.", nameof(rootFactory));

        // The configure: callback has run by now, so the caption holds whatever the
        // app set there; take ownership of a declared spec theme on top of it.
        _titleBarThemeReady = true;
        ApplyTitleBarTheme();

        if (rootFactory is not null)
            _host.Mount(rootFactory(), mountSite);
        else
            _host.Mount(renderFunc!, mountSite);

        if (_spec.ActivateOnOpen && !_disposed && (_spec.Embed is null || _spec.Embed.InitialVisibility))
            _window.Activate();
    }

    /// <summary>
    /// UWP 的 <c>ApplicationView.Title</c> 是「视图/文档标题」，不是完整窗口标题：
    /// ApplicationFrameHost 会把窗口文本拼成
    /// <c>&lt;ApplicationView.Title&gt; - &lt;清单 uap:VisualElements DisplayName&gt;</c>。
    /// 官方 UWP 模板从不写这个属性（保持默认空），所以系统只显示一次应用名
    /// （实测 <c>UWP 模板</c>）；若把应用显示名当作窗口标题写进去，就变成
    /// <c>UWP 模板 - UWP 模板</c>。
    /// </summary>
    /// <remarks>
    /// 这里只规范化「写进 ApplicationView.Title 的值」，不改 <c>WindowSpec.Title</c>：
    /// spec 仍是调用方声明的完整标题，devtools / WindowSpec 自检 / SetTitle 的语义不变。
    /// 返回 null 表示保持平台默认，调用方不要写这个属性。
    /// </remarks>
    private static string? ResolveUwpViewTitle(string? title)
    {
        if (string.IsNullOrEmpty(title)) return null;
        string displayName;
        try { displayName = global::Windows.ApplicationModel.Package.Current.DisplayName ?? string.Empty; }
        catch { displayName = string.Empty; }
        if (string.Equals(title, displayName, StringComparison.Ordinal)) return null;
        // 框架默认占位标题：应用没有声明标题时也不该出现在系统窗口文本里。
        if (string.Equals(title, "Reactor App", StringComparison.Ordinal)) return null;
        return title;
    }

    private void ApplyChrome(WindowSpec spec, bool isInitial)
    {
        try
        {
            if (_appView is { } av && ResolveUwpViewTitle(spec.Title) is { } chromeTitle)
                av.Title = chromeTitle;
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Title.set", ex);
        }

        bool topLevelChromeAllowed = IsTopLevelChromeAllowed(spec);

        // Presenter: full-screen / compact-overlay flip via AppWindow.SetPresenter.
        // Default Overlapped chrome modulators (resizable, minimizable, maximizable,
        // alwaysOnTop) only apply to OverlappedPresenter.
        if (topLevelChromeAllowed)
        {
            // UWP 桥接：AppWindow.SetPresenter 在 UWP 不存在，但 FullScreen / CompactOverlay
            // 两种演示者有标准等价物 —— ApplicationView 的视图模式。Overlapped 走原样式位逻辑
            // （UWP 下该逻辑已降级为 no-op，见 ApplyWindowStyleBits）。
            switch (spec.Presenter)
            {
                case PresenterKind.FullScreen:
                    _appWindow.EnterFullScreen();
                    break;
                case PresenterKind.CompactOverlay:
                    _appWindow.EnterCompactOverlay();
                    break;
                default:
                    // UWP 桥接：切回 Overlapped 必须显式撤销前面两种视图模式，否则
                    // FullScreen / CompactOverlay 会"粘"在窗口上（WinUI 3 里
                    // SetPresenter(Overlapped) 自带这层撤销）。构造期（默认 Overlapped、
                    // 从未请求过非默认模式）是纯 no-op。
                    _appWindow.RestoreDefaultPresenter();
                    ApplyWindowStyle(spec);
                    break;
            }
        }

        if (spec.Embed is null)
            ApplyTaskbarVisibility(spec, isInitial);
        if (topLevelChromeAllowed)
        {
            ApplyWindowLevel(spec.Level);
            ApplyCornerStyle(spec.CornerStyle);
        }

        if (topLevelChromeAllowed)
        {
            // A null spec value means "infer": a mounted TitleBar(...) element
            // sets content-extension at mount. Re-applying chrome on Update must
            // preserve that inference — writing the raw default here would
            // silently drop the window out of content-extended mode behind a
            // still-mounted TitleBar control. Keyed on the *current* mount state,
            // so the inference is withdrawn once the element goes away rather
            // than latching the window into content-extended mode for its
            // lifetime. (issue #917; inference contract documented on
            // WindowSpec.ExtendsContentIntoTitleBar)
            try { ExtendsContentIntoTitleBar = spec.ExtendsContentIntoTitleBar ?? _titleBarControlMounted; }
            catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ExtendsContentIntoTitleBar.set", ex);
            }

            // Issue #917 — the caption height option must be written AFTER the
            // content-extension flip: the native setter throws
            // ERROR_INVALID_STATE on a non-extended window.
            _specTitleBarHeight = spec.TitleBarHeight;
            ApplyTitleBarHeight(warnWhenNotExtended: spec.TitleBarHeight is not null);

            // Issue #1297 — unlike the height, PreferredTheme is legal on a
            // non-extended window (it themes the system title bar too), so it is
            // not gated on the content-extension flip above.
            _specTitleBarTheme = spec.TitleBarTheme;
            ApplyTitleBarTheme();
        }

        // UWP 桥接：WindowSpec.MinWidth/MinHeight 的平台等价物是
        // ApplicationView.SetPreferredMinSize(Size)，单位是有效像素(DIP)。构造期
        // ApplyChrome 在 Window.Activate() 之前跑，符合文档要求；Update 时机在
        // Activate 之后，平台可能忽略。MaxWidth/MaxHeight 在 UWP 无等价物，
        // 仍保留原 WM_GETMINMAXINFO 路径（B-004 已判定该路径对 CoreWindow 子 HWND
        // 不可靠，按 no-op 处理）。最小尺寸无读侧 API，见 B-008。
        if (spec.Embed is null)
            _appWindow.SetPreferredMinSize(spec.MinWidth ?? 0, spec.MinHeight ?? 0);

        // Sizing — DIP -> physical at the current per-window DPI. (spec 036 §5.1)
        // Reactor only overrides the axes the spec declares: with both null it
        // makes no Resize call at all, and with one set it resizes once, passing
        // the current (OS-chosen) extent through on the other axis.
        if (spec.Embed is null && isInitial && spec.Presenter == PresenterKind.Overlapped
            && TryBuildSpecSize(spec, out var initialSize))
        {
            try
            {
                _appWindow.Resize(initialSize);
            }
            catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.InitialResize", ex);
            }
        }

        if (spec.Embed is null)
        {
            // A declared icon that cannot be resolved (wrong format, missing file, or a
            // resource URI with no matching asset) would otherwise leave the window with
            // no icon at all, because a non-null spec.Icon used to suppress the fallback.
            bool applied;
            var declaredApplied = spec.Icon is { } icon && icon.Apply(_hwnd);
            if (declaredApplied)
            {
                // The declared icon is what the window shows now, so a cached fallback
                // handle no longer describes it. Drop it: otherwise removing the
                // declaration later would hit the "already applied" early-return in
                // TryApplyExeIconFallback and strand the declared icon on the window
                // instead of reverting to the fallback.
                ReleaseExeIconFallback();
                applied = true;
            }
            else
            {
                applied = TryApplyExeIconFallback();
            }

            // Record which source actually won, for the TitleBar projection. A declared
            // icon can resolve to a real file and still be rejected by SetIcon.
            DeclaredIconApplied = declaredApplied;

            if (applied)
            {
                _reactorAppliedIcon = true;
            }
            else if (!isInitial && _reactorAppliedIcon)
            {
                // Reactor put this window's icon there and the declaration that
                // justified it is now gone, so take it back down. Gated on having
                // applied one ourselves: an app that set its own icon imperatively
                // (a `configure:` callback calling AppWindow.SetIcon, say) must not
                // have it wiped by an unrelated chrome update, and a window that
                // never had an icon keeps whatever default the platform gave it.
                ClearWindowIcon();
                _reactorAppliedIcon = false;
            }
        }

        // Spec 045 §2.6 tear-off — window-wide alpha via WS_EX_LAYERED +
        // SetLayeredWindowAttributes. Skipped when Opacity==1.0 so opaque
        // windows pay zero layering overhead (Windows compositor fast-path).
        ApplyOpacity(spec.Opacity);

        // Spec 045 §2.6 tear-off — NoActivate must be applied before
        // Activate fires (in MountAndActivate) so the window's first show
        // observes the flag. Re-applied on Update so flips stick.
        SetNoActivate(spec.NoActivate);
        SetIgnorePointerInput(spec.IgnorePointerInput);
        if (!isInitial)
            OnHostContentRendered(_host.CurrentControl);

        // Owner relationship — only meaningful at initial apply time.
        // Subsequent Update calls do not re-parent (changing ownership of a
        // realized window has no AppWindow API and is rarely the right thing
        // for an app to do). (spec 036 §9)
        if (isInitial && spec.Embed is null && spec.Owner is { } owner && !owner._disposed)
        {
            try
            {
                NativeOwnership.SetOwner(_hwnd, owner._hwnd);
            }
            catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.SetOwner", ex);
            }
            owner.AddOwned(this);
        }

        // The window's icon is ambient state for a mounted TitleBar(...) element: it is
        // not part of the element, so no element diff can observe it changing. Push it,
        // the same way the caption height is pushed via SyncTitleBarControlHeight.
        SyncTitleBarIcon(spec);
    }

    /// <summary>
    /// Re-resolves the inherited icon on the mounted <c>TitleBar(...)</c> control after
    /// the window's own icon may have changed. No-op when no title bar is mounted, or
    /// when the element declares its own icon (or opted out with <c>.NoIcon()</c>) —
    /// those own the slot.
    /// </summary>
    /// <param name="spec">
    /// This window's spec. Passed down rather than resolved from the ambient active
    /// host: <c>ApplyChrome</c> is reachable from <c>Update</c> at any time, so with two
    /// windows open the ambient host is routinely some *other* window.
    /// </param>
    private void SyncTitleBarIcon(WindowSpec spec)
    {
        if (_titleBarIconControls.Count == 0) return;

        // Snapshot: ResyncInheritedIcon touches the visual tree, and a teardown-reentry
        // path could in principle re-enter and mutate the list mid-iteration.
        foreach (var bar in _titleBarIconControls.ToArray())
        {
            try
            {
                Core.V1Protocol.TitleBarIconDefault.ResyncInheritedIcon(
                    bar, spec, DeclaredIconApplied, UnloadableConventionIconPath);
            }
            catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
            {
                // The WinUI TitleBar control throws teardown-reentry COMExceptions while the
                // window is closing (issue #537). A cosmetic icon refresh must never take the
                // window down. Caught per control so one closing bar does not stop the rest
                // of them being refreshed.
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.SyncTitleBarIcon", ex);
            }
        }
    }

    private static bool IsTopLevelChromeAllowed(WindowSpec spec)
        => spec.Embed?.Style != WindowEmbedStyle.Child;

    private void VerifyEmbedDpiAwareness(WindowEmbedStyle style)
    {
        bool perMonitorV2 = NativeShell.AreDpiAwarenessContextsEqual(
            NativeShell.GetProcessDpiAwarenessContext(),
            NativeShell.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

        if (perMonitorV2) return;

        if (style == WindowEmbedStyle.Child)
        {
            throw new InvalidOperationException(
                "--embed requires PerMonitorV2 DPI awareness. Add <ApplicationHighDpiMode>PerMonitorV2</ApplicationHighDpiMode> to your csproj's <PropertyGroup>.");
        }

        Console.Error.WriteLine("[reactor] --embed owner mode is running without PerMonitorV2 DPI awareness; DPI fallback may be less precise.");
    }

    /// <summary>
    /// Test hook so unit tests can verify the underlying P/Invoke resolves
    /// (Win32 entry point ``GetThreadDpiAwarenessContext`` — the historical
    /// typo ``GetProcessDpiAwarenessContext`` does not exist in user32.dll and
    /// threw at first call from the embed-Child code path, regressed silently
    /// because no test exercised this entry point).
    /// </summary>
    internal static nint GetCurrentDpiAwarenessContextForTests() => NativeShell.GetProcessDpiAwarenessContext();

    private void ApplyEmbedInitialStyles(WindowEmbedStyle style)
    {
        if (style == WindowEmbedStyle.Child)
        {
            // Keep the window top-level until the devtools embed ack. WinUI initializes
            // its DesktopChildSiteBridge during Window.Activate(); converting to WS_CHILD
            // before activation can leave the content site at 0x0 even though SetParent
            // later succeeds, producing a blank embedded preview.
            ApplyExtendedStyleBits(remove: NativeShell.WS_EX_APPWINDOW, add: 0);
            return;
        }

        ApplyExtendedStyleBits(remove: NativeShell.WS_EX_APPWINDOW, add: 0);
    }

    private static (bool Resizable, bool Minimizable, bool Maximizable) ResolveResizeMode(WindowSpec spec)
    {
        var (resizable, minimizable, maximizable) = spec.ResizeMode switch
        {
            WindowResizeMode.NoResize => (false, false, false),
            WindowResizeMode.CanMinimize => (false, true, false),
            _ => (true, true, true),
        };
        return (resizable, minimizable && spec.IsMinimizable, maximizable && spec.IsMaximizable);
    }

    private static bool EffectiveShowInTaskbar(WindowSpec spec)
        => spec.ShowInTaskbarExplicit ? spec.ShowInTaskbar : spec.Style != WindowStyle.ToolWindow;

    private void ApplyWindowStyle(WindowSpec spec)
    {
        // UWP 移植：OverlappedPresenter（SetBorderAndTitleBar/IsResizable 等）在
        // UWP 不存在，无边框/工具窗/可调尺寸语义全部由下方 Win32 样式位承担。
        switch (spec.Style)
        {
            case WindowStyle.None:
                ApplyWindowStyleBits(remove: NativeShell.WS_OVERLAPPEDWINDOW, add: NativeShell.WS_POPUP);
                // Clear WS_EX_TOOLWINDOW left over from a prior ToolWindow state
                // so the borderless window doesn't inherit tool-window framing.
                ApplyExtendedStyleBits(remove: NativeShell.WS_EX_TOOLWINDOW, add: 0);
                break;
            case WindowStyle.ToolWindow:
                ApplyWindowStyleBits(remove: NativeShell.WS_POPUP, add: NativeShell.WS_OVERLAPPEDWINDOW);
                ApplyExtendedStyleBits(remove: 0, add: NativeShell.WS_EX_TOOLWINDOW);
                break;
            default:
                ApplyWindowStyleBits(remove: NativeShell.WS_POPUP, add: NativeShell.WS_OVERLAPPEDWINDOW);
                // Strip WS_EX_TOOLWINDOW when returning to Default — otherwise
                // Default→ToolWindow→Default leaves the smaller tool-window
                // caption set on the window.
                ApplyExtendedStyleBits(remove: NativeShell.WS_EX_TOOLWINDOW, add: 0);
                break;
        }

        var (resizable, minimizable, maximizable) = ResolveResizeMode(spec);
        ApplyResizeModeStyleBits(spec, resizable, minimizable, maximizable);
    }

    private void ApplyResizeModeStyleBits(WindowSpec spec, bool resizable, bool minimizable, bool maximizable)
    {
        if (spec.Style == WindowStyle.None) return;

        long add = 0;
        long remove = 0;
        if (resizable) add |= NativeShell.WS_THICKFRAME;
        else remove |= NativeShell.WS_THICKFRAME;
        if (minimizable) add |= NativeShell.WS_MINIMIZEBOX;
        else remove |= NativeShell.WS_MINIMIZEBOX;
        if (maximizable) add |= NativeShell.WS_MAXIMIZEBOX;
        else remove |= NativeShell.WS_MAXIMIZEBOX;

        ApplyWindowStyleBits(remove, add);
    }

    private void ApplyWindowStyleBits(long remove, long add)
    {
        // UWP 桥接：CoreWindow 子 HWND 不支持设置 WS_* 样式位，直接改它会在框架窗口内
        // 造出可独立改大小的无边框黑块（即"假窗口"表象）。UWP 无等价 API，降级 no-op。
        ReportUwpUnsupported(nameof(ApplyWindowStyleBits));
    }

    private void ApplyExtendedStyleBits(long remove, long add)
    {
        // UWP 桥接：CoreWindow 子 HWND 不支持设置扩展样式位（WS_EX_TOOLWINDOW 等），
        // 直接改它会在框架窗口内造出"假窗口"表象。UWP 无等价 API，降级 no-op。
        ReportUwpUnsupported(nameof(ApplyExtendedStyleBits));
    }

    private void ApplyCornerStyle(WindowCornerStyle style)
    {
        // UWP 桥接：DwmSetWindowAttribute 圆角偏好在 UWP 不可用，降级 no-op。
        ReportUwpUnsupported(nameof(ApplyCornerStyle));
    }

    private void ApplyWindowLevel(WindowLevel level)
    {
        // UWP 桥接：UWP 无 z-order / 置顶 API（HWND 层级由系统托管），降级 no-op。
        ReportUwpUnsupported(nameof(ApplyWindowLevel));
    }

    internal static int TaskbarVisibilityCycleCountForTests;

    private void ApplyTaskbarVisibility(WindowSpec spec, bool isInitial)
    {
        // UWP 桥接：WS_EX_TOOLWINDOW/APPWINDOW 在 UWP 无等价物（Alt-Tab 可见性由系统托管），降级 no-op。
        ReportUwpUnsupported(nameof(ApplyTaskbarVisibility));
    }

    /// <summary>Owner-window list snapshot. Copy-on-write under <see cref="_ownedLock"/>.</summary>
    internal IReadOnlyList<ReactorWindow> OwnedWindows => Volatile.Read(ref _ownedWindows);

    private void AddOwned(ReactorWindow child)
    {
        lock (_ownedLock)
        {
            var current = Volatile.Read(ref _ownedWindows);
            if (Array.IndexOf(current, child) >= 0) return;
            var next = new ReactorWindow[current.Length + 1];
            Array.Copy(current, next, current.Length);
            next[^1] = child;
            Volatile.Write(ref _ownedWindows, next);
        }
    }

    private void RemoveOwned(ReactorWindow child)
    {
        lock (_ownedLock)
        {
            var current = Volatile.Read(ref _ownedWindows);
            int idx = Array.IndexOf(current, child);
            if (idx < 0) return;
            var next = new ReactorWindow[current.Length - 1];
            if (idx > 0) Array.Copy(current, 0, next, 0, idx);
            if (idx < current.Length - 1) Array.Copy(current, idx + 1, next, idx, current.Length - idx - 1);
            Volatile.Write(ref _ownedWindows, next);
        }
    }

    /// <summary>
    /// Best-effort: when no explicit <see cref="WindowSpec.Icon"/> was supplied (or the one
    /// supplied could not be resolved), find an icon for the window so the caption /
    /// Alt-Tab / Win11 thumbnail show the developer's icon instead of the WinUI default.
    /// Unpackaged, this also reaches the taskbar button and Task Manager; packaged, those
    /// two come from package identity and the manifest logo instead (see
    /// <see cref="WindowSpec.Icon"/>).
    /// </summary>
    /// <remarks>
    /// <para>Two sources are tried, in order:</para>
    /// <list type="number">
    /// <item><description><c>Assets\AppIcon.ico</c> beside the app — the asset name the
    /// official WinUI 3 packaged template ships. Tried <b>first</b> because it is
    /// unambiguously author-supplied.</description></item>
    /// <item><description>The first icon embedded in the running executable's PE resources
    /// (what <c>&lt;ApplicationIcon&gt;</c> wires in). Second, so an explicit asset always
    /// wins over whatever the build happened to embed.</description></item>
    /// </list>
    /// <para>This runs for packaged apps too. A packaged app does <b>not</b> get its window
    /// <c>HICON</c> from <c>Package.appxmanifest</c>: the manifest's <c>VisualElements</c>
    /// tiles drive the shell's taskbar button through package identity, which bypasses the
    /// HWND entirely, so <c>WM_GETICON</c> stays 0 and Alt-Tab shows a generic icon. See
    /// microsoft-ui-xaml#6104 — which is why the official packaged template calls
    /// <c>AppWindow.SetIcon</c> explicitly. The manifest assets are not usable here either:
    /// they are named by MRT resource identifier rather than filename, so the literal
    /// manifest string does not exist on disk.</para>
    /// <para>Failures are silent — if neither source yields an icon, the AppWindow keeps
    /// its default. A .NET apphost built without <c>&lt;ApplicationIcon&gt;</c> carries no
    /// PE icon at all, so that is the ordinary outcome for an app that ships none.
    /// (spec 036 §4.1 — implementation-time addition)</para>
    /// </remarks>
    private bool TryApplyExeIconFallback()
    {
        if (_exeFallbackHIcon != 0)
        {
            // Already applied to this window and SetIcon took its own copy, so the icon
            // is still on the HWND — re-writing it would be redundant, and would also
            // clobber an icon the app set imperatively after this fallback first ran.
            return true;
        }

        // This runs on every chrome application, not just the first, so an app that
        // ships no icon at all would otherwise re-probe the filesystem and both
        // loaders on every Update. One attempt per window is enough: neither source
        // can appear while the window is alive.
        if (_exeFallbackAttempted) return false;
        _exeFallbackAttempted = true;

        // Load first, outside the try: both loaders are non-throwing (the generated
        // interop stubs return 0 on failure and LoadConventionAssetIcon guards its
        // own file probe).
        var hIcon = LoadConventionAssetIcon(out var conventionCandidate);

        // Which loader produced the handle. Captured before the reassignment below,
        // because after it `hIcon` no longer says where it came from.
        var fromConvention = hIcon != 0;

        // Pessimistic: an existing convention asset counts as "not adopted" until the
        // window has actually taken it. Set optimistically it would be wrong on both of
        // the failure paths below — a LoadImageW miss, and a throw out of the SetIcon
        // boundary — and in each case the title bar would project a file the caption is
        // not showing. Cleared only after SetIcon returns.
        UnloadableConventionIconPath = conventionCandidate;

        if (hIcon == 0) hIcon = LoadExecutablePeIcon();
        if (hIcon == 0) return false;

        // This method owns hIcon until SetIcon has taken it. Tracking that explicitly
        // rather than relying on the catch means every exit — success, a swallowed
        // failure, or a throw from the loaders' marshalling — frees the handle exactly
        // once instead of leaking it for the process lifetime.
        var owned = true;
        try
        {
            // UWP 移植：AppWindow.SetIcon（WinAppSDK 专属）降级为 Win32 WM_SETICON，
            // 与 WindowIcon.Apply 同一通道。
            NativeShell.SendMessage(_hwnd, NativeShell.WM_SETICON, NativeShell.ICON_BIG, hIcon);
            NativeShell.SendMessage(_hwnd, NativeShell.WM_SETICON, NativeShell.ICON_SMALL, hIcon);
            // Ownership transfers to the window here — Dispose frees it. Assigned only
            // after SetIcon succeeds, so a throw above still leaves the handle to the
            // finally below.
            _exeFallbackHIcon = hIcon;
            owned = false;

            // Adopted. Only a convention-sourced handle clears the record: a PE icon
            // adopted after the convention asset failed to load leaves the convention
            // genuinely unadopted, which is what the record should keep saying.
            if (fromConvention) UnloadableConventionIconPath = null;
            return true;
        }
        catch (Exception ex) when (IsIconApplyFailure(ex))
        {
            // Best-effort by contract: this is a cosmetic fallback for an app that
            // shipped no icon, so no failure of it may reach the caller — ApplyChrome
            // runs during render, and a propagating COMException would take the window
            // down over a missing icon. Mirrors WindowIcon.Apply, which swallows the
            // same AppWindow.SetIcon boundary.
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.TryApplyExeIconFallback", ex);
            return false;
        }
        finally
        {
            // DestroyIcon is a [LibraryImport] bool — it cannot throw at the marshal
            // boundary, so this is safe to run while an exception is in flight.
            if (owned) NativeIcon.DestroyIcon(hIcon);
        }
    }

    /// <summary>
    /// The failures the icon boundary can raise: a COM/WinRT fault out of
    /// <c>SetIcon</c> or the <c>IconId</c> factory, a handle the platform rejects, or a
    /// window that has already gone away (<see cref="ObjectDisposedException"/> derives
    /// from <see cref="InvalidOperationException"/>). Anything else is a genuine bug and
    /// propagates — the <c>finally</c> above still frees the handle either way.
    /// </summary>
    private static bool IsIconApplyFailure(Exception ex)
        => ex is COMException
              or ArgumentException
              or InvalidOperationException;

    /// <summary>
    /// Drops the cached fallback handle once a declared icon has replaced it on the
    /// window, so removing that declaration later re-runs the fallback instead of
    /// leaving the declared icon in place.
    /// </summary>
    private void ReleaseExeIconFallback()
    {
        if (_exeFallbackHIcon != 0)
        {
            // Safe for the same reason as in Dispose: the AppWindow holds its own
            // reference, and this handle is no longer the one the window displays.
            NativeIcon.DestroyIcon(_exeFallbackHIcon);
            _exeFallbackHIcon = 0;
        }

        _exeFallbackAttempted = false;
    }

    /// <summary>
    /// Sends <c>WM_SETICON</c> with a null handle to drop the window's small and big
    /// icons. Only called for an icon Reactor itself applied — see the call site.
    /// </summary>
    private void ClearWindowIcon()
    {
        _ = NativeIcon.SendMessageW(_hwnd, NativeIcon.WM_SETICON, NativeIcon.ICON_SMALL, 0);
        _ = NativeIcon.SendMessageW(_hwnd, NativeIcon.WM_SETICON, NativeIcon.ICON_BIG, 0);
    }

    /// <summary>
    /// Loads <c>Assets\AppIcon.ico</c> from the app's base directory, which resolves to the
    /// package install root for a packaged app. Returns 0 when absent.
    /// </summary>
    /// <remarks>
    /// The path half lives in <see cref="Hosting.AppIconConvention"/> because the
    /// <c>TitleBar</c> icon default needs the same file as a XAML <c>IconSource</c>
    /// rather than as an <c>HICON</c>, and the two must not disagree about which file
    /// the convention names.
    /// </remarks>
    /// <param name="candidate">
    /// The path probed, or <c>null</c> when no convention asset exists. Reported even on a
    /// load failure so the caller can tell "no such file" from "file there, would not
    /// load" — only the second is a divergence the title bar has to mirror.
    /// </param>
    private static nint LoadConventionAssetIcon(out string? candidate)
    {
        candidate = null;

        // Always AppContext.BaseDirectory, never a redirectable root: this is a native
        // LoadImageW + AppWindow.SetIcon + DestroyIcon sequence on the real window, and a
        // test has no business steering it. (The TitleBar projection's own probe root is
        // redirectable; the two are reconciled by comparing paths, not by sharing a root.)
        if (!Hosting.AppIconConvention.TryGetAssetPath(AppContext.BaseDirectory, out var path))
            return 0;

        candidate = path;
        return NativeIcon.LoadImageW(0, path, NativeIcon.IMAGE_ICON,
            0, 0, NativeIcon.LR_LOADFROMFILE | NativeIcon.LR_DEFAULTSIZE);
    }

    /// <summary>
    /// Loads the icon embedded in the running executable's PE resources (what
    /// <c>&lt;ApplicationIcon&gt;</c> wires in). Returns 0 when the image carries none.
    /// </summary>
    /// <remarks>
    /// Uses <c>ExtractIconExW</c>, not <c>LoadImageW</c> with <c>LR_LOADFROMFILE</c>:
    /// that flag loads a standalone <i>image file</i> (<c>.ico</c>/<c>.bmp</c>/<c>.cur</c>)
    /// and returns 0 for every <c>.exe</c>, PE icon resources included — measured against
    /// <c>explorer.exe</c>, which has an icon and still yields 0 that way.
    /// </remarks>
    private static nint LoadExecutablePeIcon()
    {
        var exePath = global::System.Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath)) return 0;

        // nIcons=1 extracts the first icon group only; nint.Zero for the small-icon
        // slot means there is no second handle to own and destroy.
        _ = NativeIcon.ExtractIconExW(exePath, 0, out var large, 0, 1);
        return large;
    }

    private static partial class NativeIcon
    {
        public const uint WM_SETICON = 0x0080;
        public const nint ICON_SMALL = 0;
        public const nint ICON_BIG = 1;
        public const uint IMAGE_ICON = 1;
        public const uint LR_LOADFROMFILE = 0x00000010;
        public const uint LR_DEFAULTSIZE = 0x00000040;

        // Correct for standalone .ico files. Does NOT read PE resources — see
        // LoadExecutablePeIcon.
        [global::System.Runtime.InteropServices.LibraryImport("user32.dll",
            EntryPoint = "LoadImageW",
            StringMarshalling = global::System.Runtime.InteropServices.StringMarshalling.Utf16,
            SetLastError = true)]
        public static partial nint LoadImageW(nint hInst, string lpszName,
            uint uType, int cxDesired, int cyDesired, uint fuLoad);

        // Reads icon groups out of a PE image. Both phicon parameters are
        // [out, optional] arrays; with nIcons = 1 a single `out nint` is the
        // equivalent blittable shape, and `nint.Zero` asks for large icons only.
        [global::System.Runtime.InteropServices.LibraryImport("shell32.dll",
            EntryPoint = "ExtractIconExW",
            StringMarshalling = global::System.Runtime.InteropServices.StringMarshalling.Utf16)]
        public static partial uint ExtractIconExW(string lpszFile, int nIconIndex,
            out nint phiconLarge, nint phiconSmall, uint nIcons);

        [global::System.Runtime.InteropServices.LibraryImport("user32.dll", SetLastError = true)]
        [return: global::System.Runtime.InteropServices.MarshalAs(global::System.Runtime.InteropServices.UnmanagedType.Bool)]
        public static partial bool DestroyIcon(nint hIcon);

        [global::System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
        public static partial nint SendMessageW(nint hWnd, uint msg, nint wParam, nint lParam);
    }

    private static class NativeOwnership
    {
        // GWLP_HWNDPARENT — the owner-window slot. Distinct from the
        // GWLP_PARENT used by child controls (which we never want for top-
        // level windows).
        private const int GWLP_HWNDPARENT = -8;

        private static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong)
            => NativeWindowLong.SetWindowLongPtr(hWnd, nIndex, dwNewLong);

        public static void SetOwner(nint child, nint owner)
        {
            if (child == 0 || owner == 0) return;
            // UWP 桥接：UWP 无 owner-window 概念（GWLP_HWNDPARENT 在 CoreWindow 子 HWND 上无意义），降级 no-op。
            ReactorWindow.ReportUwpUnsupported(nameof(SetOwner));
        }
    }

    private int DipToPhysicalScalar(double dip)
    {
        var dpi = Dpi == 0 ? 96 : Dpi;
        return (int)Math.Round(dip * dpi / 96.0);
    }

    private global::Windows.Graphics.SizeInt32 DipToPhysicalSize(double widthDip, double heightDip)
    {
        return new global::Windows.Graphics.SizeInt32(
            DipToPhysicalScalar(widthDip),
            DipToPhysicalScalar(heightDip));
    }

    /// <summary>
    /// Builds the physical-pixel size a spec asks for, or returns false when the
    /// spec declares neither axis — the "let the OS size the window" default.
    /// A half-specified spec keeps the current (OS-chosen) extent on the other
    /// axis, and is also skipped when that extent is not yet a real positive
    /// value. (spec 036 §4.1 / §5.1)
    /// </summary>
    private bool TryBuildSpecSize(WindowSpec spec, out global::Windows.Graphics.SizeInt32 size)
    {
        size = default;
        if (spec.Width is null && spec.Height is null) return false;

        int currentWidth = 0, currentHeight = 0;
        if (spec.Width is null || spec.Height is null)
        {
            try
            {
                var current = _appWindow.Size;
                currentWidth = current.Width;
                currentHeight = current.Height;
            }
            catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.TryBuildSpecSize", ex);
                return false;
            }

            // A non-positive current extent means there is no real OS extent to
            // preserve yet. Resizing would drive that axis to 0, which is worse
            // than leaving the window at whatever the OS gave it — skip, and let
            // the first-DPI re-apply try again once the extent is real.
            if ((spec.Width is null && currentWidth <= 0) || (spec.Height is null && currentHeight <= 0))
                return false;
        }

        size = new global::Windows.Graphics.SizeInt32(
            spec.Width is { } w ? DipToPhysicalScalar(w) : currentWidth,
            spec.Height is { } h ? DipToPhysicalScalar(h) : currentHeight);
        return true;
    }

    private global::Windows.Graphics.PointInt32 DipToPhysicalPoint(double xDip, double yDip)
    {
        var dpi = Dpi == 0 ? 96 : Dpi;
        return new global::Windows.Graphics.PointInt32(
            (int)Math.Round(xDip * dpi / 96.0),
            (int)Math.Round(yDip * dpi / 96.0));
    }

    private void OnWindowMessage(object? sender, WindowMessageEventArgs args)
    {
        switch (args.Msg)
        {
            case WindowMessageMonitor.WM_DPICHANGED:
                {
                    // wParam.HIWORD = newDPI Y, wParam.LOWORD = newDPI X. Both are
                    // identical on every system Reactor will run on; the OS only
                    // splits them for legacy 16-bit alignment.
                    var newDpi = (uint)(args.WParam & 0xFFFF);
                    if (newDpi == 0) newDpi = 96;
                    var prevDpi = Dpi;
                    Dpi = newDpi;
                    if (newDpi != prevDpi)
                        DpiChanged?.Invoke(this, newDpi);

                    // First DPI report after window creation: re-apply spec
                    // sizing against the now-known per-window DPI, but only if
                    // the user hasn't already resized the window manually and
                    // the spec actually declares a size (a null Width/Height
                    // leaves that axis to the OS).
                    if (_spec.Embed is null && !_userResized && !_firstDpiApplied)
                    {
                        try
                        {
                            if (TryBuildSpecSize(_spec, out var dpiSize))
                            {
                                // Latch only once the size really lands. If
                                // TryBuildSpecSize declined because the extent to
                                // preserve wasn't real yet, staying unlatched lets
                                // a later DPI report apply the declared axis.
                                _firstDpiApplied = true;
                                _appWindow.Resize(dpiSize);
                            }
                            else if (_spec.Width is null && _spec.Height is null)
                            {
                                // Nothing to apply, ever — stop re-checking.
                                _firstDpiApplied = true;
                            }
                        }
                        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
                        {
                            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.FirstDpiResize", ex);
                        }
                    }
                    break;
                }
            case WindowMessageMonitor.WM_GETMINMAXINFO:
                ApplyMinMaxInfo(args);
                break;
            case WindowMessageMonitor.WM_SIZING:
                _userResized = true;
                // WM_SIZING precedes WM_GETMINMAXINFO / OS track-size clamping.
                // Modify the mutable RECT in place; the OS reads it after the
                // subclass chain returns. DO NOT mark Handled — that skips
                // DefSubclassProc and bypasses any inner WinUI subclasses,
                // which then miss the size change and try to "correct" it on
                // a later message (the source of the AspectRatio flicker).
                // (spec 054 §5.2 / R1.)
                ApplyAspectRatioSizing(args.WParam, args.LParam);
                break;
            case WindowMessageMonitor.WM_EXITSIZEMOVE:
                _userResized = true;
                _lastSizingRect = GetCurrentWindowRect();
                break;
            case WindowMessageMonitor.WM_WINDOWPOSCHANGED:
                DispatchZOrderChanged(args);
                OnWindowPosChanged();
                break;
            case WindowMessageMonitor.WM_SHOWWINDOW:
                if (args.WParam != 0)
                {
                    IsVisible = true;
                    TryApplyInitialPlacement();
                }
                else IsVisible = false;
                break;
            case WindowMessageMonitor.WM_COMMAND:
                {
                    // Thumbnail-toolbar clicks arrive as WM_COMMAND with the
                    // button's iId in the LOWORD of wParam. The HIWORD is the
                    // notification code (0 for thumb buttons, but we don't
                    // filter on it — non-thumb commands are just ignored when
                    // the iId doesn't match a slot). (spec 036 §11.5)
                    var bar = Volatile.Read(ref _thumbnailToolbar);
                    if (bar is null) break;
                    var slot = (uint)(args.WParam & 0xFFFF);
                    if (bar.TryDispatchClick(slot))
                    {
                        args.Handled = true;
                        args.Result = 0;
                    }
                    break;
                }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public nint hwnd;
        public nint hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    private const uint SWP_NOZORDER = 0x0004;
    private static readonly nint HWND_TOP = 0;
    private static readonly nint HWND_TOPMOST = -1;

    private unsafe void DispatchZOrderChanged(WindowMessageEventArgs args)
    {
        var pos = (WINDOWPOS*)args.LParam;
        if (pos == null) return;
        if ((pos->flags & SWP_NOZORDER) != 0) return;

        bool movedToTop = pos->hwndInsertAfter == HWND_TOP || pos->hwndInsertAfter == HWND_TOPMOST;
        ZOrderChanged?.Invoke(this, new WindowZOrderChangedEventArgs(isCovered: !movedToTop, movedToTop));
    }

    internal void RaiseZOrderChangedForTests(bool movedToTop, bool isCovered)
        => ZOrderChanged?.Invoke(this, new WindowZOrderChangedEventArgs(isCovered, movedToTop));

    private unsafe void ApplyAspectRatioSizing(nuint edge, nint rectPtr)
    {
        var rect = (RECT*)rectPtr;
        if (rect == null) return;
        // Snapshot the USER'S pre-adjusted drag rect — _lastSizingRect must
        // store this (not our adjusted output) so the next frame's
        // corner-drag master selection can compare against the user's
        // actual cursor movement direction. Storing the adjusted rect
        // creates an oscillation feedback loop where each frame's master
        // flips and the window's width snaps wildly between drag-width
        // and (drag-height × ratio). (spec 054 §5.2 / R1 follow-up.)
        var userRect = *rect;
        var adjusted = userRect;
        if (ApplyAspectRatioSizing((int)edge, ref adjusted))
        {
            *rect = adjusted;
            _lastSizingRect = userRect;
        }
    }

    internal bool ApplyAspectRatioSizingForTests(int edge, ref RECT rect)
    {
        var userRect = rect;
        var adjusted = userRect;
        if (!ApplyAspectRatioSizing(edge, ref adjusted)) return false;
        rect = adjusted;
        _lastSizingRect = userRect;
        return true;
    }

    internal RECT ClampSizingRectForTests(RECT rect)
    {
        var spec = _spec;
        int minWidth = DipToPhysicalScalar(spec.MinWidth ?? 0);
        int minHeight = DipToPhysicalScalar(spec.MinHeight ?? 0);
        int maxWidth = spec.MaxWidth is { } maxW ? DipToPhysicalScalar(maxW) : int.MaxValue;
        int maxHeight = spec.MaxHeight is { } maxH ? DipToPhysicalScalar(maxH) : int.MaxValue;
        int width = Math.Clamp(rect.Right - rect.Left, minWidth, maxWidth);
        int height = Math.Clamp(rect.Bottom - rect.Top, minHeight, maxHeight);
        rect.Right = rect.Left + width;
        rect.Bottom = rect.Top + height;
        return rect;
    }

    private bool ApplyAspectRatioSizing(int edge, ref RECT rect)
    {
        double? ratio = EffectiveAspectRatio;
        if (ratio is null) return false;
        if (!(ratio.Value > 0.0) || !double.IsFinite(ratio.Value)) return false;

        // When AspectRatioBasis is Client, subtract chrome so the ratio
        // constrains the content area, not the outer window rect.
        // chromeH/chromeV are 0 for the Window basis (the no-op fallback)
        // AND for ExtendsContentIntoTitleBar=true: once the app paints into
        // the title-bar area, the OS's notion of "client area" no longer
        // matches the developer's notion of "content area" (the custom
        // title bar lives inside the client area), so Client basis becomes
        // ambiguous. Fall back to Window basis until a future API lets the
        // app declare its own content-area rectangle.
        bool useClientBasis = _spec.AspectRatioBasis == AspectRatioBasis.Client
            && !ExtendsContentIntoTitleBar;
        var (chromeH, chromeV) = useClientBasis ? ComputeChromeInset() : (0, 0);

        var previous = _lastSizingRect;
        if (previous.Right <= previous.Left || previous.Bottom <= previous.Top)
            previous = GetCurrentWindowRect();

        int width = Math.Max(1, rect.Right - rect.Left);
        int height = Math.Max(1, rect.Bottom - rect.Top);
        // Side-edge drags: the user is moving the edge perpendicular to the
        // axis they want to change. WMSZ_LEFT/RIGHT means they're moving
        // the WIDTH; keep their width and compute height (widthMaster=true).
        // WMSZ_TOP/BOTTOM means they're moving the HEIGHT; keep their
        // height and compute width (widthMaster=false). Corner drags pick
        // whichever axis moved further from the user's previous drag rect.
        bool widthMaster = edge switch
        {
            WMSZ_LEFT or WMSZ_RIGHT => true,
            WMSZ_TOP or WMSZ_BOTTOM => false,
            _ => Math.Abs(width - Math.Max(1, previous.Right - previous.Left))
                 >= Math.Abs(height - Math.Max(1, previous.Bottom - previous.Top)),
        };

        if (widthMaster)
        {
            // Solve for window height H such that (W - chromeH) / (H - chromeV) == ratio
            //   →   H = (W - chromeH) / ratio + chromeV.
            // Collapses to H = W / ratio when chromeH == chromeV == 0 (Window basis).
            int clientWidth = Math.Max(1, width - chromeH);
            int desiredHeight = Math.Max(1, (int)Math.Round(clientWidth / ratio.Value) + chromeV);
            switch (edge)
            {
                case WMSZ_TOP:
                case WMSZ_TOPLEFT:
                case WMSZ_TOPRIGHT:
                    rect.Top = rect.Bottom - desiredHeight;
                    break;
                default:
                    rect.Bottom = rect.Top + desiredHeight;
                    break;
            }
        }
        else
        {
            int clientHeight = Math.Max(1, height - chromeV);
            int desiredWidth = Math.Max(1, (int)Math.Round(clientHeight * ratio.Value) + chromeH);
            switch (edge)
            {
                case WMSZ_LEFT:
                case WMSZ_TOPLEFT:
                case WMSZ_BOTTOMLEFT:
                    rect.Left = rect.Right - desiredWidth;
                    break;
                default:
                    rect.Right = rect.Left + desiredWidth;
                    break;
            }
        }
        return true;
    }

    /// <summary>
    /// Returns the chrome inset (caption + borders, in physical px at the
    /// current DPI) for the current window's style and ex-style. The two
    /// values are total horizontal (left + right border) and total vertical
    /// (caption + bottom border) padding around the client area.
    /// Returns <c>(0, 0)</c> if the OS call fails.
    /// </summary>
    private (int Horizontal, int Vertical) ComputeChromeInset()
    {
        var rect = new RECT { Left = 0, Top = 0, Right = 100, Bottom = 100 };
        long style = (long)NativeShell.GetWindowLongPtr(_hwnd, NativeShell.GWL_STYLE);
        long exStyle = (long)NativeShell.GetWindowLongPtr(_hwnd, NativeShell.GWL_EXSTYLE);
        var dpi = Dpi == 0 ? 96 : Dpi;
        if (!NativeShell.AdjustWindowRectExForDpi(ref rect, unchecked((uint)style), false, unchecked((uint)exStyle), dpi))
            return (0, 0);
        int horizontal = (rect.Right - 100) + (-rect.Left);
        int vertical = (rect.Bottom - 100) + (-rect.Top);
        return (Math.Max(0, horizontal), Math.Max(0, vertical));
    }

    internal double? EffectiveAspectRatioForTests => EffectiveAspectRatio;

    internal long GetExtendedWindowStyleBitsForTests()
        => (long)NativeShell.GetWindowLongPtr(_hwnd, NativeShell.GWL_EXSTYLE);

    private double? EffectiveAspectRatio
    {
        get
        {
            var overrides = Volatile.Read(ref _aspectRatioOverrides);
            return overrides.Length > 0 ? overrides[^1].Ratio : Volatile.Read(ref _spec).AspectRatio;
        }
    }

    private RECT GetCurrentWindowRect()
    {
        if (NativeWindowing.GetWindowRect(_hwnd, out var rect)) return rect;
        var pos = _appWindow.Position;
        var size = _appWindow.Size;
        return new RECT { Left = pos.X, Top = pos.Y, Right = pos.X + size.Width, Bottom = pos.Y + size.Height };
    }

    private const int WMSZ_LEFT = 1;
    private const int WMSZ_RIGHT = 2;
    private const int WMSZ_TOP = 3;
    private const int WMSZ_TOPLEFT = 4;
    private const int WMSZ_TOPRIGHT = 5;
    private const int WMSZ_BOTTOM = 6;
    private const int WMSZ_BOTTOMLEFT = 7;
    private const int WMSZ_BOTTOMRIGHT = 8;

    internal unsafe void ApplyMinMaxInfoForTests(ref MINMAXINFO info)
    {
        fixed (MINMAXINFO* infoPtr = &info)
        {
            var args = new WindowMessageEventArgs(_hwnd, WindowMessageMonitor.WM_GETMINMAXINFO, 0, (nint)infoPtr);
            ApplyMinMaxInfo(args);
        }
    }

    private unsafe void ApplyMinMaxInfo(WindowMessageEventArgs args)
    {
        var spec = _spec;
        var sizeRoot = _sizeToContentRoot;
        bool hasSizeToContent = spec.SizeToContent != WindowSizeToContent.Manual && sizeRoot is FrameworkElement;

        // Skip when nothing is constrained — let WinUI's default min/max stand.
        if (spec.MinWidth is null && spec.MinHeight is null
            && spec.MaxWidth is null && spec.MaxHeight is null
            && !hasSizeToContent)
            return;

        // Pointer dereferences only — no API call here that throws. An
        // invalid args.LParam would crash via AccessViolationException
        // (which doesn't reach managed catches anyway); the inline null
        // check guards the only correctable case.
        var info = (MINMAXINFO*)args.LParam;
        if (info == null) return;
        var dpi = Dpi == 0 ? 96 : Dpi;

        int DipToPxScalar(double dip) => (int)Math.Round(dip * dpi / 96.0);

        if (spec.MinWidth is { } mnw) info->ptMinTrackSize.X = DipToPxScalar(mnw);
        if (spec.MinHeight is { } mnh) info->ptMinTrackSize.Y = DipToPxScalar(mnh);
        if (spec.MaxWidth is { } mxw) info->ptMaxTrackSize.X = DipToPxScalar(mxw);
        if (spec.MaxHeight is { } mxh) info->ptMaxTrackSize.Y = DipToPxScalar(mxh);

        // SizeToContent: clamp min=max to content size for the constrained
        // axis (or both). Doing it here — at the OS's pre-drag WM_GETMINMAXINFO
        // gate — eliminates the post-resize flicker that happens when we
        // correct via AppWindow.Resize from a SizeChanged handler after the
        // OS has already painted the user's drag size. (spec 054 §6.3 R7.)
        if (hasSizeToContent)
        {
            // hasSizeToContent guarantees sizeRoot is non-null FrameworkElement.
            var fwSize = (FrameworkElement)sizeRoot!;
            var desired = ResolveSizeToContentDesiredDip(fwSize);
            if (desired.Width > 0 && desired.Height > 0)
            {
                var rect = new RECT { Left = 0, Top = 0, Right = DipToPxScalar(desired.Width), Bottom = DipToPxScalar(desired.Height) };
                long style = (long)NativeShell.GetWindowLongPtr(_hwnd, NativeShell.GWL_STYLE);
                long exStyle = (long)NativeShell.GetWindowLongPtr(_hwnd, NativeShell.GWL_EXSTYLE);
                _ = NativeShell.AdjustWindowRectExForDpi(ref rect, unchecked((uint)style), false, unchecked((uint)exStyle), dpi);
                int wPx = ClampPhysicalDimension(Math.Max(1, rect.Right - rect.Left), spec.MinWidth, spec.MaxWidth);
                int hPx = ClampPhysicalDimension(Math.Max(1, rect.Bottom - rect.Top), spec.MinHeight, spec.MaxHeight);
                if (spec.SizeToContent is WindowSizeToContent.Width or WindowSizeToContent.WidthAndHeight)
                {
                    info->ptMinTrackSize.X = wPx;
                    info->ptMaxTrackSize.X = wPx;
                }
                if (spec.SizeToContent is WindowSizeToContent.Height or WindowSizeToContent.WidthAndHeight)
                {
                    info->ptMinTrackSize.Y = hPx;
                    info->ptMaxTrackSize.Y = hPx;
                }
            }
        }

        args.Handled = true;
        args.Result = 0;
    }

    // UWP 移植：Window.Activated 的事件参数是 Windows.UI.Core.WindowActivatedEventArgs。
    private void OnNativeActivated(object? sender, global::Windows.UI.Core.WindowActivatedEventArgs args)
    {
        bool isActive = args.WindowActivationState != global::Windows.UI.Core.CoreWindowActivationState.Deactivated;
        bool wasActive = IsActive;
        IsActive = isActive;
        IsVisible = true;
        if (isActive)
            ReassertFloatingWindowsForActivation(this);
        if (isActive && !wasActive)
            Activated?.Invoke(this, EventArgs.Empty);
        else if (!isActive && wasActive)
            Deactivated?.Invoke(this, EventArgs.Empty);
    }

    private static void ReassertFloatingWindowsForActivation(ReactorWindow activated)
    {
        var windows = ReactorApp.Windows;
        for (int i = 0; i < windows.Count; i++)
        {
            var candidate = windows[i];
            if (ReferenceEquals(candidate, activated) || candidate._disposed) continue;
            if (candidate.Spec.Level != WindowLevel.Floating) continue;
            candidate.ApplyWindowLevel(WindowLevel.Floating);
        }
    }

    private void OnNativeSizeChanged(object sender, Windows.UI.Core.WindowSizeChangedEventArgs args)
    {
        // Pure advisory dispatch. A throwing handler propagates to the
        // dispatcher's UnhandledException pipeline — the developer's bug
        // is theirs to see; wrapping it would just hide it.
        // Window.Bounds is already DIPs (the WinUI XAML rendering surface).
        var dip = (args.Size.Width, args.Size.Height);
        SizeChanged?.Invoke(this, new WindowDipSizeChangedEventArgs(dip, args));
    }

    // UWP 移植：AppWindow.Changed 在 UWP 不存在。位置/大小/状态变化统一由
    // WM_WINDOWPOSCHANGED 驱动（见 OnWindowMessage），承担原 OnAppWindowChanged
    // 的三项职责：位置缓存刷新、size-to-content 最大化告警复位、StateChanged 派发。
    // TryUpdatePositionCache 自带 epsilon 比较，纯大小变化不会误发 PositionChanged。
    // StateChanged 覆盖 minimize/maximize/restore（IsIconic/IsZoomed）；
    // FullScreen/CompactOverlay 状态在 UWP 永不出现（见 ResolveCurrentState）。
    private void OnWindowPosChanged()
    {
        TryUpdatePositionCache(raiseEvent: true);

        // The size-to-content maximized warning latches for one maximized spell.
        // This is the only root-independent observer of window state:
        // ApplySizeToContent's re-arm is driven by the root's SizeChanged /
        // LayoutUpdated handlers and returns at its own null-root guard, so with
        // no root attached (an Empty() tree) nothing on the content path can see
        // a restore and the next maximized spell would be silently suppressed.
        if (_sizeToContentMaximizedWarned && ResolveCurrentState() != WindowState.Maximized)
            _sizeToContentMaximizedWarned = false;

        var newState = ResolveCurrentState();
        var prev = (WindowState)Volatile.Read(ref _stateValue);
        if (newState != prev)
        {
            Volatile.Write(ref _stateValue, (int)newState);
            // Pure advisory dispatch. A throwing handler propagates to the
            // dispatcher; we've already updated _stateValue, so the framework
            // invariant is held regardless of whether the user crashes.
            StateChanged?.Invoke(this, newState);
        }
    }

    // UWP 移植：AppWindow.Closing 在 UWP 不存在，用户点 X / Alt+F4 没有可否决的关闭前
    // 事件（平台已决定隐藏视图）。替代路径是 ApplicationView.Consolidated：程序化
    // Close() 与用户关闭都会驱动公开 Closing 事件 + UseClosingGuard 谓词，但只有
    // 程序化 Close() 的 Cancel 能真的阻止关闭；Consolidated 路径下 Cancel 仅作通知
    // （见 OnAppViewConsolidated / FireClosing，语义差异登记在 B-006）。

    /// <summary>
    /// Records that a WinUI <c>TitleBar</c> control is mounted in this window's
    /// content. Set from the TitleBar element's mount path (see
    /// <c>RegisterWindowTitleBar</c> in Element.cs) for every TitleBar mount —
    /// including the <c>ExtendsContentIntoTitleBar=false</c> case where Reactor
    /// deliberately skips <c>SetTitleBar</c>. Drives
    /// <see cref="PrepareTitleBarForClose"/>. (issue #537)
    /// <para>Also captures the control itself, which is what <see cref="SyncTitleBarIcon"/>
    /// pushes the inherited icon to. Deliberately <b>not</b> reusing
    /// <see cref="_titleBarControl"/>: that reference is assigned only by
    /// <see cref="SetElementTitleBarHeight"/>, which <c>RegisterWindowTitleBar</c> skips
    /// entirely when <see cref="WindowSpec.ExtendsContentIntoTitleBar"/> is explicitly
    /// <c>false</c> (the native caption-height setter throws <c>ERROR_INVALID_STATE</c> on
    /// a non-extended window). Reusing it would leave the icon push a permanent no-op in
    /// that supported mode — the icon would be right at mount and then never track a
    /// <c>WindowSpec.Icon</c> change. Tracking separately also keeps this out of the
    /// height state machine, whose <c>sameControl</c> fast path would otherwise start
    /// skipping caption writes it previously performed.</para>
    /// </summary>
    /// <param name="control">The mounted WinUI <c>TitleBar</c> control.</param>
    internal void MarkTitleBarControlPresent(Windows.UI.Xaml.Controls.TitleBar control)
    {
        _titleBarControlPresent = true;
        _titleBarControlMounted = true;

        if (!_titleBarIconControls.Contains(control))
            _titleBarIconControls.Add(control);
    }

    /// <summary>
    /// Records that the window's <c>TitleBar</c> control has been unmounted:
    /// withdraws the <c>ExtendsContentIntoTitleBar</c> inference and the
    /// element's caption-height contribution, so a window that merely used to
    /// host a TitleBar is not left content-extended and tall forever.
    /// (issue #917)
    /// <para>
    /// Deliberately does <b>not</b> clear <see cref="_titleBarControlPresent"/>:
    /// that latch drives close-time teardown safety (issue #537), where the
    /// conservative "a control was mounted at some point" answer is the correct
    /// one.
    /// </para>
    /// </summary>
    /// <param name="unmounting">
    /// The control being unmounted, or <c>null</c> from a caller that does not know.
    /// Its entry is dropped, and the window-wide state below is withdrawn only once no
    /// mounted title bar remains.
    /// <para>That "only once none remain" is load-bearing, and subsumes an earlier
    /// identity check. A keyed or type replacement can mount the new <c>TitleBar</c>
    /// <em>before</em> unmounting the old one (<c>ChildReconciler</c>'s type-mismatch
    /// branch mounts the replacement subtree, then unmounts), so this call is often
    /// <em>stale</em>: the state already describes the replacement. Withdrawing it then
    /// would strand the live bar — losing the reference the icon push needs, and clearing
    /// <see cref="_titleBarControlMounted"/>, whose loss makes the next <c>ApplyChrome</c>
    /// resolve <c>spec.ExtendsContentIntoTitleBar ?? _titleBarControlMounted</c> to
    /// <c>false</c> and drop the window out of content-extended mode with a title bar
    /// still mounted.</para>
    /// </param>
    internal void ClearTitleBarControl(Windows.UI.Xaml.Controls.TitleBar? unmounting = null)
    {
        if (unmounting is null)
        {
            _titleBarIconControls.Clear();
        }
        else
        {
            _titleBarIconControls.Remove(unmounting);

            // Another title bar is still mounted, so the window-wide state below stays.
            if (_titleBarIconControls.Count > 0)
            {
                DropHeightContributionIfWrittenBy(unmounting);
                DropThemeDeclaration(unmounting);
                return;
            }
        }

        _titleBarControlMounted = false;
        _titleBarControl = null;
        _titleBarControlExplicitHeight = false;
        _titleBarControlHeightOwned = false;
        _elementTitleBarHeight = null;
        ApplyTitleBarHeight(warnWhenNotExtended: false);
        _titleBarThemeDeclarations.Clear();
        ApplyTitleBarTheme();
    }

    /// <summary>
    /// Withdraws the caption-theme declaration of a title bar that unmounts while other
    /// title bars remain; the most recent remaining declaration, if any, takes over.
    /// (issue #1297)
    /// </summary>
    private void DropThemeDeclaration(Windows.UI.Xaml.Controls.TitleBar? unmounting)
    {
        if (unmounting is null) return;
        var index = IndexOfThemeDeclaration(unmounting);
        if (index < 0) return;

        _titleBarThemeDeclarations.RemoveAt(index);
        ApplyTitleBarTheme();
    }

    private int IndexOfThemeDeclaration(FrameworkElement control)
    {
        for (var i = 0; i < _titleBarThemeDeclarations.Count; i++)
        {
            if (_titleBarThemeDeclarations[i].Control.TryGetTarget(out var existing)
                && ReferenceEquals(existing, control))
                return i;
        }
        return -1;
    }

    /// <summary>The most recent declaration from a title bar that is still alive.</summary>
    private WindowTitleBarTheme? CurrentElementTitleBarTheme()
    {
        for (var i = _titleBarThemeDeclarations.Count - 1; i >= 0; i--)
        {
            if (_titleBarThemeDeclarations[i].Control.TryGetTarget(out _))
                return _titleBarThemeDeclarations[i].Theme;
            _titleBarThemeDeclarations.RemoveAt(i);
        }
        return null;
    }

    /// <summary>
    /// Records the caption theme declared by a mounted <c>TitleBar(...)</c> element and
    /// applies it, unless <see cref="WindowSpec.TitleBarTheme"/> overrides it. Called from
    /// the element's mount/update path on every render, so it no-ops when nothing
    /// changed. A bar that changes its declaration becomes the most recent one; a bar
    /// that declares nothing withdraws only its own. (issue #1297)
    /// </summary>
    internal void SetElementTitleBarTheme(WindowTitleBarTheme? theme, FrameworkElement control)
    {
        var index = IndexOfThemeDeclaration(control);
        if (index >= 0 && _titleBarThemeDeclarations[index].Theme == theme) return;
        if (index < 0 && theme is null) return;

        if (index >= 0)
            _titleBarThemeDeclarations.RemoveAt(index);
        if (theme is { } declared)
            _titleBarThemeDeclarations.Add((new WeakReference<FrameworkElement>(control), declared));
        ApplyTitleBarTheme();
    }

    /// <summary>
    /// Recomputes the caption colours after the native content-extension flag was
    /// flipped directly. UWP's <c>ApplicationViewTitleBar</c> keeps alpha on the
    /// four button-background slots only while <c>ExtendViewIntoTitleBar</c> is
    /// true; <c>RegisterWindowTitleBar</c> writes that flag without going through
    /// <see cref="SetExtendViewIntoTitleBar"/>, so the theme that was resolved
    /// before the flip must be re-resolved or the caption buttons keep the opaque
    /// colour computed for the non-extended state.
    /// </summary>
    internal void RefreshTitleBarTheme() => ApplyTitleBarTheme();

    /// <summary>
    /// Writes the resolved caption theme onto the UWP system title bar
    /// (<c>ApplicationViewTitleBar</c> 的 12 个颜色槽)。UWP 没有
    /// <c>AppWindow.TitleBar.PreferredTheme</c>，颜色就是它的等价物。(issue #1297)
    /// <para>
    /// Resolution mirrors the caption height: an explicit
    /// <see cref="WindowSpec.TitleBarTheme"/> wins, otherwise the mounted
    /// <c>TitleBar(...)</c> element's declaration applies.
    /// </para>
    /// <para>
    /// <b>一次改色只算一次终态、只提交一次</b>：全方法最多一次
    /// <see cref="CommitTitleBarColors"/>，由 <c>UwpWindowOps.TitleBarColors.set</c>
    /// 在一个同步块里写齐 12 槽（终态相同则整体短路、0 写入）。旧实现有三条分支
    /// 各自提交、还会把缓存 baseline 写回去，既不是官方还原、也可能在同一次调用链
    /// 里出现两个中间帧。
    /// </para>
    /// </summary>
    /// <param name="forceRestore">
    /// <see cref="ResetTitleBarColors"/> 传 <c>true</c>：即便当前没有主题声明，也要按
    /// 官方 API 把 12 槽全部置 <c>null</c> 交回系统默认。普通重放传 <c>false</c>。
    /// </param>
    private void ApplyTitleBarTheme(bool forceRestore = false)
    {
        if (_disposed || !_titleBarThemeReady) return;

        var resolved = _specTitleBarTheme ?? CurrentElementTitleBarTheme();
        _appliedTitleBarTheme = resolved;

        // UWP 桥接：AppWindow.TitleBar.PreferredTheme（WinAppSDK 专属）在 UWP
        // 没有等价 API。这里用 ApplicationViewTitleBar 的 12 个颜色槽**近似模拟**
        // Light/Dark：调色板是固定 RGB，不会跟随系统主题切换、高对比度模式或
        // 用户强调色变化（平台 API 会）。UseDefaultAppMode/Legacy 写全 null
        // 交回系统默认，才真正由平台接管。语义差异已登记 BLOCKERS。
        //
        // 优先级：应用显式设过 TitleBarColors 后主题推导不再插手（应用的选择赢）。
        if (_titleBarColorsExplicit) return;

        var themed = ThemeToTitleBarColors(resolved, ExtendsContentIntoTitleBar);
        WindowTitleBarColors? terminal = themed;
        if (themed is null && (forceRestore || _titleBarColorsOwnedByReactor))
        {
            // 声明撤回 / Reset：官方还原。Microsoft Learn《Title bar customization》
            // "Setting a color property to null resets it to the default system color."
            // UWP 的 ApplicationViewTitleBar 只有 12 个属性、没有任何方法（无
            // ResetToDefault），所以「全 null 一次写齐」就是唯一正确的还原 API 用法。
            terminal = WindowTitleBarColors.SystemDefault;
        }

        // 无声明、框架也从未写过：不插手，保留应用自己设的颜色。
        if (terminal is not { } colors) return;

        _titleBarColorsOwnedByReactor = themed is not null;
        CommitTitleBarColors(colors);
    }

    /// <summary>
    /// 把声明式标题栏主题翻译成 UWP 的一整套颜色；返回 <c>null</c> 表示"不接管"
    /// （无声明，交还所有权），与 <see cref="WindowTitleBarColors.SystemDefault"/>
    /// （交回系统默认颜色）语义不同。
    /// </summary>
    internal static WindowTitleBarColors? ThemeToTitleBarColors(WindowTitleBarTheme? theme, bool extended) => theme switch
    {
        WindowTitleBarTheme.Light => ForTitleBarTheme(dark: false, extended),
        WindowTitleBarTheme.Dark => ForTitleBarTheme(dark: true, extended),
        WindowTitleBarTheme.Legacy or WindowTitleBarTheme.UseDefaultAppMode
            => WindowTitleBarColors.SystemDefault,
        _ => null,
    };

    private static WindowTitleBarColors ForTitleBarTheme(bool dark, bool extended)
    {
        static global::Windows.UI.Color Rgb(byte r, byte g, byte b)
            => global::Windows.UI.Color.FromArgb(255, r, g, b);
        // 只有 4 个按钮背景槽在扩展态保留 alpha；用半透明叠层模拟 WinUI 3 的
        // SubtleFill hover / pressed，而不是 UWP 那种实心灰块。
        static global::Windows.UI.Color Overlay(byte alpha, byte value)
            => global::Windows.UI.Color.FromArgb(alpha, value, value, value);

        var bg = dark ? Rgb(32, 32, 32) : Rgb(243, 243, 243);
        var fg = dark ? Rgb(243, 243, 243) : Rgb(32, 32, 32);
        var dim = dark ? Rgb(160, 160, 160) : Rgb(120, 120, 120);

        if (extended)
        {
            // WinUI 3 的 AppWindow.TitleBar.PreferredTheme 只切换系统按钮的
            // 前景/配色；标题栏背景由 Mica（或应用内容）提供，平台从不写一块
            // 不透明纯色。UWP 桥接若照非扩展态把 BackgroundColor /
            // InactiveBackgroundColor 写成 #FF202020，右上 caption 区域就会出现
            // 一块纯色矩形盖住云母 —— 即"三大金刚键的透明背景没了"。
            // 这两个槽留 null（官方文档：null = 交回系统默认，扩展态不绘制），
            // 只保留按钮背景透明 + 前景色 + 半透明 hover/pressed 叠层。
            return new WindowTitleBarColors(
                ForegroundColor: fg,
                ButtonBackgroundColor: global::Windows.UI.Colors.Transparent,
                ButtonForegroundColor: fg,
                ButtonHoverBackgroundColor: dark ? Overlay(0x18, 0xFF) : Overlay(0x14, 0x00),
                ButtonHoverForegroundColor: fg,
                ButtonPressedBackgroundColor: dark ? Overlay(0x28, 0xFF) : Overlay(0x20, 0x00),
                ButtonPressedForegroundColor: fg,
                InactiveForegroundColor: dim,
                ButtonInactiveBackgroundColor: global::Windows.UI.Colors.Transparent,
                ButtonInactiveForegroundColor: dim);
        }

        // 非扩展态：所有槽的 alpha 都会被忽略，#00FFFFFF 会被当成不透明白，
        // 所以按钮背景必须用与标题栏同色的实色。
        return new WindowTitleBarColors(
            BackgroundColor: bg,
            ForegroundColor: fg,
            ButtonBackgroundColor: bg,
            ButtonForegroundColor: fg,
            ButtonHoverBackgroundColor: dark ? Rgb(60, 60, 60) : Rgb(225, 225, 225),
            ButtonHoverForegroundColor: fg,
            ButtonPressedBackgroundColor: dark ? Rgb(80, 80, 80) : Rgb(205, 205, 205),
            ButtonPressedForegroundColor: fg,
            InactiveBackgroundColor: bg,
            InactiveForegroundColor: dim,
            ButtonInactiveBackgroundColor: bg,
            ButtonInactiveForegroundColor: dim);
    }

    /// <summary>
    /// Withdraws the caption-height contribution when the bar that supplied it is the one
    /// going away, while other title bars remain mounted.
    /// </summary>
    /// <remarks>
    /// The issue-#917 height state is a single slot — <c>_elementTitleBarHeight</c>,
    /// <see cref="_titleBarControl"/> and its two flags describe whichever bar wrote last.
    /// With several bars mounted, returning early to protect the others would otherwise
    /// leave the window sized to a bar that no longer exists, still holding a reference to
    /// it. Dropping the contribution is the honest state: nothing currently claims a
    /// height, and a remaining bar re-establishes its own on its next
    /// <c>SetElementTitleBarHeight</c>.
    /// <para>Deliberately does <em>not</em> promote another bar's height here. Which of
    /// several simultaneously-mounted bars should own the caption is an open question in
    /// the height design (today's answer is "the last one to write"), and inventing an
    /// answer inside an unmount path would settle it by accident.</para>
    /// </remarks>
    private void DropHeightContributionIfWrittenBy(Windows.UI.Xaml.Controls.TitleBar? unmounting)
    {
        if (unmounting is null || _titleBarControl is null) return;

        // A dead weak target counts as "the writer is gone" too.
        if (_titleBarControl.TryGetTarget(out var writer) && !ReferenceEquals(writer, unmounting))
            return;

        _titleBarControl = null;
        _titleBarControlExplicitHeight = false;
        _titleBarControlHeightOwned = false;
        _elementTitleBarHeight = null;
        ApplyTitleBarHeight(warnWhenNotExtended: false);
    }

    /// <summary>
    /// Records the caption height declared by the mounted <c>TitleBar(...)</c>
    /// element together with the control that declared it, and applies both
    /// halves. Called from the TitleBar element's mount/update path immediately
    /// after the <c>ExtendsContentIntoTitleBar</c> inference, which is the
    /// earliest point the native setter is legal. (issue #917)
    /// </summary>
    /// <param name="height">The element's <c>HeightOption</c>, or <c>null</c>.</param>
    /// <param name="control">The mounted WinUI <c>TitleBar</c> control.</param>
    /// <param name="controlHasExplicitHeight">
    /// <c>true</c> when the element carries an explicit <c>.Height(...)</c>
    /// modifier, which owns the control's height outright.
    /// </param>
    internal void SetElementTitleBarHeight(
        WindowTitleBarHeight? height,
        FrameworkElement? control,
        bool controlHasExplicitHeight)
    {
        // The element's Imperative entry runs on every render of the TitleBar,
        // but the native caption write is a COM call and the control write can
        // invalidate layout. Skip both when nothing that feeds them changed.
        // (issue #917 review)
        var sameControl = control is null
            ? _titleBarControl is null
            : _titleBarControl is not null
              && _titleBarControl.TryGetTarget(out var existing)
              && ReferenceEquals(existing, control);
        if (sameControl
            && _elementTitleBarHeight == height
            && _titleBarControlExplicitHeight == controlHasExplicitHeight)
            return;

        _elementTitleBarHeight = height;
        _titleBarControl = control is null ? null : new WeakReference<FrameworkElement>(control);
        _titleBarControlExplicitHeight = controlHasExplicitHeight;
        ApplyTitleBarHeight(warnWhenNotExtended: height is not null);
    }

    /// <summary>
    /// Writes the resolved caption height onto <c>AppWindow.TitleBar</c>. (issue #917)
    /// <para>
    /// Resolution mirrors <c>ExtendsContentIntoTitleBar</c>: an explicit
    /// <see cref="WindowSpec.TitleBarHeight"/> wins, otherwise the mounted
    /// <c>TitleBar(...)</c> element's declaration applies. When neither declares
    /// a value Reactor writes nothing — so an app that sets
    /// <c>PreferredHeightOption</c> imperatively keeps ownership — except to
    /// return a previously Reactor-applied value to
    /// <see cref="WindowTitleBarHeight.Standard"/>.
    /// </para>
    /// <para>
    /// The native setter throws <c>ERROR_INVALID_STATE</c> (0x8007139F) when the
    /// window is not content-extended, so the write is gated on
    /// <c>ExtendsContentIntoTitleBar</c>. A declared height on a window that
    /// never extends warns rather than throwing; it is re-applied automatically
    /// once a <c>TitleBar(...)</c> element flips the window into extended mode.
    /// </para>
    /// </summary>
    private void ApplyTitleBarHeight(bool warnWhenNotExtended)
    {
        var resolved = _specTitleBarHeight ?? _elementTitleBarHeight;
        if (resolved is null)
        {
            // No height is declared, so the invalid "height set on a
            // non-extended window" combination cannot hold — re-arm, or
            // re-declaring the height later would be a new invalid state that
            // never warned. Must happen before the early return below: an
            // invalid height is never applied, so _appliedTitleBarHeight stays
            // null and that return is exactly the path a removal takes.
            _warnedTitleBarHeightNotExtended = false;
            if (_appliedTitleBarHeight is null) return; // never declared — leave the app's value alone
            resolved = WindowTitleBarHeight.Standard;   // declaration removed — return to the default
        }

        bool extended;
        try { extended = ExtendsContentIntoTitleBar; }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.TitleBarHeight.state", ex);
            return;
        }

        if (!extended)
        {
            // Warn on entering the invalid combination, not on every re-apply.
            // ApplyChrome runs for any unequal spec, so an app that leaves
            // TitleBarHeight set on a non-extended window would otherwise emit
            // one release-visible warning per unrelated field change. Re-armed
            // below once the window is content-extended again.
            if (warnWhenNotExtended && !_warnedTitleBarHeightNotExtended)
            {
                _warnedTitleBarHeightNotExtended = true;
                Interlocked.Increment(ref TitleBarHeightNotExtendedWarningCountForTests);
                DiagnosticLog.Warning(
                    LogCategory.Hosting,
                    "ReactorWindow.TitleBarHeight",
                    _titleBarControlMounted
                        // A TitleBar is already rendered, so "render one" is not the
                        // remedy — the spec is forcing the window out of the mode the
                        // native setter requires. (issue #917 review)
                        ? "TitleBarHeight requires a content-extended window, but WindowSpec.ExtendsContentIntoTitleBar "
                          + "is explicitly false. Remove it (a TitleBar(...) element infers true) or set it to true. "
                          + "The height option was not applied."
                        : "TitleBarHeight requires a content-extended window; set WindowSpec.ExtendsContentIntoTitleBar = true "
                          + "or render a TitleBar(...) element. The height option was not applied.");
            }
            // The caption stayed Standard, so the control must not go tall either.
            _effectiveTitleBarHeight = WindowTitleBarHeight.Standard;
            SyncTitleBarControlHeight();
            return;
        }

        // Content-extended: the invalid combination is gone, so a later relapse
        // is a new edge and warns again.
        _warnedTitleBarHeightNotExtended = false;

        // UWP 移植：AppWindow.TitleBar.PreferredHeightOption（WinAppSDK 专属）在
        // UWP 不存在，原生高度写入降级为空转；状态簿记保留，控件侧仍由
        // SyncTitleBarControlHeight 对齐。
        _appliedTitleBarHeight = _specTitleBarHeight ?? _elementTitleBarHeight;
        _effectiveTitleBarHeight = resolved;

        SyncTitleBarControlHeight();
    }

    /// <summary>
    /// Sizes the mounted WinUI <c>TitleBar</c> control to the caption height
    /// Reactor actually applied. (issue #917)
    /// <para>
    /// The control does <b>not</b> track <c>AppWindow.TitleBar.PreferredHeightOption</c>
    /// — a tall caption over a 32 DIP control leaves the two visibly disagreeing —
    /// so Reactor pairs the two. An explicit <c>.Height(...)</c> on the element
    /// owns the control outright and is never touched, and Reactor only clears a
    /// height it set itself.
    /// </para>
    /// <para>
    /// Also called by the reconciler <em>after</em> inline modifiers have run
    /// (see <c>TitleBarElement.SyncControlHeightAfterModifiers</c>), so removing
    /// an explicit <c>.Height(...)</c> from a still-tall TitleBar falls back to
    /// the implied tall height rather than to auto.
    /// </para>
    /// </summary>
    internal void SyncTitleBarControlHeight()
    {
        if (_titleBarControlExplicitHeight) return;
        if (_titleBarControl is null || !_titleBarControl.TryGetTarget(out var control)) return;

        if (_effectiveTitleBarHeight == WindowTitleBarHeight.Tall)
        {
            // Runs after every render via the post-modifier hook; skip the DP
            // write (and the layout invalidation it triggers) when the control
            // already carries the height Reactor owns. Compared with a
            // sub-pixel tolerance rather than == because Height is a double DP
            // (and is NaN while unset, which correctly falls through to the
            // write since every NaN comparison is false). (issue #917 review)
            if (_titleBarControlHeightOwned
                && Math.Abs(control.Height - TitleBarElement.TallTitleBarControlHeight) < HeightEpsilon)
                return;
            control.Height = TitleBarElement.TallTitleBarControlHeight;
            _titleBarControlHeightOwned = true;
        }
        else if (_titleBarControlHeightOwned)
        {
            control.ClearValue(FrameworkElement.HeightProperty);
            _titleBarControlHeightOwned = false;
        }
    }

    /// <summary>Sub-pixel tolerance for comparing DIP heights. (issue #917)</summary>
    private const double HeightEpsilon = 0.01;

    /// <summary>
    /// Make a mounted WinUI <c>TitleBar</c> control safe to tear down, before
    /// the native window close runs. (issue #537)
    /// <para>
    /// The WinUI <c>Windows.UI.Xaml.Controls.TitleBar</c> control corrupts the
    /// heap (<c>STATUS_HEAP_CORRUPTION</c>, 0xC0000374) during its teardown when
    /// the window's <c>ExtendsContentIntoTitleBar</c> is <c>false</c> — the
    /// control is designed for the content-extended (custom title bar) mode and
    /// its caption-button / AppWindow interop is only released cleanly in that
    /// mode. Reactor lets an app set <c>ExtendsContentIntoTitleBar=false</c>
    /// while still rendering a <c>TitleBar(...)</c> element (in which case
    /// Reactor skips <c>SetTitleBar</c>), so the control reaches the unsafe
    /// teardown on close.
    /// </para>
    /// <para>
    /// Flipping the window back into the content-extended mode here — while the
    /// HWND and AppWindow are still fully alive, before <c>Window.Close()</c>
    /// initiates the native destroy — routes the control through its safe
    /// teardown path. The window is closing, so the (otherwise user-visible)
    /// chrome change has no effect, and the public <c>ExtendsContentIntoTitleBar</c>
    /// value the app observes during the window's life is unchanged. When no
    /// TitleBar control was ever mounted, or the window already extends, the flip
    /// is a no-op.
    /// </para>
    /// <para>
    /// Idempotent (guarded by <see cref="_titleBarTeardownPrepared"/>) so the
    /// many teardown paths that call it — <see cref="Close"/>, the owner-close
    /// cascade, the <c>OnAppWindowClosing</c> chrome/Alt+F4 path,
    /// <see cref="Dispose()"/>, and the <c>ReactorApp</c> exit prep — are all
    /// safe and never double-flip. The guard is only latched <em>after</em> a
    /// successful flip (or one mooted by an in-flight native teardown); any
    /// other flip failure leaves the window un-prepared so a later
    /// close/exit/dispose path retries rather than reaching the unsafe native
    /// teardown believing the prep is already done.
    /// </para>
    /// </summary>
    private void PrepareTitleBarForClose()
    {
        if (!_titleBarControlPresent || _titleBarTeardownPrepared) return;

        try
        {
            ExtendsContentIntoTitleBar = true;
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        {
            // The native teardown is already in flight: the TitleBar control is
            // no longer reachable and the flip is moot. Fall through and latch
            // the guard so overlapping paths don't retry into the same reentry.
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.TitleBarClosePrep", ex);
        }

        // Latch only after the flip actually succeeded (or was mooted by an
        // in-flight teardown above). A flip that throws any *other* exception
        // skips this line, leaving the window un-prepared so a later
        // close/exit/dispose path retries rather than reaching the unsafe native
        // teardown believing the prep is already done. (issue #537)
        _titleBarTeardownPrepared = true;
    }

    /// <summary>
    /// Make this window and every owned descendant's mounted WinUI
    /// <c>TitleBar</c> control safe to tear down, depth-first, before a native
    /// close. (issue #537)
    /// <para>
    /// The owner-close cascade and programmatic <see cref="Close"/> close owned
    /// children via the raw <c>Window.Close()</c> path, which does not raise
    /// <c>AppWindow.Closing</c> on the child — so the child's own cascade never
    /// runs and a grandchild's TitleBar would otherwise reach the unsafe
    /// teardown unprepared. Walking the owned tree here prepares every level.
    /// Idempotent per window (see <see cref="PrepareTitleBarForClose"/>), so
    /// overlapping close paths can't double-flip.
    /// </para>
    /// </summary>
    internal void PrepareTitleBarTreeForClose()
    {
        PrepareTitleBarForClose();

        var owned = OwnedWindows;
        for (int i = 0; i < owned.Count; i++)
        {
            var child = owned[i];
            if (child._disposed) continue;
            child.PrepareTitleBarTreeForClose();
        }
    }

    // ── UseClosingGuard registration ──────────────────────────────────
    private sealed class ClosingGuard
    {
        public Func<bool> CanClose { get; }
        public ClosingGuard(Func<bool> fn) { CanClose = fn; }
    }
    private readonly Lock _closingGuardsLock = new();
    private readonly List<ClosingGuard> _closingGuards = new();

    /// <summary>
    /// Register a synchronous "can the window close right now?" predicate.
    /// Returns an unregister token that must run during the calling
    /// component's cleanup. Multiple guards stack — any returning <c>false</c>
    /// cancels the close. (spec 036 §7 / §3.4)
    /// </summary>
    internal IDisposable RegisterClosingGuard(Func<bool> canClose)
    {
        ArgumentNullException.ThrowIfNull(canClose);
        var guard = new ClosingGuard(canClose);
        lock (_closingGuardsLock) { _closingGuards.Add(guard); }
        return new GuardToken(this, guard);
    }

    internal int ClosingGuardCountForTests
    {
        get { lock (_closingGuardsLock) { return _closingGuards.Count; } }
    }

    private sealed class GuardToken : IDisposable
    {
        private readonly ReactorWindow _owner;
        private ClosingGuard? _guard;
        public GuardToken(ReactorWindow owner, ClosingGuard guard) { _owner = owner; _guard = guard; }
        public void Dispose()
        {
            var g = Interlocked.Exchange(ref _guard, null);
            if (g is null) return;
            lock (_owner._closingGuardsLock) { _owner._closingGuards.Remove(g); }
        }
    }

    /// <summary>
    /// UWP 用户关闭信号：<c>ApplicationView.Consolidated</c>（点 X / Alt+F4 / 从最近使用
    /// 列表移除）。平台此时只是把视图从 shell 隐藏，Window 实例仍在且
    /// <c>Window.Closed</c> 不会触发，所以这里负责把框架的关闭链补齐。
    /// </summary>
    private void OnAppViewConsolidated(
        ApplicationView sender,
        global::Windows.UI.ViewManagement.ApplicationViewConsolidatedEventArgs args)
    {
        if (_disposed || _closeChainStarted) return;
        // 程序化 Close() 已经把 reason 定为 AppClosed 并跑过 Closing / Cancel 判定；
        // TryConsolidateAsync 送达的 Consolidated 只是那条关闭链的落地通知，不能把
        // 理由改回 UserClosed，更不能二次触发 Closing（否则守卫谓词/Cancel 计数翻倍）。
        if (!_nativeCloseRequested)
        {
            _closingReason = WindowCloseReason.UserClosed;
            // Consolidated 是"已经隐藏了"的通知，没有 Cancel 通道（WinUI 3 AppWindow.Closing
            // 的 veto 语义在 UWP 无等价物 —— 见 B-006）。仍然触发公开 Closing 事件让应用做
            // 收尾/记录，但不把 Cancel 当成能把窗口拉回来，避免框架谎称"关闭已取消"。
            FireClosing(WindowCloseReason.UserClosed, honorCancel: false);
        }
        OnNativeClosed(this, EventArgs.Empty);
    }

    /// <summary>
    /// 触发公开 <see cref="Closing"/> 事件并收纳 <c>RegisterClosingGuard</c> 谓词。
    /// 返回 <c>true</c> 表示允许继续关闭；<paramref name="honorCancel"/> 为 false 时只通知、
    /// 不否决（平台已不可逆地隐藏视图）。
    /// </summary>
    private bool FireClosing(WindowCloseReason reason, bool honorCancel = true)
    {
        var args = new WindowClosingEventArgs(reason);
        try { Closing?.Invoke(this, args); }
        finally
        {
            ClosingGuard[] guards;
            lock (_closingGuardsLock) { guards = _closingGuards.ToArray(); }
            foreach (var g in guards)
                if (!g.CanClose()) args.Cancel = true;
        }
        return !honorCancel || !args.Cancel;
    }

    // UWP 移植：Window.Closed 的事件参数是 object（无 WindowEventArgs 类型）。
    private void OnNativeClosed(object? sender, object args)
    {
        if (_disposed || _closeChainStarted) return;
        _closeChainStarted = true;

        // Save BEFORE disposing the host — at this point the HWND is still
        // alive but the close is irrevocable, so GetWindowPlacement returns
        // the user's last interactive size/position. Best-effort.
        TrySavePersistedPlacement();

        // try/finally so framework cleanup (RemoveOwned, UnregisterWindow,
        // Dispose) runs regardless of whether the user's Closed handler
        // throws. The user's exception still propagates to the dispatcher
        // (the developer sees their bug); but for the limp-along case where
        // the app sets Application.UnhandledException += (..., Handled = true)
        // we don't leave stale window references behind.
        try
        {
            Closed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            // Detach from the owner's child-list so a later owner-close cascade
            // doesn't iterate over an already-closed pointer. (spec 036 §9)
            var spec = _spec;
            spec.Owner?.RemoveOwned(this);

            ReactorApp.UnregisterWindow(this);
            Dispose();
        }
    }

    internal void OnHostContentRendered(UIElement? root)
    {
        if (_disposed) return;
        var spec = Volatile.Read(ref _spec);
        if (spec.IsMovableByBackground)
            AttachBackgroundDragRoot(root);
        else
            DetachBackgroundDragRoot();
        AttachSizeToContentRoot(spec, root as FrameworkElement);
    }

    private void AttachBackgroundDragRoot(UIElement? root)
    {
        if (ReferenceEquals(_backgroundDragRoot, root)) return;
        DetachBackgroundDragRoot();
        if (root is null) return;
        _backgroundDragHandler = OnBackgroundPointerPressed;
        root.PointerPressed += _backgroundDragHandler;
        _backgroundDragRoot = root;
    }

    private void DetachBackgroundDragRoot()
    {
        if (_backgroundDragRoot is not null && _backgroundDragHandler is not null)
            _backgroundDragRoot.PointerPressed -= _backgroundDragHandler;
        _backgroundDragRoot = null;
        _backgroundDragHandler = null;
    }

    private void AttachSizeToContentRoot(WindowSpec spec, FrameworkElement? root)
    {
        if (spec.SizeToContent == WindowSizeToContent.Manual)
        {
            DetachSizeToContentRoot();
            // Size-to-content is off, which ends any ignored-while-maximized
            // spell — re-arm so enabling it again reports. Deliberately here and
            // not inside DetachSizeToContentRoot: that also runs when the
            // reconciler merely swaps the root (below) while the window stays
            // maximized, and re-arming there would emit one warning per render.
            _sizeToContentMaximizedWarned = false;
            return;
        }

        if (root is null)
        {
            // Size-to-content is still on; the tree just rendered to nothing
            // (an Empty() root reconciles to a null control, as does a root that
            // is not a FrameworkElement). That is a detach, not the end of the
            // spell, so the latch is deliberately preserved — exactly as for the
            // root-replacement path below. Re-arming here would let a component
            // alternating Empty() with a real root warn once per render.
            DetachSizeToContentRoot();
            return;
        }

        if (!ReferenceEquals(_sizeToContentRoot, root))
        {
            DetachSizeToContentRoot();
            _sizeToContentSizeChangedHandler = (_, _) => ApplySizeToContent();
            _sizeToContentLayoutUpdatedHandler = (_, _) => ApplySizeToContent();
            root.SizeChanged += _sizeToContentSizeChangedHandler;
            root.LayoutUpdated += _sizeToContentLayoutUpdatedHandler;
            _sizeToContentRoot = root;
        }

        // SizeToContent is inherently one layout pass behind the initial content mount,
        // so apply after root layout settles; this can leave one frame at the initial size.
        ApplySizeToContent();
    }

    private void DetachSizeToContentRoot()
    {
        if (_sizeToContentRoot is not null)
        {
            if (_sizeToContentSizeChangedHandler is not null)
                _sizeToContentRoot.SizeChanged -= _sizeToContentSizeChangedHandler;
            if (_sizeToContentLayoutUpdatedHandler is not null)
                _sizeToContentRoot.LayoutUpdated -= _sizeToContentLayoutUpdatedHandler;
        }
        _sizeToContentRoot = null;
        _sizeToContentSizeChangedHandler = null;
        _sizeToContentLayoutUpdatedHandler = null;
    }

    private void OnBackgroundPointerPressed(object sender, PointerRoutedEventArgs args)
    {
        if (args.OriginalSource is DependencyObject source && !ShouldSuppressBackgroundDrag(source))
            BeginDragMove();
        // Deliberately do not mark handled: pointer/click semantics still bubble
        // for controls, tests, and accessibility (spec 054 §5.3 / R2).
    }

    internal static int SizeToContentMaximizedWarningCountForTests;

    // Edge-trigger for the title-bar-height "not extended" warning. ApplyChrome
    // re-applies on any unequal spec, so without this an app that keeps the
    // invalid combination would warn on every unrelated field change.
    private bool _warnedTitleBarHeightNotExtended;
    internal static int TitleBarHeightNotExtendedWarningCountForTests;

    internal void ApplySizeToContentForTests() => ApplySizeToContent();

    private void ApplySizeToContent()
    {
        var spec = Volatile.Read(ref _spec);
        // Size-to-content off: nothing to apply. Re-arming the maximized-warning
        // latch is AttachSizeToContentRoot's Manual branch's job, which ApplyChrome
        // reaches via OnHostContentRendered on every spec change. Doing it here too
        // would be redundant, and this method also runs for reasons unrelated to a
        // spec change.
        if (spec.SizeToContent == WindowSizeToContent.Manual) return;
        var root = _sizeToContentRoot;
        if (root is null || _sizeToContentApplying) return;

        if (ResolveCurrentState() == WindowState.Maximized)
        {
            // Warn on the edge into the ignored state, not on every layout pass.
            // LayoutUpdated drives this method continuously, and DiagnosticLog.Warning
            // is release-visible, so warning per pass would emit an unbounded ETW
            // stream for as long as the window stays maximized. Re-armed below once
            // it is restored, so a later maximize warns again.
            if (!_sizeToContentMaximizedWarned)
            {
                _sizeToContentMaximizedWarned = true;
                Interlocked.Increment(ref SizeToContentMaximizedWarningCountForTests);
                DiagnosticLog.Warning(LogCategory.Hosting, "ReactorWindow.SizeToContent", "SizeToContent is ignored while the window is maximized.");
            }
            return;
        }

        _sizeToContentMaximizedWarned = false;

        var desiredDip = ResolveSizeToContentDesiredDip(root);
        if (!(desiredDip.Width > 0) || !(desiredDip.Height > 0)) return;

        int desiredClientWidth = DipToPhysicalScalar(desiredDip.Width);
        int desiredClientHeight = DipToPhysicalScalar(desiredDip.Height);
        var rect = new RECT { Left = 0, Top = 0, Right = desiredClientWidth, Bottom = desiredClientHeight };
        long style = (long)NativeShell.GetWindowLongPtr(_hwnd, NativeShell.GWL_STYLE);
        long exStyle = (long)NativeShell.GetWindowLongPtr(_hwnd, NativeShell.GWL_EXSTYLE);
        _ = NativeShell.AdjustWindowRectExForDpi(ref rect, unchecked((uint)style), false, unchecked((uint)exStyle), Dpi == 0 ? 96 : Dpi);

        int targetWidth = Math.Max(1, rect.Right - rect.Left);
        int targetHeight = Math.Max(1, rect.Bottom - rect.Top);
        targetWidth = ClampPhysicalDimension(targetWidth, spec.MinWidth, spec.MaxWidth);
        targetHeight = ClampPhysicalDimension(targetHeight, spec.MinHeight, spec.MaxHeight);

        var current = _appWindow.Size;
        int nextWidth = spec.SizeToContent is WindowSizeToContent.Width or WindowSizeToContent.WidthAndHeight
            ? targetWidth
            : current.Width;
        int nextHeight = spec.SizeToContent is WindowSizeToContent.Height or WindowSizeToContent.WidthAndHeight
            ? targetHeight
            : current.Height;

        if (nextWidth == current.Width && nextHeight == current.Height) return;

        _sizeToContentApplying = true;
        try
        {
            SizeToContentApplyCountForTests++;
            _appWindow.Resize(new global::Windows.Graphics.SizeInt32(nextWidth, nextHeight));
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.SizeToContent.Resize", ex);
        }
        finally
        {
            _sizeToContentApplying = false;
        }
    }

    private int ClampPhysicalDimension(int value, double? minDip, double? maxDip)
    {
        if (minDip is { } min)
            value = Math.Max(value, DipToPhysicalScalar(min));
        if (maxDip is { } max)
            value = Math.Min(value, DipToPhysicalScalar(max));
        return value;
    }

    private static global::Windows.Foundation.Size ResolveSizeToContentDesiredDip(FrameworkElement root)
    {
        FrameworkElement target = root;
        if (root is ScrollViewer sv && sv.Content is FrameworkElement content)
            target = content;

        var desired = target.DesiredSize;
        double width = desired.Width > 0 ? desired.Width : target.ActualWidth;
        double height = desired.Height > 0 ? desired.Height : target.ActualHeight;
        return new global::Windows.Foundation.Size(width, height);
    }

    private static bool ShouldSuppressBackgroundDrag(DependencyObject source)
        => BackgroundDragSuppressorForTests(source) is not null;

    private static bool IsBuiltInInteractive(DependencyObject current)
        => current is ButtonBase
            or TextBox
            or PasswordBox
            or RichEditBox
            or Slider
            or Thumb
            or Selector
            or ListViewBase
            or ComboBox;

    // ── public mutators ───────────────────────────────────────────────

    /// <summary>
    /// Show and focus the window. UI-thread only. No-op after disposal.
    /// </summary>
    [UIThreadOnly]
    public void Activate()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(Activate));
        if (_disposed) return;
        _window.Activate();
        IsVisible = true;
    }

    /// <summary>
    /// Hide the window without closing. UI-thread only. No-op after disposal.
    /// </summary>
    [UIThreadOnly]
    public void Hide()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(Hide));
        if (_disposed) return;
        try { _appWindow.Hide(); }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Hide", ex); }
        IsVisible = false;
    }

    /// <summary>
    /// Show a previously hidden window. UI-thread only. No-op after disposal.
    /// </summary>
    [UIThreadOnly]
    public void Show()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(Show));
        if (_disposed) return;
        try { _appWindow.Show(); }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Show", ex); }
        IsVisible = true;
    }

    /// <summary>
    /// Close the window. UI-thread only. The <see cref="Closing"/> event
    /// (Phase 3) will run first; if any subscriber sets
    /// <see cref="WindowClosingEventArgs.Cancel"/> the close aborts.
    /// Idempotent — a second call after disposal is a no-op.
    /// </summary>
    [UIThreadOnly]
    public void Close()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(Close));
        if (_disposed) return;

        // 多视图：每个窗口绑定在自己的视图线程（ASTA）上，UWP 的 Window 是线程亲和的
        // WinRT 对象——从一个视图的线程关另一个视图的窗口，`_window.Close()` 抛
        // RPC_E_WRONG_THREAD (0x8001010E)。实测见 artifacts/p3-lifecycle。
        // 跨视图关闭一律排到目标窗口自己的队列上执行；本方法因此变成"请求关闭"。
        if (_viewQueue is { HasThreadAccess: false } queue)
        {
            queue.TryEnqueue(() =>
            {
                try { Close(); }
                catch (Exception ex) { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Close (cross-view)", ex); }
            });
            return;
        }

        _closingReason = WindowCloseReason.AppClosed;
        // 公开 Closing 事件（可 Cancel）+ RegisterClosingGuard 谓词。取消时不碰原生窗口、
        // 也不 latch _nativeCloseRequested，后续 Close() 仍能重试（WinUI 3 同语义）。
        if (!FireClosing(WindowCloseReason.AppClosed)) return;
        // Programmatic Window.Close() does not raise AppWindow.Closing in this
        // WinUI host, so the PrepareTitleBarForClose call in OnAppWindowClosing
        // never runs on this path. Do it here, before the native close, while
        // the AppWindow is still alive: a WinUI TitleBar mounted in an
        // ExtendsContentIntoTitleBar=false window corrupts the heap during its
        // teardown unless the window is flipped back into content-extended mode
        // first. Prepare the owned tree too — closing this window can tear down
        // owned descendants that likewise never see their own AppWindow.Closing.
        // Idempotent. (issue #537)
        PrepareTitleBarTreeForClose();
        CloseNativeWindowOnce();
    }

    /// <summary>
    /// Request the underlying native <see cref="Window.Close"/> at most once for
    /// this window, regardless of how many close paths converge on it
    /// (programmatic <see cref="Close"/>, the owner-close cascade, the
    /// <c>ReactorApp</c> exit prep). A redundant native close on a window whose
    /// teardown has already started re-enters native destroy and faults with an
    /// <c>ACCESS_VIOLATION</c> (0xC0000005) that corrupts later windows in the
    /// process — the multi-window batch teardown crash this guards. (issue #647)
    /// </summary>
    // <snippet:teardown-reentry-diagnostic>
    private void CloseNativeWindowOnce()
    {
        if (_disposed || _nativeCloseRequested) return;
        _nativeCloseRequested = true;

        // UWP：主视图上 Window.Close() 抛 InvalidOperationException
        // （"Closing main window is not allowed."，0x8000000E）。"关窗口"的编程等价是
        // ApplicationView.TryConsolidateAsync() —— 文档原话 "programmatic equivalent to
        // a user closing the app"，它把视图从 shell 隐藏而不是销毁 Window，也不终止进程。
        // 此前这里直接伪造 OnNativeClosed + 无条件 RequestEventLoopExit，把"关窗口"
        // 做成了"杀应用"，既击穿 ShutdownPolicy.Explicit / 托盘常驻，也让 Closing 取消
        // 形同虚设。现在关闭链交给 Consolidated → OnNativeClosed → UnregisterWindow →
        // EvaluateShutdownPolicy：默认 OnPrimaryWindowClosed 由 SafeExit() 退出；
        // Explicit / OnLastSurfaceClosed 则保留进程。
        if (ReferenceEquals(this, ReactorApp.PrimaryWindow) && _appView is { } av)
        {
            try
            {
                // 平台侧"最后一个视图关闭就终止应用"必须服从框架策略：只有
                // OnPrimaryWindowClosed 允许平台终止，否则 Explicit/托盘场景会被平台
                // 抢在 ShutdownPolicy 之前把进程杀掉。
                try
                {
                    ApplicationView.TerminateAppOnFinalViewClose =
                        ReactorApp.ShutdownPolicy == ShutdownPolicy.OnPrimaryWindowClosed;
                }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.TerminateAppOnFinalViewClose", ex);
                }

                var op = av.TryConsolidateAsync();
                // 平台不保证一定发 Consolidated（返回 false、松散注册环境等）。异步完成后
                // 若框架关闭链仍未启动，就补一次，避免 UnregisterWindow / ShutdownPolicy
                // 永远不跑；Consolidated 先到时 _closeChainStarted 会让这次补链变 no-op。
                op.Completed = (info, status) =>
                {
                    var queue = _viewQueue;
                    if (queue is null) return;
                    try
                    {
                        queue.TryEnqueue(() =>
                        {
                            if (_disposed || _closeChainStarted) return;
                            OnNativeClosed(this, EventArgs.Empty);
                        });
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.TryConsolidateAsync.Completed", ex);
                    }
                };
                return; // 不在调用栈里伪造 Closed，也不主动杀进程
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.TryConsolidateAsync", ex);
                // consolidate 不可用：落到下面 Window.Close() 兜底（次视图本来就走这里）。
            }
        }

        try { _window.Close(); }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Close", ex); }
        catch (InvalidOperationException ex) when (ex.HResult == UwpMainWindowCloseRefused)
        {
            // 平台明确拒绝关闭主视图（0x8000000E）。窗口还在屏幕上，不能假装已关掉；
            // 但框架侧关闭链仍要跑一次，让 EvaluateShutdownPolicy 按策略决定进程寿命
            // （默认策略会退出，Explicit 会保留进程并留下 B-006 登记的"窗口仍可见"限制）。
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Close (UWP main view refused)", ex);
            OnNativeClosed(_window, EventArgs.Empty);
        }
    }

    /// <summary>
    /// UWP 拒绝关闭主窗口时返回的 HRESULT：COR_E_INVALIDOPERATION (0x8000000E)。
    /// </summary>
    private const int UwpMainWindowCloseRefused = unchecked((int)0x8000000E);
    // </snippet:teardown-reentry-diagnostic>

    /// <summary>Force-save the current window placement when placement persistence is enabled.</summary>
    [UIThreadOnly]
    public void SavePlacement()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SavePlacement));
        if (_disposed) return;
        TrySavePersistedPlacement();
    }

    /// <summary>
    /// Diff <paramref name="next"/> against the current spec and apply only the
    /// fields that changed. UI-thread only.
    /// </summary>
    [UIThreadOnly]
    public void Update(WindowSpec next)
    {
        ArgumentNullException.ThrowIfNull(next);
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(Update));
        if (_disposed) throw new ObjectDisposedException(nameof(ReactorWindow));

        next.ValidateThrowing();

        // Warn on entering the condition, not on every Update. The throwing
        // invariants above must run every time, but this validation happens
        // ahead of the equality check below — so an app that keeps a chromeless,
        // non-draggable window while changing any other field (a title, an
        // opacity tween) would otherwise emit one ETW event per update for the
        // life of the window. Re-armed when the condition clears.
        if (!next.HasNoDragAffordance)
        {
            _warnedNoDragAffordance = false;
        }
        else if (!_warnedNoDragAffordance)
        {
            _warnedNoDragAffordance = true;
            next.WarnOnSuspiciousCombinations();
        }

        // Only re-apply chrome when something visible changed. Equality on the
        // record handles all simple scalar fields; reference-types (Icon,
        // Backdrop, Owner) compare by reference which is the right behavior here.
        var prev = _spec;
        Volatile.Write(ref _spec, next);
        // Issue #1291 — the error handler is host state, not chrome: apply it on its own
        // and keep a handler-only change (e.g. a fresh lambda) from re-applying chrome.
        bool handlerChanged = !Equals(prev.RenderErrorHandler, next.RenderErrorHandler);
        if (handlerChanged)
            _host.RenderErrorHandler = next.RenderErrorHandler;
        bool specChanged = handlerChanged
            ? !Equals(prev with { RenderErrorHandler = null }, next with { RenderErrorHandler = null })
            : !Equals(prev, next);
        if (specChanged)
        {
            ApplyChrome(next, isInitial: false);
            // Re-seed backdrop default in case Update changed it. The next
            // render-pass Apply call will pick up the new default if the
            // tree carries no Backdrop modifier of its own. (spec 036 §3.3)
            if (!Equals(prev.Backdrop, next.Backdrop))
                _host.BackdropApplier.SetWindowDefault(next.Backdrop);
            // When the aspect-ratio lock changed to a new non-null value,
            // immediately resize the window to conform — otherwise the new
            // ratio only takes effect on the next interactive resize, which
            // looks broken from the user's perspective. Also re-conform
            // when only the basis flipped (Window ↔ Client) but the ratio
            // stayed the same — switching from window-rect to client-rect
            // at 1:1 means the window must grow vertically to keep the
            // client area square.
            bool aspectChanged = !Nullable.Equals(prev.AspectRatio, next.AspectRatio);
            bool basisChanged = prev.AspectRatioBasis != next.AspectRatioBasis && next.AspectRatio is not null;
            if (aspectChanged || basisChanged)
                ConformToAspectRatio(aspectChanged ? prev.AspectRatio : null, next.AspectRatio);
        }
    }

    /// <summary>Resize to <paramref name="width"/> x <paramref name="height"/> DIPs. UI-thread only.</summary>
    [UIThreadOnly]
    public void SetSize(double width, double height)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetSize));
        if (_disposed) return;
        if (!(width > 0) || !(height > 0))
            throw new ArgumentOutOfRangeException(nameof(width), "Width and height must be positive.");
        // SetSize counts as a "user resize" — once the app code resizes, the
        // first-DPI re-apply path stops fighting it. (spec 036 §5.1)
        _userResized = true;
        try { _appWindow.Resize(DipToPhysicalSize(width, height)); }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.SetSize", ex); }
    }

    /// <summary>
    /// Move to <paramref name="x"/>,<paramref name="y"/> DIPs. UI-thread only.
    /// </summary>
    /// <remarks>
    /// The DIP→physical conversion uses the <b>current window's</b> DPI. On
    /// mixed-DPI multi-monitor setups, moving across to a monitor with a
    /// different scale factor can land at a slightly different physical
    /// position than a caller expects, because Windows virtual-screen
    /// coordinates are physical pixels with no global DIP coordinate space.
    /// For predictable cross-monitor placement, prefer <see cref="CenterOnScreen"/>
    /// (which resolves against the destination <c>DisplayArea</c>) or
    /// move in two steps — <c>SetPosition</c> onto the target monitor, then
    /// adjust within it. (spec 036 §5.2)
    /// </remarks>
    [UIThreadOnly]
    public void SetPosition(double x, double y)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetPosition));
        if (_disposed) return;
        try
        {
            _appWindow.Move(DipToPhysicalPoint(x, y));
            TryUpdatePositionCache(raiseEvent: true);
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.SetPosition", ex); }
    }

    /// <summary>
    /// Move the window to an absolute <b>screen-physical</b> pixel position,
    /// skipping the DIP round-trip performed by <see cref="SetPosition"/>.
    /// </summary>
    /// <remarks>
    /// UWP 移植：WinUI 3 的 <c>AppWindow.Move(PointInt32)</c> 在 UWP <b>无等价 API</b>，
    /// <c>UwpWindowOps.Move</c> 已降级为一次性告警 no-op（B-004）。保留本入口只是
    /// 维持调用点形状；物理像素坐标同样不会生效，调用方不要依赖它定位窗口。
    /// 可用替代：<c>WindowSpec.StartPosition</c> / <c>CenterOnScreen()</c> 的启动定位。
    /// </remarks>
    [UIThreadOnly]
    public void SetPositionPhysical(int x, int y)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetPositionPhysical));
        if (_disposed) return;
        try
        {
            _appWindow.Move(new global::Windows.Graphics.PointInt32(x, y));
            TryUpdatePositionCache(raiseEvent: true);
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.SetPositionPhysical", ex); }
    }

    /// <summary>Set the window caption text.</summary>
    /// <remarks>
    /// UWP 移植：<c>Windows.UI.Xaml.Window</c> 没有 <c>Title</c> 属性（WinUI 3 经由
    /// <c>AppWindow.Title</c> 设置），这里走 <c>ApplicationView.Title</c>，与构造期
    /// <c>ApplyChrome</c> 的写法一致；不再用 Win32 <c>SetWindowText</c> 改 CoreWindow
    /// 子 HWND。同步写回 <see cref="Spec"/>，避免后续
    /// <c>Update</c>/<c>ApplyChrome</c> 用旧标题覆盖本次设置。
    /// </remarks>
    [UIThreadOnly]
    public void SetTitle(string title)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetTitle));
        if (_disposed) return;
        var value = title ?? string.Empty;
        var prev = Volatile.Read(ref _spec);
        if (!string.Equals(prev.Title, value, StringComparison.Ordinal))
            Volatile.Write(ref _spec, prev with { Title = value });
        // 传应用显示名 / 空串都表示「恢复平台默认」，写空串清掉先前的自定义视图标题；
        // 直接把显示名写进去会让系统文本变成 "App - App"（见 ResolveUwpViewTitle）。
        try { if (_appView is { } av) av.Title = ResolveUwpViewTitle(value) ?? string.Empty; }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.SetTitle", ex); }
    }

    /// <summary>桥接 UWP 扩展标题栏 API（AppWindow.TitleBar.ExtendsContentIntoTitleBar 的 UWP 等价）。</summary>
    /// <remarks>
    /// 命令式设置会同步写回 <see cref="Spec"/>：ApplyChrome 每次用
    /// <c>spec.ExtendsContentIntoTitleBar ?? _titleBarControlMounted</c> 重放扩展态，
    /// 不写回的话，之后任何一次 <see cref="Update"/>（哪怕只改标题）都会把这里设的值
    /// 打回 false —— 命令式入口就形同虚设。与 <see cref="SetTitle"/> 的写回语义一致。
    /// </remarks>
    public void SetExtendViewIntoTitleBar(bool value)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetExtendViewIntoTitleBar));
        if (_disposed) return;
        var prev = Volatile.Read(ref _spec);
        if (prev.ExtendsContentIntoTitleBar != value)
            Volatile.Write(ref _spec, prev with { ExtendsContentIntoTitleBar = value });
        _appWindow.ExtendViewIntoTitleBar = value;
        // 扩展态决定按钮背景能否用透明色（非扩展态 alpha 被平台忽略）。切换后必须
        // 让主题推导重算一次，否则公开入口直接切换时按钮背景会停留在上一态的颜色。
        ApplyTitleBarTheme();
    }

    /// <summary>
    /// 把某个 UI 元素声明为自定义标题栏的拖拽/系统菜单区域
    /// （<c>Windows.UI.Xaml.Window.SetTitleBar</c>）。
    /// </summary>
    /// <remarks>
    /// <para>UWP 契约：完全自定义模式下 <see cref="ExtendsContentIntoTitleBar"/>
    /// 须为 <c>true</c> 该拖拽区才生效。本方法<b>不会</b>自动改扩展态，调用方需先调
    /// <see cref="SetExtendViewIntoTitleBar"/><c>(true)</c>；框架自己挂载
    /// <c>TitleBar(...)</c> 元素的路径已在调用前显式置位。</para>
    /// <para>调用后系统接管该元素及其子树的指针输入（拖拽移动窗口、右键系统菜单、
    /// 双击最大化），应用不再收到这些元素的 pointer input。交互式控件不要作为它的
    /// 子元素，须以更高 z-order 叠放在它之上；拖拽区元素本身要可命中测试
    /// （例如 Grid 需设 <c>Background="Transparent"</c>）。</para>
    /// <para>传 <c>null</c> 是官方的拖拽区还原入口：Microsoft Learn《Title bar
    /// customization》"You can also pass <c>null</c> as the parameter to
    /// SetTitleBar and set ExtendViewIntoTitleBar to <c>false</c> to revert to the
    /// default system title bar"。完整还原请直接调 <see cref="ResetTitleBar"/>，
    /// 它会一次做完三件事（撤拖拽区 / 关扩展 / 颜色交回系统默认）。</para>
    /// </remarks>
    public void SetTitleBar(UIElement? titleBar)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetTitleBar));
        if (_disposed) return;
        _appWindow.SetTitleBar(titleBar);
    }

    /// <summary>
    /// UWP 桥接：系统标题栏的 12 个颜色槽（<c>ApplicationViewTitleBar</c>），
    /// 对应 WinUI 3 <c>AppWindow.TitleBar</c> 的各颜色属性。
    /// </summary>
    /// <remarks>
    /// <para>setter 一次提交写齐全 12 个槽（整组终态没变则整体短路、不碰平台）：
    /// <c>null</c> 表示该槽交回系统默认颜色。设过之后
    /// 声明式 <see cref="WindowSpec.TitleBarTheme"/> 不再覆盖应用的选择；调
    /// <see cref="ResetTitleBarColors"/> 可交还主题/系统接管。</para>
    /// <para>关闭按钮的 hover/pressed 背景由系统强制接管，写入不生效。</para>
    /// </remarks>
    /// <summary>
    /// 窗口背景材质的命令式入口（UWP 桥接）。与 <see cref="TitleBarColors"/> 同风格：
    /// 立即应用并同步写回 <see cref="Spec"/>，否则后续 <see cref="Update"/> 会用旧
    /// <c>WindowSpec.Backdrop</c> 把材质打回去。声明式入口是
    /// <c>WindowSpec.Backdrop</c> 与 DSL 的 <c>Backdrop(...)</c> 修饰符；树级修饰符
    /// 依旧优先，会在下一次 render pass 覆盖这里的值。
    /// </summary>
    public BackdropChoice? Backdrop
    {
        get => Volatile.Read(ref _spec).Backdrop;
        set
        {
            ThreadAffinity.ThrowIfNotOnUIThread("set_Backdrop");
            if (_disposed) return;
            var prev = Volatile.Read(ref _spec);
            if (!Equals(prev.Backdrop, value))
                Volatile.Write(ref _spec, prev with { Backdrop = value });
            _host.BackdropApplier.SetWindowDefault(value);
            _host.BackdropApplier.Apply(value);
        }
    }

    public WindowTitleBarColors TitleBarColors
    {
        get => _disposed ? WindowTitleBarColors.SystemDefault : _appWindow.TitleBarColors;
        set
        {
            ThreadAffinity.ThrowIfNotOnUIThread("set_TitleBarColors");
            if (_disposed) return;
            _titleBarColorsExplicit = true;
            CommitTitleBarColors(value);
        }
    }

    /// <summary>
    /// 把标题栏颜色交回系统默认，并撤销应用的显式接管。
    /// </summary>
    /// <remarks>
    /// <b>官方 UWP 还原 API</b>（Microsoft Learn《Title bar customization - UWP applications》
    /// 与《ApplicationViewTitleBar Class》成员页核实，2026-11-05）：
    /// <list type="bullet">
    /// <item><c>ApplicationViewTitleBar</c> 只有 12 个可读写颜色属性、<b>没有任何方法</b>，
    /// 不存在 <c>ResetToDefault()</c> —— 那是 Windows App SDK / WinUI 3 的
    /// <c>AppWindowTitleBar.ResetToDefault()</c>，UWP 里调不到。</item>
    /// <item>"Setting a color property to <c>null</c> resets it to the default system
    /// color." → 颜色还原就是把 12 个槽全部置 <c>null</c>，即
    /// <see cref="WindowTitleBarColors.SystemDefault"/>。</item>
    /// <item>"If you set any title bar color, we recommend that you explicitly set all
    /// the colors." → 一次整组写齐，不留半个旧值。</item>
    /// </list>
    /// 旧实现写回的是启动时缓存的 baseline（可能是应用自己的自定义色），既不是官方
    /// 还原、也可能把陈旧的调色板重新贴回标题栏；且 baseline 分支与主题分支各自提交，
    /// 一次 Reset 可能落两个中间帧。现在只算一次终态、只做一次整组提交。
    /// 若窗口仍声明了 <c>TitleBarTheme</c>，终态按声明的主题调色板（框架仍在接管）；
    /// 否则就是 12 槽全 null 的系统默认。
    /// </remarks>
    public void ResetTitleBarColors()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(ResetTitleBarColors));
        if (_disposed) return;
        _titleBarColorsExplicit = false;

        if (!_titleBarThemeReady)
        {
            _titleBarColorsOwnedByReactor = false;
            CommitTitleBarColors(WindowTitleBarColors.SystemDefault);
            return;
        }
        ApplyTitleBarTheme(forceRestore: true);
    }

    /// <summary>
    /// 按官方步骤把整个标题栏还原成<b>系统默认标题栏</b>（不只是颜色）。
    /// Microsoft Learn《Title bar customization》：
    /// "You can also pass <c>null</c> as the parameter to SetTitleBar and set
    /// ExtendViewIntoTitleBar to <c>false</c> to revert to the default system title bar."
    /// </summary>
    /// <remarks>
    /// 三件事一次做完：撤掉自定义拖拽区、关闭内容扩展、把 12 个颜色槽全部置
    /// <c>null</c>。颜色仍然只走 <see cref="CommitTitleBarColors"/> 的<b>单次</b>整组
    /// 提交 —— 这里刻意不调 <see cref="SetExtendViewIntoTitleBar"/>（它会触发一次
    /// <c>ApplyTitleBarTheme</c>，导致颜色被提交两次），而是直接写平台属性与 spec。
    /// 调用方若挂载过 <c>TitleBar(...)</c> 元素，应先卸载它，否则下一次 render 的
    /// <c>RegisterWithWindow</c> 会重新把扩展态和拖拽区装回去。
    /// </remarks>
    public void ResetTitleBar()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(ResetTitleBar));
        if (_disposed) return;

        _appWindow.SetTitleBar(null);
        _appWindow.ExtendViewIntoTitleBar = false;
        var prev = Volatile.Read(ref _spec);
        if (prev.ExtendsContentIntoTitleBar != false || prev.TitleBarTheme is not null)
            Volatile.Write(ref _spec, prev with
            {
                ExtendsContentIntoTitleBar = false,
                TitleBarTheme = null,
            });
        _specTitleBarTheme = null;
        _titleBarThemeDeclarations.Clear();
        _appliedTitleBarTheme = null;

        _titleBarColorsExplicit = false;
        _titleBarColorsOwnedByReactor = false;
        CommitTitleBarColors(WindowTitleBarColors.SystemDefault);
    }

    /// <summary>
    /// 标题栏颜色的**唯一提交点**。所有改色路径（显式设色 / 主题推导 / Reset /
    /// 扩展态切换 / ApplyChrome 重放）都经这里，保证一次逻辑改色只有一次提交。
    /// 整组终态交给 <c>UwpWindowOps</c>：读回 12 槽比对，相同则 0 写入，不同则
    /// 一个同步块内一次写齐 12 槽。框架侧不做逐槽处理，也不分阶段补写。
    /// </summary>
    private void CommitTitleBarColors(WindowTitleBarColors colors)
        => _appWindow.TitleBarColors = colors;

    /// <summary>
    /// 诊断累计值：本窗口对 <c>ApplicationViewTitleBar</c> 颜色槽的**实际写入**次数。
    /// 一次提交固定写齐 12 槽；终态相同的调用被短路记 0。
    /// </summary>
    public long TitleBarColorSlotWrites => _appWindow.ColorSlotWrites;

    /// <summary>
    /// 诊断累计值：整组提交次数（每次提交一次写齐 12 槽，终态相同不计数）。
    /// 用于证明"一次逻辑改色 = 一次提交"，不参与业务逻辑。
    /// </summary>
    public long TitleBarColorCommits => _appWindow.ColorCommits;

    /// <summary>
    /// UWP 桥接：窗口几何（<c>Windows.UI.Xaml.Window.Bounds</c> /
    /// <c>ApplicationView.VisibleBounds</c>）+ 标题栏拖拽区布局度量
    /// （<c>CoreApplicationViewTitleBar.Height</c> /
    /// <c>SystemOverlayLeftInset</c> / <c>SystemOverlayRightInset</c>）。
    /// </summary>
    public WindowTitleBarMetrics TitleBarMetrics => _appWindow.Metrics;

    /// <summary>
    /// UWP 桥接：<c>ApplicationView</c> 只读状态 + <c>Window.Visible</c> 的一次性快照。
    /// UWP 没有 WinUI 3 <c>AppWindow.Changed</c> 那种统一通知，需要时主动读；
    /// 变更通知见 <see cref="VisibleBoundsChanged"/> / <see cref="VisibilityChanged"/>。
    /// </summary>
    public WindowViewState ViewState => _disposed ? default : _appWindow.ViewState;

    /// <summary>平台权威可见性（<c>Windows.UI.Xaml.Window.Visible</c>），区别于框架簿记 <see cref="IsVisible"/>。</summary>
    public bool NativeWindowVisible
    {
        get
        {
            if (_disposed) return false;
            try { return _window.Visible; }
            catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.NativeWindowVisible", ex);
                return false;
            }
        }
    }

    /// <summary>能力探测：当前设备是否支持指定视图模式（例如 <c>CompactOverlay</c>）。</summary>
    public bool IsViewModeSupported(ApplicationViewMode mode) => _appWindow.IsViewModeSupported(mode);

    /// <summary>
    /// 命令式设置窗口最小尺寸（DIP）。平台会夹到 192x48..500x500 有效像素，
    /// 且无读侧 API —— 调用成功不等于系统已接受，见 B-008。声明式
    /// <c>WindowSpec.MinWidth/MinHeight</c> 会在构造期 / <c>Update</c> 时自动调用它。
    /// </summary>
    [UIThreadOnly]
    public void SetPreferredMinSize(double width, double height)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetPreferredMinSize));
        if (_disposed) return;
        if (width < 0 || height < 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Minimum size must be non-negative; (0,0) resets to system default.");
        _appWindow.SetPreferredMinSize(width, height);
    }

    /// <summary>撤销最小尺寸声明，交回系统默认。</summary>
    [UIThreadOnly]
    public void ResetPreferredMinSize()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(ResetPreferredMinSize));
        if (_disposed) return;
        _appWindow.ResetPreferredMinSize();
    }

    /// <summary>UWP 平台能力：本窗口是否允许被截图/录屏（WinUI 3 <c>AppWindow</c> 无对应属性）。</summary>
    public bool IsScreenCaptureEnabled
    {
        get => _disposed || _appWindow.IsScreenCaptureEnabled;
        set
        {
            ThreadAffinity.ThrowIfNotOnUIThread("set_IsScreenCaptureEnabled");
            if (_disposed) return;
            _appWindow.IsScreenCaptureEnabled = value;
        }
    }

    /// <summary>视图持久化标识（<c>ApplicationView.PersistedStateId</c>），对应 <c>WindowSpec.PersistenceId</c>。</summary>
    public string PersistedStateId
    {
        get => _disposed ? string.Empty : _appWindow.PersistedStateId;
        set
        {
            ThreadAffinity.ThrowIfNotOnUIThread("set_PersistedStateId");
            if (_disposed) return;
            _appWindow.PersistedStateId = value ?? string.Empty;
        }
    }

    /// <summary>布局边界模式：<c>UseVisible</c>（默认）/ <c>UseCoreWindow</c>。</summary>
    public ApplicationViewBoundsMode DesiredBoundsMode
    {
        get => _disposed ? default : _appWindow.DesiredBoundsMode;
        set
        {
            ThreadAffinity.ThrowIfNotOnUIThread("set_DesiredBoundsMode");
            if (_disposed) return;
            _appWindow.DesiredBoundsMode = value;
        }
    }

    /// <summary>全屏时系统边缘手势覆盖层策略（<c>Standard</c> / <c>Minimal</c>）。</summary>
    public FullScreenSystemOverlayMode FullScreenSystemOverlayMode
    {
        get => _disposed ? default : _appWindow.FullScreenSystemOverlayMode;
        set
        {
            ThreadAffinity.ThrowIfNotOnUIThread("set_FullScreenSystemOverlayMode");
            if (_disposed) return;
            _appWindow.FullScreenSystemOverlayMode = value;
        }
    }

    /// <summary>全屏时重新显示标准系统 UI（标题栏等）。</summary>
    [UIThreadOnly]
    public void ShowStandardSystemOverlays()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(ShowStandardSystemOverlays));
        if (_disposed) return;
        _appWindow.ShowStandardSystemOverlays();
    }

    /// <summary>
    /// UWP 桥接：启动几何（<c>ApplicationView.PreferredLaunchViewSize</c> +
    /// <c>PreferredLaunchWindowingMode</c>），静态设置，须在首个窗口
    /// <c>Activate()</c> 之前调用（通常在 OnLaunched 早期）。
    /// </summary>
    public static void SetPreferredLaunchSize(double width, double height)
    {
        if (!(width > 0) || !(height > 0))
            throw new ArgumentOutOfRangeException(nameof(width), "Width and height must be positive.");
        try
        {
            ApplicationView.PreferredLaunchWindowingMode =
                ApplicationViewWindowingMode.PreferredLaunchViewSize;
            ApplicationView.PreferredLaunchViewSize =
                new global::Windows.Foundation.Size(width, height);
        }
        catch (Exception ex)
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.SetPreferredLaunchSize", ex);
        }
    }

    /// <summary>读回当前进程的下次启动几何与其窗口化模式。</summary>
    public static (double Width, double Height, ApplicationViewWindowingMode Mode) GetPreferredLaunch()
    {
        try
        {
            var size = ApplicationView.PreferredLaunchViewSize;
            return (size.Width, size.Height, ApplicationView.PreferredLaunchWindowingMode);
        }
        catch (Exception ex)
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.GetPreferredLaunch", ex);
            return (0, 0, ApplicationViewWindowingMode.Auto);
        }
    }

    /// <summary>撤销启动几何声明，交回 Windows 自动选择窗口尺寸。</summary>
    public static void ResetPreferredLaunch()
    {
        try { ApplicationView.PreferredLaunchWindowingMode = ApplicationViewWindowingMode.Auto; }
        catch (Exception ex)
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ResetPreferredLaunch", ex);
        }
    }

    private void OnTitleBarLayoutMetricsChanged(
        global::Windows.ApplicationModel.Core.CoreApplicationViewTitleBar sender, object args)
    {
        TitleBarLayoutMetricsChanged?.Invoke(this, _appWindow.Metrics);
    }

    private void OnTitleBarVisibilityChanged(
        global::Windows.ApplicationModel.Core.CoreApplicationViewTitleBar sender, object args)
    {
        TitleBarVisibilityChanged?.Invoke(this, sender.IsVisible);
    }

    private void OnAppViewVisibleBoundsChanged(
        global::Windows.UI.ViewManagement.ApplicationView sender, object args)
    {
        // VisibleBounds 变化时把当前几何快照一并转给订阅者，省一次跨对象读取。
        VisibleBoundsChanged?.Invoke(this, _appWindow.Metrics);
    }

    private void OnNativeVisibilityChanged(object sender, global::Windows.UI.Core.VisibilityChangedEventArgs args)
    {
        // 只转发平台真值，不覆写 IsVisible 簿记：UWP 的 Hide()/Show() 是 no-op，
        // 框架那两位表达的是"应用请求过什么"，与"平台实际是否可见"不是一回事。
        VisibilityChanged?.Invoke(this, args.Visible);
    }

    /// <summary>Set or clear the width/height aspect lock used during interactive resize.</summary>
    [UIThreadOnly]
    public void SetAspectRatio(double? ratio)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetAspectRatio));
        if (_disposed) return;
        ValidateAspectRatio(ratio, Volatile.Read(ref _spec).ResizeMode);
        var prev = Volatile.Read(ref _spec);
        Volatile.Write(ref _spec, prev with { AspectRatio = ratio });
        ConformToAspectRatio(prev.AspectRatio, ratio);
    }

    /// <summary>
    /// When the aspect-ratio lock changes to a non-null value (either from
    /// null or from a different ratio), immediately resize the window so its
    /// current dimensions conform to the new ratio. Width is preserved and
    /// height is recomputed (<c>height = width / ratio</c>) — matches the
    /// width-master convention used in the WM_SIZING handler for side-edge
    /// drags. Clamps the new height against <c>MinHeight</c>/<c>MaxHeight</c>
    /// constraints. No-op when the new ratio is null, invalid, the same as
    /// the previous (or close enough), or the window is already conforming.
    /// </summary>
    private void ConformToAspectRatio(double? prevRatio, double? newRatio)
    {
        if (newRatio is not double ratio) return;
        if (!(ratio > 0.0) || !double.IsFinite(ratio)) return;
        if (prevRatio is double p && Math.Abs(p - ratio) < 0.0001) return;
        try
        {
            var current = _appWindow.Size;
            if (current.Width <= 0 || current.Height <= 0) return;
            var spec = _spec;
            // See ApplyAspectRatioSizing for the ExtendsContentIntoTitleBar
            // rationale — Client basis is ambiguous when the app paints
            // into the title bar, so fall back to Window basis.
            bool useClientBasis = spec.AspectRatioBasis == AspectRatioBasis.Client
                && !ExtendsContentIntoTitleBar;
            var (chromeH, chromeV) = useClientBasis ? ComputeChromeInset() : (0, 0);
            int clientW = Math.Max(1, current.Width - chromeH);
            int clientH = Math.Max(1, current.Height - chromeV);
            var currentRatio = (double)clientW / clientH;
            if (Math.Abs(currentRatio - ratio) < 0.001) return;

            int newHeight = Math.Max(1, (int)Math.Round(clientW / ratio) + chromeV);
            newHeight = ClampPhysicalDimension(newHeight, spec.MinHeight, spec.MaxHeight);
            _userResized = true;
            _appWindow.Resize(new global::Windows.Graphics.SizeInt32(current.Width, newHeight));
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ConformToAspectRatio", ex);
        }
    }

    private int _dragMoveActive; // 0 = idle, 1 = drag-in-progress

    /// <summary>Begin a window drag/move loop as if the title bar had been clicked-and-dragged.</summary>
    /// <remarks>
    /// Call from a left-button <c>PointerPressed</c> handler. We snapshot the
    /// initial cursor + window screen position, then run a dispatcher timer
    /// that polls <c>GetCursorPos</c> at ~60Hz and calls <c>AppWindow.Move</c>
    /// until <c>GetAsyncKeyState(VK_LBUTTON)</c> reports the button is no
    /// longer pressed. The timer-based approach is necessary because WinUI 3
    /// routes pointer input through a child <c>InputSiteBridge</c> HWND, so
    /// synthesizing <c>WM_NCLBUTTONDOWN</c> (or <c>WM_SYSCOMMAND</c> +
    /// <c>SC_MOVE | HTCAPTION</c>) on the top-level HWND silently falls into
    /// keyboard/cursor-track move mode rather than mouse-driven click-drag
    /// (DefWindowProc doesn't see a recent WM_LBUTTONDOWN message). The
    /// polling approach is simple, reliable, and doesn't depend on the OS's
    /// non-client message routing. The trade-off vs. the OS modal drag loop
    /// is no Aero Snap during the drag — acceptable for the small floating
    /// windows (command palettes, tool palettes) that need IsMovableByBackground.
    /// </remarks>
    [UIThreadOnly]
    public void BeginDragMove()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(BeginDragMove));
        if (_disposed) return;
        // Re-entrancy: one active drag at a time per window.
        if (Interlocked.CompareExchange(ref _dragMoveActive, 1, 0) != 0) return;

        Interlocked.Increment(ref BeginDragMovePostCountForTests);

        if (SuppressDragMoveTimerForTests)
        {
            // Selftest path: leave _dragMoveActive=1 so reentrancy tests can
            // observe the guard. Tests reset state at fixture teardown.
            return;
        }

        if (!NativeWindowing.GetCursorPos(out var startCursor))
        {
            Volatile.Write(ref _dragMoveActive, 0);
            return;
        }
        var startWindowPos = _appWindow.Position;

        // UWP 移植：Window.DispatcherQueue 不存在；用 Windows.System.DispatcherQueue。
        var timer = global::Windows.System.DispatcherQueue.GetForCurrentThread()!.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(16); // ~60Hz follow rate
        timer.Tick += (_, _) =>
        {
            // Stop when the left mouse button is no longer held — that ends
            // the drag the same way a real title-bar drag does on release.
            if ((NativeWindowing.GetAsyncKeyState(NativeWindowing.VK_LBUTTON) & 0x8000) == 0)
            {
                timer.Stop();
                Volatile.Write(ref _dragMoveActive, 0);
                return;
            }
            if (_disposed)
            {
                timer.Stop();
                Volatile.Write(ref _dragMoveActive, 0);
                return;
            }
            if (!NativeWindowing.GetCursorPos(out var cursor)) return;
            var dx = cursor.X - startCursor.X;
            var dy = cursor.Y - startCursor.Y;
            try
            {
                _appWindow.Move(new global::Windows.Graphics.PointInt32(
                    startWindowPos.X + dx, startWindowPos.Y + dy));
            }
            catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
            {
                // Window closing mid-drag — bail out cleanly.
                timer.Stop();
                Volatile.Write(ref _dragMoveActive, 0);
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.BeginDragMove.Move", ex);
            }
        };
        timer.Start();
    }

    internal bool SimulateBackgroundPointerPressedForTests(DependencyObject source)
    {
        if (ShouldSuppressBackgroundDrag(source)) return false;
        BeginDragMove();
        return true;
    }

    internal static string? BackgroundDragSuppressorForTests(DependencyObject source)
    {
        for (DependencyObject? current = source; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (DragAttachedProperties.GetIsDragEnabled(current) == false)
                return $"DragFalse:{current.GetType().Name}";
            if (IsBuiltInInteractive(current))
                return $"Interactive:{current.GetType().Name}";
        }
        return null;
    }

    [UIThreadOnly]
    internal IDisposable RegisterAspectRatioOverride(double? ratio)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(RegisterAspectRatioOverride));
        ValidateAspectRatio(ratio, Volatile.Read(ref _spec).ResizeMode);
        var entry = new AspectRatioOverride(Interlocked.Increment(ref _nextAspectRatioOverrideId), ratio);
        lock (_aspectRatioOverrideLock)
        {
            var current = Volatile.Read(ref _aspectRatioOverrides);
            var next = new AspectRatioOverride[current.Length + 1];
            Array.Copy(current, next, current.Length);
            next[^1] = entry;
            Volatile.Write(ref _aspectRatioOverrides, next);
        }
        return new AspectRatioOverrideToken(this, entry.Id);
    }

    private sealed record AspectRatioOverride(int Id, double? Ratio);

    private sealed class AspectRatioOverrideToken : IDisposable
    {
        private ReactorWindow? _owner;
        private readonly int _id;
        public AspectRatioOverrideToken(ReactorWindow owner, int id) { _owner = owner; _id = id; }
        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            if (owner is null) return;
            lock (owner._aspectRatioOverrideLock)
            {
                var current = Volatile.Read(ref owner._aspectRatioOverrides);
                int idx = Array.FindIndex(current, e => e.Id == _id);
                if (idx < 0) return;
                var next = new AspectRatioOverride[current.Length - 1];
                if (idx > 0) Array.Copy(current, 0, next, 0, idx);
                if (idx < current.Length - 1) Array.Copy(current, idx + 1, next, idx, current.Length - idx - 1);
                Volatile.Write(ref owner._aspectRatioOverrides, next);
            }
        }
    }

    private static void ValidateAspectRatio(double? ratio, WindowResizeMode resizeMode)
    {
        if (ratio is null) return;
        if (!(ratio.Value > 0.0) || !double.IsFinite(ratio.Value))
            throw new ArgumentOutOfRangeException(nameof(ratio), "Aspect ratio must be finite and greater than 0.");
        if (resizeMode == WindowResizeMode.NoResize)
            throw new InvalidOperationException("Aspect ratio cannot be combined with ResizeMode.NoResize.");
    }

    /// <summary>
    /// Set window-wide alpha in [0..1]. 1.0 strips the layered-window
    /// extended style; values below 1.0 install it and call
    /// <c>SetLayeredWindowAttributes</c>. UI-thread only. No-op after disposal.
    /// </summary>
    [UIThreadOnly]
    public void SetOpacity(double opacity)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetOpacity));
        if (_disposed) return;
        if (!(opacity >= 0.0 && opacity <= 1.0) || double.IsNaN(opacity))
            throw new ArgumentOutOfRangeException(nameof(opacity), "Opacity must be in [0, 1].");
        ApplyOpacity(opacity);
        // Mirror into _spec so a subsequent Update() diff doesn't fight the
        // imperative call. Volatile.Write because Spec is read from any thread.
        var prev = Volatile.Read(ref _spec);
        Volatile.Write(ref _spec, prev with { Opacity = opacity });
    }

    private void ApplyOpacity(double opacity)
    {
        // Clamp defensively even though Validate() / SetOpacity already
        // checked — the Win32 LWA_ALPHA byte is [0..255].
        if (opacity < 0.0) opacity = 0.0;
        if (opacity > 1.0) opacity = 1.0;
        // UWP 桥接：WS_EX_LAYERED / SetLayeredWindowAttributes 在 UWP 无等价物，
        // 窗口透明度无法在运行时设置（仅 manifest/Acrylic 背景可近似）。降级 no-op。
        ReportUwpUnsupported(nameof(SetOpacity));
    }

    /// <summary>
    /// Toggle the <c>WS_EX_NOACTIVATE</c> extended style on the underlying
    /// HWND. When set, the window appears without stealing foreground
    /// activation (matches VS tool-window / drag-preview behavior).
    /// UI-thread only. No-op after disposal.
    /// </summary>
    [UIThreadOnly]
    public void SetNoActivate(bool noActivate)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetNoActivate));
        if (_disposed) return;
        // Mirror into _spec so Update() diffs see the live value.
        var prev = Volatile.Read(ref _spec);
        if (prev.NoActivate != noActivate)
            Volatile.Write(ref _spec, prev with { NoActivate = noActivate });
        // UWP 桥接：WS_EX_NOACTIVATE 在 UWP 无等价物，降级 no-op。
        ReportUwpUnsupported(nameof(SetNoActivate));
    }

    /// <summary>
    /// Toggle the <c>WS_EX_TRANSPARENT</c> extended style on the underlying
    /// HWND. When set, mouse events pass THROUGH the window to whatever's
    /// underneath. The window must already be layered (via
    /// <see cref="SetOpacity"/> with a value &lt; 1.0) when enabling —
    /// the OS only honors transparent on layered windows. UI-thread only.
    /// No-op after disposal.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="ignore"/> is true but the window is not
    /// currently layered. Call <see cref="SetOpacity"/> with a value &lt; 1.0
    /// first.
    /// </exception>
    [UIThreadOnly]
    public void SetIgnorePointerInput(bool ignore)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetIgnorePointerInput));
        if (_disposed) return;
        // Mirror into _spec so Update() diffs see the live value.
        var prev = Volatile.Read(ref _spec);
        if (prev.IgnorePointerInput != ignore)
            Volatile.Write(ref _spec, prev with { IgnorePointerInput = ignore });
        // UWP 桥接：WS_EX_TRANSPARENT 在 UWP 无等价物（无法让鼠标穿透到下层窗口），降级 no-op。
        ReportUwpUnsupported(nameof(SetIgnorePointerInput));
    }

    private static class NativeShell
    {
        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const long WS_BORDER = 0x00800000;
        public const long WS_CAPTION = 0x00C00000;
        public const long WS_SYSMENU = 0x00080000;
        public const long WS_THICKFRAME = 0x00040000;
        public const long WS_MINIMIZEBOX = 0x00020000;
        public const long WS_MAXIMIZEBOX = 0x00010000;
        public const long WS_OVERLAPPEDWINDOW = WS_CAPTION | WS_SYSMENU | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;
        public const long WS_CHILD = 0x40000000;
        public const long WS_CLIPSIBLINGS = 0x04000000;
        public const long WS_POPUP = 0x80000000L;
        public const long WS_EX_TOOLWINDOW = 0x00000080;
        public const long WS_EX_APPWINDOW = 0x00040000;
        public const long WS_EX_TOPMOST = 0x00000008;
        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public static readonly nint DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4;

        public static nint GetWindowLongPtr(nint hWnd, int nIndex)
            => NativeWindowLong.GetWindowLongPtr(hWnd, nIndex);

        public static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong)
            => NativeWindowLong.SetWindowLongPtr(hWnd, nIndex, dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(nint hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(nint hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsZoomed(nint hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AdjustWindowRectExForDpi(ref RECT lpRect, uint dwStyle,
            [MarshalAs(UnmanagedType.Bool)] bool bMenu, uint dwExStyle, uint dpi);

        // The Win32 API name is GetThreadDpiAwarenessContext (no params). The
        // historical typo `GetProcessDpiAwarenessContext` does not exist in
        // user32.dll and threw EntryPointNotFoundException at first call (the
        // thread context is set by SetProcessDpiAwarenessContext at process
        // init, so reading the thread context is equivalent for our embed
        // PerMonitorV2 check).
        [DllImport("user32.dll", EntryPoint = "GetThreadDpiAwarenessContext")]
        public static extern nint GetProcessDpiAwarenessContext();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AreDpiAwarenessContextsEqual(nint dpiContextA, nint dpiContextB);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern nint SetParent(nint hWndChild, nint hWndNewParent);

        // UWP 移植：AppWindow.SetIcon（WinAppSDK 专属）的 Win32 替代通道。
        public const uint WM_SETICON = 0x0080;
        public static readonly nint ICON_SMALL = 0;
        public static readonly nint ICON_BIG = 1;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);

        // UWP 移植：Window.Title（WinUI 专属）的 Win32 替代。
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowText(nint hWnd, string lpString);
    }

    private static class NativeWindowing
    {
        public const int VK_LBUTTON = 0x01;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(nint hWnd, out RECT lpRect);
    }

    private static class NativeOpacity
    {
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_LAYERED = 0x00080000;
        public const long WS_EX_NOACTIVATE = 0x08000000;
        public const long WS_EX_TRANSPARENT = 0x00000020;
        public const uint LWA_ALPHA = 0x00000002;

        // SetWindowPos flags — used after SetWindowLong to commit
        // cached frame-style changes (spec 045 §2.6 tear-off).
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;

        public static nint GetWindowLongPtr(nint hWnd, int nIndex)
            => NativeWindowLong.GetWindowLongPtr(hWnd, nIndex);

        public static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong)
            => NativeWindowLong.SetWindowLongPtr(hWnd, nIndex, dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetLayeredWindowAttributes(nint hwnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
    }

    /// <summary>Center on the window's current monitor. UI-thread only.</summary>
    [UIThreadOnly]
    public void CenterOnScreen()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(CenterOnScreen));
        if (_disposed) return;
        try
        {
            // UWP 移植：DisplayArea.GetFromWindowId 替换为 MonitorFromWindow + rcWork。
            var area = WorkAreaForWindow(_hwnd);
            if (area is null) return;
            var work = area.Value;
            var size = _appWindow.Size;
            int x = work.Left + Math.Max(0, (work.Right - work.Left - size.Width) / 2);
            int y = work.Top + Math.Max(0, (work.Bottom - work.Top - size.Height) / 2);
            _appWindow.Move(new global::Windows.Graphics.PointInt32(x, y));
            TryUpdatePositionCache(raiseEvent: true);
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        { DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.CenterOnScreen", ex); }
    }

    /// <summary>
    /// Replace the thumbnail-toolbar buttons for this window. Shortcut kept for
    /// compatibility; equivalent to <c>TaskbarItem.SetThumbnailToolbar(...)</c>.
    /// Up to seven buttons; duplicate ids throw. The first call adds the button
    /// set, later calls diff and update only the changed slots. (spec 036 §11.5)
    /// </summary>
    /// <exception cref="ArgumentException">
    /// Thrown when more than seven buttons are supplied or when ids are
    /// duplicated.
    /// </exception>
    [UIThreadOnly]
    public void SetThumbnailToolbar(IReadOnlyList<ThumbnailToolbarButton> buttons)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(SetThumbnailToolbar));
        if (_disposed) throw new ObjectDisposedException(nameof(ReactorWindow));
        ArgumentNullException.ThrowIfNull(buttons);

        Hosting.Shell.ThumbnailToolbarState state;
        lock (_shellLock)
        {
            state = _thumbnailToolbar ??= new Hosting.Shell.ThumbnailToolbarState(_hwnd);
        }
        state.Replace(buttons);
    }

    /// <summary>
    /// Hide all thumbnail-toolbar buttons. Shortcut kept for compatibility;
    /// equivalent to <c>TaskbarItem.ClearThumbnailToolbar()</c>. Idempotent;
    /// safe to call before <see cref="SetThumbnailToolbar"/> has been called.
    /// (spec 036 §11.5)
    /// </summary>
    [UIThreadOnly]
    public void ClearThumbnailToolbar()
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(ClearThumbnailToolbar));
        if (_disposed) return;
        var state = Volatile.Read(ref _thumbnailToolbar);
        state?.Replace(global::System.Array.Empty<ThumbnailToolbarButton>());
    }

    /// <summary>Mount a new component root. UI-thread only.</summary>
    [UIThreadOnly]
    public void Mount(Component root)
    {
        var mountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(Mount));
        if (_disposed) throw new ObjectDisposedException(nameof(ReactorWindow));
        ArgumentNullException.ThrowIfNull(root);
        _host.Mount(root, mountSite);
    }

    /// <summary>Mount a new render-function root. UI-thread only.</summary>
    [UIThreadOnly]
    public void Mount(Func<RenderContext, Element> render)
    {
        var mountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(Mount));
        if (_disposed) throw new ObjectDisposedException(nameof(ReactorWindow));
        ArgumentNullException.ThrowIfNull(render);
        _host.Mount(render, mountSite);
    }

    // ── teardown ──────────────────────────────────────────────────────

    /// <summary>
    /// Idempotent dispose. Detaches event handlers and disposes the host.
    /// The native window has typically already been closed by this point —
    /// this is the cleanup that runs after Window.Closed fires.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // 解绑 HWND：允许后续在同一视图线程上开新 ReactorWindow（旧的已进关闭流程）。
        s_boundHwnds.TryRemove(_hwnd, out _);

        // Non-close teardown path: a direct Dispose() (not preceded by a
        // Close()/cascade) still tears down the content, including any mounted
        // WinUI TitleBar control. Make it safe first, while the window is still
        // alive. Idempotent and a no-op when a close path already prepared it
        // (the usual order: Window.Closed → Dispose). (issue #537)
        PrepareTitleBarForClose();

        // The mounted title bars are held strongly for the icon push, and nothing else
        // drops them on this path: Reconciler.Dispose runs component cleanups and unmounts
        // navigation-host children, but never the root visual tree, so
        // ClearTitleBarControl is not reached on an ordinary native close. An app that
        // keeps a reference to a closed ReactorWindow would otherwise keep every TitleBar
        // wrapper and its applied-icon record alive with it.
        _titleBarIconControls.Clear();
        _titleBarThemeDeclarations.Clear();

        _embedWatchdog?.Stop();
        DetachBackgroundDragRoot();
        DetachSizeToContentRoot();

        // Event unsubscription — these throw at most COMException when the
        // proxy is already disconnected (which is exactly the "we're tearing
        // down anyway" case). Narrow to the teardown-reentry HR set.
        try { _window.Activated -= OnNativeActivated; }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult)) { /* expected during teardown */ }
        try { _window.SizeChanged -= OnNativeSizeChanged; }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult)) { /* expected during teardown */ }
        // UWP 移植：AppWindow.Changed / Closing 无对应订阅，退订点已删。
        try { _window.Closed -= OnNativeClosed; }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult)) { /* expected during teardown */ }
        // UWP 桥接：退订用户关闭信号，否则已释放的 ReactorWindow 会被 ApplicationView
        // 事件源一直强引用住（与下面 LayoutMetricsChanged 同理）。
        if (_appViewConsolidatedSubscribed)
        {
            _appViewConsolidatedSubscribed = false;
            try
            {
                if (_appView is { } av) av.Consolidated -= OnAppViewConsolidated;
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ApplicationView.Consolidated.unsubscribe", ex);
            }
        }
        // UWP 桥接：退订构造期挂上的 CoreApplicationViewTitleBar.LayoutMetricsChanged，
        // 否则已释放的 ReactorWindow 会被 WinRT 事件源一直强引用住。
        if (_titleBarMetricsSubscribed)
        {
            _titleBarMetricsSubscribed = false;
            try
            {
                if (CoreTitleBar is { } ctb)
                {
                    ctb.LayoutMetricsChanged -= OnTitleBarLayoutMetricsChanged;
                    ctb.IsVisibleChanged -= OnTitleBarVisibilityChanged;
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.LayoutMetricsChanged.unsubscribe", ex);
            }
        }

        if (_appViewVisibleBoundsSubscribed)
        {
            _appViewVisibleBoundsSubscribed = false;
            try
            {
                if (_appView is { } avb) avb.VisibleBoundsChanged -= OnAppViewVisibleBoundsChanged;
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.ApplicationView.VisibleBoundsChanged.unsubscribe", ex);
            }
        }
        if (_windowVisibilitySubscribed)
        {
            _windowVisibilitySubscribed = false;
            try { _window.VisibilityChanged -= OnNativeVisibilityChanged; }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.Window.VisibilityChanged.unsubscribe", ex);
            }
        }

        // Cleanup chain: nested try/finally so all four disposes run even if
        // one throws, while the first exception still propagates. ReactorHost
        // and _persistedScope both have idempotent Dispose; double-dispose
        // is safe even if a downstream subscriber already disposed them.
        try { _messageMonitor.Dispose(); }
        finally
        {
            try { _host.Dispose(); }
            finally
            {
                try { _persistedScope.Dispose(); }
                finally
                {
                    // Release thumbnail-toolbar HICONs and clear the
                    // click-dispatch map so a late WM_COMMAND can't reach
                    // freed handlers. (spec 036 §11.5)
                    Volatile.Read(ref _thumbnailToolbar)?.Dispose();
                }
            }
        }

        // Free the EXE-fallback HICON if we loaded one. AppWindow keeps its
        // own internal reference, so post-Close destruction is safe.
        if (_exeFallbackHIcon != 0)
        {
            // DestroyIcon is a [DllImport] bool — cannot throw at the marshal
            // layer on an nint argument. Failure (handle already freed) returns
            // false silently, which is fine here.
            NativeIcon.DestroyIcon(_exeFallbackHIcon);
            _exeFallbackHIcon = 0;
        }
    }

    /// <summary>The reason the close currently in progress was initiated. Phase 3.</summary>
    internal WindowCloseReason ClosingReason => _closingReason;

    // ── Persistence + initial placement (spec 036 §3.2 / §8) ──────────

    /// <summary>
    /// On the first <c>WM_SHOWWINDOW</c>, apply initial placement. When
    /// <see cref="WindowSpec.PersistPlacement"/> is enabled we first try the
    /// registered placement store; if no payload restores, we apply
    /// <see cref="WindowSpec.PersistenceFallback"/>. Idempotent: subsequent
    /// shows take no action so hide/show cycles preserve user placement.
    /// </summary>
    private void TryApplyInitialPlacement()
    {
        if (_persistenceRestoreAttempted) return;
        _persistenceRestoreAttempted = true;

        var spec = _spec;

        bool restored = spec.PersistPlacement
            && !string.IsNullOrEmpty(spec.PersistenceId)
            && TryRestorePersistedPlacementCore(spec);
        if (restored)
        {
            _userResized = true;
            return;
        }

        var placement = spec.PersistPlacement ? spec.PersistenceFallback : spec.StartPosition;
        ApplyInitialPlacement(spec, placement);
    }

    private void ApplyInitialPlacement(WindowSpec spec, WindowStartPosition placement)
    {
        try
        {
            switch (placement)
            {
                case WindowStartPosition.Manual when spec.ManualPosition is { } pos:
                    _appWindow.Move(DipToPhysicalPoint(pos.X, pos.Y));
                    TryUpdatePositionCache(raiseEvent: true);
                    break;
                case WindowStartPosition.CenterOnPrimary:
                    CenterIn(PrimaryWorkArea());
                    break;
                case WindowStartPosition.CenterOnOwner:
                    CenterIn(OwnerWorkArea(spec.Owner));
                    break;
                case WindowStartPosition.CenterOnCurrent:
                    CenterOnCurrentMonitor();
                    break;
                // Default falls through to WinUI's default placement.
            }
        }
        catch (COMException ex) when (HResults.IsTeardownReentry(ex.HResult))
        {
            DiagnosticLog.SwallowedError(LogCategory.Hosting, "ReactorWindow.TryApplyInitialPlacement", ex);
        }
    }

    private bool TryRestorePersistedPlacementCore(WindowSpec spec)
    {
        if (!spec.PersistPlacement || string.IsNullOrEmpty(spec.PersistenceId)) return false;
        var store = ReactorApp.ResolvePersistenceStore();
        if (store is null) return false;

        // All three downstream calls now signal failure via a return value
        // rather than throwing — store.TryRead is narrowed inside the store
        // (see C.5 audit entries for JsonFileStore / PackagedSettingsStore),
        // MonitorEnumeration.Snapshot has no failure modes that surface as
        // exceptions on managed nint args, and WindowPlacementCodec.Restore
        // catches IOException internally and returns false. No outer catch
        // needed; a propagating exception would be a genuine bug.
        if (!store.TryRead(spec.PersistenceId!, out var data) || data is null)
            return false;
        var monitors = MonitorEnumeration.Snapshot();
        // Fingerprint mismatch / malformed payload returns false; caller
        // falls back to spec's default placement.
        return WindowPlacementCodec.Restore(_hwnd, data, monitors);
    }

    // UWP 移植：DisplayArea → Win32 Monitor/工作区。RECT 使用 NativePlacement 的
    // Left/Top/Right/Bottom 形状。
    private void CenterIn(NativePlacement.RECT? work)
    {
        if (work is null) return;
        var rect = work.Value;
        var size = _appWindow.Size;
        int x = rect.Left + Math.Max(0, (rect.Right - rect.Left - size.Width) / 2);
        int y = rect.Top + Math.Max(0, (rect.Bottom - rect.Top - size.Height) / 2);
        _appWindow.Move(new global::Windows.Graphics.PointInt32(x, y));
        TryUpdatePositionCache(raiseEvent: true);
    }

    private static NativePlacement.RECT? PrimaryWorkArea()
    {
        var pt = new POINT { X = 0, Y = 0 };
        nint monitor = NativePlacement.MonitorFromPoint(pt, NativePlacement.MONITOR_DEFAULTTOPRIMARY);
        if (monitor == 0) return null;
        var info = new NativePlacement.MONITORINFO { cbSize = Marshal.SizeOf<NativePlacement.MONITORINFO>() };
        return NativePlacement.GetMonitorInfo(monitor, ref info)
            ? info.rcWork
            : (NativePlacement.RECT?)null;
    }

    private static NativePlacement.RECT? WorkAreaForWindow(nint hwnd)
    {
        nint monitor = NativePlacement.MonitorFromWindow(hwnd, NativePlacement.MONITOR_DEFAULTTONEAREST);
        if (monitor == 0) return null;
        var info = new NativePlacement.MONITORINFO { cbSize = Marshal.SizeOf<NativePlacement.MONITORINFO>() };
        return NativePlacement.GetMonitorInfo(monitor, ref info)
            ? info.rcWork
            : (NativePlacement.RECT?)null;
    }

    // UWP 移植：DisplayArea.GetFromWindowId(owner.Id) → owner HWND 的 Monitor 工作区；
    // owner 缺失/已销毁时回退主显示器工作区（与原 DisplayArea.Primary 语义一致）。
    private static NativePlacement.RECT? OwnerWorkArea(ReactorWindow? owner)
    {
        if (owner is null || owner._disposed) return PrimaryWorkArea();
        return WorkAreaForWindow(owner._hwnd) ?? PrimaryWorkArea();
    }

    private void CenterOnCurrentMonitor()
    {
        if (!NativePlacement.GetCursorPos(out var pt))
        {
            CenterIn(PrimaryWorkArea());
            return;
        }

        nint monitor = NativePlacement.MonitorFromPoint(pt, NativePlacement.MONITOR_DEFAULTTONEAREST);
        if (monitor == 0)
        {
            CenterIn(PrimaryWorkArea());
            return;
        }

        var info = new NativePlacement.MONITORINFO { cbSize = Marshal.SizeOf<NativePlacement.MONITORINFO>() };
        if (!NativePlacement.GetMonitorInfo(monitor, ref info))
        {
            CenterIn(PrimaryWorkArea());
            return;
        }

        var work = info.rcWork;
        var size = _appWindow.Size;
        int x = work.Left + Math.Max(0, (work.Right - work.Left - size.Width) / 2);
        int y = work.Top + Math.Max(0, (work.Bottom - work.Top - size.Height) / 2);
        _appWindow.Move(new global::Windows.Graphics.PointInt32(x, y));
        TryUpdatePositionCache(raiseEvent: true);
    }

    private static class NativePlacement
    {
        public const uint MONITOR_DEFAULTTOPRIMARY = 0x00000001;
        public const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern nint MonitorFromPoint(POINT pt, uint dwFlags);

        // UWP 移植：DisplayArea.GetFromWindowId 的 Win32 替代。
        [DllImport("user32.dll")]
        public static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);
    }

    /// <summary>
    /// Capture the current placement on close into the persistence store.
    /// Best-effort: failures log and don't bubble into the close path.
    /// (spec 036 §8)
    /// </summary>
    private bool TrySavePersistedPlacement()
    {
        var spec = _spec;
        if (!spec.PersistPlacement || string.IsNullOrEmpty(spec.PersistenceId)) return false;

        var store = ReactorApp.ResolvePersistenceStore();
        if (store is null) return false;

        // Same shape as TryRestorePersistedPlacementCore — every downstream
        // failure mode now returns a sentinel value (null/false) rather than
        // throwing. store.Write narrows internally per the C.5 audit entry.
        var monitors = MonitorEnumeration.Snapshot();
        var payload = WindowPlacementCodec.Capture(_hwnd, monitors);
        if (payload is null) return false;
        store.Write(spec.PersistenceId!, payload);
        return true;
    }

    /// <summary>
    /// UWP 移植：WinUI3 AppWindow 的最小 shim。位置/大小/显隐经 Win32 实现，
    /// 保持既有 40+ 调用点形状不变；Changed/Closing 事件、Presenter、TitleBar、
    /// SetIcon、IsShownInSwitchers、Id 在 UWP 无对应物，调用点已分别降级/删除。
    /// </summary>
    // internal：ReactorWindow.WindowOps 是 internal 属性，暴露的类型不得低于属性本身
    // （CS0053）。类型本身仍是实现细节，跨程序集不可见；对外的公开入口是 ReactorWindow
    // 上那组 public 桥接方法。
    internal sealed class UwpWindowOps
    {
        private readonly ReactorWindow _owner;
        private readonly nint _hwnd;
        private readonly ApplicationView? _appView;

        public UwpWindowOps(ReactorWindow owner, nint hwnd, ApplicationView? appView)
        {
            _owner = owner;
            _hwnd = hwnd;
            _appView = appView;
        }

        // 位置/尺寸只读：直接读 CoreWindow 子 HWND 的矩形（只读，不改变样式位，安全）。
        public global::Windows.Graphics.PointInt32 Position
        {
            get
            {
                if (!NativeWindowing.GetWindowRect(_hwnd, out var rect))
                    return new global::Windows.Graphics.PointInt32(0, 0);
                return new global::Windows.Graphics.PointInt32(rect.Left, rect.Top);
            }
        }

        public global::Windows.Graphics.SizeInt32 Size
        {
            get
            {
                if (!NativeWindowing.GetWindowRect(_hwnd, out var rect))
                    return new global::Windows.Graphics.SizeInt32(0, 0);
                return new global::Windows.Graphics.SizeInt32(
                    Math.Max(0, rect.Right - rect.Left),
                    Math.Max(0, rect.Bottom - rect.Top));
            }
        }

        // UWP 桥接：尺寸改走 ApplicationView.TryResizeView（DIP 单位，best-effort；
        // 系统可能因最小尺寸/多视图约束忽略请求）。不再用 SetWindowPos 改 CoreWindow 子 HWND。
        public void Resize(global::Windows.Graphics.SizeInt32 size)
        {
            if (_appView is null) return;
            double dpi = _owner._dpi == 0 ? 96.0 : _owner._dpi;
            var dip = new global::Windows.Foundation.Size(size.Width * 96.0 / dpi, size.Height * 96.0 / dpi);
            try { _appView.TryResizeView(dip); }
            catch (Exception ex) { DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.Resize", ex); }
        }

        // BLOCKED：UWP 无运行时设置窗口位置的 API（CoreWindow.Bounds 只读）。
        public void Move(global::Windows.Graphics.PointInt32 point)
            => ReportUwpUnsupported(nameof(Move));

        // BLOCKED：UWP 无隐藏窗口 API（只能关闭视图）。
        public void Hide() => ReportUwpUnsupported(nameof(Hide));

        // UWP 窗口由 Window.Activate 显示，无需显式 Show。
        public void Show() { }

        // 扩展标题栏（AppWindow.TitleBar.ExtendsContentIntoTitleBar 的 UWP 等价）：
        // CoreApplicationViewTitleBar.ExtendViewIntoTitleBar。此前"画假窗口"修复只桥了
        // Title/Resize/FullScreen/CompactOverlay，漏掉了这条（用户指出"没接扩展标题栏api"）。
        // 直接复用宿主的 ExtendsContentIntoTitleBar（它已正确写
        // CoreApplication.GetCurrentView().TitleBar.ExtendViewIntoTitleBar）。
        public bool ExtendViewIntoTitleBar
        {
            get => _owner.ExtendsContentIntoTitleBar;
            set => _owner.ExtendsContentIntoTitleBar = value;
        }

        // 设定自定义标题栏的可拖拽/系统菜单区域：Windows.UI.Xaml.Window.SetTitleBar。
        // UWP 契约：完全自定义模式下 ExtendViewIntoTitleBar 须为 true 拖拽区才生效；
        // 前置条件由调用方保证，本方法不自动改扩展态（"声明拖拽区"不等于
        // "顺带隐藏系统标题栏"）。框架路径 Element.RegisterWithWindow 已在调用前
        // 显式置 true；公开入口 ReactorWindow.SetTitleBar 由调用方自行确保。
        // 另注：调用后系统接管该 UIElement 及其子树的指针输入，应用不再收到这些
        // 元素的 pointer input；交互式控件不能作为它的子元素（须以更高 z-order 叠放）。
        // 另注：传 null 是官方的拖拽区还原入口（ResetTitleBar 走这条），不是错误用法。
        // 调用后系统接管该 UIElement 及其子树的指针输入，应用不再收到这些
        // 元素的 pointer input；交互式控件不能作为它的子元素（须以更高 z-order 叠放）。
        public void SetTitleBar(global::Windows.UI.Xaml.UIElement? titleBar)
        {
            // 用宿主已绑定的 Window 而不是 Window.Current：两者在单视图下相同，但
            // 宿主在构造期就固定了对象，多视图/激活链重入时不会拿错视图的 Window。
            try { _owner._window.SetTitleBar(titleBar); }
            catch (Exception ex) { DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.SetTitleBar", ex); }
        }

        /// <summary>
        /// UWP 桥接：WinUI 3 <c>AppWindow.TitleBar</c> 的各颜色属性 →
        /// <c>ApplicationView.GetForCurrentView().TitleBar</c>（ApplicationViewTitleBar）。
        /// 移动/平板等没有系统标题栏的设备上该对象为 null，读写按 no-op 降级。
        /// </summary>
        private global::Windows.UI.ViewManagement.ApplicationViewTitleBar? NativeTitleBar
        {
            get
            {
                try { return _appView?.TitleBar; }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.NativeTitleBar", ex);
                    return null;
                }
            }
        }

        public WindowTitleBarColors TitleBarColors
        {
            get
            {
                if (NativeTitleBar is not { } tb) return WindowTitleBarColors.SystemDefault;
                try
                {
                    return new WindowTitleBarColors(
                        tb.BackgroundColor,
                        tb.ForegroundColor,
                        tb.ButtonBackgroundColor,
                        tb.ButtonForegroundColor,
                        tb.ButtonHoverBackgroundColor,
                        tb.ButtonHoverForegroundColor,
                        tb.ButtonPressedBackgroundColor,
                        tb.ButtonPressedForegroundColor,
                        tb.InactiveBackgroundColor,
                        tb.InactiveForegroundColor,
                        tb.ButtonInactiveBackgroundColor,
                        tb.ButtonInactiveForegroundColor);
                }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.TitleBarColors.get", ex);
                    return WindowTitleBarColors.SystemDefault;
                }
            }
            set
            {
                if (NativeTitleBar is not { } tb) return;
                try
                {
                    // 一次改完所有颜色：先把当前 12 槽整组读回，与目标完全相同就整组
                    // 短路（重复设同色、ApplyChrome/Update 的重放都不碰平台，0 写入）；
                    // 否则在**一个同步块内一次写齐全部 12 槽**，中途不插入任何其它
                    // 逻辑、不分批、不分阶段补写。这就是"一次改完所有颜色"。
                    //
                    // 平台下限（B-009，Microsoft Learn 成员页已核实）：
                    // ApplicationViewTitleBar 只有 12 个各自独立的 WinRT 属性，
                    // 没有 BeginUpdate/Deferral/批量 API，物理上仍是 12 次属性 set。
                    // 这里的"一次"是**一次逻辑提交**：一次算终态、一次调用、一次
                    // 连续写齐，屏幕上不再出现"第一批槽 + 第二批槽"或"默认色中间
                    // 帧 + 主题色终帧"两个阶段。官方原文 "we recommend that you
                    // explicitly set all the colors" 也正好要求整组显式设齐，避免
                    // 用户强调色与未设置的槽拼出意外组合；还原同理：官方没有
                    // ResetToDefault，"Setting a color property to null resets it to
                    // the default system color"，所以全 null 也走这一条整组提交。
                    //
                    // 顺序：先写平时不可见的 hover / pressed / inactive 槽，最后写
                    // 常显的背景 / 前景 / 按钮槽。即便平台仍把 12 次写入画成中间帧，
                    // 也先落在不可见槽上，不会先出现"新背景 + 旧前景"的反差帧。
                    var current = new WindowTitleBarColors(
                        tb.BackgroundColor,
                        tb.ForegroundColor,
                        tb.ButtonBackgroundColor,
                        tb.ButtonForegroundColor,
                        tb.ButtonHoverBackgroundColor,
                        tb.ButtonHoverForegroundColor,
                        tb.ButtonPressedBackgroundColor,
                        tb.ButtonPressedForegroundColor,
                        tb.InactiveBackgroundColor,
                        tb.InactiveForegroundColor,
                        tb.ButtonInactiveBackgroundColor,
                        tb.ButtonInactiveForegroundColor);

                    if (WholeSame(current, value)) return;

                    // ── 单次提交开始：不可见槽优先 ──────────────────────────
                    tb.ButtonHoverBackgroundColor = value.ButtonHoverBackgroundColor;
                    tb.ButtonHoverForegroundColor = value.ButtonHoverForegroundColor;
                    tb.ButtonPressedBackgroundColor = value.ButtonPressedBackgroundColor;
                    tb.ButtonPressedForegroundColor = value.ButtonPressedForegroundColor;
                    tb.InactiveBackgroundColor = value.InactiveBackgroundColor;
                    tb.InactiveForegroundColor = value.InactiveForegroundColor;
                    tb.ButtonInactiveBackgroundColor = value.ButtonInactiveBackgroundColor;
                    tb.ButtonInactiveForegroundColor = value.ButtonInactiveForegroundColor;

                    // ── 常显槽最后 ──────────────────────────────────────────
                    tb.BackgroundColor = value.BackgroundColor;
                    tb.ForegroundColor = value.ForegroundColor;
                    tb.ButtonBackgroundColor = value.ButtonBackgroundColor;
                    tb.ButtonForegroundColor = value.ButtonForegroundColor;
                    // ── 单次提交结束 ────────────────────────────────────────

                    ColorSlotWrites += 12;
                    ColorCommits++;
                }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.TitleBarColors.set", ex);
                }
            }
        }

        /// <summary>整组比较 12 槽；用于"终态没变就不提交"的短路，不参与颜色语义。</summary>
        private static bool WholeSame(WindowTitleBarColors a, WindowTitleBarColors b)
        {
            static bool Same(global::Windows.UI.Color? x, global::Windows.UI.Color? y)
                => x is { } p && y is { } q ? p.Equals(q) : x is null && y is null;

            return Same(a.BackgroundColor, b.BackgroundColor)
                && Same(a.ForegroundColor, b.ForegroundColor)
                && Same(a.ButtonBackgroundColor, b.ButtonBackgroundColor)
                && Same(a.ButtonForegroundColor, b.ButtonForegroundColor)
                && Same(a.ButtonHoverBackgroundColor, b.ButtonHoverBackgroundColor)
                && Same(a.ButtonHoverForegroundColor, b.ButtonHoverForegroundColor)
                && Same(a.ButtonPressedBackgroundColor, b.ButtonPressedBackgroundColor)
                && Same(a.ButtonPressedForegroundColor, b.ButtonPressedForegroundColor)
                && Same(a.InactiveBackgroundColor, b.InactiveBackgroundColor)
                && Same(a.InactiveForegroundColor, b.InactiveForegroundColor)
                && Same(a.ButtonInactiveBackgroundColor, b.ButtonInactiveBackgroundColor)
                && Same(a.ButtonInactiveForegroundColor, b.ButtonInactiveForegroundColor);
        }

        /// <summary>
        /// 诊断累计值：本窗口对 <c>ApplicationViewTitleBar</c> 颜色槽的**实际写入**
        /// 次数。一次提交固定写齐 12 槽，终态相同的提交记 0；用于量化改色次数。
        /// </summary>
        internal long ColorSlotWrites { get; private set; }

        /// <summary>
        /// 诊断累计值：整组提交的次数（每次提交一次写齐 12 槽）。终态相同的调用
        /// 被短路，不计数。用于证明"一次逻辑改色 = 一次提交"，不参与业务逻辑。
        /// </summary>
        internal long ColorCommits { get; private set; }

        /// <summary>
        /// UWP 桥接：窗口几何（<c>Window.Bounds</c> = 客户区，语义近
        /// <c>GetClientRect</c>；<c>ApplicationView.VisibleBounds</c> = 未被系统 UI
        /// 遮挡的可见区，无 Win32 等价物。UWP 没有 <c>GetWindowRect</c> 等价 API）
        /// + 自定义拖拽区布局度量
        /// （CoreApplicationViewTitleBar.Height / SystemOverlayLeftInset /
        /// SystemOverlayRightInset / IsVisible）。
        /// </summary>
        public WindowTitleBarMetrics Metrics
        {
            get
            {
                var bounds = default(global::Windows.Foundation.Rect);
                var visibleBounds = default(global::Windows.Foundation.Rect);
                try
                {
                    // UWP 实证：ApplicationView 只有 VisibleBounds，窗口边界是
                    // Windows.UI.Xaml.Window.Bounds（CoreWindow.Bounds 的 XAML 投影）。
                    bounds = _owner._window.Bounds;
                    if (_appView is { } av) visibleBounds = av.VisibleBounds;
                }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.Metrics.bounds", ex);
                }

                double height = 0, leftInset = 0, rightInset = 0;
                bool isVisible = false;
                try
                {
                    if (_owner.CoreTitleBar is { } ctb)
                    {
                        height = ctb.Height;
                        leftInset = ctb.SystemOverlayLeftInset;
                        rightInset = ctb.SystemOverlayRightInset;
                        isVisible = ctb.IsVisible;
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.Metrics.titleBar", ex);
                }
                return new WindowTitleBarMetrics(
                    height, leftInset, rightInset, isVisible, bounds, visibleBounds);
            }
        }

        /// <summary>
        /// 是否经 Reactor 请求过非默认视图模式。构造期默认为 false，因此
        /// <see cref="RestoreDefaultPresenter"/> 在默认 Overlapped 窗口上是纯 no-op；
        /// 也避免把用户自己（不经 Reactor）切的模式强行改回来。
        /// </summary>
        private bool _nonDefaultPresenterRequested;

        /// <summary>UWP 桥接：<c>SetPresenter(FullScreen)</c> → <c>TryEnterFullScreenMode</c>。</summary>
        public void EnterFullScreen()
        {
            if (_appView is null) return;
            _nonDefaultPresenterRequested = true;
            try { _appView.TryEnterFullScreenMode(); }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.EnterFullScreen", ex);
            }
        }

        /// <summary>UWP 桥接：<c>SetPresenter(CompactOverlay)</c> → <c>TryEnterViewModeAsync</c>。</summary>
        public void EnterCompactOverlay()
        {
            if (_appView is null) return;
            _nonDefaultPresenterRequested = true;
            try
            {
                _ = _appView.TryEnterViewModeAsync(
                    global::Windows.UI.ViewManagement.ApplicationViewMode.CompactOverlay);
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.EnterCompactOverlay", ex);
            }
        }

        /// <summary>
        /// UWP 桥接：WinUI 3 <c>SetPresenter(Overlapped)</c> 隐含的"撤销"语义。
        /// UWP 下切回普通窗口必须显式 <c>ExitFullScreenMode()</c> /
        /// <c>TryEnterViewModeAsync(Default)</c>，否则前一种视图模式会粘住。
        /// </summary>
        /// <remarks>
        /// 不能用 <c>_appView.ViewMode == CompactOverlay</c> 当守卫：进入 CompactOverlay
        /// 是异步请求，紧接着（实测 6ms）切回 Overlapped 时 ViewMode 仍是 Default，
        /// 守卫会误判"无需还原"直接跳过 —— 2026-11-04 探针实测首采 800x600、
        /// 1.5s 后窗口却变成 320x180.67（CompactOverlay 粘住）。改为按"是否请求过"
        /// 无条件发一次 Default，让平台按请求顺序收敛到默认模式。
        /// </remarks>
        public void RestoreDefaultPresenter()
        {
            if (_appView is null || !_nonDefaultPresenterRequested) return;
            _nonDefaultPresenterRequested = false;
            try
            {
                if (_appView.IsFullScreenMode) _appView.ExitFullScreenMode();
                _ = _appView.TryEnterViewModeAsync(
                    global::Windows.UI.ViewManagement.ApplicationViewMode.Default);
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.RestoreDefaultPresenter", ex);
            }
        }

        /// <summary>
        /// 声明式 <c>WindowSpec.MinWidth/MinHeight</c> 的 UWP 等价物：
        /// <c>ApplicationView.SetPreferredMinSize</c>（单位是有效像素，即 DIP）。
        /// </summary>
        /// <remarks>
        /// 平台约束（Microsoft Learn）：下限 192x48、上限 500x500，越界自动夹到范围内；
        /// 传 (0,0) 恢复系统默认；只对当前视图生效、不跨进程重启持久化；文档要求
        /// 在 <c>Window.Activate()</c> 之前设置（构造期 ApplyChrome 正是此时机，
        /// <c>Update</c> 时机在 Activate 之后，可能被系统忽略）。
        /// <b>该 API 没有读侧</b>：无法验证系统是否真的接受，只能验证调用成功，见 B-008。
        /// </remarks>
        public void SetPreferredMinSize(double widthDip, double heightDip)
        {
            if (_appView is null) return;
            try
            {
                _appView.SetPreferredMinSize(
                    new global::Windows.Foundation.Size(widthDip, heightDip));
            }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.SetPreferredMinSize", ex);
            }
        }

        /// <summary>撤销最小尺寸声明，交回系统默认。</summary>
        public void ResetPreferredMinSize() => SetPreferredMinSize(0, 0);

        /// <summary>
        /// 能力探测：<c>ApplicationView.IsViewModeSupported</c>。UWP 上 CompactOverlay
        /// 并非所有设备都支持，盲目 <c>TryEnterViewModeAsync</c> 会静默失败；
        /// 调用方应先问一次。
        /// </summary>
        public bool IsViewModeSupported(global::Windows.UI.ViewManagement.ApplicationViewMode mode)
        {
            if (_appView is null) return false;
            try { return _appView.IsViewModeSupported(mode); }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.IsViewModeSupported", ex);
                return false;
            }
        }

        /// <summary>
        /// UWP 平台能力（WinUI 3 <c>AppWindow</c> 无对应属性）：禁止/恢复本窗口被截图、
        /// 录屏或投屏捕获。可读写，探针用 true→false→true 往返验证。
        /// </summary>
        public bool IsScreenCaptureEnabled
        {
            get
            {
                if (_appView is null) return true;
                try { return _appView.IsScreenCaptureEnabled; }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.IsScreenCaptureEnabled.get", ex);
                    return true;
                }
            }
            set
            {
                if (_appView is null) return;
                try { _appView.IsScreenCaptureEnabled = value; }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.IsScreenCaptureEnabled.set", ex);
                }
            }
        }

        /// <summary>
        /// 视图持久化标识：<c>ApplicationView.PersistedStateId</c>，对应 WinUI 3
        /// <c>AppWindow.PersistedStateId</c> / 框架 <c>WindowSpec.PersistenceId</c>。
        /// 平台据此保存/恢复视图状态，不等于框架自己的布局持久化。
        /// </summary>
        public string PersistedStateId
        {
            get
            {
                if (_appView is null) return string.Empty;
                try { return _appView.PersistedStateId ?? string.Empty; }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.PersistedStateId.get", ex);
                    return string.Empty;
                }
            }
            set
            {
                if (_appView is null) return;
                try { _appView.PersistedStateId = value; }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.PersistedStateId.set", ex);
                }
            }
        }

        /// <summary>布局边界模式：<c>UseVisible</c>（可见区，默认）/ <c>UseCoreWindow</c>（整个客户区）。</summary>
        public global::Windows.UI.ViewManagement.ApplicationViewBoundsMode DesiredBoundsMode
        {
            get
            {
                if (_appView is null) return default;
                try { return _appView.DesiredBoundsMode; }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.DesiredBoundsMode.get", ex);
                    return default;
                }
            }
            set
            {
                if (_appView is null) return;
                try { _appView.SetDesiredBoundsMode(value); }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.DesiredBoundsMode.set", ex);
                }
            }
        }

        /// <summary>
        /// 全屏时系统边缘手势覆盖层策略：<c>Standard</c> / <c>Minimal</c>。
        /// 对应 WinUI 3 <c>FullScreenPresenter</c> 的覆盖层行为。
        /// </summary>
        public global::Windows.UI.ViewManagement.FullScreenSystemOverlayMode FullScreenSystemOverlayMode
        {
            get
            {
                if (_appView is null) return default;
                try { return _appView.FullScreenSystemOverlayMode; }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.FullScreenSystemOverlayMode.get", ex);
                    return default;
                }
            }
            set
            {
                if (_appView is null) return;
                try { _appView.FullScreenSystemOverlayMode = value; }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.FullScreenSystemOverlayMode.set", ex);
                }
            }
        }

        /// <summary>全屏时重新显示标准系统 UI（标题栏等）。</summary>
        public void ShowStandardSystemOverlays()
        {
            if (_appView is null) return;
            try { _appView.ShowStandardSystemOverlays(); }
            catch (Exception ex)
            {
                DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.ShowStandardSystemOverlays", ex);
            }
        }

        /// <summary>
        /// 一次性读出 <c>ApplicationView</c> 的只读状态 + <c>Window.Visible</c>。
        /// UWP 没有 WinUI 3 <c>AppWindow.Changed</c> 那种统一变更通知，
        /// 所以状态以快照形式提供，变化通知由 <c>VisibleBoundsChanged</c> /
        /// <c>VisibilityChanged</c> 两个平台事件分别转发。
        /// </summary>
        public WindowViewState ViewState
        {
            get
            {
                if (_appView is not { } av) return default;
                try
                {
                    return new WindowViewState(
                        av.Id,
                        av.ViewMode,
                        av.IsFullScreenMode,
                        av.Orientation,
                        av.AdjacentToLeftDisplayEdge,
                        av.AdjacentToRightDisplayEdge,
                        av.IsOnLockScreen,
                        av.DesiredBoundsMode,
                        _owner._window.Visible,
                        av.IsScreenCaptureEnabled,
                        av.PersistedStateId ?? string.Empty,
                        av.VisibleBounds);
                }
                catch (Exception ex)
                {
                    DiagnosticLog.SwallowedError(LogCategory.Hosting, "UwpWindowOps.ViewState", ex);
                    return default;
                }
            }
        }
    }
}
