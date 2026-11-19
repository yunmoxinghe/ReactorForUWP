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
/// Window.Content = Frame(_root，挂 Mica 附加属性，材质画刷也写这里；Frame 默认模板会绘制 Background，亚克力才真正可见)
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
/// <b>同一个 Control</b> 上，且顺序固定：Mica = 先清背景再 Set(true)，
/// Acrylic = 先 Set(false) 释放所有权再写刷。早先把画刷写到子级 <c>_slot</c>，
/// 会让 WinUI 残留的回退刷留在 <c>_root</c>，Win10/高对比度下双重着色。
/// 同时缓存并复用单个 AcrylicBrush（模板做法）：切换不换对象、主题变化只原地改
/// TintColor/FallbackColor，避免每次重建合成效果产生空帧。
/// </para>
/// <para>
/// <b>2026-11-06 三次修正（严格对齐 UWP-Blank-Template 的 Acrylic 配方）</b>：
/// 模板 <c>App.xaml.cs:99-172</c> 不取 <c>SystemControlAcrylicWindowBrush</c>，
/// 而是在同一个根 <see cref="Control"/> 上自建 <see cref="AcrylicBrush"/>：
/// <c>BackgroundSource=HostBackdrop</c>、<c>TintColor</c> 按主题取
/// <c>#FF202020</c>(Dark) / <c>#FFF3F3F3</c>(Light)、<c>TintOpacity=0.8</c>、
/// <c>FallbackColor=TintColor</c>；主题变化只<b>原地改</b>同一个画刷的两个颜色，
/// 从不换对象；应用失败时退回不透明 <see cref="SolidColorBrush"/> 兜底首帧。
/// 平台共享资源在 WinUI 2 的 Dark 字典里是 <c>#FF1C1C1C / 0.8 / #FF1F1F1F</c>
/// （<c>AcrylicBrush_rs3_themeresources.xaml:12-17</c>），它是共享实例、不能改
/// tint，也不随应用 <c>RequestedTheme</c> 重解析；深色下与「合成失败变黑」无法区分。
/// 自建刷让配方可见、可控、可随主题切换 —— 这是模板的做法。
/// </para>
/// <para>
/// <b>2026-11-06 根因（已坐实，非环境/非配方）</b>：
/// 之前「亚克力变黑」不是配方、也不是系统禁用，而是<b>窗口根用了 <see cref="ContentControl"/>——
/// 它的默认模板只有裸 <c>ContentPresenter</c>、不绑定 <c>Background</c>，所以给
/// <c>_root.Background</c> 赋亚克力刷虽能被读回（探针 <c>hostBg=AcrylicBrush</c>），却<b>永不绘制</b>，
/// 窗口直接露出后面那层黑色 <c>CoreWindow</c></b>。这恰好解释了「改 TintOpacity/FallbackColor 完全无效」：
/// 因为刷子压根没被画出来。对照模板用 <see cref="Frame"/> 作窗口根（默认模板
/// <c>Border Background="{TemplateBinding Background}"</c>，Background 会被画出），故把 <c>_root</c>
/// 从 <c>ContentControl</c> 换成 <c>Frame</c>（见 <see cref="InstallStableRoot"/>），亚克力现在真正渲染。
/// 配方本身沿用模板的 <c>TintOpacity=0.8</c> 深色磨砂观感。
/// </para>
/// <para>
/// <b>2026-11-15 四次修正（库级主题接线，对齐 WinUI 2 / 官方模板）</b>：
/// 官方 <c>App.xaml.cs:84-97</c> 的 <c>ApplyTheme()</c> 把主题写到
/// <c>Window.Current.Content.RequestedTheme</c>；WinUI 2 的 <c>XamlWindowHandler</c> 也
/// 只监听窗口根的 <c>ActualThemeChanged</c> 并读它的 <c>ActualTheme</c> 去调
/// <c>MicaController::UpdateTheme</c>（本地
/// <c>参考仓库/microsoft-ui-xaml-winui2/dev/Materials/Backdrop/SystemBackdropWindowHandler.cpp:198-207, 224-233</c>）。
/// 本 applier 的 <c>_root</c> 正是 <c>Window.Content</c>，但此前应用内主题只写在
/// Reactor 内容根 <c>_slot.Child</c>（DSL 的 <c>.RequestedTheme(...)</c>），窗口根恒为
/// Default ⇒ Mica tint / fallback 刷 / 系统按钮都不跟随应用主题。
/// 现在由 <see cref="SyncRootTheme"/> 在每帧 render 后把根树声明的主题同步到 <c>_root</c>，
/// 并把窗口根的 <c>ActualThemeChanged</c> 常驻挂接（两种材质都挂，对齐官方
/// <c>ApplyMaterial()</c> 的 <c>App.xaml.cs:106-111</c>），广播 <see cref="WindowTheme.Changed"/>。
/// 同步只写 <c>RequestedTheme</c> 一个属性，不重建材质、不反复 Set 附加属性，
/// 因此走 WinUI 2 自带的 250ms crossfade，不会触发「代码调用无动画瞬切」。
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

    // 模板做法：缓存一个自建 AcrylicBrush，切换材质不重建对象；主题变化只原地改
    // TintColor/FallbackColor。不使用平台共享主题资源（它不可改、不随应用主题重解析）。
    private AcrylicBrush? _acrylicBrush;
    // 窗口根主题钩子常驻（Mica / Acrylic / None 都挂），对齐官方
    // App.xaml.cs:106-111「无论 Mica 还是 Acrylic 都注册主题切换事件」。
    // 早先只在内置亚克力生效期间挂，Mica 分支注销，导致 Mica 下窗口根
    // 的主题事件没有任何库级消费者。
    private bool _themeHooked;

    // 是否曾由库接管窗口根的 RequestedTheme。根树未声明 .RequestedTheme(...) 时
    // 完全不碰 Window.Content —— app 可能像 GalleryTheme 那样自己按 WinUI 2 的方式
    // 写窗口根，库不能每帧把它覆盖回 Default。
    private bool _rootThemeOwned;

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
        // 窗⼝根必须是会真正绘制 Background 的元素。UWP-Blank-Template 用的是 Frame
        // （其默认模板是 <Border Background="{TemplateBinding Background}">，Background 会被画出）。
        // 之前用 ContentControl：它的默认模板只有裸 ContentPresenter、不绑定 Background，
        // 所以 _root.Background = 亚克力 虽被赋值（探针能读回），却永远不绘制 —— 窗口直接露出
        // 后面那层黑色 CoreWindow，表现为「亚克力变黑 / 改配方无效果」。换成 Frame 对齐模板即修。
        _root = new Frame
        {
            Content = _slot,
            Background = null,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        // 唯一一次写 Window.Content。之后任何 render / 材质切换都不再碰它。
        _window.Content = _root;

        // 窗口根 ActualThemeChanged 常驻挂接：WinUI 2 自己会接住同一事件重写
        // Mica tint（SystemBackdropWindowHandler.cpp:198-207），库这边广播
        // WindowTheme.Changed 并在内置亚克力分支原地改 tint。官方
        // App.xaml.cs:106-111 明确「无论 Mica 还是 Acrylic 都注册主题切换事件」。
        HookThemeChanges();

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
                    // 内置桌面亚克力走模板配方的缓存实例：反复切换不重建画刷对象。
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
                // 官方顺序：无条件把根 Background 置 null，再 Set(true)。挂上之后
                // _root.Background 归 WinUI 2 所有，不留旧刷。主题钩子常驻，不在这里注销
                // （App.xaml.cs:106-111 两种材质都挂）。
                ApplyBackground(_root, null);
                _appliedBrush = null;
                SetMica(true);
            }
            else
            {
                // 模板顺序：先 Set(false) 释放 Background 所有权（Dispose 不会还原它），
                // 再由应用把材质画刷写回同一个 Control。
                SetMica(false);
                bool applied = ApplyBackground(CurrentRoot(), backdrop);
                _appliedBrush = applied ? backdrop : null;
                // 主题钩子常驻；OnRootActualThemeChanged 内部按「当前是否 Mica」+「画刷
                // 是否为本 applier 自建」自行判断要不要改 tint，自定义 factory 画刷不代改。
            }
        }
        catch (global::System.Exception ex)
        {
            Debug.WriteLine($"[Reactor] Backdrop apply threw: {ex.GetType().Name}: {ex.Message}");
            // 模板 ApplyMaterial 的 catch：材质应用失败时写不透明主题色，
            // 避免首帧出现黑/白空窗。这里再包一层，别让兜底把异常抛回 render 循环。
            try { ApplyBackground(_root, new SolidColorBrush(AcrylicTintForTheme())); }
            catch (global::System.Exception fallbackEx)
            {
                Debug.WriteLine($"[Reactor] Backdrop fallback brush failed: {fallbackEx.GetType().Name}: {fallbackEx.Message}");
            }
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

        // 窗口根主题钩子常驻到 host 销毁；这里注销，避免宿主被复用后残留回调。
        UnhookThemeChanges();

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
    /// UWP 移植映射（2026-11-06 按 UWP-Blank-Template + Microsoft Learn 复核）：
    /// <list type="bullet">
    /// <item>Mica / MicaAlt → <c>BackdropMaterial.ApplyToRootOrPageBackground</c>；此处返回 null。</item>
    /// <item>DesktopAcrylic → 按模板自建的 HostBackdrop <c>AcrylicBrush</c>（显式 tint/fallback）。</item>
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

    /// <summary>
    /// 只构造窗口级（HostBackdrop）亚克力画刷，不产生 Backdrop 源的画刷。
    /// 参数与 UWP-Blank-Template <c>App.xaml.cs:118-129</c> 逐项一致。
    /// </summary>
    internal static Brush CreateWindowAcrylicBrush() => CreateWindowAcrylicBrush(out _);

    /// <summary>同上，额外回报画刷是否由本 applier 自建（可原地改 TintColor）。</summary>
    /// <param name="owned">
    /// 恒为 <c>true</c>；保留参数是为了将来若允许外部注入平台共享资源刷（会是
    /// <c>false</c>）时不必改调用点语义。
    /// </param>
    internal static Brush CreateWindowAcrylicBrush(out bool owned)
    {
        owned = true;
        var tint = AcrylicTintForTheme();
        return new AcrylicBrush
        {
            BackgroundSource = AcrylicBackgroundSource.HostBackdrop,
            TintColor = tint,
            // 与 UWP-Blank-Template（App.xaml.cs:118-129）严格一致：TintOpacity=0.8、
            // FallbackColor 与 TintColor 同色。真正的「亚克力变黑」根因不是配方，而是窗口根
            // 曾用 ContentControl（默认模板不绘制 Background，刷子被赋值却永不绘制，露出后面
            // 黑色 CoreWindow）。已把 _root 换成同模板的 Frame（其默认模板会绘制 Background），
            // 亚克力现在真正渲染出来；此处的深 tint 是模板的「深色磨砂」观感。
            TintOpacity = 0.8,
            FallbackColor = tint,
        };
    }

    /// <summary>
    /// 把 Reactor 根树声明的 <see cref="ElementTheme"/> 同步到窗口根（<c>Window.Content</c>
    /// 的那层 Frame）。这是应用内主题能作用到 Mica 的唯一库级入口：
    /// WinUI 2 的 <c>XamlWindowHandler</c> 只监听窗口根的 <c>ActualThemeChanged</c>
    /// （<c>SystemBackdropWindowHandler.cpp:198-207, 224-233</c>），而 DSL 的
    /// <c>.RequestedTheme(...)</c> 原本只落到 <c>_slot.Child</c>。
    /// <para>
    /// 只写 <c>RequestedTheme</c> 一个属性且幂等：不重建材质、不反复 Set
    /// <c>BackdropMaterial</c> 附加属性。WinUI 2 收到事件后走自己的
    /// <c>MicaController::Crossfade</c>（250ms），不会命中 <c>!oldBrush</c> 的
    /// 「立即换刷」分支，也就没有代码调用造成的无动画瞬切。
    /// </para>
    /// <paramref name="declared"/> 为 <c>null</c> 时表示根树没声明主题：库从未接管过就
    /// 完全不碰窗口根（app 可能像 GalleryTheme 那样自己写），接管过则归还 Default。
    /// </summary>
    internal void SyncRootTheme(ElementTheme? declared)
    {
        if (_root is null || WindowSurfaceGone) return;

        if (declared is null)
        {
            if (!_rootThemeOwned) return;
            _rootThemeOwned = false;
            if (_root.RequestedTheme != ElementTheme.Default)
                _root.RequestedTheme = ElementTheme.Default;
            return;
        }

        _rootThemeOwned = true;
        var value = declared.Value;
        if (_root.RequestedTheme == value) return;
        _root.RequestedTheme = value;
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

    /// <summary>
    /// 复用的窗口级亚克力画刷。模板做法：切换材质不重建画刷对象，只在主题变化时
    /// 原地改 TintColor/FallbackColor，避免合成效果重建产生空帧。
    /// </summary>
    private Brush GetOrCreateAcrylicBrush()
        => _acrylicBrush ??= (AcrylicBrush)CreateWindowAcrylicBrush();

    // 官方 App.xaml.cs:106-111：无论 Mica 还是 Acrylic 都在窗口根注册
    // ActualThemeChanged，且先 -= 再 += 防重复。这里在 InstallStableRoot 挂一次、
    // Reset 注销一次，用 bool 保证不会重复挂委托。
    private void HookThemeChanges()
    {
        if (_root is null || _themeHooked) return;
        _root.ActualThemeChanged += OnRootActualThemeChanged;
        _themeHooked = true;
    }

    private void UnhookThemeChanges()
    {
        if (_root is null || !_themeHooked) return;
        _root.ActualThemeChanged -= OnRootActualThemeChanged;
        _themeHooked = false;
    }

    /// <summary>
    /// 模板 App.xaml.cs:147-171：主题变化时先刷新标题栏，再只原地改同一个
    /// AcrylicBrush 的 TintColor/FallbackColor，不换对象、不动可视树、不重建合成效果。
    /// </summary>
    private void OnRootActualThemeChanged(FrameworkElement sender, object args)
    {
        // 广播必须排在所有 early return 之前：Mica 分支下面会直接 return，但三大
        // 金刚键仍要跟随窗口根主题。对齐官方 OnActualThemeChanged → CustomizeTitleBar()。
        WindowTheme.NotifyChanged(sender.ActualTheme);

        if (_root is null || _acrylicBrush is null) return;
        // Mica 置位时 Background 归 WinUI 2 所有，别去改它写的刷。
        if (MuxControls.BackdropMaterial.GetApplyToRootOrPageBackground(_root)) return;
        // 自定义 factory 画刷归调用方所有，不代改。
        if (!ReferenceEquals(_root.Background, _acrylicBrush)) return;
        var tint = AcrylicTintFor(sender.ActualTheme);
        _acrylicBrush.TintColor = tint;
        _acrylicBrush.FallbackColor = tint;
    }

    /// <summary>
    /// 模板 <c>GetIsDarkTheme()</c>：优先窗口根的 <c>ActualTheme</c>，
    /// 为 Default 时回落到 <c>Application.RequestedTheme</c>。
    /// </summary>
    private static Color AcrylicTintForTheme()
    {
        ElementTheme actual = ElementTheme.Default;
        try
        {
            actual = (Window.Current?.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;
        }
        catch (global::System.Exception)
        {
            // 非 UI 线程 / 窗口已销毁：落回应用级主题。
        }
        if (actual == ElementTheme.Default)
            actual = Application.Current?.RequestedTheme == ApplicationTheme.Dark
                ? ElementTheme.Dark
                : ElementTheme.Light;
        return AcrylicTintFor(actual);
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

    private static Brush? TransparentUnsupported()
    {
        Core.Diagnostics.DiagnosticLog.Warning(
            Core.Diagnostics.LogCategory.Hosting,
            "Backdrop.Transparent",
            "TransparentBackdrop has no UWP counterpart; falling back to no backdrop.");
        return null;
    }
}
