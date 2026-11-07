using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Reactor;

namespace WinUIGalleryReactor;

/// <summary>
/// Turns OS activations into gallery navigation.
/// </summary>
/// <remarks>
/// <para><b>UWP 移植说明。</b>官方版本靠 WinAppSDK 的 <c>AppInstance</c> 做两件事：
/// 冷启动时从激活载荷里取 URI（<c>GetActivatedEventArgs</c>），暖启动时把第二次
/// 启动的激活转发给已在跑的实例（<c>RedirectActivationToAsync</c>）并退出自己
/// 那个进程。</para>
///
/// <para>UWP 没有这套 API，但也不需要——激活由平台直接投递到
/// <c>Application.OnActivated</c>，而迁移后的框架已经接住了它：</para>
/// <list type="bullet">
/// <item><b>冷启动</b>：<c>ReactorApplication.OnActivated</c> →
/// <c>ParseActivatedArgs</c> → 协议 URI 落到
/// <see cref="ReactorApp.AppContext"/>.LaunchActivation（<c>LaunchKind.Protocol</c>）。
/// 画廊在首次渲染时读 <see cref="InitialRoute"/>，那时 AppContext 已就绪。</item>
/// <item><b>暖启动</b>：框架在已有窗口时把激活载荷通过
/// <see cref="ReactorApp.Activated"/> 事件抛出来，本类订阅它并转成
/// <see cref="RouteActivated"/>。</item>
/// </list>
///
/// <para>官方版本里"第二次启动时转发给已运行实例、然后自己退出"这套单实例
/// 逻辑在 UWP 下不存在，也不需要：协议激活由系统投递给已注册的实例，UWP 的
/// <c>Windows.Universal</c> 设备族本身没有多实例。</para>
///
/// <para>对外 API 与官方版本保持一致，<c>Program.cs</c> 与
/// <c>GalleryShell.cs</c> 无需改动。</para>
/// </remarks>
public static class GalleryActivation
{
    /// <summary>Guards <see cref="_initialRoute"/> and <see cref="_pendingRoute"/>.</summary>
    static readonly Lock Gate = new();

    static GalleryRoute? _initialRoute;
    static GalleryRoute? _pendingRoute;

    /// <summary>
    /// Subscribe to the framework's re-activation event — the UWP equivalent of the
    /// official version's <c>AppInstance.Activated</c> forwarding.
    /// </summary>
    /// <remarks>
    /// A static constructor, so the subscription is in place before the first
    /// activation can arrive: <c>Program.cs</c> touches this type before
    /// <c>ReactorApp.Run</c> starts the message loop, and a protocol activation
    /// raised during startup must not be lost.
    /// </remarks>
    static GalleryActivation() => ReactorApp.Activated += OnFrameworkActivated;

    /// <summary>
    /// The route this process was launched with, or <c>null</c> for a plain launch.
    /// </summary>
    /// <remarks>
    /// <para>Resolved lazily on first read rather than captured at startup: the
    /// protocol URI only becomes available once the framework has processed the
    /// activation (<see cref="ReactorApp.AppContext"/>), which happens after
    /// <c>Program.cs</c> has already called
    /// <see cref="TryRedirectToRunningInstance"/>. The shell reads this during its
    /// first render — after the window exists, so after the activation was
    /// processed.</para>
    /// <para>Written once and then left alone: later activations go through the
    /// <see cref="RouteActivated"/> subscription, not through here.</para>
    /// </remarks>
    public static GalleryRoute? InitialRoute
    {
        get
        {
            lock (Gate)
            {
                _initialRoute ??= ResolveFromFrameworkActivation();
                return _initialRoute;
            }
        }
    }

    /// <summary>
    /// Raised on the UI thread when a link arrives while the gallery is already
    /// running.
    /// </summary>
    public static event Action<GalleryRoute>? RouteActivated;

    /// <summary>
    /// Take a route that arrived before anything could handle it — because the UI thread
    /// didn't exist yet, or because the shell hadn't finished subscribing.
    /// </summary>
    /// <remarks>
    /// The shell calls this immediately after subscribing to
    /// <see cref="RouteActivated"/>. Without the hand-off, a link that lands in the gap
    /// between process start and first render is simply dropped: the shell only reads
    /// <see cref="InitialRoute"/> once, on its first render, so a later write there
    /// would never be seen.
    /// </remarks>
    public static bool TryTakePendingRoute([NotNullWhen(true)] out GalleryRoute? route)
    {
        lock (Gate)
        {
            route = _pendingRoute;
            _pendingRoute = null;
        }
        return route is not null;
    }

    /// <summary>
    /// Claim the single-instance key, or hand our activation to whoever already holds
    /// it.
    /// </summary>
    /// <returns>
    /// <c>true</c> when this process redirected and should exit immediately without
    /// starting WinUI; <c>false</c> when this process is the primary instance and
    /// should carry on booting.
    /// </returns>
    /// <remarks>
    /// <b>UWP 移植：恒为 <c>false</c>。</b>官方版本靠 WinAppSDK 的
    /// <c>AppInstance.FindOrRegisterForKey</c> + <c>RedirectActivationToAsync</c>
    /// 实现单实例转发，UWP 没有这套 API。也不需要：协议激活由系统直接投递给
    /// 已注册的实例（框架的 <see cref="ReactorApp.Activated"/>），不存在"第二个
    /// 进程抢激活然后自己退出"的场景。
    /// </remarks>
    public static bool TryRedirectToRunningInstance()
    {
        return false;
    }

    /// <summary>
    /// Resolve the cold-start route from the framework's activation payload.
    /// </summary>
    /// <remarks>
    /// Only protocol activations carry a link. A plain launch has no payload, and a
    /// file / toast activation is not something the gallery routes on — both return
    /// <c>null</c>, which the shell treats as "start on the home page".
    /// </remarks>
    static GalleryRoute? ResolveFromFrameworkActivation()
    {
        var activation = ReactorApp.AppContext?.LaunchActivation;
        if (activation is null) return null;
        if (activation.Kind != LaunchKind.Protocol) return null;

        return GalleryActivationRouting.Resolve(activation.Arguments, null, null);
    }

    /// <summary>
    /// Handles an activation that arrived while the gallery was already running.
    /// </summary>
    /// <remarks>
    /// The framework raises <see cref="ReactorApp.Activated"/> on the UI thread, but
    /// the navigation and the window activation are still marshalled explicitly: the
    /// event's thread is an implementation detail of the platform callback, and the
    /// shell's state setters expect the UI thread.
    /// </remarks>
    static void OnFrameworkActivated(object? sender, LaunchActivation activation)
    {
        // No command-line fallback here: this process's argv belongs to the *original*
        // launch, so falling back to it would re-navigate to wherever the gallery was
        // first opened instead of honouring (or ignoring) the incoming activation.
        //
        // A null route means the activation carried no link at all. That must bring the
        // window forward and nothing else; substituting HomeRoute here would throw away
        // whatever page the user was actually reading.
        var route = activation.Kind == LaunchKind.Protocol
            ? GalleryActivationRouting.Resolve(activation.Arguments, null, null)
            : null;

        var dispatcher = ReactorApp.UIDispatcher;
        if (dispatcher is null)
        {
            // The UI thread doesn't exist yet — this activation raced startup. Park the
            // route for the shell to drain once it has subscribed.
            if (route is not null) Park(route);
            return;
        }

        if (!dispatcher.TryEnqueue(() =>
        {
            // Bring the existing window forward first: a link that navigates a window
            // the user can't see is worse than not handling it at all. This is also the
            // whole job for a plain re-launch.
            try { ReactorApp.PrimaryWindow?.Activate(); }
            catch (Exception ex)
            {
                global::System.Diagnostics.Debug.WriteLine(
                    $"[Gallery] window activation failed: {ex.GetType().Name}: {ex.Message}");
            }

            if (route is null) return;

            var handler = RouteActivated;
            if (handler is null)
            {
                // Mounted between the null check and here, or not mounted at all.
                Park(route);
                return;
            }

            handler(route);
        }) && route is not null)
        {
            // The dispatcher refused the work item (shutting down). Park rather than
            // silently drop, in case another window is still coming up.
            Park(route);
        }
    }

    /// <summary>
    /// Hold a route that could not be delivered yet. Last one wins: if two links arrive
    /// before the shell is listening, the user's most recent intent is the right one.
    /// </summary>
    static void Park(GalleryRoute route)
    {
        lock (Gate) _pendingRoute = route;
    }
}
