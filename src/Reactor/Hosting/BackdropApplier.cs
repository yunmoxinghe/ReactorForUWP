using System.Diagnostics;
using Microsoft.UI.Reactor.Core;
using Windows.UI;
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
/// <c>BackgroundSource = HostBackdrop</c>（窗口级亚克力）。前者是附加属性、只能挂在
/// <see cref="Control"/> 上且要求内容背景透明；后者是普通画刷。
/// <para>
/// <b>不接应用内亚克力</b>：<c>AcrylicBackgroundSource.Backdrop</c> 采样应用内 XAML
/// 内容，是给 Flyout / NavigationView 这类 XAML 元素的 <c>Background</c> 用的，不是
/// 窗口背景材质。本 applier 只服务窗口，故只保留 HostBackdrop 一支。
/// </para>
/// <para>
/// 2026-11-05 所有权修正：<see cref="ReactorHost"/> 每次 render 都会写
/// <c>Window.Content</c>。早先的实现为了让 Mica 附加属性有 Control 宿主，在每帧
/// render 末尾再把一层 ContentControl「抢回」窗口根 —— 两个所有者争同一个槽位，
/// 点击触发的状态更新必然再撞一次，内容树会被吞掉（用户反馈「点一下内容就没了」）。
/// 现在改为一次性建立稳定根，<c>Window.Content</c> 在本 applier 生命周期内只写一次：
/// <code>
/// Window.Content = ContentControl(_root，挂 Mica 附加属性，材质画刷也写这里)
///   └─ Border(_slot，恒透明，交给 ReactorHost.ContentTarget)
///        └─ Reactor 内容（每帧只写 _slot.Child）
/// </code>
/// 材质切换只改 <c>_root</c> 的附加属性或 <c>_root.Background</c>，结构永不变化；
/// 撤销/Reset 也不拆容器。这是用框架自带的 <c>ContentTarget</c> 机制消除竞态，
/// 没有重设计 Reconciler，也没有引入 HWND / DWM 互操作。
/// </para>
/// <para>
/// <b>2026-11-05 二次修正（对照 UWP-Blank-Template + WinUI 2 官方源码）</b>：
/// 官方 <c>dev/Materials/Backdrop/BackdropMaterial.cpp</c> 证实，附加属性置 true 时
/// <c>BackdropMaterialState</c> 会<b>接管同一个 Control 的 Background 属性</b>（有
/// MicaController 时写透明刷，Win10/回退时写不透明主题色，并在主题/高对比度变化时重写）；
/// 置 false 时 <c>Dispose()</c> <b>不还原</b> Background。因此 Mica 与 Acrylic 必须写在
/// <b>同一个 Control</b> 上，且顺序固定：Mica = 先清自己写的刷再 Set(true)，
/// Acrylic = 先 Set(false) 释放所有权再写刷。早先把画刷写到子级 <c>_slot</c>，
/// 会让 WinUI 残留的回退刷留在 <c>_root</c>，Win10/高对比度下双重着色。
/// 同时缓存并复用单个 AcrylicBrush（模板做法）：切换不换对象、主题变化只原地改
/// TintColor/FallbackColor，避免每次重建合成效果产生空帧。
/// </para>
/// </remarks>
internal sealed class BackdropApplier
{
    // Windows whose native surface has been torn down (Window.Closed has fired).
    // Writing a backdrop on such a window faults deep in the WinUI backdrop
    // interop — an unmanaged fault no try/catch can trap — and the WinUI backdrop
    // machinery is global, so the corruption takes down later windows in the same
    // process too. Tracked process-wide (keyed weakly on the Window) and consulted
    // before every background write. (issue #647)
    private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> s_closedWindows = new();
    private static readonly object s_closedMarker = new();

    /// <summary>
    /// Record that <paramref name="window"/>'s native surface has been torn down
    /// (its <c>Closed</c> event fired). Idempotent. (issue #647)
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

    // 稳定根：_root 只赋值一次，_slot 是 ReactorHost 唯一的内容目标。
    // 材质（Mica 附加属性 + 材质画刷）全部落在 _root 这一个 Control 上；
    // _slot 生命周期内恒透明，保证 Mica 能透过内容区显示。
    private ContentControl? _root;
    private Border? _slot;
    private global::System.Action<Border?>? _setContentTarget;

    // 复用的窗口级亚克力画刷。模板的做法：切换材质不重建画刷对象，
    // 主题变化时只原地改 TintColor/FallbackColor，避免合成效果重建产生空帧。
    private AcrylicBrush? _acrylicBrush;
    // 主题资源刷是平台共享实例，不能改它的 TintColor；只有退化自建的才能原地改。
    private bool _acrylicBrushOwned;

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

    /// <summary>
    /// Installs the window's stable content root exactly once and hands the inner
    /// <see cref="Border"/> to <see cref="ReactorHost.ContentTarget"/>. Must run
    /// before the first render (called from the <see cref="ReactorWindow"/>
    /// constructor). From this point on <c>Window.Content</c> is owned solely by
    /// this applier and <see cref="ReactorHost"/> writes only <c>_slot.Child</c>.
    /// </summary>
    internal void InstallStableRoot(global::System.Action<Border?> setContentTarget)
    {
        if (_window is null || _root is not null) return;
        _setContentTarget = setContentTarget;

        _slot = new Border
        {
            Background = null,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _root = new ContentControl
        {
            Content = _slot,
            Background = null,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        // 主题变化时原地更新自建亚克力画刷，不重建对象（模板做法）。
        // Mica 附加属性置位时 Background 归 WinUI 所有，handler 会自行跳过。
        _root.ActualThemeChanged += OnRootActualThemeChanged;

        // 唯一一次写 Window.Content。之后任何 render / 材质切换都不再碰它。
        _window.Content = _root;
        setContentTarget(_slot);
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

        // 未接线的宿主（例如外部直接 new ReactorHost 而不经 ReactorWindow）不偷偷
        // 抢窗口根：那会重新引入两个所有者的竞态。如实记一行并让本次 apply no-op。
        if (_root is null)
        {
            Debug.WriteLine("[Reactor] Backdrop stable root not installed; apply ignored. Call InstallStableRoot before the first render.");
            return false;
        }

        var nextKind = choice?.Kind;
        var nextFactory = choice?.Factory;

        // No change since last apply — bail out before touching the window.
        // 稳定根之后不再需要「宿主是否被顶掉」的检查：它不可能被顶掉。
        if (_hasApplied && nextKind == _lastKind && ReferenceEquals(nextFactory, _lastFactory))
            return false;

        bool wantsMica = nextKind is BackdropKind.Mica or BackdropKind.MicaAlt;

        Brush? backdrop = null;
        if (!wantsMica)
        {
            try
            {
                backdrop = nextFactory is not null
                    ? nextFactory()
                    // 内置桌面亚克力走缓存实例：反复切换不重建画刷对象。
                    : nextKind == BackdropKind.DesktopAcrylic
                        ? GetOrCreateAcrylicBrush()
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
                // 顺序按官方语义：先把应用自己写的画刷从 _root 上摘掉，
                // 再挂 Mica —— 挂上之后 _root.Background 即归 WinUI 2 所有。
                ClearOwnBackground();
                SetMica(true);
            }
            else
            {
                // 先摘附加属性释放 Background 所有权（Dispose 不会还原它），
                // 再由应用把材质画刷写回同一个 Control。
                SetMica(false);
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
    /// The stable root is deliberately NOT torn down: removing it would hand
    /// Window.Content ownership back to the per-render path and reintroduce the
    /// content-loss race this applier exists to prevent.
    /// </summary>
    public void Reset(bool windowClosed = false)
    {
        bool canTouchWindow = !windowClosed && !WindowSurfaceGone;

        if (_window is null)
        {
            _hasApplied = false;
            return;
        }

        if (canTouchWindow)
        {
            try
            {
                SetMica(false);
                ApplyBackground(CurrentRoot(), null);
            }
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
    /// <item>DesktopAcrylic → <c>SystemControlAcrylicWindowBrush</c>（HostBackdrop，窗口级亚克力）。</item>
    /// <item>Transparent → UWP 无对应物，保留警告并降级为无背景。</item>
    /// <item>应用内亚克力（Backdrop 源）不属于窗口材质，已从 <see cref="BackdropKind"/>
    /// 删除；XAML 元素要用请自己设 <c>AcrylicBrush</c>。</item>
    /// </list>
    /// </remarks>
    internal static Brush? Materialize(BackdropKind? kind) => kind switch
    {
        null or BackdropKind.None => null,
        BackdropKind.Mica => null,
        BackdropKind.MicaAlt => null,
        BackdropKind.DesktopAcrylic => CreateWindowAcrylicBrush(),
        BackdropKind.Transparent => TransparentUnsupported(),
        _ => null,
    };

    // UWP 系统自带的窗口级亚克力主题资源（HostBackdrop）。它自带
    // Light/Dark/HighContrast 三套字典，并随「透明效果关闭 / 省电模式 / 低端硬件」
    // 自动回退纯色，比手写 tint 更贴近官方推荐做法（Microsoft Learn《Acrylic
    // material》）。资源缺失时才退化到代码构造，且只设 HostBackdrop，不编造 tint 配方。
    private const string WindowAcrylicResourceKey = "SystemControlAcrylicWindowBrush";

    /// <summary>只构造窗口级（HostBackdrop）亚克力画刷，不产生 Backdrop 源的画刷。</summary>
    internal static Brush CreateWindowAcrylicBrush() => CreateWindowAcrylicBrush(out _);

    /// <param name="owned">
    /// <c>true</c> 表示退化自建的画刷，可以由本 applier 原地改 TintColor；
    /// <c>false</c> 表示取到的是平台主题资源里的共享实例，禁止改动。
    /// </param>
    internal static Brush CreateWindowAcrylicBrush(out bool owned)
    {
        try
        {
            var resources = Application.Current?.Resources;
            if (resources is not null && resources.ContainsKey(WindowAcrylicResourceKey)
                && resources[WindowAcrylicResourceKey] is Brush themed)
            {
                Debug.WriteLine($"[Reactor] Acrylic theme resource used: {WindowAcrylicResourceKey} -> {themed.GetType().Name}");
                owned = false;
                return themed;
            }
            Debug.WriteLine($"[Reactor] Acrylic theme resource '{WindowAcrylicResourceKey}' unavailable; using default-tint AcrylicBrush.");
        }
        catch (global::System.Exception ex)
        {
            Debug.WriteLine($"[Reactor] Acrylic theme resource lookup failed for '{WindowAcrylicResourceKey}': {ex.GetType().Name}: {ex.Message}");
        }

        var tint = AcrylicTintFor(ElementTheme.Default);
        owned = true;
        return new AcrylicBrush
        {
            BackgroundSource = AcrylicBackgroundSource.HostBackdrop,
            TintColor = tint,
            TintOpacity = 0.8,
            FallbackColor = tint,
        };
    }

    /// <summary>
    /// Toggles the WinUI 2 Mica attached property on the stable root. Pure
    /// property write — never re-parents anything. The attached property is the
    /// single source of truth: WinUI owns it and can change it, so we read it
    /// back instead of keeping a private bool that can drift out of sync.
    /// </summary>
    private void SetMica(bool value)
    {
        if (_root is null) return;
        if (MuxControls.BackdropMaterial.GetApplyToRootOrPageBackground(_root) == value) return;
        MuxControls.BackdropMaterial.SetApplyToRootOrPageBackground(_root, value);
    }

    /// <summary>
    /// 材质宿主恒为 <c>_root</c>：Mica 附加属性和材质画刷必须落在同一个
    /// <see cref="Control"/> 上（WinUI 2 会接管该 Control 的 Background 所有权）。
    /// 内容槽 <c>_slot</c> 恒透明，只承载 Reactor 内容。
    /// </summary>
    private FrameworkElement? CurrentRoot() => _root;

    /// <summary>只清理由本 applier 写上去的背景，绝不擦掉应用自己声明的 Background。</summary>
    private void ClearOwnBackground()
    {
        if (_root is null || _appliedBrush is null) return;
        if (TryGetBackground(_root, out var current) && ReferenceEquals(current, _appliedBrush))
            SetBackground(_root, null);
        _appliedBrush = null;
    }

    /// <summary>
    /// 复用的窗口级亚克力画刷。模板做法：切换材质不重建画刷对象，只在主题变化时
    /// 原地改 TintColor/FallbackColor，避免合成效果重建产生空帧。
    /// 主题资源刷是平台共享实例，不能改它的 TintColor；只有退化自建的才标记 owned。
    /// </summary>
    private Brush GetOrCreateAcrylicBrush()
    {
        if (_acrylicBrush is not null) return _acrylicBrush;
        var created = CreateWindowAcrylicBrush(out bool owned);
        if (created is AcrylicBrush ab)
        {
            _acrylicBrush = ab;
            _acrylicBrushOwned = owned;
        }
        return created;
    }

    /// <summary>主题变化时只原地改自建画刷的两个属性，不换对象、不动可视树。</summary>
    private void OnRootActualThemeChanged(FrameworkElement sender, object args)
    {
        if (_root is null || _acrylicBrush is null || !_acrylicBrushOwned) return;
        // Mica 置位时 Background 归 WinUI 2 所有，别去改它写的刷。
        if (MuxControls.BackdropMaterial.GetApplyToRootOrPageBackground(_root)) return;
        if (!ReferenceEquals(_root.Background, _acrylicBrush)) return;
        var tint = AcrylicTintFor(sender.ActualTheme);
        _acrylicBrush.TintColor = tint;
        _acrylicBrush.FallbackColor = tint;
    }

    private static Color AcrylicTintFor(ElementTheme theme)
    {
        bool dark = theme switch
        {
            ElementTheme.Dark => true,
            ElementTheme.Light => false,
            _ => Application.Current?.RequestedTheme == ApplicationTheme.Dark,
        };
        // 与 UWP-Blank-Template 的 Acrylic 配方一致：首帧就有不透明 Fallback，
        // 合成效果未就绪 / Win10 回退 / 关透明效果 / 高对比度时不会闪黑或闪白。
        return dark
            ? Color.FromArgb(255, 32, 32, 32)
            : Color.FromArgb(255, 243, 243, 243);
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
