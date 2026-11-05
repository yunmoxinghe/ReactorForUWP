using System.Diagnostics;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// Applies a Reactor <see cref="BackdropChoice"/> modifier to a hosting
/// <see cref="Window"/>. Mutates the window's content-root background only when the
/// effective backdrop kind has changed since the last application, so repeated
/// re-renders that carry the same backdrop modifier do not allocate or trigger
/// visual reflows.
/// </summary>
/// <remarks>
/// Spec 033 §6. Hosting boundaries (<see cref="ReactorHost"/>,
/// <see cref="ReactorHostControl"/>) own one instance of this helper for the
/// lifetime of the host. <see cref="ReactorHostControl"/> hosts that do not own
/// their window pass <c>null</c> for <c>window</c> and the applier no-ops with a
/// debug log.
/// UWP 移植：WinUI3 的窗口级 <c>Window.SystemBackdrop</c> 在 UWP 不存在。官方 UWP
/// 入口是 WinUI 2 的 <c>Microsoft.UI.Xaml.Controls.BackdropMaterial</c>（Mica，
/// Win11 22000+；Win10 由控件自身回退纯色），以及 <see cref="AcrylicBrush"/> 的
/// <c>BackgroundSource</c>（HostBackdrop / Backdrop）。前者是附加属性、只能挂在
/// <see cref="Control"/> 上且要求内容背景透明；后者是普通画刷。
/// </remarks>
internal sealed class BackdropApplier
{
    // Windows whose native surface has been torn down (Window.Closed has fired).
    // Writing Window.SystemBackdrop on such a window faults with an
    // ACCESS_VIOLATION (0xC0000005) deep in the WinUI backdrop interop — an
    // unmanaged fault no try/catch can trap — and the WinUI backdrop machinery
    // is global, so the corruption takes down later windows in the same process
    // too. A window can outlive its native surface in two ways that reach a
    // BackdropApplier: an app-driven Application.Exit() that tears down every
    // open window mid-process, and a test harness that reuses one Window object
    // across many hosts. Tracked process-wide (keyed weakly on the Window so a
    // genuinely collected window doesn't leak) and consulted before every
    // background write. (issue #647)
    private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> s_closedWindows = new();
    private static readonly object s_closedMarker = new();

    /// <summary>
    /// Record that <paramref name="window"/>'s native surface has been torn down
    /// (its <c>Closed</c> event fired), so no <see cref="BackdropApplier"/> — including
    /// one created later for a reused window — writes a backdrop on it
    /// again. Idempotent. (issue #647)
    /// </summary>
    internal static void MarkWindowClosed(Window? window)
    {
        if (window is null) return;
        s_closedWindows.AddOrUpdate(window, s_closedMarker);
    }

    private readonly Window? _window;

    // Last-applied state — used so the host's per-render apply pass is a no-op
    // when the modifier hasn't changed. We compare on kind/factory identity, not
    // on the materialized backdrop instance, because WinUI's setter triggers a
    // visual reflow even when the new value equals the old.
    private BackdropKind? _lastKind;
    private global::System.Func<Brush?>? _lastFactory;
    private bool _hasApplied;

    // Spec 036 §3.3 — a window-level default seeded by WindowSpec.Backdrop.
    // The render-pass Apply consults this when the tree's modifier is null
    // so apps that declare backdrop on the spec don't have to also push a
    // Backdrop modifier through the root component.
    private BackdropChoice? _windowDefault;

    // UWP 移植：Mica 的宿主。ReactorHost 每次内容根变化时直接写
    // Window.Content，会把它顶掉；Apply 在每次 render pass 末尾被调用，因此这里
    // 只做引用级的宿主结构校验并在必要时重挂（不重新物化材质）。
    private ContentControl? _micaHost;
    private bool _micaApplied;

    // 标记「本 applier 造的宿主」。ReactorHost 每次 render 都会重写 Window.Content，
    // 切材质时窗口上可能残留上一轮的宿主；没有标记就无法区分它和应用自己的
    // ContentControl，容易把宿主再塞进另一个宿主的 Content（0x80070057 + 内容树丢失）。
    private static readonly object s_micaHostMarker = new();

    private static bool IsMicaHost(UIElement? element)
        => element is ContentControl cc && ReferenceEquals(cc.Tag, s_micaHostMarker);

    // 只清理由本 applier 写上去的背景，不替应用擦掉它自己声明的 Background。
    private Brush? _appliedBrush;

    public BackdropApplier(Window? window)
    {
        _window = window;
    }

    // True once the owning window's native surface has been torn down — see
    // s_closedWindows. Background writes are skipped from here on. (issue #647)
    private bool WindowSurfaceGone => _window is not null && s_closedWindows.TryGetValue(_window, out _);

    /// <summary>
    /// Sets the window-level default backdrop. Used by
    /// <see cref="ReactorWindow"/> to apply <see cref="WindowSpec.Backdrop"/>
    /// before the first render so the user sees the right material from
    /// frame zero. Tree-level <c>BackdropChoice</c> modifiers still take
    /// precedence on subsequent renders.
    /// </summary>
    internal void SetWindowDefault(BackdropChoice? choice)
    {
        _windowDefault = choice;
    }

    /// <summary>True when this applier has a real owning window to mutate.</summary>
    public bool HasWindow => _window is not null;

    /// <summary>
    /// Applies <paramref name="choice"/> to the window. Pass <c>null</c> to clear
    /// the backdrop (returns the window to its default — usually
    /// system-themed solid background).
    /// </summary>
    /// <returns>
    /// True if the backdrop on the window changed as a result of this call.
    /// </returns>
    public bool Apply(BackdropChoice? choice)
    {
        // Tree modifier wins; fall back to the window-level default seeded
        // from WindowSpec.Backdrop. (spec 036 §3.3)
        choice ??= _windowDefault;
        if (_window is null)
        {
            // Spec: no-op + debug log when the host does not own a Window.
            // Only log on first encounter so re-renders aren't noisy.
            if (!_hasApplied && choice is not null)
            {
                Debug.WriteLine("[Reactor] Backdrop modifier ignored: host does not own a Window.");
                _hasApplied = true;
            }
            return false;
        }

        // The window's native surface has been torn down (e.g. Application.Exit
        // closed it, or the harness is reusing a closed Window). Skip it. (issue #647)
        if (WindowSurfaceGone)
            return false;

        var nextKind = choice?.Kind;
        var nextFactory = choice?.Factory;

        // Mica 生效期间，ReactorHost 换内容根会重写 Window.Content，把宿主顶掉。
        // 每帧做一次引用级检查；宿主被顶掉时本次不能短路，要把材质重新挂回去。
        bool hostReinstalled = _micaApplied && EnsureMicaHost();

        // No change since last apply — bail out before touching the window.
        if (_hasApplied && !hostReinstalled && nextKind == _lastKind && ReferenceEquals(nextFactory, _lastFactory))
            return false;

        bool wantsMica = nextKind is BackdropKind.Mica or BackdropKind.MicaAlt;

        Brush? backdrop = null;
        if (!wantsMica)
        {
            try
            {
                backdrop = nextFactory is not null
                    ? nextFactory()
                    : Materialize(nextKind);
            }
            catch (global::System.Exception ex)
            {
                // Backdrop instantiation can fail on Win10 or under restricted hosting
                // models. A constructor throw would otherwise propagate up the render
                // loop; catch and fall back to "no backdrop" with a diagnostic log.
                Debug.WriteLine($"[Reactor] Backdrop materialization failed for kind={nextKind}: {ex.GetType().Name}: {ex.Message}");
                if (nextKind == BackdropKind.Transparent)
                    Core.Diagnostics.DiagnosticLog.Warning(Core.Diagnostics.LogCategory.Hosting, "Backdrop.Transparent", "TransparentBackdrop is unsupported; falling back to no backdrop.");
                backdrop = null;
            }
        }

        try
        {
            if (wantsMica)
            {
                if (nextKind == BackdropKind.MicaAlt)
                {
                    // WinUI 2 的 BackdropMaterial 只暴露 Mica 一种材质，没有 Windows App SDK
                    // MicaKind.BaseAlt 的对应物。不伪造 tint，明确记为降级。
                    Debug.WriteLine("[Reactor] BackdropKind.MicaAlt has no UWP counterpart; applying Mica (alt variant unavailable).");
                }
                EnsureMicaHost();
                ClearOwnBackground();
            }
            else
            {
                ReleaseMicaHost(restoreContent: true);
                bool applied = ApplyBackground(CurrentRoot(), backdrop);
                _appliedBrush = applied ? backdrop : null;
            }
        }
        catch (global::System.Exception ex)
        {
            Debug.WriteLine($"[Reactor] Backdrop apply threw: {ex.GetType().Name}: {ex.Message}");
            return false;
        }

        Debug.WriteLine(
            $"[Reactor] Backdrop set on window {_window.GetHashCode():X8}: kind={(nextKind?.ToString() ?? (nextFactory is not null ? "factory" : "None"))}");

        _lastKind = nextKind;
        _lastFactory = nextFactory;
        _hasApplied = true;
        return true;
    }

    /// <summary>
    /// Clears the backdrop and resets internal state. Called by the host on dispose
    /// so subsequent non-Reactor hosts on the same window see a clean slate.
    /// </summary>
    /// <param name="windowClosed">
    /// When <c>true</c> the owning window has already been closed/destroyed. The
    /// background write is then skipped (in addition to the
    /// process-wide closed-window guard).
    /// Clearing the backdrop on a window that is going away is pointless anyway.
    /// The internal last-applied state is still reset so a reused applier starts
    /// clean. (issue #647)
    /// </param>
    public void Reset(bool windowClosed = false)
    {
        bool canTouchWindow = !windowClosed && !WindowSurfaceGone;

        if (_window is null)
        {
            _hasApplied = false;
            return;
        }

        // 先撤销 Mica 附加属性（窗口已毁时只清本地引用，不再碰 Window.Content）。
        ReleaseMicaHost(restoreContent: canTouchWindow);

        if (canTouchWindow)
        {
            try { ApplyBackground(CurrentRoot(), null); }
            catch (global::System.Exception ex)
                when (ex is global::System.ObjectDisposedException
                    or global::System.InvalidOperationException
                    or global::System.ArgumentException)
            {
                Debug.WriteLine($"[Reactor] Backdrop reset failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        _appliedBrush = null;
        _lastKind = null;
        _lastFactory = null;
        _hasApplied = false;
    }

    /// <summary>
    /// Materializes a built-in backdrop instance for the given kind. Returns null
    /// for <see cref="BackdropKind.None"/> (clears the host window) and for Mica
    /// variants (Mica is an attached property, not a <see cref="Brush"/>).
    /// </summary>
    /// <remarks>
    /// Visible for tests in the same assembly so the materialization mapping can
    /// be exercised without standing up a full host.
    /// UWP 移植映射（2026-11-05 按 Microsoft Learn 复核）：
    /// <list type="bullet">
    /// <item>Mica / MicaAlt → <c>BackdropMaterial.ApplyToRootOrPageBackground</c>；此处返回 null。</item>
    /// <item>DesktopAcrylic → HostBackdrop 亚克力（采样窗口背后的桌面/其他窗口）。</item>
    /// <item>AcrylicThin → Backdrop 亚克力（应用内亚克力，采样应用内容）。</item>
    /// <item>Transparent → UWP 无对应物，保留警告并降级为无背景。</item>
    /// </list>
    /// </remarks>
    internal static Brush? Materialize(BackdropKind? kind) => kind switch
    {
        null or BackdropKind.None => null,
        BackdropKind.Mica => null,
        BackdropKind.MicaAlt => null,
        BackdropKind.DesktopAcrylic => CreateAcrylicBrush(hostBackdrop: true),
        BackdropKind.AcrylicThin => CreateAcrylicBrush(hostBackdrop: false),
        BackdropKind.Transparent => TransparentUnsupported(),
        _ => null,
    };

    // UWP 系统自带的亚克力主题资源：Window = HostBackdrop（桌面亚克力），
    // Element = Backdrop（应用内亚克力）。它们自带 Light/Dark/HighContrast 三套
    // 字典，并随「透明效果关闭 / 省电模式 / 低端硬件」自动回退纯色，比手写 tint 更
    // 贴近官方推荐做法（见 Microsoft Learn《Acrylic material》）。资源缺失时才退化到
    // 代码构造，且只设 BackgroundSource，不编造 tint 配方。
    private const string WindowAcrylicResourceKey = "SystemControlAcrylicWindowBrush";
    private const string ElementAcrylicResourceKey = "SystemControlAcrylicElementBrush";

    internal static Brush CreateAcrylicBrush(bool hostBackdrop)
    {
        string key = hostBackdrop ? WindowAcrylicResourceKey : ElementAcrylicResourceKey;
        try
        {
            var resources = Application.Current?.Resources;
            if (resources is not null && resources.ContainsKey(key) && resources[key] is Brush themed)
            {
                Debug.WriteLine($"[Reactor] Acrylic theme resource used: {key} -> {themed.GetType().Name}");
                return themed;
            }
            Debug.WriteLine($"[Reactor] Acrylic theme resource '{key}' unavailable; using default-tint AcrylicBrush.");
        }
        catch (global::System.Exception ex)
        {
            Debug.WriteLine($"[Reactor] Acrylic theme resource lookup failed for '{key}': {ex.GetType().Name}: {ex.Message}");
        }

        return new AcrylicBrush
        {
            BackgroundSource = hostBackdrop
                ? AcrylicBackgroundSource.HostBackdrop
                : AcrylicBackgroundSource.Backdrop,
        };
    }

    /// <summary>
    /// Ensures a stable <see cref="ContentControl"/> root carrying the WinUI 2 Mica
    /// attached property. Returns true when the host had to be created or re-attached
    /// (i.e. the content root moved).
    /// </summary>
    /// <remarks>
    /// <para>The WinUI 2 <c>BackdropMaterial.SetApplyToRootOrPageBackground</c>
    /// accessor takes a <c>Windows.UI.Xaml.Controls.Control</c>; a Reactor root is
    /// normally a <see cref="Panel"/>, so the attached property cannot be set on it.
    /// A ContentControl wrapper is the smallest XAML-level shape that both hosts the
    /// whole content region and satisfies the API. No HWND / DWM interop is used.</para>
    /// <para>Official guidance: "do not also set the Background property on the UI
    /// content. The background must be transparent so the backdrop material shows
    /// through." The wrapper's Background is therefore left null, and
    /// <see cref="ClearOwnBackground"/> only removes a brush this applier wrote.</para>
    /// </remarks>
    private bool EnsureMicaHost()
    {
        if (_window is null) return false;
        if (_micaHost is not null && ReferenceEquals(_window.Content, _micaHost))
            return false;

        var content = _window.Content;
        // 窗口上挂着我们造的旧宿主（ReactorHost 换根顶掉了本轮宿主，或上一轮
        // ReleaseMicaHost 没走还原分支）：先把它里面的真实 UI 内容取出来。
        // 绝不把 ContentControl 塞进另一个 ContentControl.Content —— 那会抛
        // ArgumentException(0x80070057)，并把整棵内容树吞掉（用户看到按钮全没了）。
        if (!ReferenceEquals(content, _micaHost) && IsMicaHost(content))
        {
            var stale = (ContentControl)content;
            content = stale.Content as UIElement;
            stale.Content = null;
        }
        // 兜底：自引用无论如何都不允许。
        if (ReferenceEquals(content, _micaHost)) return false;

        // Detach before re-parenting: WinUI throws "Element already has a logical
        // parent" otherwise.
        _window.Content = null;

        if (_micaHost is null)
        {
            _micaHost = new ContentControl
            {
                Tag = s_micaHostMarker,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Background = null,
            };
        }
        else
        {
            _micaHost.Content = null;
        }

        if (!_micaApplied)
        {
            MuxControls.BackdropMaterial.SetApplyToRootOrPageBackground(_micaHost, true);
            _micaApplied = true;
        }

        _micaHost.Content = content;
        _window.Content = _micaHost;
        return true;
    }

    private void ReleaseMicaHost(bool restoreContent)
    {
        var host = _micaHost;
        if (host is null) return;

        if (_micaApplied)
        {
            try { MuxControls.BackdropMaterial.SetApplyToRootOrPageBackground(host, false); }
            catch (global::System.Exception ex)
            {
                Debug.WriteLine($"[Reactor] BackdropMaterial detach failed: {ex.GetType().Name}: {ex.Message}");
            }
            _micaApplied = false;
        }

        var current = _window?.Content;
        var inner = host.Content as UIElement;
        host.Content = null;

        if (restoreContent && _window is not null)
        {
            if (ReferenceEquals(current, host))
                _window.Content = inner;                    // 常规：还原真实内容根
            else if (IsMicaHost(current))
                ((ContentControl)current).Content = inner;  // 后继宿主：把内容迁过去，别丢
            // 否则 ReactorHost 已经把新根写进 Window.Content；宿主持有的旧根
            // 按框架正常换根语义丢弃，绝不写回去覆盖新根。
        }

        _micaHost = null;
    }

    /// <summary>内容根：Mica 宿主在位时它在 host.Content 里，否则就是 Window.Content。</summary>
    private FrameworkElement? CurrentRoot()
    {
        var content = _window?.Content;
        if (_micaHost is not null && ReferenceEquals(content, _micaHost))
            return _micaHost.Content as FrameworkElement;
        return content as FrameworkElement;
    }

    /// <summary>只清理由本 applier 写上去的背景，绝不擦掉应用自己声明的 Background。</summary>
    private void ClearOwnBackground()
    {
        var root = CurrentRoot();
        if (root is null || _appliedBrush is null) return;
        if (TryGetBackground(root, out var current) && ReferenceEquals(current, _appliedBrush))
            SetBackground(root, null);
        _appliedBrush = null;
    }

    // UWP 的 Window 没有 SystemBackdrop 属性；背景只能落在内容控件上。
    // Border/Panel/Control 覆盖绝大多数 Reactor 宿主根形状；其他类型 no-op。
    private static bool ApplyBackground(FrameworkElement? fe, Brush? brush)
    {
        if (fe is null) return false;
        switch (fe)
        {
            case Border border:
                border.Background = brush;
                return true;
            case Panel panel:
                panel.Background = brush;
                return true;
            case Control control:
                control.Background = brush;
                return true;
            default:
                Debug.WriteLine("[Reactor] Backdrop background ignored: window content type does not expose a Background.");
                return false;
        }
    }

    private static bool TryGetBackground(FrameworkElement fe, out Brush? brush)
    {
        switch (fe)
        {
            case Border border: brush = border.Background; return true;
            case Panel panel: brush = panel.Background; return true;
            case Control control: brush = control.Background; return true;
            default: brush = null; return false;
        }
    }

    private static void SetBackground(FrameworkElement fe, Brush? brush) => ApplyBackground(fe, brush);

    private static Brush? TransparentUnsupported()
    {
        Core.Diagnostics.DiagnosticLog.Warning(
            Core.Diagnostics.LogCategory.Hosting,
            "Backdrop.Transparent",
            "TransparentBackdrop has no UWP counterpart; falling back to no backdrop.");
        return null;
    }
}
