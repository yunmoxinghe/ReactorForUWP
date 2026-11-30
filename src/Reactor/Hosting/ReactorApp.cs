using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Hosting.Devtools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Windows.ApplicationModel.Activation;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Markup;
using WinUI = Windows.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

/// <summary>
/// Configuration for ReactorApp.Run. Scoped as a single record to avoid scattered static fields.
/// </summary>
/// <remarks>
/// Parameter order groups the flat window-shape options together
/// (<c>WindowTitle</c> through <c>WindowIcon</c>), then the alternate-entry fields that
/// replace them wholesale: <c>Startup</c> for the multi-window entry, and
/// <c>InitialWindowSpec</c> for the <c>Run(WindowSpec, ...)</c> overloads. Every
/// construction site passes arguments by name, so the order is documentation rather
/// than contract.
/// </remarks>
internal record ReactorAppOptions(
    Func<Component>? RootFactory = null,
    Func<RenderContext, Element>? RootRenderFunc = null,
    Action<ReactorHost>? Configure = null,
    string WindowTitle = "Reactor App",
    double? WindowWidth = null,
    double? WindowHeight = null,
    bool FullScreen = false,
    WindowIcon? WindowIcon = null,
    Action<ReactorAppContext>? Startup = null,
    WindowSpec? InitialWindowSpec = null,
    Core.SourceLocation? RootMountSite = null);

public static partial class ReactorApp
{
    // Application.Start blocks and creates ReactorApplication via parameterless constructor,
    // so we must communicate config through a static. Using a single record keeps this scoped.
    private static ReactorAppOptions _options = new();
    internal static ReactorAppOptions Options
    {
        get => Volatile.Read(ref _options);
        set => Volatile.Write(ref _options, value);
    }
    private static ReactorHost? _activeHost;
    /// <summary>
    /// Legacy alias for the host of the first window opened in this process.
    /// (spec 036 §4.3 / §12.4)
    /// </summary>
    [Obsolete("Use ReactorApp.PrimaryWindow.Host or ReactorApp.Windows.")]
    public static ReactorHost? ActiveHost
    {
        get => Volatile.Read(ref _activeHost);
        internal set => Volatile.Write(ref _activeHost, value);
    }

    // Internal setter that bypasses the obsolete shim — used by ReactorHost
    // and the Window primitive. Treated as the single source of truth for the
    // legacy alias. Phase 4 deletes this once consumers migrate.
    internal static ReactorHost? ActiveHostInternal
    {
        get => Volatile.Read(ref _activeHost);
        set => Volatile.Write(ref _activeHost, value);
    }

    // ── Spec 036: process-wide window topology ─────────────────────────────
    private static ReactorWindow[] _windows = global::System.Array.Empty<ReactorWindow>();
    private static ReactorTrayIcon[] _trayIcons = global::System.Array.Empty<ReactorTrayIcon>();
    private static ReactorWindow? _primaryWindow;
    private static int _shutdownPolicy = (int)ShutdownPolicy.OnPrimaryWindowClosed;
    private static Windows.System.DispatcherQueue? _uiDispatcher;
    private static ReactorAppContext? _appContext;

    /// <summary>
    /// Snapshot of every open <see cref="ReactorWindow"/>. Copy-on-write; safe
    /// to enumerate from any thread.
    /// </summary>
    public static IReadOnlyList<ReactorWindow> Windows => Volatile.Read(ref _windows);

    /// <summary>
    /// The first window opened during this process's startup callback, or
    /// <c>null</c> when none has been opened (tray-only / pre-startup).
    /// </summary>
    public static ReactorWindow? PrimaryWindow
    {
        get => Volatile.Read(ref _primaryWindow);
        internal set => Volatile.Write(ref _primaryWindow, value);
    }

    /// <summary>
    /// The UI <see cref="Windows.System.DispatcherQueue"/> captured
    /// at <c>OnLaunched</c> — null until the first window has been bootstrapped.
    /// </summary>
    public static Windows.System.DispatcherQueue? UIDispatcher
    {
        get => Volatile.Read(ref _uiDispatcher);
        internal set => Volatile.Write(ref _uiDispatcher, value);
    }

    private static Hosting.Persistence.IWindowPersistenceStore? _windowPersistenceStore;
    private static int _persistenceStoreLocked;

    /// <summary>
    /// Process-wide store backing <see cref="WindowSpec.PersistenceId"/>.
    /// Defaults are picked lazily on first window open: packaged apps get
    /// <see cref="Hosting.Persistence.PackagedSettingsStore"/>; unpackaged apps
    /// get <see cref="Hosting.Persistence.JsonFileStore"/>. Setting this
    /// property after the first <c>OpenWindow</c> throws — windows that
    /// already loaded their placement from the previous store would get a
    /// half-populated state. (spec 036 §8)
    /// </summary>
    /// <remarks>
    /// Unpackaged apps can opt into
    /// <see cref="Hosting.Persistence.UnpackagedAppDataStore"/> by assigning one here
    /// before the first <c>OpenWindow</c>. It persists under the Windows App SDK's
    /// app-data root for an explicit publisher/product pair instead of the entry
    /// process's name, so saved layouts survive an executable rename. It is not the
    /// auto-detected default because the two stores key their data differently, so
    /// switching does not migrate existing saved layouts. (spec 063 §4)
    /// </remarks>
    public static Hosting.Persistence.IWindowPersistenceStore? WindowPersistenceStore
    {
        get => Volatile.Read(ref _windowPersistenceStore);
        set
        {
            if (Volatile.Read(ref _persistenceStoreLocked) != 0)
                throw new InvalidOperationException(
                    "ReactorApp.WindowPersistenceStore can only be set before the first OpenWindow. (spec 036 §8)");
            Volatile.Write(ref _windowPersistenceStore, value);
        }
    }

    internal static IDisposable UseWindowPersistenceStoreForTests(Hosting.Persistence.IWindowPersistenceStore? store)
    {
        var previous = Volatile.Read(ref _windowPersistenceStore);
        var previousLocked = Volatile.Read(ref _persistenceStoreLocked);
        Volatile.Write(ref _windowPersistenceStore, store);
        return new TestPersistenceStoreScope(previous, previousLocked);
    }

    private sealed class TestPersistenceStoreScope : IDisposable
    {
        private Hosting.Persistence.IWindowPersistenceStore? _previous;
        private readonly int _previousLocked;
        public TestPersistenceStoreScope(Hosting.Persistence.IWindowPersistenceStore? previous, int previousLocked)
        {
            _previous = previous;
            _previousLocked = previousLocked;
        }
        public void Dispose()
        {
            var previous = Interlocked.Exchange(ref _previous, null);
            Volatile.Write(ref _windowPersistenceStore, previous);
            Volatile.Write(ref _persistenceStoreLocked, _previousLocked);
        }
    }

    internal static Hosting.Persistence.IWindowPersistenceStore? ResolvePersistenceStore()
    {
        // Snapshot once and lock subsequent assignments. Idempotent; the
        // CompareExchange flips 0→1 on the first window open per process.
        Interlocked.CompareExchange(ref _persistenceStoreLocked, 1, 0);
        var store = Volatile.Read(ref _windowPersistenceStore);
        if (store is not null) return store;

        // Auto-pick: packaged apps get the WinRT settings store; unpackaged
        // apps get the JSON file store.
        try
        {
            store = Hosting.Persistence.PackagedSettingsStore.IsAvailable()
                ? new Hosting.Persistence.PackagedSettingsStore()
                : new Hosting.Persistence.JsonFileStore();
            Volatile.Write(ref _windowPersistenceStore, store);
        }
        catch (Exception ex)
        {
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] ResolvePersistenceStore failed: {ex.GetType().Name}: {ex.Message}");
        }
        return store;
    }

    /// <summary>Process-shutdown policy. Defaults to <see cref="ShutdownPolicy.OnPrimaryWindowClosed"/>.</summary>
    /// <remarks>
    /// <para>Settable from any thread and at any point in the process lifetime,
    /// and read back immediately. Reactor takes ownership of the event loop at
    /// startup (see <see cref="TakeOwnershipOfDispatcherLifetime"/>), so this
    /// value is consulted when a decision is due rather than mirrored into
    /// platform state — there is no window in which the policy and the platform
    /// can disagree.</para>
    /// <para>Two moments consult it. A surface close reaches
    /// <see cref="EvaluateShutdownPolicy"/>, which reads the value then, so a
    /// change made any time beforehand counts. Startup is the exception:
    /// <see cref="ExitIfStartupOpenedNoSurface"/> runs the instant the launch
    /// path finishes, so a zero-surface startup is judged against whatever the
    /// policy holds at that instant. Set it before <c>Run</c>, or on the UI
    /// thread before the startup callback returns — a write posted from another
    /// thread during startup can land too late to be seen.</para>
    /// </remarks>
    public static ShutdownPolicy ShutdownPolicy
    {
        get => (ShutdownPolicy)Volatile.Read(ref _shutdownPolicy);
        set => Volatile.Write(ref _shutdownPolicy, (int)value);
    }

    /// <summary>
    /// Hands the lifetime of this thread's event loop to
    /// <see cref="EvaluateShutdownPolicy"/>. UI-thread only; called once from
    /// <c>OnLaunched</c>. (spec 036 §6.2)
    /// </summary>
    /// <remarks>
    /// <para>WinUI quits the thread's <c>DispatcherQueue</c> event loop when the
    /// last XAML window closes unless
    /// <c>Application.DispatcherShutdownMode</c> is
    /// <c>DispatcherShutdownMode.OnExplicitShutdown</c>, and
    /// <c>Application.Start</c> resets that property to
    /// <c>DispatcherShutdownMode.OnLastWindowClose</c>. Leaving it there
    /// makes the platform a second, uncoordinated decision-maker: it cannot see
    /// <see cref="ShutdownPolicy.Explicit"/>, a surviving tray icon, or a window
    /// that opted out via <c>ExcludeFromShutdownPolicy</c>, so it would end
    /// processes that §6.2 says should keep running.</para>
    /// <para>Called from <c>OnLaunched</c> on the launch shapes Reactor drives —
    /// the <c>Run(startup)</c> callback and the legacy <c>Run&lt;TRoot&gt;</c>
    /// bridge — before any window exists. It is deliberately NOT called when
    /// <see cref="ReactorApplication"/> was constructed directly without
    /// <c>ReactorApp.Run</c> (the selftest harness shape): that host owns its own
    /// windows, never reaches the zero-surface check, and would be left pumping
    /// forever once its windows closed.</para>
    /// <para>Taking ownership unconditionally — rather than only for the
    /// policies that obviously need it — is what makes §6.2 exhaustive. Every
    /// exit then flows through one place: <see cref="EvaluateShutdownPolicy"/>
    /// on a surface close, the zero-surface check in <c>OnLaunched</c>, or an
    /// explicit <see cref="Exit(int)"/>. The default policy reaches
    /// <see cref="SafeExit"/> whenever the elected primary closes, and
    /// <c>ReactorWindow</c> subscribes to the native <c>Window.Closed</c>, so a
    /// user-initiated close is observed exactly like an app-initiated one.</para>
    /// <para>Only written when Reactor owns the <see cref="Application"/> — that
    /// is, when <see cref="Application.Current"/> is a
    /// <see cref="ReactorApplication"/>. A WinUI app that embeds
    /// <c>ReactorHostControl</c> runs its own <see cref="Application"/> and
    /// manages its own windows; Reactor does not decide when that process ends,
    /// so it leaves that app's <c>Application.DispatcherShutdownMode</c>
    /// at whatever the app chose or inherited.</para>
    /// <para>A failed write is fatal, not best-effort. This is the one write
    /// standing between the app and issue #1204: continuing without it leaves
    /// <see cref="ShutdownPolicy"/> reporting the requested value while the
    /// platform is still free to end the process on last-window-close — the
    /// original bug, now silent. The catch exists only to attach a diagnostic
    /// explaining that consequence before rethrowing, because the bare WinRT
    /// exception would not say it. And the caught types are not benign here:
    /// this runs synchronously in <c>OnLaunched</c>, on the UI thread, against an
    /// <see cref="Application"/> constructed moments earlier, so a disposed
    /// object, an invalid operation, or a COM fault all mean the XAML runtime is
    /// already broken. Failing at the point it is detectable beats limping into a
    /// lifetime the app did not ask for.</para>
    /// <para>An app can still override that by returning <c>true</c> from
    /// <see cref="ReactorApplication.OnUnhandledException"/>, which marks the
    /// rethrow handled. Reactor does not escalate to
    /// <see cref="Environment.FailFast(string)"/> to prevent it: an app that
    /// force-handles every exception has asked to keep running, and the
    /// resulting state is the pre-fix one — the platform still ends the process
    /// on last-window-close, so the policy is ignored rather than the process
    /// hanging. The <see cref="AppLogger"/> error above is what makes that
    /// visible.</para>
    /// </remarks>
    internal static void TakeOwnershipOfDispatcherLifetime()
    {
        if (Application.Current is not ReactorApplication app) return;
        try
        {
            // P4(UWP): Application.DispatcherShutdownMode — WinUI3/WinAppSDK 专属 API；
            // UWP 的 Windows.UI.Xaml.Application 无此概念（进程随后一个窗口关闭退出由平台固定）。
            // app.DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or COMException)
        {
            const string message =
                "Reactor could not take ownership of the dispatcher shutdown mode, so WinUI would end the " +
                "process when the last window closes regardless of ReactorApp.ShutdownPolicy. (issue #1204)";
            AppLogger?.LogError(ex, message);
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] {message} {ex.GetType().Name}: {ex.Message}");
            throw;
        }
    }

    /// <summary>Fires on the UI thread when a <see cref="ReactorWindow"/> opens.</summary>
    public static event EventHandler<ReactorWindow>? WindowOpened;

    /// <summary>Fires on the UI thread when a <see cref="ReactorWindow"/> closes.</summary>
    public static event EventHandler<ReactorWindow>? WindowClosed;

    /// <summary>
    /// Snapshot of every open <see cref="ReactorTrayIcon"/>. Copy-on-write;
    /// safe to enumerate from any thread. (spec 036 §11.4)
    /// </summary>
    public static IReadOnlyList<ReactorTrayIcon> TrayIcons => Volatile.Read(ref _trayIcons);

    /// <summary>Fires on the UI thread when a <see cref="ReactorTrayIcon"/> opens.</summary>
    public static event EventHandler<ReactorTrayIcon>? TrayIconOpened;

    /// <summary>Fires on the UI thread when a <see cref="ReactorTrayIcon"/> closes.</summary>
    public static event EventHandler<ReactorTrayIcon>? TrayIconClosed;

    // Process-wide ILogger picked up by ReactorHost / ReactorHostControl when
    // the caller doesn't pass one explicitly. Null by default. Apps that want
    // a unified fallback should set this BEFORE creating the first host —
    // hosts snapshot the value at construction, so a later set won't retro-
    // actively wire up already-running hosts. Also routes ReactorApplication's
    // unhandled-exception handler when devtools is off.
    //
    // Cold-path note: leaving this null keeps Microsoft.Extensions.Logging
    // resolution off the JIT critical path entirely — none of the LoggerExtensions
    // call sites get walked when the field is null.
    private static ILogger? _appLogger;
    public static ILogger? AppLogger
    {
        get => Volatile.Read(ref _appLogger);
        set => Volatile.Write(ref _appLogger, value);
    }

    private static RenderErrorHandler? _defaultRenderErrorHandler;

    /// <summary>
    /// App-wide replacement for the built-in render-error fallback, which shows the full
    /// exception text (type, message, stack trace). <c>null</c> (the default) keeps the
    /// built-in fallback. (issue #1291)
    /// </summary>
    /// <remarks>
    /// <para>Consulted at error time by every <see cref="Hosting.ReactorHost"/> and
    /// <see cref="Hosting.ReactorHostControl"/> that has no handler of its own — including
    /// windows opened after this is set, tray flyouts, and embedded host controls. A host
    /// overrides it with <see cref="Hosting.ReactorHost.RenderErrorHandler"/>, and a window
    /// with <see cref="WindowSpec.RenderErrorHandler"/>.</para>
    /// <para>Covers every place Reactor catches a render-time exception outside an
    /// <c>ErrorBoundary</c>: the root render, child component renders, the reconcile pass,
    /// effect flushes, and effect cleanups during dispose. See <see cref="RenderErrorHandler"/>.</para>
    /// </remarks>
    public static RenderErrorHandler? DefaultRenderErrorHandler
    {
        get => Volatile.Read(ref _defaultRenderErrorHandler);
        set => Volatile.Write(ref _defaultRenderErrorHandler, value);
    }

    // ── XAML control-assembly registration ─────────────────────────────────
    //
    // The lifted XAML loader resolves `local:` namespaces and Generic.xaml type
    // references through Application.Current's IXamlMetadataProvider chain.
    // ReactorApplication auto-discovers the *entry assembly's* compiler-generated
    // provider, but that breaks down for third-party control libraries when the
    // consuming Reactor app has no XAML files of its own — in that case the
    // app's compiler-generated provider doesn't exist, so referenced libraries
    // never get chained. Registered providers fill that gap.
    //
    // CopyOnWrite snapshot semantics so reads from GetXamlType (called on the UI
    // thread, hot path) need no locking.
    private static IXamlMetadataProvider[] _registeredXamlMetadataProviders = [];
    private static readonly Lock _registeredXamlMetadataProvidersLock = new();

    /// <summary>
    /// Registers a XAML metadata provider so its types are visible to the WinUI
    /// XAML loader for this process. Required when a third-party control library
    /// is referenced from a Reactor app that has no XAML files of its own (and
    /// therefore no compiler-generated provider that would auto-chain to the
    /// library). Call before <see cref="Run{TRoot}(string, double?, double?, bool, WindowIcon?, Action{ReactorHost}?)"/>.
    /// Idempotent (same instance is added at most once) and thread-safe.
    /// See https://github.com/microsoft/microsoft-ui-reactor/issues/142.
    /// </summary>
    public static void RegisterControlAssembly(IXamlMetadataProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        lock (_registeredXamlMetadataProvidersLock)
        {
            var current = _registeredXamlMetadataProviders;
            if (Array.IndexOf(current, provider) >= 0) return;
            var next = new IXamlMetadataProvider[current.Length + 1];
            Array.Copy(current, next, current.Length);
            next[^1] = provider;
            Volatile.Write(ref _registeredXamlMetadataProviders, next);
        }
    }

    /// <summary>
    /// Convenience overload that locates the XAML-compiler-generated
    /// <c>IXamlMetadataProvider</c> in <paramref name="assembly"/> (the type the
    /// XAML compiler emits when the project has at least one XAML file) and
    /// registers it. Throws if no such provider is found — pass the
    /// <see cref="IXamlMetadataProvider"/> instance directly if your library
    /// uses a non-standard provider type.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Caller-supplied assembly's XAML metadata provider is preserved by the XAML compiler that emits it.")]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Parameterless ctor invoked on a freshly-discovered IXamlMetadataProvider type.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Reflection over caller-supplied assembly types; XAML compiler preserves IXamlMetadataProvider implementations.")]
    public static void RegisterControlAssembly(global::System.Reflection.Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var provider = FindXamlMetadataProviderInAssembly(assembly)
            ?? throw new InvalidOperationException(
                $"No IXamlMetadataProvider found in {assembly.GetName().Name}. " +
                "The XAML compiler only generates one when the project has at least one XAML file. " +
                "If you have a hand-written provider, pass the instance directly to RegisterControlAssembly.");
        RegisterControlAssembly(provider);
    }

    /// <summary>
    /// Tolerant variant of <see cref="RegisterControlAssembly(global::System.Reflection.Assembly)"/>:
    /// registers the assembly's XAML metadata provider if it has one, and silently
    /// does nothing (returning <c>false</c>) if it does not. A pure-code control
    /// library — e.g. code-only panels with no XAML files (and therefore no
    /// compiler-generated provider) — has nothing to register and needs nothing.
    /// Used by generated control registrations, which cannot know in advance
    /// whether a wrapped control's assembly ships XAML.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "See RegisterControlAssembly(Assembly).")]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "See RegisterControlAssembly(Assembly).")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "See RegisterControlAssembly(Assembly).")]
    public static bool TryRegisterControlAssembly(global::System.Reflection.Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var provider = FindXamlMetadataProviderInAssembly(assembly);
        if (provider is null) return false;
        RegisterControlAssembly(provider);
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "See RegisterControlAssembly(Assembly).")]
    [UnconditionalSuppressMessage("Trimming", "IL2062", Justification = "See RegisterControlAssembly(Assembly).")]
    [UnconditionalSuppressMessage("Trimming", "IL2065", Justification = "See RegisterControlAssembly(Assembly).")]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "See RegisterControlAssembly(Assembly).")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "See RegisterControlAssembly(Assembly).")]
    internal static IXamlMetadataProvider? FindXamlMetadataProviderInAssembly(global::System.Reflection.Assembly assembly)
    {
        global::System.Type[] types;
        try { types = assembly.GetTypes(); }
        catch (global::System.Reflection.ReflectionTypeLoadException ex) { types = ex.Types.OfType<global::System.Type>().ToArray(); }

        foreach (var t in types)
        {
            if (!typeof(IXamlMetadataProvider).IsAssignableFrom(t)) continue;
            if (t.IsAbstract || t.IsInterface) continue;
            // P3(UWP) —— 应用自己的类也实现了 IXamlMetadataProvider（就是
            // ReactorApplication 这个基类带来的），而它派生自 Application：进程内只允许
            // 存在一个 Application 实例，再 Activator.CreateInstance 一次会在
            // Application 基构造里抛 E_UNEXPECTED(0x8000FFFF)，包成
            // TargetInvocationException 冒到 FirstChance。
            // WinUI 3 时代这条只是噪音；UWP 下它发生在启动资源引导
            // → 构造 XamlControlsResources 的路径上，正好落在启动关键区，必须跳过。
            if (typeof(global::Windows.UI.Xaml.Application).IsAssignableFrom(t)) continue;
            if (t.GetConstructor(global::System.Type.EmptyTypes) is null) continue;
            try { return (IXamlMetadataProvider)global::System.Activator.CreateInstance(t)!; }
            catch { /* keep scanning — a broken candidate must not deny a valid one */ }
        }
        return null;
    }

    internal static IXamlMetadataProvider[] RegisteredControlAssemblyProviders
        => Volatile.Read(ref _registeredXamlMetadataProviders);

    // Session-scoped flag. True iff the process was launched with a devtools
    // subverb (--devtools app / --devtools run) and the binary was built with
    // Reactor.DevtoolsSupport enabled. Frozen after startup; read by UseDevtools()
    // and by the DevtoolsMenu component to decide whether to render themselves.
    private static int _devtoolsEnabled;
    public static bool DevtoolsEnabled
    {
        get => Volatile.Read(ref _devtoolsEnabled) != 0;
        internal set
        {
            Volatile.Write(ref _devtoolsEnabled, value ? 1 : 0);
            // Spec 010 — source mapping is a devtools-session capability, so it
            // one-way-follows this flag: turning devtools off turns it off too.
            //
            // It does NOT change how leaf controls are tagged. Reconciler.NeedsTag has no
            // arm for this flag on ordinary elements, deliberately: a stamped element carries
            // its CallSite in the Extensions bucket, which already satisfies NeedsTag's
            // existing `Extensions is not null` test. An arm there would only tag UNstamped
            // leaves — which have no location to hand back — while re-introducing the
            // per-leaf ReactorState allocation PR #468 removed. Component boundaries are the
            // one exception: their Border wrappers are tagged while the flag is on, so an
            // inspector can find every component (one allocation per component).
            Diagnostics.ReactorSourceMap.Enabled = value;
        }
    }

    // Unpackaged WinUI apps (WindowsPackageType=None) don't inherit DPI awareness from an
    // MSIX manifest, so the process defaults to DPI-unaware and Windows applies blurry bitmap
    // scaling. Setting PerMonitorV2 awareness before any window is created tells the OS the
    // app will handle DPI itself, producing crisp rendering at any scale factor.
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetProcessDpiAwarenessContext(nint value);

    private static readonly nint DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4;

    /// <summary>
    /// Launches the app. <paramref name="width"/> / <paramref name="height"/> are
    /// DIPs; leave them <c>null</c> (the default) to let the OS pick the initial
    /// window size, exactly as a plain XAML <c>Window</c> does. Enable the
    /// <c>Reactor.DevtoolsSupport</c> runtime host
    /// configuration switch in DEBUG builds to allow the <c>mur devtools</c> /
    /// <c>--devtools</c> surface: component switching via VS Code, MCP agent tools,
    /// and component listing.
    /// </summary>
    /// <param name="title">Window caption text.</param>
    /// <param name="width">Initial DIP width; <c>null</c> defers to the OS.</param>
    /// <param name="height">Initial DIP height; <c>null</c> defers to the OS.</param>
    /// <param name="fullScreen">Open with the full-screen presenter.</param>
    /// <param name="icon">
    /// Optional window icon — the Win32 <c>HICON</c> Windows shows in the window's
    /// caption and the Alt-Tab switcher. Use an <c>.ico</c>: build it with
    /// <see cref="WindowIcon.FromPath"/> for a file beside the app, or
    /// <see cref="WindowIcon.FromResource"/> for a packaged <c>ms-appx:///</c> asset.
    /// When omitted, Reactor falls back to <c>Assets\AppIcon.ico</c> and then to the
    /// executable's embedded icon. Distinct from <c>TitleBar(...).Icon(...)</c>, which
    /// sets the app mark drawn inside the window. Note that in a <b>packaged</b> app this
    /// does not change the taskbar button or Task Manager — the shell draws those from
    /// package identity and the manifest's <c>Square44x44Logo</c>; see
    /// <see cref="WindowSpec.Icon"/>.
    /// </param>
    /// <param name="configure">
    /// Optional callback invoked on the UI thread before the root mounts.
    /// </param>
    public static void Run<TRoot>(
        string title = "Reactor App",
        double? width = null,
        double? height = null,
        bool fullScreen = false,
        WindowIcon? icon = null,
        Action<ReactorHost>? configure = null)
        where TRoot : Component, new()
    {
        var rootMountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        EmitDipBehaviorChangeNoticeOnce(width, height);
        if (TryRunDevtools(title, width, height, fullScreen, configure, hostRoot: typeof(TRoot), hostRootFactory: static () => new TRoot(), rootMountSite: rootMountSite)) return;

        StartApplication(() => new ReactorAppOptions(
            RootFactory: () => new TRoot(),
            Configure: configure,
            WindowTitle: title,
            WindowWidth: width,
            WindowHeight: height,
            FullScreen: fullScreen,
            WindowIcon: icon,
            RootMountSite: rootMountSite));
    }

    /// <summary>
    /// Same as <see cref="Run{TRoot}(string, double?, double?, bool, WindowIcon?, Action{ReactorHost}?)"/>
    /// but instantiates <typeparamref name="TApp"/> as the WinUI application object, so the
    /// package manifest's <c>EntryPoint</c> can name a real, constructed type instead of a
    /// placeholder. Additive: the single-generic overloads keep using
    /// <see cref="ReactorApplication"/>. <c>new()</c> keeps this AOT-safe (no reflection).
    /// </summary>
    public static void Run<TRoot, TApp>(
        string title = "Reactor App",
        double? width = null,
        double? height = null,
        bool fullScreen = false,
        WindowIcon? icon = null,
        Action<ReactorHost>? configure = null)
        where TRoot : Component, new()
        where TApp : ReactorApplication, new()
    {
        var rootMountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        EmitDipBehaviorChangeNoticeOnce(width, height);
        if (TryRunDevtools(title, width, height, fullScreen, configure, hostRoot: typeof(TRoot), hostRootFactory: static () => new TRoot(), rootMountSite: rootMountSite)) return;

        StartApplication<TApp>(() => new ReactorAppOptions(
            RootFactory: () => new TRoot(),
            Configure: configure,
            WindowTitle: title,
            WindowWidth: width,
            WindowHeight: height,
            FullScreen: fullScreen,
            WindowIcon: icon,
            RootMountSite: rootMountSite));
    }

    /// <summary>
    /// Launches the app with a full <see cref="WindowSpec"/> for the primary window, so it
    /// gets the same declarative surface as a secondary window opened via
    /// <see cref="OpenWindow(WindowSpec, Func{Component}, Action{ReactorHost})"/> —
    /// icon, min/max size, backdrop, corner style, start position, and placement
    /// persistence.
    /// </summary>
    /// <remarks>
    /// Under <c>--devtools run</c> the preview host substitutes its own window; it reads
    /// title and size from the spec and ignores the remaining fields, exactly as it does
    /// for the flat overloads.
    /// </remarks>
    public static void Run<TRoot>(
        WindowSpec spec,
        Action<ReactorHost>? configure = null)
        where TRoot : Component, new()
    {
        var rootMountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        ArgumentNullException.ThrowIfNull(spec);
        spec.Validate();
        EmitDipBehaviorChangeNoticeOnce(spec.Width, spec.Height);
        if (TryRunDevtools(spec.Title, spec.Width, spec.Height, IsFullScreen(spec), configure, hostRoot: typeof(TRoot), hostRootFactory: static () => new TRoot(), rootMountSite: rootMountSite)) return;

        StartApplication(() => new ReactorAppOptions(
            RootFactory: () => new TRoot(),
            Configure: configure,
            WindowTitle: spec.Title,
            WindowWidth: spec.Width,
            WindowHeight: spec.Height,
            FullScreen: IsFullScreen(spec),
            InitialWindowSpec: spec,
            RootMountSite: rootMountSite));
    }

    /// <summary>
    /// <see cref="Run{TRoot}(WindowSpec, Action{ReactorHost})"/> plus an explicit
    /// application type; see
    /// <see cref="Run{TRoot, TApp}(string, double?, double?, bool, WindowIcon?, Action{ReactorHost}?)"/>.
    /// </summary>
    public static void Run<TRoot, TApp>(
        WindowSpec spec,
        Action<ReactorHost>? configure = null)
        where TRoot : Component, new()
        where TApp : ReactorApplication, new()
    {
        var rootMountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        ArgumentNullException.ThrowIfNull(spec);
        spec.Validate();
        EmitDipBehaviorChangeNoticeOnce(spec.Width, spec.Height);
        if (TryRunDevtools(spec.Title, spec.Width, spec.Height, IsFullScreen(spec), configure, hostRoot: typeof(TRoot), hostRootFactory: static () => new TRoot(), rootMountSite: rootMountSite)) return;

        StartApplication<TApp>(() => new ReactorAppOptions(
            RootFactory: () => new TRoot(),
            Configure: configure,
            WindowTitle: spec.Title,
            WindowWidth: spec.Width,
            WindowHeight: spec.Height,
            FullScreen: IsFullScreen(spec),
            InitialWindowSpec: spec,
            RootMountSite: rootMountSite));
    }

    /// <summary>
    /// Launches the app with a render function instead of a Component subclass.
    /// <paramref name="width"/> / <paramref name="height"/> are DIPs; leave them
    /// <c>null</c> to let the OS pick the initial window size.
    /// See the generic overload for devtools activation semantics.
    /// </summary>
    /// <param name="title">Window caption text.</param>
    /// <param name="rootRender">Render function for the window's root content.</param>
    /// <param name="width">Initial DIP width; <c>null</c> defers to the OS.</param>
    /// <param name="height">Initial DIP height; <c>null</c> defers to the OS.</param>
    /// <param name="fullScreen">Open with the full-screen presenter.</param>
    /// <param name="icon">
    /// Optional window icon. See
    /// <see cref="Run{TRoot}(string, double?, double?, bool, WindowIcon, Action{ReactorHost})"/>.
    /// </param>
    /// <param name="configure">
    /// Optional callback invoked on the UI thread before the root mounts.
    /// </param>
    public static void Run(
        string title,
        Func<RenderContext, Element> rootRender,
        double? width = null,
        double? height = null,
        bool fullScreen = false,
        WindowIcon? icon = null,
        Action<ReactorHost>? configure = null)
    {
        var rootMountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        EmitDipBehaviorChangeNoticeOnce(width, height);
        if (TryRunDevtools(title, width, height, fullScreen, configure, rootRenderFunc: rootRender, rootMountSite: rootMountSite)) return;

        StartApplication(() => new ReactorAppOptions(
            RootRenderFunc: rootRender,
            Configure: configure,
            WindowTitle: title,
            WindowWidth: width,
            WindowHeight: height,
            FullScreen: fullScreen,
            WindowIcon: icon,
            RootMountSite: rootMountSite));
    }

    /// <summary>
    /// Launches the app with a render function and a full <see cref="WindowSpec"/> for the
    /// primary window. See
    /// <see cref="Run{TRoot}(WindowSpec, Action{ReactorHost})"/> for the spec semantics.
    /// </summary>
    public static void Run(
        WindowSpec spec,
        Func<RenderContext, Element> rootRender,
        Action<ReactorHost>? configure = null)
    {
        var rootMountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(rootRender);
        spec.Validate();
        EmitDipBehaviorChangeNoticeOnce(spec.Width, spec.Height);
        if (TryRunDevtools(spec.Title, spec.Width, spec.Height, IsFullScreen(spec), configure, rootRenderFunc: rootRender, rootMountSite: rootMountSite)) return;

        StartApplication(() => new ReactorAppOptions(
            RootRenderFunc: rootRender,
            Configure: configure,
            WindowTitle: spec.Title,
            WindowWidth: spec.Width,
            WindowHeight: spec.Height,
            FullScreen: IsFullScreen(spec),
            InitialWindowSpec: spec,
            RootMountSite: rootMountSite));
    }

    /// <summary>
    /// Flattens a spec's presenter choice onto the boolean the devtools probe and the
    /// legacy option record carry.
    /// </summary>
    private static bool IsFullScreen(WindowSpec spec) => spec.Presenter == PresenterKind.FullScreen;

    /// <summary>
    /// Resolves the <see cref="WindowSpec"/> the primary window opens with: an explicitly
    /// supplied spec wins outright, otherwise one is synthesized from the flat
    /// title / size / fullscreen / icon options the legacy <c>Run</c> overloads carry.
    /// </summary>
    /// <remarks>
    /// Split out of <c>ReactorApplication.OnLaunched</c> so the mapping is reachable from
    /// headless tests — it touches no WinUI types. <c>DevtoolsHost</c> depends on the
    /// synthesis branch: it passes <c>InitialWindowSpec: null</c> for the non-embed preview
    /// and expects the flat options to be honoured.
    /// </remarks>
    internal static WindowSpec BuildInitialWindowSpec(ReactorAppOptions opts)
        => opts.InitialWindowSpec ?? new WindowSpec
        {
            Title = opts.WindowTitle,
            Width = opts.WindowWidth,
            Height = opts.WindowHeight,
            Presenter = opts.FullScreen ? PresenterKind.FullScreen : PresenterKind.Overlapped,
            Icon = opts.WindowIcon,
        };

    /// <summary>
    /// Multi-window startup entry. The <paramref name="startup"/> callback runs
    /// on the UI thread after WinUI bootstraps and before any default window is
    /// opened. Open windows or tray icons (Phase 8) directly from inside the
    /// callback. (spec 036 §4.3 / §6.1)
    /// </summary>
    public static void Run(Action<ReactorAppContext> startup)
    {
        ArgumentNullException.ThrowIfNull(startup);
        // This overload takes no size arguments, so there is nothing to report
        // here. Apps using it are multi-window: they size each window through
        // the public OpenWindow(WindowSpec) overloads, which emit the notice
        // themselves. The emit deliberately sits on those public entries rather
        // than on OpenWindowCore, because the core is also the funnel for
        // framework-created windows (e.g. docking's floating panes, whose
        // width/height default to non-null literals) — reporting those would
        // announce a migration the app never asked for and cannot act on.
        EmitDipBehaviorChangeNoticeOnce();
        StartApplication(() => new ReactorAppOptions(Startup: startup));
    }

    /// <summary>
    /// Test seam: when set, <see cref="StartApplication"/> hands the options to this callback
    /// instead of starting WinUI, so a headless test can see what a <c>Run</c> overload would
    /// pass to <see cref="ReactorApplication"/> (for example the root mount site).
    /// </summary>
#pragma warning disable CS0649 // Assigned via InternalsVisibleTo (Reactor.SourceMap.Tests), never inside this assembly.
    internal static Action<ReactorAppOptions>? StartApplicationForTest;
#pragma warning restore CS0649

    /// <summary>
    /// Shared startup tail for every <c>Run</c> overload: enter an STA, initialize the
    /// process, publish the options <see cref="ReactorApplication"/> reads on launch, and
    /// hand control to WinUI. Blocks until the app exits.
    /// </summary>
    /// <param name="options">
    /// Invoked on the STA thread after <c>InitProcess</c>, preserving the original
    /// construction order of every overload.
    /// </param>
    private static void StartApplication(Func<ReactorAppOptions> options)
        => StartApplication<ReactorApplication>(options);

    /// <summary>
    /// Typed tail of <see cref="StartApplication(Func{ReactorAppOptions})"/>: the
    /// application object handed to WinUI is <typeparamref name="TApp"/>, constructed
    /// inside the <c>Application.Start</c> callback. Exists so a consuming app can make
    /// the manifest's <c>EntryPoint</c> name a real type (e.g. <c>App</c>) that is
    /// actually instantiated. <c>new()</c> keeps it AOT-safe (no reflection).
    /// </summary>
    private static void StartApplication<TApp>(Func<ReactorAppOptions> options)
        where TApp : ReactorApplication, new()
    {
        if (StartApplicationForTest is { } capture)
        {
            capture(options());
            return;
        }

        RunOnSta(() =>
        {
            InitProcess();
            Options = options();

            // 元数据 provider 的 Initialize 是纯托管注册，可提前到 Application.Start
            // 之前（实测成功，省下引导回调里约 9ms）。控件资源字典不行：
            // new XamlControlsResources() 在此时抛 COMException（XAML 运行时尚未
            // 物化 App），实测预热尝试反而倒贴 33ms，已据此回退。
            TryPrewarmXamlTypeInfo();

            // 与 XAML 编译器生成的 Program.Main 完全同形（见下）。进程级初始化
            // InitProcess 放在 Main 之前，不属于模板的 Application.Start 回调。
            StartXamlApplication<TApp>();
        });
    }

    /// <summary>
    /// Byte-for-byte equivalent of the <c>Program.Main</c> that
    /// <c>Microsoft.Xaml.XamlCompiler.CodeGenerators.CSharpAppPass1</c> generates for
    /// an app with an <c>App.xaml</c> (CsWinRT / modern UWP branch):
    /// <c>Application.Start(p => { DispatcherQueueSynchronizationContext; new App(); })</c>.
    /// </summary>
    /// <remarks>
    /// Keeping the callback as one shared method means the Reactor entry and the official
    /// XAML-template entry cannot drift apart: the only extra work Reactor does is
    /// <see cref="InitProcess"/> (DPI awareness + ComWrappers), which runs before Main,
    /// and the process-wide <see cref="Options"/> assignment. Neither touches the
    /// <c>Application.Start</c> callback, which is the part the XAML framework cares about.
    /// Reference: <c>notes/reference/app-xaml-entry-reverse.md</c> §4.2 / §4.3.
    /// </remarks>
    internal static void StartXamlApplication<TApp>()
        where TApp : ReactorApplication, new()
    {
        Application.Start(_ =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new TApp();
        });
    }

    // ── WinUI 2 metadata prewarm ───────────────────────────────────────────

    private static bool s_prewarmedXamlTypeInfo;

    internal static bool XamlTypeInfoPrewarmed => s_prewarmedXamlTypeInfo;

    /// <summary>
    /// 把 <c>XamlControlsXamlMetaDataProvider.Initialize()</c> 提到
    /// <c>Application.Start</c> 之前。它是纯托管静态注册，不碰 Application.Resources，
    /// 因此不受「构造期 / Start 回调内不能读 Resources」的限制；引导回调因此可以
    /// 跳过这一步。失败时引导路径会重新 Initialize，行为不变。
    /// </summary>
    private static void TryPrewarmXamlTypeInfo()
    {
        try
        {
            global::Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider.Initialize();
            s_prewarmedXamlTypeInfo = true;
        }
        catch (Exception)
        {
        }
    }

    // ── window topology ───────────────────────────────────────────────────

    /// <summary>
    /// Open a window with a <see cref="Component"/> root. UI-thread only.
    /// (spec 036 §4.3)
    /// </summary>
    /// <param name="spec">Declarative description of the window's chrome.</param>
    /// <param name="root">Factory invoked once to materialize the root component.</param>
    /// <param name="configure">
    /// Optional callback invoked on the UI thread <b>before</b> the root mounts.
    /// Use it for pre-mount setup that needs the live <see cref="ReactorHost"/>
    /// (logger wiring, custom reconciler registrations, host-level event
    /// hooks). Mirror of the <c>configure</c> parameter on the legacy
    /// <see cref="Run{TRoot}(string, double?, double?, bool, WindowIcon?, Action{ReactorHost}?)"/>
    /// entry — secondary windows now have the same escape hatch as the
    /// primary.
    /// </param>
    [UIThreadOnly]
    public static ReactorWindow OpenWindow(
        WindowSpec spec,
        Func<Component> root,
        Action<ReactorHost>? configure = null)
    {
        var mountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(root);
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(OpenWindow));
        return OpenAndAnnounce(spec, () => OpenWindowCore(spec, root, renderFunc: null, configure: configure, mountSite: mountSite));
    }

    /// <summary>
    /// Open a window with a render-function root. UI-thread only. See the
    /// <see cref="OpenWindow(WindowSpec, Func{Component}, Action{ReactorHost}?)"/>
    /// overload for <paramref name="configure"/> semantics.
    /// </summary>
    [UIThreadOnly]
    public static ReactorWindow OpenWindow(
        WindowSpec spec,
        Func<RenderContext, Element> render,
        Action<ReactorHost>? configure = null)
    {
        var mountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(render);
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(OpenWindow));
        return OpenAndAnnounce(spec, () => OpenWindowCore(spec, rootFactory: null, render, configure: configure, mountSite: mountSite));
    }

    /// <summary>
    /// Open a window in a <b>new UWP view</b> — a real second top-level window with its own
    /// UI thread (ASTA). UI-thread only; the returned task completes once the new window's
    /// root has mounted and the view is shown.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 为什么不是同步的 <see cref="OpenWindow(WindowSpec, Func{Component}, Action{ReactorHost}?)"/>：
    /// 同一个视图线程只有一个 <c>Window.Current</c>，同步重入只会拿到同一个 Window 对象。
    /// 真正的第二个窗口必须 <c>CoreApplication.CreateNewView()</c>，然后在该视图的
    /// <c>Dispatcher</c> 上建窗口（<c>Window.Current</c> 才是 per-view 正确取值），
    /// 最后 <c>ApplicationViewSwitcher.TryShowAsStandaloneAsync</c> 把它显示出来。
    /// </para>
    /// <para>
    /// 新视图的 UI 线程在调用返回前就被登记进 UI 线程表，所以在该视图里调用
    /// <c>ReactorApp</c> 的窗口 API 不会被 <see cref="ThreadAffinity"/> 拦下。
    /// </para>
    /// </remarks>
    [UIThreadOnly]
    public static async global::System.Threading.Tasks.Task<ReactorWindow> OpenWindowAsync(
        WindowSpec spec,
        Func<Component> root,
        Action<ReactorHost>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(root);
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(OpenWindowAsync));

        var mountSite = Diagnostics.ReactorSourceMap.TakeRootMountSite();

        // CreateNewView 之后，CoreApplicationView 的属性只能在该视图自己的线程上读
        // （实测：调用方线程读 IsHosted/IsMain 抛 RPC_E_WRONG_THREAD 0x8000001F）。
        var view = global::Windows.ApplicationModel.Core.CoreApplication.CreateNewView();
        var completion = new global::System.Threading.Tasks.TaskCompletionSource<ReactorWindow>(
            global::System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        var viewId = 0;

        await view.Dispatcher.RunAsync(global::Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
        {
            try
            {
                RegisterUiThread();
                viewId = global::Windows.UI.ViewManagement.ApplicationView.GetForCurrentView().Id;
                var window = OpenWindowCore(spec, root, renderFunc: null, configure: configure, mountSite: mountSite);
                completion.TrySetResult(window);
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        });

        var opened = await completion.Task;

        // Activate 之后还要 TryShowAsStandalone，否则新视图是"存在但看不见"。
        try
        {
            if (viewId != 0)
                await global::Windows.UI.ViewManagement.ApplicationViewSwitcher.TryShowAsStandaloneAsync(viewId);
        }
        catch (Exception ex)
        {
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] TryShowAsStandaloneAsync failed: {ex.GetType().Name}: {ex.Message}");
        }

        return opened;
    }

    // UI 线程表：主视图在 StartPrimaryUi 登记，OpenWindowAsync 建的新视图在自己的
    // Dispatcher 上登记。ThreadAffinity 用它放行"非主视图"的窗口操作。
    private static readonly global::System.Collections.Concurrent.ConcurrentDictionary<int, byte> _uiThreads = new();

    internal static void RegisterUiThread() =>
        _uiThreads.TryAdd(Environment.CurrentManagedThreadId, 0);

    internal static bool IsUiThread(int threadId) => _uiThreads.ContainsKey(threadId);

    // Internal overload used by the legacy Run<TRoot>/Run(string, Func) bridges
    // so they can plug in their pre-mount Configure callback in the slot the
    // public OpenWindow path doesn't expose.
    internal static ReactorWindow OpenWindowCore(
        WindowSpec spec,
        Func<Component>? rootFactory,
        Func<RenderContext, Element>? renderFunc,
        Action<ReactorHost>? configure,
        bool excludeFromShutdownPolicy = false,
        Core.SourceLocation? mountSite = null)
    {
        // The open and its failed-open cleanup are one outermost Reactor frame for render-error
        // propagation (issue #1291). A synchronous first render can rethrow an error the app
        // declined via RenderError.Propagate(); the Close/Dispose below must run as nested
        // frames, not as a new top-level dispatch, or they would clear the "already offered"
        // mark while that exception is still unwinding.
        using var propagationScope = RenderErrorDispatch.EnterPropagationScope();
        ReactorWindow window = new ReactorWindow(spec);
        window.ExcludeFromShutdownPolicy = excludeFromShutdownPolicy;
        try
        {
            // configure runs inside the cleanup region, not before it: the
            // ReactorWindow ctor has already created the native Window and
            // AppWindow, so a throwing pre-mount callback would otherwise leak
            // one that is neither registered nor disposed — invisible to
            // ReactorApp.Windows and therefore to PrepareOpenWindowsForExit.
            configure?.Invoke(window.Host);
            RegisterWindow(window);
            window.MountAndActivate(rootFactory, renderFunc, mountSite);
            EmitWindowOpened(window);
        }
        catch (Exception)
        {
            // evaluateShutdownPolicy: false — a failed open is not a surface
            // close. MountAndActivate can throw after RegisterWindow, and if the
            // failed window was the elected primary, evaluating here would call
            // SafeExit while the caller is still unwinding: the app would die
            // over an OpenWindow failure it may well handle, even with other
            // windows still open. The launch paths' zero-surface decision owns
            // the lifetime call instead.
            UnregisterWindow(window, evaluateShutdownPolicy: false);
            // Dispose alone is not enough: it unsubscribes handlers and tears
            // down the host, but never closes the native Window the
            // ReactorWindow ctor already created. Without this, a failed open
            // leaves a live untracked window on screen — most visibly under
            // ShutdownPolicy.Explicit, where the process keeps running.
            try { window.Close(); } catch (Exception ex) when (ex is not OutOfMemoryException) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] failed-open Close threw: {ex.Message}"); }
            try { window.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] failed-open Dispose threw: {ex.Message}"); }
            throw;
        }
        return window;
    }

    /// <summary>
    /// Open a system-tray icon. UI-thread only. The returned handle stays
    /// alive until <see cref="ReactorTrayIcon.Close"/> / <see cref="ReactorTrayIcon.Dispose"/>
    /// is called or the process exits. (spec 036 §11.4)
    /// </summary>
    [UIThreadOnly]
    public static ReactorTrayIcon OpenTrayIcon(TrayIconSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(OpenTrayIcon));
        var icon = new ReactorTrayIcon(spec);
        RegisterTrayIcon(icon);
        try
        {
            icon.RegisterWithShell();
        }
        catch
        {
            UnregisterTrayIcon(icon);
            try { icon.Dispose(); } catch { /* best effort */ }
            throw;
        }
        return icon;
    }

    /// <summary>Look up an open tray icon by <see cref="WindowKey"/>.</summary>
    public static ReactorTrayIcon? FindTrayIcon(WindowKey key)
    {
        var snapshot = TrayIcons;
        for (int i = 0; i < snapshot.Count; i++)
        {
            var t = snapshot[i];
            if (t.Key is { } k && k.Equals(key)) return t;
        }
        return null;
    }

    /// <summary>Look up an open window by <see cref="WindowKey"/>.</summary>
    public static ReactorWindow? FindWindow(WindowKey key)
    {
        var snapshot = Windows;
        for (int i = 0; i < snapshot.Count; i++)
        {
            var w = snapshot[i];
            if (w.Key is { } k && k.Equals(key)) return w;
        }
        return null;
    }

    /// <summary>
    /// The open <see cref="ReactorWindow"/> whose content tree <paramref name="root"/> belongs
    /// to. UWP 移植：UWP 无 ContentIsland / AppWindowId。调用方（RegisterEmbeddedTitleBar 的
    /// Loaded 回调）必然跑在 XamlRoot 所属视图的 UI 线程上，此时 <c>Window.Current</c> 就是
    /// 该视图的窗口 —— 按 HWND 精确归属；多视图下每个视图各有自己的树，不能用
    /// "首个未关闭窗口"（那会把第二视图的 TitleBar 登记到第一视图的窗口，破坏 #1396/#537
    /// 的堆损坏防护）。取不到 <c>Window.Current</c>（测试/无头宿主）时退化为首个未关闭窗口；
    /// 取到了但不属于任何 ReactorWindow（纯 WinUI Window 宿主的 embed）返回 null —— 与
    /// RegisterEmbeddedTitleBar 注释的"no ReactorWindow has no window to register with"一致。
    /// </summary>
    internal static ReactorWindow? FindWindowForXamlRoot(XamlRoot? root)
    {
        var current = global::Windows.UI.Xaml.Window.Current;
        if (current is not null)
        {
            var hwnd = UwpWindowInterop.GetHwnd(current);
            var snapshot = Windows;
            for (int i = 0; i < snapshot.Count; i++)
            {
                var w = snapshot[i];
                if (w.Hwnd == hwnd) return w;
            }
            return null;
        }

        // 无 Window.Current（测试/无头宿主）：保留"首个未关闭窗口"退化。
        var fallback = Windows;
        for (int i = 0; i < fallback.Count; i++)
        {
            var w = fallback[i];
            if (!w.IsClosingOrDisposed) return w;
        }
        return null;
    }

    /// <summary>
    /// Exit the process. UI-thread only. With <paramref name="exitCode"/> set
    /// to its default (<c>0</c>), routes through
    /// <see cref="Application.Exit"/> so WinUI gets a clean unwind. With a
    /// non-zero exit code, calls <see cref="Application.Exit"/> first to
    /// release resources, then <see cref="Environment.Exit(int)"/> with the
    /// requested code so the parent process sees it (assigning
    /// <see cref="Environment.ExitCode"/> would only take effect on a
    /// natural managed-entry-point return, which an app under
    /// <c>Application.Start</c> does not perform).
    /// </summary>
    [UIThreadOnly]
    public static void Exit(int exitCode = 0)
    {
        ThreadAffinity.ThrowIfNotOnUIThread(nameof(Exit));
        PrepareOpenWindowsForExit();
        RequestEventLoopExit();
        if (exitCode != 0)
            Environment.Exit(exitCode);
    }

    // Copy-on-write add. UI-thread only — reads can happen anywhere.
    internal static void RegisterWindow(ReactorWindow window)
    {
        var current = Volatile.Read(ref _windows);
        var next = new ReactorWindow[current.Length + 1];
        Array.Copy(current, next, current.Length);
        next[^1] = window;
        Volatile.Write(ref _windows, next);

        // An auxiliary window (e.g. a docking tear-off floating window) must
        // never become the fallback primary: closing it would otherwise fire
        // ShutdownPolicy.OnPrimaryWindowClosed and tear the whole app down, even
        // though it is just a transient docking surface. (issue #647)
        if (PrimaryWindow is null)
            PrimaryWindow = ElectPrimaryWindow(next);

        ReactorDisplay.RegisterWindowMonitor(window, window.MessageMonitor);

        try { WindowOpened?.Invoke(null, window); }
        catch (Exception ex) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] WindowOpened threw: {ex.Message}"); }
    }

    /// <summary>
    /// <c>ReactorEventSource.WindowOpened</c> for a window whose open completed (its root
    /// mounted, so the root component type is known). Records the reported type on the
    /// window so <see cref="UnregisterWindow(ReactorWindow, bool)"/> reports the matching
    /// <c>WindowClosed</c> — and only for a window whose open was reported. A window the
    /// first render already closed is no longer registered and is not reported at all.
    /// </summary>
    private static void EmitWindowOpened(ReactorWindow window)
    {
        if (Array.IndexOf(Volatile.Read(ref _windows), window) < 0) return;
        var windowType = window.Host.RootComponent is { } root
            ? Core.Diagnostics.ComponentNames.For(root, element: null)
            : nameof(ReactorWindow);
        window.DiagnosticWindowType = windowType;
        Core.Diagnostics.ReactorEventSource.Log.WindowOpened(windowType, window.Hwnd);
    }

    // Pick the first window eligible to be the application's PrimaryWindow,
    // skipping auxiliary windows (e.g. docking tear-off floating windows) that
    // opted out via ExcludeFromShutdownPolicy. Returns null when only auxiliary
    // windows remain. Shared by initial registration and unregister re-election
    // so the two election sites cannot drift apart. (issue #647)
    private static ReactorWindow? ElectPrimaryWindow(ReactorWindow[] candidates) =>
        Array.Find(candidates, static c => !c.ExcludeFromShutdownPolicy);

    // Copy-on-write remove. Idempotent — removing an already-removed window
    // (Phase 1 path runs Dispose → close cascade twice in some failure modes)
    // is a no-op.
    internal static void UnregisterWindow(ReactorWindow window) =>
        UnregisterWindow(window, evaluateShutdownPolicy: true);

    /// <param name="window">The window to remove from the process-wide registry.</param>
    /// <param name="evaluateShutdownPolicy">
    /// <c>false</c> for a window that never successfully opened. A failed open is
    /// not a surface close, so it must not decide process lifetime: the window
    /// could have been the elected primary, and running the evaluator here would
    /// call <see cref="SafeExit"/> while the caller is still unwinding — killing
    /// the app over an <c>OpenWindow</c> failure the caller may well handle, and
    /// even when other windows remain.
    /// </param>
    internal static void UnregisterWindow(ReactorWindow window, bool evaluateShutdownPolicy)
    {
        var current = Volatile.Read(ref _windows);
        int idx = Array.IndexOf(current, window);
        if (idx < 0) return;

        var next = new ReactorWindow[current.Length - 1];
        if (idx > 0) Array.Copy(current, 0, next, 0, idx);
        if (idx < current.Length - 1) Array.Copy(current, idx + 1, next, idx, current.Length - idx - 1);
        Volatile.Write(ref _windows, next);

        // Capture whether this window was the primary BEFORE we re-elect, so
        // ShutdownPolicy.OnPrimaryWindowClosed can distinguish "primary just
        // died" from "secondary closed while primary still alive." Re-election
        // goes through the same ElectPrimaryWindow helper as initial
        // registration so an excluded auxiliary window (e.g. a docking tear-off)
        // can never be promoted to primary on the unregister path either, which
        // would re-introduce the exact OnPrimaryWindowClosed teardown #647
        // closes. (issue #647)
        bool wasPrimary = ReferenceEquals(PrimaryWindow, window);
        if (wasPrimary)
            PrimaryWindow = ElectPrimaryWindow(next);

        ReactorDisplay.UnregisterWindowMonitor(window);

        // Only a window whose open was reported: a failed open never announced itself.
        if (window.DiagnosticWindowType is { } windowType)
        {
            window.DiagnosticWindowType = null;
            Core.Diagnostics.ReactorEventSource.Log.WindowClosed(windowType, window.Hwnd);
        }

        try { WindowClosed?.Invoke(null, window); }
        catch (Exception ex) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] WindowClosed threw: {ex.Message}"); }

        if (evaluateShutdownPolicy)
            EvaluateShutdownPolicy(closedWasPrimary: wasPrimary);
    }

    // OnPrimaryWindowClosed: exit when the just-closed window was the primary.
    // OnLastSurfaceClosed: exit when both windows and tray icons are gone.
    // Explicit: never exit from a surface-close event — the app drives Exit().
    //
    // This is the sole authority on process lifetime for every policy:
    // TakeOwnershipOfDispatcherLifetime puts the platform into
    // OnExplicitShutdown at launch, so nothing else will quit the event loop.
    // That is what lets the OnPrimaryWindowClosed arm honour issue #647 — a
    // window that opted out via ExcludeFromShutdownPolicy is never elected
    // primary, so closing it leaves closedWasPrimary false and the app alive
    // even when it was the last window on screen.
    internal static void EvaluateShutdownPolicy(bool closedWasPrimary)
    {
        var policy = ShutdownPolicy;
        var snapshot = Windows;
        switch (policy)
        {
            case ShutdownPolicy.OnPrimaryWindowClosed:
                if (closedWasPrimary)
                    SafeExit();
                break;
            case ShutdownPolicy.OnLastSurfaceClosed:
                if (snapshot.Count == 0 && TrayIconCount == 0)
                    SafeExit();
                break;
            case ShutdownPolicy.Explicit:
                break;
        }
    }

    // Phase-8: real tray-icon registry. Counts the COW snapshot so the
    // OnLastSurfaceClosed branch agrees with the rest of the surface.
    internal static int TrayIconCount => Volatile.Read(ref _trayIcons).Length;

    // Copy-on-write add. UI-thread only — reads can happen anywhere. (spec 036 §11.4)
    internal static void RegisterTrayIcon(ReactorTrayIcon icon)
    {
        var current = Volatile.Read(ref _trayIcons);
        var next = new ReactorTrayIcon[current.Length + 1];
        Array.Copy(current, next, current.Length);
        next[^1] = icon;
        Volatile.Write(ref _trayIcons, next);

        try { TrayIconOpened?.Invoke(null, icon); }
        catch (Exception ex) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] TrayIconOpened threw: {ex.Message}"); }
    }

    // Copy-on-write remove. Idempotent.
    internal static void UnregisterTrayIcon(ReactorTrayIcon icon)
    {
        var current = Volatile.Read(ref _trayIcons);
        int idx = Array.IndexOf(current, icon);
        if (idx < 0) return;

        var next = new ReactorTrayIcon[current.Length - 1];
        if (idx > 0) Array.Copy(current, 0, next, 0, idx);
        if (idx < current.Length - 1) Array.Copy(current, idx + 1, next, idx, current.Length - idx - 1);
        Volatile.Write(ref _trayIcons, next);

        try { TrayIconClosed?.Invoke(null, icon); }
        catch (Exception ex) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] TrayIconClosed threw: {ex.Message}"); }

        // Closing the final tray icon when no windows remain should exit just
        // like closing the final window, so it goes through the same evaluator
        // rather than re-deriving the condition here. A tray icon is never the
        // elected primary, hence closedWasPrimary: false — which makes the
        // OnPrimaryWindowClosed and Explicit arms no-ops and leaves the
        // OnLastSurfaceClosed arm, whose "no windows and no tray icons left"
        // test is exactly what this used to spell out inline. Keeping one
        // decision point is what lets §6.2 claim every surface-close exit is
        // EvaluateShutdownPolicy's.
        EvaluateShutdownPolicy(closedWasPrimary: false);
    }

    /// <summary>
    /// Applies the zero-surface startup decision (spec 036 §6.2): a launch that
    /// produced no window and no tray icon must not leave the process running
    /// under a policy that does not permit it. UI-thread only.
    /// </summary>
    /// <remarks>
    /// <para>With the default <see cref="ShutdownPolicy.OnPrimaryWindowClosed"/>
    /// this is the "I forgot to OpenWindow" guard. Apps that intend a
    /// zero-surface startup pick <see cref="ShutdownPolicy.Explicit"/> or
    /// <see cref="ShutdownPolicy.OnLastSurfaceClosed"/>; the latter still exits
    /// here when no tray icon was opened either, because then nothing is left.</para>
    /// <para>This is evaluated the moment the launch path finishes, so it reads
    /// whatever <see cref="ShutdownPolicy"/> holds at that instant — a policy
    /// written asynchronously from another thread during startup may not have
    /// landed yet. Set the policy before <c>Run</c>, or on the UI thread before
    /// the startup callback returns.</para>
    /// <para>Called from a <c>finally</c> on both launch paths: once dispatcher
    /// ownership has been taken, a startup that throws and is then marked handled
    /// by the app's <c>OnUnhandledException</c> would otherwise leave the event
    /// loop pumping with nothing on screen.</para>
    /// </remarks>
    internal static void ExitIfStartupOpenedNoSurface()
    {
        if (Windows.Count != 0) return;

        var policy = ShutdownPolicy;
        if (policy == ShutdownPolicy.Explicit) return;
        if (policy == ShutdownPolicy.OnLastSurfaceClosed && TrayIconCount != 0) return;

        // RequestEventLoopExit handles and logs its own failures, so there is
        // nothing left to guard here.
        RequestEventLoopExit();
    }

    /// <summary>
    /// Ends this thread's event loop. UI-thread only.
    /// </summary>
    /// <remarks>
    /// <see cref="Application.Exit"/> is the primary path.
    /// <c>DispatcherQueue.EnqueueEventLoopExit</c> is the documented alternative
    /// for a thread running under
    /// <c>DispatcherShutdownMode.OnExplicitShutdown</c>, and it is the
    /// reason this fallback exists at all: taking ownership of the loop removed
    /// WinUI's automatic last-window shutdown, so a suppressed
    /// <see cref="Application.Exit"/> failure would otherwise leave the process
    /// pumping forever with no remaining way out. Both attempts are logged
    /// through <see cref="AppLogger"/>; if both fail there is nothing further
    /// Reactor can do from managed code, and the error is at least visible.
    /// </remarks>
    private static void RequestEventLoopExit()
    {
        // Deliberately broad, on both attempts — filtered only to let a genuinely
        // catastrophic OutOfMemoryException through rather than mask it.
        // Application.Exit() tears open windows down synchronously, and
        // ReactorWindow.OnNativeClosed invokes user Closed callbacks without
        // catching them, so an arbitrary app exception can surface here.
        // Narrowing to the usual WinRT teardown set would let one escape before
        // the fallback runs and leave an OnExplicitShutdown loop pumping with no
        // remaining way out — the exact failure this method exists to prevent.
        // Do not narrow these further.
        try
        {
            Application.Current?.Exit();
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLogger?.LogError(ex, "ReactorApp: Application.Exit() failed; falling back to EnqueueEventLoopExit.");
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] Application.Exit threw: {ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            // P4(UWP): DispatcherQueue.EnqueueEventLoopExit 是 WinUI3 API；
            // UWP 用 CoreApplication.Exit() 关闭 UI 线程事件循环。
            global::Windows.ApplicationModel.Core.CoreApplication.Exit();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLogger?.LogError(ex, "ReactorApp: EnqueueEventLoopExit() also failed; the event loop may not terminate.");
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] EnqueueEventLoopExit threw: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// End of a surface-close shutdown. On UWP the platform, not the app, owns
    /// process lifetime: <c>CloseNativeWindowOnce</c> has already consolidated
    /// the primary view and written
    /// <c>ApplicationView.TerminateAppOnFinalViewClose</c> from
    /// <see cref="ShutdownPolicy"/>, so Windows suspends the app and terminates
    /// it when it needs the resources. Calling <c>Application.Exit()</c> here
    /// short-circuits that path: <c>CoreApplication.Exiting</c> fires in the
    /// middle of the close chain and managed teardown is truncated (no
    /// <c>ProcessExit</c>, no <c>Run()</c> return), which looks exactly like a
    /// crash-exit. Measured on the loose-registered probe: with the explicit
    /// Exit removed the platform still ends the process, and the evidence log
    /// reaches ROOT_CLEANUP / TIMER_CLEANUP instead of stopping at APP_EXITING.
    /// Keep the managed fallback only when the platform flag is off (e.g. the
    /// last secondary view closed, or the flag could not be written) — otherwise
    /// the event loop would pump forever with no surfaces left.
    /// </summary>
    private static void SafeExit()
    {
        PrepareOpenWindowsForExit();

        try
        {
            if (global::Windows.UI.ViewManagement.ApplicationView.TerminateAppOnFinalViewClose)
                return; // 平台接管：不主动杀自己
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] TerminateAppOnFinalViewClose read failed: {ex.Message}");
        }

        RequestEventLoopExit();
    }

    // 进程寿命的唯一决策点是 EvaluateShutdownPolicy（见上方）。UWP 主视图的"关闭"
    // 由 ApplicationView.TryConsolidateAsync / Consolidated 驱动 ReactorWindow 的关闭链，
    // 不再有"关窗即强杀进程"的专用兜底（旧 ExitForRefusedMainWindowClose 已移除：
    // 它无条件 RequestEventLoopExit，击穿了 Explicit / 托盘常驻策略）。

    // Issue #537 — Application.Exit() tears down every open window's native
    // surface without routing through ReactorWindow.Close()/OnAppWindowClosing,
    // so a still-open window with a mounted WinUI TitleBar in an
    // ExtendsContentIntoTitleBar=false mode would reach the unsafe teardown and
    // corrupt the heap. (This is reachable under the default
    // OnPrimaryWindowClosed policy: closing the primary fires SafeExit() while
    // secondary ECITB=false TitleBar windows are still open.) Flip each live
    // window — and its owned descendants — back into content-extended mode
    // first, while their AppWindows are still alive. Idempotent per window, so
    // windows already prepared by a close path are no-ops.
    //
    // This is the terminal exit boundary: Exit()/SafeExit() call this OUTSIDE
    // any surrounding try, and there is no later path that could retry, so the
    // per-window prep is wrapped best-effort and isolated — one window's
    // unexpected teardown-race throw is logged and the loop continues so the
    // remaining windows are still prepared (narrowing the catch here would let
    // a single window abort the prep of every other open window). `internal`
    // for selftest visibility — Application.Exit() cannot run in-process, so the
    // TitleBar exit-prep fixture drives this loop directly.
    internal static void PrepareOpenWindowsForExit()
    {
        var snapshot = Windows;
        for (int i = 0; i < snapshot.Count; i++)
        {
            // Best-effort: a window mid-teardown can throw while we flip its
            // title-bar mode. Catch only the exceptions a teardown-racing
            // AppWindow/title-bar interop call can realistically surface so a
            // genuine bug elsewhere still propagates.
            try { snapshot[i].PrepareTitleBarTreeForClose(); }
            catch (ObjectDisposedException ex) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] PrepareOpenWindowsForExit threw: {ex.Message}"); }
            catch (InvalidOperationException ex) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] PrepareOpenWindowsForExit threw: {ex.Message}"); }
            catch (COMException ex) { global::System.Diagnostics.Debug.WriteLine($"[Reactor] PrepareOpenWindowsForExit threw: {ex.Message}"); }
        }
    }

    /// <summary>
    /// The launch context for this process: set the first time the app is activated (by
    /// <c>OnLaunched</c> or by a non-Launch activation such as file/protocol), then left
    /// alone. Read it to learn how the process was started — <c>null</c> before activation.
    /// </summary>
    public static ReactorAppContext? AppContext
    {
        get => Volatile.Read(ref _appContext);
        internal set => Volatile.Write(ref _appContext, value);
    }

    // ── 应用级生命周期（UWP Application 实例事件 → 公开事件） ─────────────
    //
    // 这些事件挂在 ReactorApplication 上，而该实例由框架自己创建，所以应用一行代码
    // 都不用写就拿到挂起/恢复/前后台/已有界面时的再激活。参数原样透传（含
    // SuspendingOperation），需要延后收尾的应用自己 GetDeferral()。

    /// <summary>App is about to be suspended. Take a deferral from the args to extend the budget.</summary>
    public static event EventHandler<global::Windows.ApplicationModel.SuspendingEventArgs>? Suspending;

    /// <summary>App resumed from Suspended to Running.</summary>
    public static event EventHandler<object?>? Resuming;

    /// <summary>App moved from foreground to background (or is about to be suspended).</summary>
    public static event EventHandler<global::Windows.ApplicationModel.EnteredBackgroundEventArgs>? EnteredBackground;

    /// <summary>App is coming back to the foreground; UI is about to become visible.</summary>
    public static event EventHandler<global::Windows.ApplicationModel.LeavingBackgroundEventArgs>? LeavingBackground;

    /// <summary>
    /// A new activation arrived while the process was already running and had at least one
    /// window (file / protocol / toast / share …). Cold-start activations do not raise this:
    /// they go through the normal launch path, and the payload is on
    /// <see cref="AppContext"/>.<see cref="ReactorAppContext.LaunchActivation"/>.
    /// </summary>
    public static event EventHandler<LaunchActivation>? Activated;

    /// <summary>Boxed so the raise sites share one try/catch policy.</summary>
    internal static void RaiseSuspending(global::Windows.ApplicationModel.SuspendingEventArgs e) =>
        RaiseSafe(Suspending, e, nameof(Suspending));

    internal static void RaiseResuming() =>
        RaiseSafe<object?>(Resuming, null, nameof(Resuming));

    internal static void RaiseEnteredBackground(global::Windows.ApplicationModel.EnteredBackgroundEventArgs e) =>
        RaiseSafe(EnteredBackground, e, nameof(EnteredBackground));

    internal static void RaiseLeavingBackground(global::Windows.ApplicationModel.LeavingBackgroundEventArgs e) =>
        RaiseSafe(LeavingBackground, e, nameof(LeavingBackground));

    internal static void RaiseActivated(LaunchActivation activation) =>
        RaiseSafe(Activated, activation, nameof(Activated));

    /// <summary>
    /// Event handlers run inside a platform callback that has no managed frame above it, so an
    /// exception escaping one becomes a process kill with no useful diagnostics. Swallow + log
    /// instead, and hand it to the app's unhandled-exception policy for visibility.
    /// </summary>
    private static void RaiseSafe<T>(EventHandler<T>? handler, T args, string name)
    {
        if (handler is null) return;
        try { handler(null, args); }
        catch (Exception ex)
        {
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] {name} handler threw: {ex.GetType().Name}: {ex.Message}");
            ReactorApplication.ReportUnhandled(ex);
        }
    }

    private static int _dipBehaviorChangeNoticeEmitted;

    /// <summary>
    /// Opens a window and then announces its declared size, in that order.
    /// </summary>
    /// <remarks>
    /// The order is the point, which is why this is a named method rather than two lines
    /// at each call site. <see cref="EmitDipBehaviorChangeNoticeOnce"/> latches once per
    /// process, so announcing first would let a spec that is about to be rejected consume
    /// the latch and silence the next window that legitimately should report.
    /// <para>The open callback is what validates — <c>ReactorWindow</c>'s constructor calls
    /// <c>WindowSpec.Validate</c> — so this deliberately does <b>not</b> validate again.
    /// <c>Validate</c> is not side-effect free: it maintains edge-triggered warning state
    /// (see <c>WindowSpec.NoDragAffordanceWarningCountForTests</c>), so a second call would
    /// double-count those warnings and defeat the edge trigger.</para>
    /// </remarks>
    /// <param name="spec">The window spec whose size is announced once the open succeeds.</param>
    /// <param name="open">Opens the window; throws if <paramref name="spec"/> is invalid.</param>
    internal static ReactorWindow OpenAndAnnounce(WindowSpec spec, Func<ReactorWindow> open)
    {
        var window = open();
        EmitDipBehaviorChangeNoticeOnce(spec.Width, spec.Height);
        return window;
    }

    /// <summary>
    /// Emit one stderr <c>[reactor]</c> info-line per process the first time a window is
    /// opened <em>with an explicit size</em> — whether through a <c>Run</c> overload or a
    /// public <c>OpenWindow(WindowSpec, …)</c> call — describing the DIP-vs-pixel size
    /// behavior change (spec 036 §12.1) and the dropped 1024×768 size default
    /// (spec 036 §12.2a).
    /// </summary>
    /// <remarks>
    /// Call sites pass the caller's declared size so the notice stays silent for
    /// an app that declares none. Such an app has nothing to migrate — it already
    /// gets the OS-chosen extent the message exists to announce — and warning it
    /// anyway contradicts the guidance to omit the arguments. The notice is
    /// therefore driven by whether a size was supplied, not by <c>Run</c> being
    /// reached at all.
    /// </remarks>
    /// <param name="width">Caller-supplied DIP width, or <c>null</c> when unset.</param>
    /// <param name="height">Caller-supplied DIP height, or <c>null</c> when unset.</param>
    internal static void EmitDipBehaviorChangeNoticeOnce(double? width = null, double? height = null)
    {
        if (width is null && height is null) return;
        if (Interlocked.CompareExchange(ref _dipBehaviorChangeNoticeEmitted, 1, 0) != 0) return;
        Console.Error.WriteLine(
            "[reactor] WindowSpec.Width / Height and ReactorApp.Run<T>(width, height) are now DIPs, " +
            "and both are optional. On a 100% display an explicit size is unchanged; on 200% the window " +
            "is twice as large in physical pixels. Omitting width/height now lets the OS choose the " +
            "initial size — pass width: 1024, height: 768 to keep the old default extent. (spec 036 §12.1 / §12.2a)");
    }

    /// <summary>
    /// Checks the process command-line for <c>--devtools</c> or the deprecated <c>--preview</c>.
    /// If a devtools subverb is selected, launches the corresponding flow (list, run, etc.).
    /// With <c>--vscode</c>, starts the capture server for the VS Code preview panel. Devtools
    /// dispatch requires the build-time <c>Reactor.DevtoolsSupport</c> switch.
    /// </summary>
    private static bool TryRunDevtools(string title, double? width, double? height, bool fullScreen, Action<ReactorHost>? configure, Type? hostRoot = null, Func<Component>? hostRootFactory = null, Func<RenderContext, Element>? rootRenderFunc = null, Core.SourceLocation? rootMountSite = null)
    {
        // 记下"这次 Run 的参数形状"，再按命令行立刻试一次。
        //
        // 两次尝试是平台差异逼出来的。官方宿主是桌面进程：devtools 启动器
        // Process.Start(exe, args) 把参数放进命令行，Main 里读一次就够了，本方法
        // 就是那次读取。UWP 没有这条路径 —— 应用先要包身份才能初始化 XAML，带身份
        // 的启动只能走 IApplicationActivationManager，而它的 arguments 不进命令行、
        // 只进 LaunchActivatedEventArgs.Arguments，且到达时刻是 OnLaunched，晚于 Main。
        // 于是这里先无条件记一份，等 StartPrimaryUi 拿到激活参数后再分发一次。
        // 所以：命令行这次对 UWP 永远不命中（无参数可读），真正生效的是那一次延迟分发。
        _pendingDevtoolsDispatch = args => TryRunDevtoolsCore(args, title, width, height, fullScreen, configure, hostRoot, hostRootFactory, rootRenderFunc, exitOnUnavailable: true, rootMountSite: rootMountSite);

        return TryRunDevtoolsCore(CommandLineArgsForTest ?? Environment.GetCommandLineArgs(), title, width, height, fullScreen, configure, hostRoot, hostRootFactory, rootRenderFunc, exitOnUnavailable: true, rootMountSite: rootMountSite);
    }

    /// <summary>Test seam: replaces the process command line <c>Run</c> checks for <c>--devtools</c>.</summary>
#pragma warning disable CS0649 // assigned only by tests through InternalsVisibleTo
    internal static string[]? CommandLineArgsForTest;
#pragma warning restore CS0649

    /// <summary>
    /// <c>Run</c> 记下的 devtools 分发入口（已绑定当次 Run 的全部窗口参数）。
    /// 只供"激活参数里的 devtools 调用"这一次延迟分发使用，用完即清。
    /// </summary>
    private static Func<string[], bool>? _pendingDevtoolsDispatch;

    /// <summary>
    /// 用激活参数字符串再试一次 devtools 分发。返回 <c>true</c> 表示调用已被 devtools
    /// 接管（<c>list</c> / <c>tree</c> 这类一次性动作，以及被显式拒绝的
    /// <c>run</c> / <c>screenshot</c>），调用方不应再建常规窗口。
    /// </summary>
    /// <remarks>
    /// <para>为什么需要它：devtools 的第一次分发发生在 <c>Run</c>（即 <c>Main</c>），
    /// 而 UWP 的应用参数要到 <c>OnLaunched</c> 才随 <see cref="Windows.ApplicationModel.Activation.LaunchActivatedEventArgs"/>
    /// 到达，那时已经晚了。这里补的就是这一段时差。</para>
    /// <para>判据是"解析出子命令了吗"而不是"命令行是不是空"：UWP 被打包激活器拉起时
    /// 命令行常带 <c>-ServerName:</c> 之类的激活协议开关，非空但不含应用参数。
    /// 如果命令行里本来就有 <c>--devtools</c>，<c>Run</c> 已经处理过，这里必须放手，
    /// 否则同一次调用会被分发两遍。</para>
    /// <para>只分发一次：清空挂在最前面。否则后续激活（跳转列表、协议）会被同一个
    /// 闭包再判一次，虽然参数不同不会命中，但没必要留着这份引用。</para>
    /// </remarks>
    internal static bool TryDispatchPendingDevtoolsFromActivation(string? arguments)
    {
        var dispatch = _pendingDevtoolsDispatch;
        _pendingDevtoolsDispatch = null;
        if (dispatch is null || string.IsNullOrEmpty(arguments)) return false;

        var cli = Environment.GetCommandLineArgs();
        if (DevtoolsCliParser.Parse(cli).Subverb is not null) return false;

        var extra = TokenizeActivationArguments(arguments);
        if (extra.Count == 0) return false;

        var merged = new string[cli.Length + extra.Count];
        cli.CopyTo(merged, 0);
        extra.CopyTo(merged, cli.Length);

        var parsed = DevtoolsCliParser.Parse(merged);
        if (parsed.Subverb is null) return false;

        // run / screenshot 的实现会自己再 Application.Start 一次（在 Main 里跑的时候
        // 那是本进程的第一次启动）。延迟分发点在运行中的应用内部，同一个进程里
        // Application.Start 第二次会以 stowed exception 0xc000027b 崩在 Windows.UI.Xaml.dll
        // ——实测如此，且崩的是应用而不是调用方，看不出原因。所以这里显式拒绝并说明，
        // 宁可给一条可读的诊断，也不要把"没反应"换成"莫名崩溃"。
        if (parsed.Subverb is DevtoolsSubverb.Run or DevtoolsSubverb.Screenshot)
        {
            Console.Error.WriteLine(
                $"[devtools] '--devtools {parsed.Subverb.ToString().ToLowerInvariant()}' cannot run through a UWP activation: " +
                "the subverb starts its own XAML application, but activation arguments only arrive after this app has already started, " +
                "and a process cannot call Application.Start twice. Use '--devtools app' to enable devtools inside the running app.");
            Environment.ExitCode = 2;
            return true;
        }

        return dispatch(merged);
    }

    /// <summary>
    /// 把激活参数字符串切成 argv 形状。只认空白分隔与双引号分组 ——
    /// 这个字符串本身就是命令行语法，没有更复杂的转义规则需要复刻。
    /// </summary>
    private static List<string> TokenizeActivationArguments(string? arguments)
    {
        var tokens = new List<string>();
        if (string.IsNullOrEmpty(arguments)) return tokens;

        var current = new global::System.Text.StringBuilder();
        bool inQuotes = false;
        foreach (var ch in arguments)
        {
            if (ch == '"') { inQuotes = !inQuotes; continue; }
            if (!inQuotes && char.IsWhiteSpace(ch))
            {
                if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); }
                continue;
            }
            current.Append(ch);
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        return tokens;
    }

    internal static bool TryRunDevtoolsForTest(string[] args, string title, double? width, double? height, Action<ReactorHost>? configure = null, Type? hostRoot = null)
    {
        return TryRunDevtoolsCore(args, title, width, height, fullScreen: false, configure, hostRoot, hostRootFactory: null, rootRenderFunc: null, exitOnUnavailable: false);
    }

    private static bool TryRunDevtoolsCore(string[] args, string title, double? width, double? height, bool fullScreen, Action<ReactorHost>? configure, Type? hostRoot = null, Func<Component>? hostRootFactory = null, Func<RenderContext, Element>? rootRenderFunc = null, bool exitOnUnavailable = false, Core.SourceLocation? rootMountSite = null)
    {
        var options = DevtoolsCliParser.Parse(args);

        if (options.PreviewAndDevtoolsConflict)
        {
            Console.Error.WriteLine("[devtools] Error: pass either --devtools or --preview, not both.");
            return true;
        }

        if (!string.IsNullOrEmpty(options.EmbedValidationError))
        {
            Console.Error.WriteLine($"[reactor] {options.EmbedValidationError}");
            Environment.ExitCode = 2;
            if (exitOnUnavailable) Environment.Exit(2);
            return true;
        }

        if (options.Subverb is null) return false;

        if (ReactorFeatures.IsDevtoolsSupported && ReactorDevtoolsBootstrap.Current is { } host)
        {
            var request = new ReactorDevtoolsBootRequest(
                options,
                title,
                options.WindowWidth ?? width,
                options.WindowHeight ?? height,
                fullScreen,
                hostRoot,
                hostRootFactory,
                rootRenderFunc,
                configure)
            {
                RootMountSite = rootMountSite,
            };
            return host.TryHandleCommandLine(request);
        }

        EmitDevtoolsNotAvailableMessage();
        Environment.ExitCode = 2;
        if (exitOnUnavailable) Environment.Exit(2);
        return true;
    }

    private static void EmitDevtoolsNotAvailableMessage()
    {
        Console.Error.WriteLine(
            "[reactor] --devtools requested but this binary was built without Reactor.DevtoolsSupport or without the Microsoft.UI.Reactor.Devtools package. " +
            "Devtools must be enabled at build time. Add the following to your csproj and rebuild:");
        Console.Error.WriteLine(
            "  <RuntimeHostConfigurationOption Include=\"Reactor.DevtoolsSupport\" Value=\"true\" Trim=\"true\" />");
    }

    internal static void ResetDevtoolsEnabledForTests()
    {
        Interlocked.Exchange(ref _devtoolsEnabled, 0);
        // Spec 010 — keep the derived source-map flag in lockstep; the field
        // write above bypasses the property setter that normally mirrors it.
        Diagnostics.ReactorSourceMap.Enabled = false;
    }

    internal static void ResetDipBehaviorChangeNoticeForTests()
    {
        Interlocked.Exchange(ref _dipBehaviorChangeNoticeEmitted, 0);
    }

    internal static void ResetRegisteredControlAssembliesForTests()
    {
        lock (_registeredXamlMetadataProvidersLock)
            Volatile.Write(ref _registeredXamlMetadataProviders, []);
    }

    internal static void InitProcess()
    {
        if (!SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
            global::System.Diagnostics.Debug.WriteLine($"SetProcessDpiAwarenessContext failed: {Marshal.GetLastWin32Error()}");
        WinRT.ComWrappersSupport.InitializeComWrappers();
    }

    /// <summary>
    /// Ensures the action runs on an STA thread. WinUI 3's DesktopChildSiteBridge requires
    /// STA for UI Automation (screen readers, test tools) to traverse into the XAML island.
    /// Top-level statements and async Main produce MTA threads where [STAThread] cannot be
    /// applied, so we re-launch on a dedicated STA thread when needed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// P3(UWP) —— 这条规则在 UWP 下不成立，必须原地执行。实测（<c>UwpLifecycleProbe</c>，
    /// 2026-11-03）：平台调用 <c>Main</c> 的入口线程 <c>GetApartmentState()</c> 报告
    /// <c>MTA</c>，而它才是 <c>Windows.UI.Xaml.Application.Start</c> 认的那条线程。
    /// 按原规则另起一条 STA 线程再调 <c>Start</c>，XAML 的 Application statics 会抛
    /// <c>COMException 0x8001010E</c>「应用程序调用一个已为另一线程整理的接口」，
    /// 随后进程以 <c>0xe0434352</c> fast-fail（WER: MoAppCrash）。
    /// </para>
    /// <para>
    /// 官方注释里那句"DesktopChildSiteBridge 需要 STA"是 WinAppSDK 桌面宿主的前提，
    /// UWP 没有 DesktopChildSiteBridge，也没有"Main 跑在 MTA、另起 UI 线程"这种形态：
    /// 入口线程就是 UI 线程。因此保留方法签名（调用点不动，与官方结构一致），
    /// 只去掉"换线程"这一步。
    /// </para>
    /// </remarks>
    internal static void RunOnSta(Action action)
    {
        // 官方实现（保留供对照）：
        //   if (GetApartmentState() == STA) { action(); return; }
        //   起一条新 STA 线程 → 在里面 action() → Join → 重抛。
        // UWP：入口线程即 UI 线程，换线程会破坏 Application statics 的线程归属。
        action();
    }
}

/// <summary>
/// Application subclass that implements IXamlMetadataProvider so the native XAML
/// schema context can resolve managed types from XBF theme resources.
/// The shared library's App.xaml ApplicationDefinition supplies the platform root
/// XamlControlsResources; the queued C# bootstrap remains for Reactor theme resources
/// and as a fallback when root resources are unavailable.
/// The IXamlMetadataProvider implementation delegates to the WinUI controls'
/// built-in provider so that custom control types (TextCommandBarFlyout, etc.)
/// can be instantiated from XBF theme resources.
/// </summary>
public partial class ReactorApplication : Application, IXamlMetadataProvider
{
    // XAML metadata provider for Reactor's own types. Framework MSBuild now emits
    // Reactor_XamlTypeInfo.XamlMetaDataProvider; resolve and preserve it using the same
    // assembly-qualified lookup as the official implementation. The generated provider
    // chains to WinUI2's XamlControls provider (see XamlTypeInfo.g.cs); if a build does
    // not run the Framework XAML compiler, retain the WinUI2 provider fallback.
    private IXamlMetadataProvider? _reactorProvider;

    private IXamlMetadataProvider ReactorProvider => _reactorProvider ??= CreateReactorProvider();

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors,
        "Microsoft.UI.Reactor.Reactor_XamlTypeInfo.XamlMetaDataProvider", "Reactor")]
    private static IXamlMetadataProvider CreateReactorProvider()
    {
        var providerType = global::System.Type.GetType(
            "Microsoft.UI.Reactor.Reactor_XamlTypeInfo.XamlMetaDataProvider, Reactor",
            throwOnError: false);
        return providerType is null
            ? new Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider()
            : (IXamlMetadataProvider)global::System.Activator.CreateInstance(providerType)!;
    }

    // Fallback provider covering types WinUI may look up by-string that are not in the
    // generated library provider (e.g. user-defined types in the consuming project
    // referenced by ResourceDictionary keys). Additive safety net — in the normal path
    // the Reactor provider already satisfies queries.
    private IXamlMetadataProvider? _coreProvider;
    private IXamlMetadataProvider CoreProvider => _coreProvider ??= new Hosting.ReactorCoreXamlMetadataProvider();

    // Provider for the consuming app's own XAML-compiler-generated metadata. Without this,
    // a custom Control declared in the user's project crashes when WinUI loads its
    // Themes/Generic.xaml because `local:` namespace lookups go through Application.Current
    // (which is this ReactorApplication) and our chain only knew about Reactor's own types.
    // Empty providers (apps with no custom XAML types) collapse to a no-op stub and cost
    // one reflection scan of the entry assembly at startup.
    // See https://github.com/microsoft/microsoft-ui-reactor/issues/142.
    private IXamlMetadataProvider? _hostAppProvider;
    private IXamlMetadataProvider HostAppProvider => _hostAppProvider ??= DiscoverHostAppProvider();

    private static IXamlMetadataProvider DiscoverHostAppProvider()
    {
        // The XAML compiler emits one IXamlMetadataProvider per project that has any XAML
        // file (typically named `<Sanitized(AssemblyName)>_XamlTypeInfo.XamlMetaDataProvider`,
        // but the exact name varies). Scanning the entry assembly is robust to that drift.
        var entry = global::System.Reflection.Assembly.GetEntryAssembly();
        if (entry is null) return EmptyXamlMetadataProvider.Instance;

        var found = ReactorApp.FindXamlMetadataProviderInAssembly(entry);
        // Reactor's own generated provider lives in the Reactor assembly; if the entry
        // assembly happens to BE Reactor (unit-test hosting), ReactorProvider already
        // covers it and we'd just be re-finding the same type.
        if (found is not null && found.GetType().FullName != "Microsoft.UI.Reactor.Reactor_XamlTypeInfo.XamlMetaDataProvider")
            return found;
        return EmptyXamlMetadataProvider.Instance;
    }

    private sealed partial class EmptyXamlMetadataProvider : IXamlMetadataProvider
    {
        public static readonly EmptyXamlMetadataProvider Instance = new();
        public IXamlType? GetXamlType(Type type) => null;
        public IXamlType? GetXamlType(string fullName) => null;
        public XmlnsDefinition[] GetXmlnsDefinitions() => [];
    }

    /// <summary>
    /// Optional callback for unhandled exceptions. If set, called before deciding whether to handle.
    /// Return true to mark the exception as handled; return false (or leave null) to let it crash.
    /// </summary>
    /// <remarks>
    /// Also receives render errors an app's <see cref="RenderErrorHandler"/> routes here with
    /// <see cref="RenderError.Propagate"/>. That call is made by Reactor itself, not by WinUI,
    /// so it happens even when the app's <c>Application</c> is not a
    /// <see cref="ReactorApplication"/> (for example a XAML app hosting
    /// <c>ReactorHostControl</c>). See <see cref="RenderError.Propagate"/> for what happens
    /// when it returns false.
    /// </remarks>
    public static Func<Exception, bool>? OnUnhandledException { get; set; }

    public ReactorApplication()
    {
        // 与官方入口封装对齐：构造函数第一步调用 XAML 编译器为 App.xaml 生成的
        // InitializeComponent（UWP 生成文件 obj/.../App.g.i.cs：只置 _contentLoaded
        // 守卫 + DEBUG 钩子，不做 LoadComponent、不读 Resources）。这一步恢复官方
        // ReactorApplication() 构造的同形调用，本身不物化 XBF。
        // 官方库 ReactorApplication.xaml 是 Page/Nested 形状，其 InitializeComponent 带
        // LoadComponent；UWP 构造期调它会抛 0x8000FFFF，故真正的根 XBF 显式装载放在
        // 下方排队的 BootstrapWinUi2Resources 回调里（TryLoadRootApplicationXbf）。
        // Hosting/ReactorApplication.xaml 旧 Page/Nested 生成物已由 csproj 的 Page Remove
        // 排除，避免重复定义。
        InitializeComponent();

        // Application.Resources 在构造期仍不可读（0x8000FFFF），根 XBF 的显式
        // LoadComponent 与 Reactor 自有主题字典都排到 UI 队列，在 OnLaunched 之前完成。
        // 2026-11-08 实测两处都太早：
        //   • 构造期末尾（已先调 XamlControlsXamlMetaDataProvider.Initialize）：
        //     Application.Resources 的 getter 本身抛
        //     ABI.Windows.UI.Xaml.IApplicationMethods.get_Resources
        //     → COMException 0x8000FFFF (E_UNEXPECTED)，随后 XAML stowed
        //     exception 0xc000027b，进程在 OnLaunched 之前退出。
        //   • Application.Start 回调里 new ReactorApplication() 返回之后、回调
        //     返回之前：同一个 getter、同一个 HRESULT，同样 0xc000027b。
        // 构造期 Resources 属性不可用是 UWP 运行时实测约束（返回层未证实）；平台根
        // App.xbf 加载不经过应用代码读取该属性。
        //
        // 额外 C# 资源引导的可用时机是"构造期只排队、回调返回后由 UI 队列执行"：
        //   DispatcherQueue.TryEnqueue → 实测排在 Application.Start 回调之后、
        //   OnLaunched 之前（probe：CTOR_ENQUEUED → QUEUE_BEGIN → QUEUE_END →
        //   ONLAUNCHED），且此时 Resources 已可访问。这样资源在 OnLaunched 与任何
        //   控件创建之前就绪，最接近官方"构造期就绪"的可见语义。
        // StartPrimaryUi 开头保留同步兜底：若某条激活路径没经过该队列，仍保证
        // 控件创建前资源已就绪（与旧行为一致，不会更差）。

        UnhandledException += (_, e) =>
        {
            // A render error the app asked to propagate (RenderError.Propagate) was already
            // offered to OnUnhandledException, which declined it; don't ask twice.
            if (RenderErrorDispatch.TryConsumeDeclined(e.Exception))
                return;
            // Don't set e.Handled = true for unknown exceptions — let the app crash
            // with a useful error rather than silently running in a corrupt state.
            // Read the callback once: a one-shot callback that unregisters itself before
            // returning true must still have its decision applied.
            var callback = OnUnhandledException;
            bool handled = ReportUnhandled(e.Exception, callback);
            if (callback is not null)
                e.Handled = handled;
        };

        // 应用级生命周期：UWP 把挂起/恢复/前后台都做成 Application 的实例事件，而这个
        // 实例就是框架 new 出来的 —— 所以这里统一挂一次，应用零改动就能收到（P3(UWP)：
        // 之前这些事件全靠应用自己在 App 里挂，框架侧一个挂点都没有）。
        // 只做分发，不抢 deferral：需要延后收尾的应用在自己的处理器里
        // e.SuspendingOperation.GetDeferral()，框架不替它决定预算怎么花。
        this.Suspending += (_, e) => ReactorApp.RaiseSuspending(e);
        this.Resuming += (_, _) => ReactorApp.RaiseResuming();
        this.EnteredBackground += (_, e) => ReactorApp.RaiseEnteredBackground(e);
        this.LeavingBackground += (_, e) => ReactorApp.RaiseLeavingBackground(e);

        // 资源引导的时机见本构造函数开头的注释：构造期不能碰 Resources，
        // 只把引导排到 UI 队列；StartPrimaryUi 另有同步兜底。
        // §17 交错 A/B 实测：这段引导落在平台固定的「Application.Start 回调返回 →
        // OnLaunched」准备期里，几乎是免费的；取消队列回调、改在 OnLaunched 内同步
        // 做，平台准备期照旧 ~200ms 空等，引导再原样付一遍，反而慢 10~30ms。
        Windows.System.DispatcherQueue.GetForCurrentThread()?.TryEnqueue(BootstrapWinUi2Resources);
    }

    /// <summary>
    /// The shared unhandled-exception path: logs through <see cref="ReactorApp.AppLogger"/>
    /// and asks <see cref="OnUnhandledException"/>. Also used for render errors routed here
    /// by <see cref="RenderError.Propagate"/>, which WinUI would not surface through
    /// <see cref="Application.UnhandledException"/> on its own.
    /// </summary>
    internal static bool ReportUnhandled(Exception ex) => ReportUnhandled(ex, OnUnhandledException);

    private static bool ReportUnhandled(Exception ex, Func<Exception, bool>? callback)
    {
        ReactorApp.AppLogger?.LogError(ex, "UnhandledException: {ExceptionType}: {ExceptionMessage}", ex.GetType().Name, ex.Message);
        return callback is not null && callback(ex);
    }

    // 只做一次：OnLaunched 在单视图 UWP 里只来一次，但派生类可能自己又调基类构造，
    // 幂等更省心。
    private bool _winUi2Bootstrapped;

    // 启动回调只跑一次：OnLaunched 与 OnActivated（file/protocol 冷启动）走同一条
    // StartPrimaryUi，某些激活形状下两者可能先后到达，重复跑回调会开第二套窗口。
    private bool _startupInvoked;

    /// <summary>
    /// UWP 版的"App.xaml 里那份 <c>&lt;XamlControlsResources/&gt;</c>"：先初始化 WinUI 2 的
    /// XAML 元数据 provider，再把资源字典合并到 <see cref="Application.Resources"/>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 顺序不能反：provider 未初始化时构造 <c>XamlControlsResources</c> 会抛
    /// <c>E_UNEXPECTED</c>（0x8000FFFF）。时机见 <see cref="ReactorApplication"/> 构造函数：
    /// 构造期与 Application.Start 回调内都不能碰 Resources；引导由构造函数排队到 UI 队列，
    /// 实测在 OnLaunched 之前执行，StartPrimaryUi 开头另有同步兜底。
    /// </para>
    /// <para>
    /// 与旧仓 <c>ReactorApplication.BootstrapWinUi2</c> 一致。缺了它的症状：
    /// WinUI 2 控件的默认样式取不到，首次布局抛不带托管堆栈的 COMException，
    /// 进程 0xc000027b 直接退出。
    /// </para>
    /// </remarks>
    /// <summary>
    /// 编译产物路径：布局根有 <c>ReactorAppResources.xbf</c> 时，用一次
    /// <c>Application.LoadComponent</c> 原生物化三套主题字典、20 条角色别名与
    /// 3 个命名样式，取代 C# 引导里的 <c>WinUI2ThemeResources.Install</c> +
    /// <c>SelfContainedNamedStyles.EnsureRegistered</c>。
    /// </summary>
    /// <remarks>
    /// <para><b>XamlControlsResources 故意不在 XBF 里</b>：实测由 XAML 编译器的
    /// <c>Activate_0_XamlControlsResources()</c> new 出来的实例，其 ThemeDictionaries
    /// 不像 C# <c>new XamlControlsResources()</c> + <c>ControlsResourcesVersion=Version2</c>
    /// 那样完整装载；元素级 <c>RequestedTheme</c> 求值 <c>ControlCornerRadius</c>
    /// 会抛 COMException 0x800F1000，首帧 reconcile 直接中断。控件资源这一层
    /// 仍由本方法用 C# 构造（官方模板也要付同样的 ~40ms），XBF 只承载纯数据。</para>
    /// <para>产物由 <c>tools/xbf-host</c> 经 VS XAML 编译器生成，构建期有同源哈希护栏。
    /// 装载在构造函数排队的 DispatcherQueue 回调里做（构造期读 Resources 会
    /// 0x8000FFFF，见 §18）。</para>
    /// <para><b>失败即回落</b>：布局里没这个文件、PRI 没索引、类型表不全，或
    /// 完整性检查没过，都返回 false 让 <see cref="BootstrapWinUi2Resources"/>
    /// 走原来的纯 .NET 兼容路径。装载只作用在一个临时字典上，失败不留残骸。</para>
    /// </remarks>
    private const string CompiledAppResourcesUri = "ms-appx:///ReactorAppResources.xaml";

    private bool TryBootstrapCompiledResources()
    {
        try
        {
            if (!ReactorApp.XamlTypeInfoPrewarmed)
                global::Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider.Initialize();

            var compiled = new global::Windows.UI.Xaml.ResourceDictionary();
            global::Windows.UI.Xaml.Application.LoadComponent(
                compiled,
                new global::System.Uri(CompiledAppResourcesUri),
                global::Windows.UI.Xaml.Controls.Primitives.ComponentResourceLocation.Application);

            // 完整性：少任何一项都宁可回退，不能让 UI 带着半套资源启动。
            // XBF 装载期会即时求值 Style Setter 里的 ThemeResource；若 XBF 不
            // 自含（引用了平台控件资源键），整个 Style 会被静默丢弃，这里要能
            // 具体指出是哪一个，避免又变成"看起来加载成功其实没样式"。
            var themes = compiled.ThemeDictionaries.Count;
            var missing = new global::System.Collections.Generic.List<string>();
            if (themes < 3) missing.Add("themes");
            if (!compiled.TryGetValue("SubtleButtonStyle", out var subtle)
                || subtle is not global::Windows.UI.Xaml.Style) missing.Add("subtle");
            if (!compiled.TryGetValue("TitleBarBackButtonStyle", out var back)
                || back is not global::Windows.UI.Xaml.Style) missing.Add("back");
            if (!compiled.TryGetValue("TitleBarPaneToggleButtonStyle", out var pane)
                || pane is not global::Windows.UI.Xaml.Style) missing.Add("pane");
            if (missing.Count > 0)
                return false;

            var appResources = Resources;
            // App.xaml 根已把 XamlControlsResources 设为 Application.Resources 本身；
            // 消费方也可能在 MergedDictionaries 中提供它。两种情况下都复用现有实例，
            // 只在缺失时按兼容路径创建 Version2，避免重复合并控件默认样式。
            var hasXamlControlsResources =
                appResources is global::Microsoft.UI.Xaml.Controls.XamlControlsResources
                || appResources.MergedDictionaries.Any(static dictionary =>
                    dictionary is global::Microsoft.UI.Xaml.Controls.XamlControlsResources);
            if (!hasXamlControlsResources)
            {
                var controls = new global::Microsoft.UI.Xaml.Controls.XamlControlsResources();
                controls.ControlsResourcesVersion =
                    global::Microsoft.UI.Xaml.Controls.ControlsResourcesVersion.Version2;
                appResources.MergedDictionaries.Add(controls);
            }
            appResources.MergedDictionaries.Add(compiled);

            // 资源树换了内容，丢掉 ThemeRef 的 (键,主题) 解析缓存。
            global::Microsoft.UI.Reactor.Core.ThemeRef.InvalidateResolutionCache();

            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            return false;
        }
    }

    /// <summary>
    /// 平台级根 XAML 物化：把库 `App.xaml` 的 ApplicationDefinition 编译产物（布局里的
    /// `Reactor/App.xbf`，由 `Reactor.pri` 以 ms-appx:///Reactor/App.xaml 索引）装载进
    /// <see cref="Application.Resources"/>。可观察结果与官方 ReactorApplication 构造函数里
    /// `InitializeComponent()` → `LoadComponent` 相近：XBF 反序列化后
    /// `<Application.Resources><XamlControlsResources/></Application.Resources>` 会把
    /// XamlControlsResources 实例**直接设为 Resources 本身**（merged 为空），而不是
    /// 走 C# fallback 在普通 ResourceDictionary 里合并一份。尚未证明两者的初始化
    /// 顺序、资源作用域与生命周期等价。
    /// </summary>
    /// <remarks>
    /// <para><b>时机</b>：构造期与 Application.Start 回调内调 LoadComponent 会抛
    /// 0x8000FFFF（§18.3 实测）；本方法只在构造函数排队的 DispatcherQueue 回调里
    /// 调用（ctor 返回之后、OnLaunched 之前），此时 HRESULT=0 且 Resources 才是
    /// XamlControlsResources。</para>
    /// <para><b>URI</b>：必须是 `ms-appx:///Reactor/App.xaml`（按 x:Class 的库程序集
    /// basename）。`ms-appx://Reactor/Files/Reactor/App.xbf` 与官方 basename
    /// `Reactor/Hosting/ReactorApplication.xaml` 在本仓布局里都实测 0x802B000A。</para>
    /// <para><b>失败即回落</b>：布局缺 XBF、PRI 未索引、类型表不全，或 x:Class 与实例
    /// 不一致，都返回 false 让 <see cref="BootstrapWinUi2Resources"/> 继续走 C# 路径；
    /// 装载只作用在 Application 本身，失败不留半初始化残骸。</para>
    /// </remarks>
    private bool TryLoadRootApplicationXbf()
    {
        const string rootXamlUri = "ms-appx:///Reactor/App.xaml";
        try
        {
            if (!ReactorApp.XamlTypeInfoPrewarmed)
                global::Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider.Initialize();

            global::Windows.UI.Xaml.Application.LoadComponent(
                this,
                new global::System.Uri(rootXamlUri),
                global::Windows.UI.Xaml.Controls.Primitives.ComponentResourceLocation.Application);

            var res = Resources;
            if (res is global::Microsoft.UI.Xaml.Controls.XamlControlsResources)
            {
                global::System.Diagnostics.Debug.WriteLine("[Reactor] Root App.xbf materialized via LoadComponent (Application.Resources=XamlControlsResources, merged=0).");
                return true;
            }
            // LoadComponent 成功但资源形态不对（例如 XBF 与源码不同版）：不信任它，回 C#。
            return false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] Root App.xbf LoadComponent failed ({ex.HResult:X8}): {ex.Message}; falling back to C# bootstrap.");
            return false;
        }
    }

    private void BootstrapWinUi2Resources()
    {
        if (_winUi2Bootstrapped) return;
        _winUi2Bootstrapped = true;

        // 先试平台级根 XBF 物化（官方 InitializeComponent→LoadComponent 语义）。
        // 成功后 Resources 已是 XamlControlsResources；后续主题 XBF 装载会复用它，
        // 不会再合并第二份控件样式（见 TryBootstrapCompiledResources 的 hasXamlControlsResources）。
        TryLoadRootApplicationXbf();

        if (TryBootstrapCompiledResources())
            return;

        if (!ReactorApp.XamlTypeInfoPrewarmed)
            global::Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider.Initialize();

        var appResources = Resources;
        var dictionaries = appResources.MergedDictionaries;
        // 官方 App.xbf 的 <Application.Resources><XamlControlsResources/></Application.Resources>
        // 是把 XamlControlsResources 直接设为 Application.Resources 本身（它继承
        // ResourceDictionary），**不是** MergedDictionaries 里的一项。§18 探针实测：
        // 引导回调里 LoadComponent 成功后 Resources 就是该实例而 MergedDictionaries
        // 为空，只查后者会误判"控件资源缺失"并再叠加一份，造成两套控件样式。
        // 默认路径（程序化引导）Resources 仍是普通 ResourceDictionary，行为不变。
        var hasXamlControlsResources =
            appResources is global::Microsoft.UI.Xaml.Controls.XamlControlsResources;
        if (!hasXamlControlsResources)
        {
            foreach (var dictionary in dictionaries)
            {
                if (dictionary is global::Microsoft.UI.Xaml.Controls.XamlControlsResources)
                {
                    hasXamlControlsResources = true;
                    break;
                }
            }
        }

        if (!hasXamlControlsResources)
        {
            // WinUI 2.6+ 把控件样式拆成 Version1 / Version2 两套；文档对默认值说法
            // 不一致，所以显式钉死到新样式集，不依赖运行时默认。必须在合并进
            // Resources 之前设置：该属性不支持运行时修改。
            //
            // 注意：这并不能修复 MuxControls.ScrollView 在本机 UWP 上的 realize
            // fail-fast（0xc000027b）——那是控件自身的原生问题，由
            // Core/ScrollViewElement.Descriptor.cs 在 UWP 上改挂系统 ScrollViewer 解决。
            var resources = new global::Microsoft.UI.Xaml.Controls.XamlControlsResources();
            resources.ControlsResourcesVersion =
                global::Microsoft.UI.Xaml.Controls.ControlsResourcesVersion.Version2;
            dictionaries.Add(resources);
        }

        // 平台字典的 ThemeDictionaries 在 UWP 上会在加载期把内部 {StaticResource}
        // 按「当时应用主题」求值并固化：加载时是 Light，则 Default 字典里的控件角色
        // 画刷也变成 Light 颜色（反之亦然）。这里不再读平台实例重建，而是合并一份
        // 自包含、每主题字面值的完整字典（三套 ThemeDictionaries，内部无
        // StaticResource），标签键覆盖平台条目；主题切换仍由原生 {ThemeResource}
        // 与元素级 RequestedTheme 完成。
        // 资源引导是同一批启动期查找：Install 的 60 次角色别名查找与
        // EnsureRegistered 的 60 次语义画刷查找共用一份自身条目快照，避免
        // 两处各自把三份 1283~1718 条的主题字典重新枚举一遍。
        var indexCache = new global::Microsoft.UI.Reactor.Core.OwnEntryIndexCache();
        global::Microsoft.UI.Reactor.Compat.WinUI2ThemeResources.Install(Resources, indexCache);

        // 顺序不能反：自包含字典必须先挂上，别名层与 Style 里的 {ThemeResource}
        // 才能在 XamlReader.Load / 首次 mount 时查到键。
        global::Microsoft.UI.Reactor.Compat.SelfContainedNamedStyles.EnsureRegistered(Resources, indexCache);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 对齐官方模板：`if (e.PrelaunchActivated == false) { ... Navigate; Activate; }`。
        // 官方在这一步仍然会建 Frame（为后续真实启动预热），但本框架没有导航栈，
        // 等价的"不产生可见 UI"就是整体跳过：预启动阶段不跑 startup 回调、不建窗口、
        // 也不置 _startupInvoked，等真正的用户启动再次进入 OnLaunched 时走完整路径。
        // 平台语义依据：Windows 文档 "Handle app prelaunch" 要求用该标志跳过
        // 只在用户显式启动时才应执行的代码。
        if (args.PrelaunchActivated) return;

        StartPrimaryUi(ParseLaunchActivation(args));
    }

    // ── 非 Launch 激活 ───────────────────────────────────────────────────
    //
    // UWP 把 file / protocol / share / search / picker / cached-file-updater 全做成
    // Application 的 protected virtual 入口（Windows.UI.Xaml.Application 方法表）。
    // 不覆盖它们，进程会起来但一个窗口都不开 —— 迁移到 UWP 后一直是这个状态。
    // 所有入口收敛到 HandleActivation：已有界面的交回应用（路由/开新视图），
    // 冷启动的走和 OnLaunched 完全相同的建窗路径。
    protected override void OnActivated(IActivatedEventArgs args) => HandleActivation(args);
    protected override void OnFileActivated(FileActivatedEventArgs args) => HandleActivation(args);
    protected override void OnSearchActivated(SearchActivatedEventArgs args) => HandleActivation(args);
    protected override void OnShareTargetActivated(ShareTargetActivatedEventArgs args) => HandleActivation(args);
    protected override void OnFileOpenPickerActivated(FileOpenPickerActivatedEventArgs args) => HandleActivation(args);
    protected override void OnFileSavePickerActivated(FileSavePickerActivatedEventArgs args) => HandleActivation(args);
    protected override void OnCachedFileUpdaterActivated(CachedFileUpdaterActivatedEventArgs args) => HandleActivation(args);

    /// <summary>
    /// Shared entry for every non-Launch activation. Warm activations (a window already
    /// exists) only raise <see cref="ReactorApp.Activated"/> — the payload belongs to the
    /// running UI, and re-running the startup callback would open a duplicate window.
    /// </summary>
    private void HandleActivation(IActivatedEventArgs args)
    {
        var activation = ParseActivatedArgs(args);

        if (ReactorApp.Windows.Count > 0)
        {
            ReactorApp.RaiseActivated(activation);
            return;
        }

        StartPrimaryUi(activation);
    }

    /// <summary>
    /// The one path that brings up the process's first UI: WinUI 2 bootstrap, dispatcher
    /// capture, launch context, then either the explicit startup callback or the legacy
    /// single-window bridge.
    /// </summary>
    private void StartPrimaryUi(Microsoft.UI.Reactor.LaunchActivation activation)
    {
        // devtools 的第一次分发在 Run（即 Main）里，那时 UWP 还看不到应用参数 ——
        // 参数随本次激活才到。在这里补上那一次，位置必须在建窗之前。
        if (ReactorApp.TryDispatchPendingDevtoolsFromActivation(activation.Arguments))
        {
            // 已被 devtools 接管（list / tree 这类一次性动作）。官方宿主此时
            // 直接从 Run 返回、进程随之结束；UWP 里 Application.Start 已经在跑，
            // 对应的收尾就是不再建窗并退出。
            Exit();
            return;
        }

        // 兜底：正常路径下资源引导已由构造函数排入 UI 队列、在 OnLaunched 之前完成；
        // 若某条激活形状没有经过该队列，至少在这里同步补做，保证任何控件创建前资源就绪。
        if (!_winUi2Bootstrapped) BootstrapWinUi2Resources();

        // Capture the UI dispatcher first thing so anything below — including
        // a startup callback that itself opens windows — sees the right
        // process-wide UI thread reference. (spec 036 §4.3 / §6.1)
        // 用 ??= 而不是直接赋值：非 Launch 冷启动也走这条路径，重复进来时不该把
        // 第一条 UI 线程的引用冲掉。
        ReactorApp.UIDispatcher ??= Windows.System.DispatcherQueue.GetForCurrentThread();
        ReactorApp.RegisterUiThread();

        var opts = ReactorApp.Options;
        var ctx = new ReactorAppContext(activation);
        // 首次激活决定进程的"启动上下文"，后续激活不覆盖它（载荷走 Activated 事件）。
        ReactorApp.AppContext ??= ctx;

        // 只跑一次：OnLaunched 与 OnActivated 在某些激活形状下可能先后到达，
        // 重复进 StartPrimaryUi 会开第二套窗口。守卫放在两条路径共用处：
        // Path 1（startup 回调）与 Path 2（legacy 桥）都要防。
        if (_startupInvoked) return;
        _startupInvoked = true;

        // ── Path 1: explicit Run(Action<ReactorAppContext>) startup callback.
        if (opts.Startup is not null)
        {
            // Before the callback, so windows it opens are already governed.
            ReactorApp.TakeOwnershipOfDispatcherLifetime();

            try
            {
                opts.Startup(ctx);
            }
            finally
            {
                // In a finally because ownership has already been taken: if the
                // callback throws and the app's OnUnhandledException marks it
                // handled, nothing else would end a process that never opened a
                // surface. Before ownership, the platform's OnLastWindowClose
                // rescued that case.
                ReactorApp.ExitIfStartupOpenedNoSurface();
            }
            return;
        }

        // ── Path 2: legacy Run<TRoot> / Run(string, Func) bridge — synthesize
        //   a WindowSpec and route through OpenWindowCore so devtools / sample
        //   call sites continue to see one host, one window, with the same
        //   pre-mount Configure callback timing.
        //
        // When neither RootFactory nor RootRenderFunc is set, the
        // ReactorApplication was constructed without going through
        // ReactorApp.Run — the canonical case is the self-test host harness,
        // which constructs the Application directly and owns its own Window
        // creation. Skip the bridge so we don't try to open a window with
        // nothing to mount (which would otherwise cascade into shutdown
        // during OnLaunched). (spec 036 §4.3)
        //
        // Dispatcher ownership is skipped for the same reason it is skipped for
        // a non-ReactorApplication host: this launch shape has no Reactor
        // surfaces and never reaches the zero-surface check above, so Reactor is
        // not the thing deciding when the process ends. Forcing
        // OnExplicitShutdown here would leave such a host pumping forever once
        // its own windows closed.
        if (opts.RootFactory is null && opts.RootRenderFunc is null) return;

        ReactorApp.TakeOwnershipOfDispatcherLifetime();

        var spec = ReactorApp.BuildInitialWindowSpec(opts);

        try
        {
            ReactorApp.OpenWindowCore(spec, opts.RootFactory, opts.RootRenderFunc, opts.Configure, mountSite: opts.RootMountSite);
        }
        finally
        {
            // Same reasoning as the startup path: OpenWindowCore unregisters and
            // disposes the window before rethrowing, so a handled failure here
            // leaves zero surfaces under an owned dispatcher.
            ReactorApp.ExitIfStartupOpenedNoSurface();
        }
    }

    /// <summary>
    /// Maps a non-Launch activation onto Reactor's <see cref="Microsoft.UI.Reactor.LaunchActivation"/>.
    /// Uses the UWP args directly — <c>Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()</c>
    /// carries the same <see cref="IActivatedEventArgs"/> and is only needed inside <c>Main</c>
    /// (before XAML starts), which is the app's own code.
    /// </summary>
    private static Microsoft.UI.Reactor.LaunchActivation ParseActivatedArgs(IActivatedEventArgs args)
    {
        try
        {
            switch (args)
            {
                case IProtocolActivatedEventArgs protocol:
                    return new Microsoft.UI.Reactor.LaunchActivation(
                        LaunchKind.Protocol, protocol.Uri?.ToString(), Array.Empty<string>());

                case IFileActivatedEventArgs file:
                    {
                        var paths = new List<string>();
                        if (file.Files is { } items)
                        {
                            foreach (var item in items)
                            {
                                if (!string.IsNullOrEmpty(item?.Path)) paths.Add(item.Path);
                            }
                        }
                        return new Microsoft.UI.Reactor.LaunchActivation(LaunchKind.File, null, paths);
                    }

                case IToastNotificationActivatedEventArgs toast:
                    return new Microsoft.UI.Reactor.LaunchActivation(
                        LaunchKind.Toast, toast.Argument, Array.Empty<string>());
            }

            // Share / search / picker / cached-file-updater 没有对应的 LaunchKind，
            // 归到 Normal；需要细分的应用读 args.Kind（原始枚举仍可从自己的
            // Application 子类按需取）。
            return Microsoft.UI.Reactor.LaunchActivation.Normal;
        }
        catch (Exception ex)
        {
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] ParseActivatedArgs failed: {ex.GetType().Name}: {ex.Message}");
            return Microsoft.UI.Reactor.LaunchActivation.Normal;
        }
    }


    /// <summary>
    /// Maps the WinUI <see cref="LaunchActivatedEventArgs"/> + the richer
    /// <c>Microsoft.Windows.AppLifecycle.AppInstance.GetActivatedEventArgs</c>
    /// onto Reactor's <see cref="Microsoft.UI.Reactor.LaunchActivation"/>
    /// shape. Best-effort — every WinRT failure logs to <c>Debug.WriteLine</c>
    /// and falls back to <see cref="Microsoft.UI.Reactor.LaunchActivation.Normal"/>
    /// so a malformed activation never breaks startup. (spec 036 §11.6)
    /// </summary>
    private static Microsoft.UI.Reactor.LaunchActivation ParseLaunchActivation(LaunchActivatedEventArgs args)
    {
        // SECURITY (spec 036 §0.5): never log Arguments / Files at default
        // verbosity — they may carry user paths or untrusted shell strings.
        // Trace-only logging happens in the Reactor.AppLogger sink controlled
        // by the host app, not here.

        try
        {
            // 非 Launch 激活（file / protocol / toast / share …）不从这里进来：
            // 它们走 ReactorApplication.OnActivated 等覆盖方法（见 ParseActivatedArgs），
            // 由 Windows.UI.Xaml.Application 的虚方法直接投递 IActivatedEventArgs。
            // 这里只处理 Launch 形状：LaunchActivatedEventArgs.Arguments，兜底读命令行。

            // Default: a Launch-kind activation. WinUI's Windows.UI.Xaml
            // LaunchActivatedEventArgs exposes the argument string directly.
            string? launchArgs = null;
            try { launchArgs = args?.Arguments; } catch { }
            if (string.IsNullOrEmpty(launchArgs))
                launchArgs = TryReadCommandLineArguments();

            // Heuristic: a non-empty argument string from a regular Launch
            // arrives here only when the user activated a jump-list entry,
            // a tray "Open" command, or a thumbnail-toolbar button — all
            // re-launch the process with the same exe and the entry's args.
            // We can't tell those three apart from the WinUI surface alone,
            // so we tag them all as JumpList. Apps that need finer detail
            // can inspect the argument shape themselves.
            var kind = string.IsNullOrEmpty(launchArgs) ? LaunchKind.Normal : LaunchKind.JumpList;
            return new Microsoft.UI.Reactor.LaunchActivation(kind, launchArgs, Array.Empty<string>());
        }
        catch (Exception ex)
        {
            global::System.Diagnostics.Debug.WriteLine($"[Reactor] ParseLaunchActivation failed: {ex.GetType().Name}: {ex.Message}");
            return Microsoft.UI.Reactor.LaunchActivation.Normal;
        }
    }

    private static string? TryReadCommandLineArguments()
    {
        try
        {
            var cli = Environment.GetCommandLineArgs();
            if (cli.Length <= 1) return null;

            // 跳过 OLE/DCOM 激活开关。打包应用由 IApplicationActivationManager 拉起时，
            // 命令行里带的是 `-ServerName:<AppX 标识>`（以及 `-Embedding`、`-Processid:` 等），
            // 它们是激活器与 COM 服务器之间的协议，不是应用参数。实测（2026-11-03，
            // UwpLifecycleProbe）：不过滤的话，一次普通点开会被判成 JumpList，参数是
            // `-ServerName:App.AppX…mca`。
            var kept = new List<string>(cli.Length - 1);
            for (int i = 1; i < cli.Length; i++)
            {
                var a = cli[i];
                if (string.IsNullOrEmpty(a)) continue;
                if (a.StartsWith("-ServerName:", StringComparison.OrdinalIgnoreCase)) continue;
                if (a.StartsWith("-Processid:", StringComparison.OrdinalIgnoreCase)) continue;
                if (a.Equals("-Embedding", StringComparison.OrdinalIgnoreCase)) continue;
                kept.Add(a);
            }
            if (kept.Count == 0) return null;

            // The convention is a single deep-link URI per launch.
            return kept.Count == 1 ? kept[0] : string.Join(' ', kept);
        }
        catch { return null; }
    }

    // IXamlMetadataProvider — delegate to the library's generated provider (which already
    // chains to XamlControlsXamlMetaDataProvider internally) and fall back to the core
    // provider for any schema-only types the generated one doesn't carry. Returning null
    // here is the WinUI convention for "unknown type" even though the WinRT interface
    // types it as non-nullable.
    public virtual IXamlType GetXamlType(Type type)
    {
        var t = ReactorProvider.GetXamlType(type);
        if (t is not null) return t;
        t = HostAppProvider.GetXamlType(type);
        if (t is not null) return t;
        foreach (var p in ReactorApp.RegisteredControlAssemblyProviders)
        {
            t = p.GetXamlType(type);
            if (t is not null) return t;
        }
        return CoreProvider.GetXamlType(type)!;
    }

    public virtual IXamlType GetXamlType(string fullName)
    {
        var t = ReactorProvider.GetXamlType(fullName);
        if (t is not null) return t;
        t = HostAppProvider.GetXamlType(fullName);
        if (t is not null) return t;
        foreach (var p in ReactorApp.RegisteredControlAssemblyProviders)
        {
            t = p.GetXamlType(fullName);
            if (t is not null) return t;
        }
        return CoreProvider.GetXamlType(fullName)!;
    }

    public virtual XmlnsDefinition[] GetXmlnsDefinitions()
    {
        // UWP/WinUI2 的 XamlControlsXamlMetaDataProvider.GetXmlnsDefinitions() 实测返回
        // null（官方 WinUI3 生成的 provider 返回数组），直接透传会让调用方在 .Length 上
        // NullReference；IXamlMetadataProvider 契约要求返回数组，这里按空数组归一化。
        var reactor = ReactorProvider.GetXmlnsDefinitions() ?? [];
        var host = HostAppProvider.GetXmlnsDefinitions() ?? [];
        var registered = ReactorApp.RegisteredControlAssemblyProviders;
        var registeredCount = 0;
        var registeredDefs = new XmlnsDefinition[registered.Length][];
        for (var i = 0; i < registered.Length; i++)
        {
            registeredDefs[i] = registered[i].GetXmlnsDefinitions() ?? [];
            registeredCount += registeredDefs[i].Length;
        }
        if (host.Length == 0 && registeredCount == 0) return reactor;
        var combined = new XmlnsDefinition[reactor.Length + host.Length + registeredCount];
        var offset = 0;
        global::System.Array.Copy(reactor, 0, combined, offset, reactor.Length); offset += reactor.Length;
        global::System.Array.Copy(host, 0, combined, offset, host.Length); offset += host.Length;
        for (var i = 0; i < registeredDefs.Length; i++)
        {
            global::System.Array.Copy(registeredDefs[i], 0, combined, offset, registeredDefs[i].Length);
            offset += registeredDefs[i].Length;
        }
        return combined;
    }
}
