using System;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Navigation;

namespace Reactor.Core.Tests;

/// <summary>
/// 导航生命周期 hook 的语义回归（移植自官方 RenderContext.UseNavigationLifecycle，
/// 纯逻辑、不需要 UI 线程）。协调器侧的调用时序（谁先谁后、Cancel 如何回滚）
/// 由 UwpApp 自检页覆盖——这里只锁 hook 层本身的契约。
/// </summary>
internal static class NavigationLifecycleHookTests
{
    public static void Run()
    {
        Program.Section("UseNavigationLifecycle — 注册与读取");

        var ctx = new RenderContext();

        ctx.BeginRender();
        ctx.UseNavigationLifecycle(
            onNavigatedTo: _ => { },
            onNavigatedFrom: _ => { });
        ctx.EndRender();

        var hook = ctx.GetNavigationLifecycleHook();
        Program.Expect("注册过就能取到", true, hook is not null);

        // 再渲染一轮：EndRender 的数量校验不抛 = 槽位是复用的（若每轮追加，
        // 第二次 EndRender 会抛 HookOrderException）；且取到的是同一个实例。
        ctx.BeginRender();
        ctx.UseNavigationLifecycle(
            onNavigatedTo: _ => { },
            onNavigatedFrom: _ => { });
        ctx.EndRender();
        Program.Expect("重复渲染复用同一槽位", true, ReferenceEquals(hook, ctx.GetNavigationLifecycleHook()));

        // 没注册的组件取不到
        var plain = new RenderContext();
        plain.BeginRender();
        plain.UseState(0);
        plain.EndRender();
        Program.Expect("没注册的组件取到 null", true, plain.GetNavigationLifecycleHook() is null);

        Program.Section("UseNavigationLifecycle — 回调每渲染刷新");

        var refresh = new RenderContext();
        var seen = 0;

        refresh.BeginRender();
        refresh.UseNavigationLifecycle(onNavigatedTo: _ => seen = 1);
        refresh.EndRender();

        refresh.BeginRender();
        refresh.UseNavigationLifecycle(onNavigatedTo: _ => seen = 2);
        refresh.EndRender();

        var refreshed = refresh.GetNavigationLifecycleHook()!;
        refreshed.OnNavigatedTo!.Invoke(new NavigatedToContext("b", "a", NavigationMode.Push));
        Program.Expect("最新闭包当帧即生效", 2, seen);

        Program.Section("UseNavigationLifecycle — 四个回调各自归位");

        var quad = new RenderContext();
        quad.BeginRender();
        quad.UseNavigationLifecycle(
            onNavigatingTo: _ => { },
            onNavigatedTo: _ => { },
            onNavigatingFrom: _ => { },
            onNavigatedFrom: _ => { });
        quad.EndRender();

        var quadHook = quad.GetNavigationLifecycleHook()!;
        Program.Expect("onNavigatingTo 就位", true, quadHook.OnNavigatingTo is not null);
        Program.Expect("onNavigatedTo 就位", true, quadHook.OnNavigatedTo is not null);
        Program.Expect("onNavigatingFrom 就位", true, quadHook.OnNavigatingFrom is not null);
        Program.Expect("onNavigatedFrom 就位", true, quadHook.OnNavigatedFrom is not null);

        // 只传一部分：没传的保持 null（协调器按 null 跳过，不是抛）
        var partial = new RenderContext();
        partial.BeginRender();
        partial.UseNavigationLifecycle(onNavigatingFrom: _ => { });
        partial.EndRender();
        var partialHook = partial.GetNavigationLifecycleHook()!;
        Program.Expect("没传的回调保持 null", true,
            partialHook.OnNavigatingTo is null && partialHook.OnNavigatedTo is null
            && partialHook.OnNavigatedFrom is null && partialHook.OnNavigatingFrom is not null);

        Program.Section("UseNavigationLifecycle — hook 顺序契约");

        var order = new RenderContext();
        order.BeginRender();
        order.UseState(0);
        order.UseNavigationLifecycle();
        order.EndRender();

        Program.Throws<HookOrderException>("同位置换了 hook 类型抛 HookOrderException", () =>
        {
            order.BeginRender();
            order.UseState(0);
            order.UseState(1); // 第二个槽期望 NavigationLifecycleHookState
            order.EndRender();
        });

        var countOrder = new RenderContext();
        countOrder.BeginRender();
        countOrder.UseNavigationLifecycle();
        countOrder.EndRender();

        Program.Throws<HookOrderException>("hook 数量减少抛 HookOrderException", () =>
        {
            countOrder.BeginRender();
            countOrder.EndRender();
        });

        Program.Section("导航上下文 — Cancel 语义（协调器回滚的判据）");

        var toCtx = new NavigatingToContext("detail", "home", NavigationMode.Push);
        Program.Expect("NavigatingToContext 初值未取消", false, toCtx.IsCancelled);
        Program.Expect("NavigatingToContext.Route", "detail", toCtx.Route);
        Program.Expect("NavigatingToContext.PreviousRoute", "home", toCtx.PreviousRoute);
        Program.Expect("NavigatingToContext.Mode", NavigationMode.Push, toCtx.Mode);
        toCtx.Cancel();
        Program.Expect("Cancel 之后 IsCancelled", true, toCtx.IsCancelled);

        var fromCtx = new NavigatingFromContext("home", "detail", NavigationMode.Push);
        Program.Expect("NavigatingFromContext 初值未取消", false, fromCtx.IsCancelled);
        Program.Expect("NavigatingFromContext.Route（离开的路由）", "home", fromCtx.Route);
        Program.Expect("NavigatingFromContext.TargetRoute（去往的路由）", "detail", fromCtx.TargetRoute);
        fromCtx.Cancel();
        Program.Expect("Cancel 之后 IsCancelled", true, fromCtx.IsCancelled);

        var navigatedTo = new NavigatedToContext("detail", "home", NavigationMode.Push);
        Program.Expect("NavigatedToContext.Route", "detail", navigatedTo.Route);
        Program.Expect("NavigatedToContext.PreviousRoute", "home", navigatedTo.PreviousRoute);

        var navigatedFrom = new NavigatedFromContext("home", "detail", NavigationMode.Push);
        Program.Expect("NavigatedFromContext.Route（离开的路由）", "home", navigatedFrom.Route);
        Program.Expect("NavigatedFromContext.TargetRoute（去往的路由）", "detail", navigatedFrom.TargetRoute);
    }
}
