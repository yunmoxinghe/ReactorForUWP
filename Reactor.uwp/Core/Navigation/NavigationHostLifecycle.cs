// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Core/V1Protocol/NavigationHostLifecycle.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 本文件**不是逐行移植**，是**按官方同名类的语义重写**：同名、同职责、结构不同。
// 别把它当 A6 那一批读——用 `bash tools/migration/port_diff.sh Core/Navigation/NavigationHostLifecycle.cs --show`
// 实测：归一化后官方 280 行、我们 334 行，38 个差异块里官方独有 89 行、我们独有 142 行，
// 能逐行对上的只有 191 行。所以"移植自 Microsoft / MIT"这句在这里的含义是
// **衍生自官方源码（MIT）**，不是"码面等于官方"。互迁移时这一族要靠下面的语义清单，不要靠码面。
//
// 为什么必须重写（一句话）：官方这个类是 V1 引擎的一部分，宿主的 per-instance 状态
// 由引擎传进来的 requestRerender 与 Mount 返回值驱动；本框架的 handler 侧 Mount 是 void、
// 重渲染入口要自己合成、递归卸载要"控件+元素"配对。这三条一改，两个函数的骨架就都变了。
// 每处改动都在原地写了注释说明为什么必须改/为什么这么选。
//
// 语义清单（相对官方的全部差异，共 8 处；这 8 条就是这一族的对齐规格）：
//  1) 命名空间落在 Microsoft.UI.Reactor.Navigation（与本框架其余导航件一起）；
//     官方在 Core.V1Protocol，因为它的 Mount/Update 是 V1 引擎的一部分。
//  2) WinUI.Grid -> Windows.UI.Xaml.Controls.Grid（UWP/WinUI 2 的基础 XAML 类型位置）。
//  3) reconciler.Mount(el, requestRerender) -> reconciler.MountChild(el)；
//     reconciler.UpdateChild(...) -> reconciler.UpdateChildControl(...)；
//     reconciler.UnmountChild(ctrl) -> reconciler.UnmountChildControl(ctrl, element)。
//     本框架的 Build/Patch 自己管组件重渲染接线；卸载必须带元素才能递归
//     （见 Reconciler.UnmountTree），官方靠"元素标签打在控件上"所以不用传。
//  4) ElementPool.MarkCompositorTainted -> CompositorTaint.Mark（本框架不池化，只保留标记）。
//  5) NoteBoundaryMountRegistration 未移植：本框架没有错误边界（boundary）概念，
//     没有对应的挂载日志要记。官方那是 issue #1291 的边界回滚用的。
//  6) requestRerender 的获取方式：官方由引擎把宿主级 requestRerender 传进 Mount；
//     本框架 handler 的 Mount 签名没有这个参数，改为在挂载时合成——
//     "拥有本宿主的组件的重渲染入口 + 宿主整树重渲染"。
//     两者都走各自的批处理器，同源时自动合并成一次渲染。
//     语义与官方等价：路由变更后界面一定会重新 diff 到 NavigationHost。
//  7) Update 的"丢失跟踪"分支：官方返回一个换掉的新控件（引擎负责替换）；
//     本框架 handler 的 Update 是 void、换不了控件，改为就地重建节点与子内容。
//     该分支在两边都是不可达的防御性代码（官方注释原话：unreachable under
//     normal V1 operation）。
//  8) 缓存淘汰回调拿到整个 CachedPage（官方只给 UIElement），因为第 3 条：
//     递归卸载需要元素。NavigationCache 里的对应改动有单独注释。
// ============================================================

using System;
using Microsoft.UI.Reactor.Core;
using Reactor.Uwp.Internal;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Hosting;

namespace Microsoft.UI.Reactor.Navigation;

/// <summary>
/// V1 owned 的 NavigationHost 挂载/更新逻辑（官方同名类的移植）。
/// <para>
/// NavigationHost 是"控件侧挂载"的：返回给引擎的是一个宿主 Grid，真正的页面内容
/// （由 routeMap 解出）住在 Grid 的 Children 里，路由变化时换页。per-instance 的
/// 路由 / 缓存 / 过渡状态记在协调器的 <c>_navigationHostNodes</c> 表里，
/// 与 <c>Reconciler.CleanupNavigationHostNode</c>（handler 的 Unmount 调它）共享。
/// </para>
/// <para>
/// 生命周期 hook 的遍历器（<c>InvokeNavigatingFrom</c> / <c>InvokeNavigatingTo</c> /
/// <c>CollectLifecycleHooks</c> / <c>InvokePostNavigationLifecycle</c>）在官方里
/// 留在 Reconciler 上（要读 <c>_componentNodes</c>），本框架同样把它们放在
/// Reconciler 上，这里回调进去——与官方结构一致。
/// </para>
/// </summary>
internal static class NavigationHostLifecycle
{
    public static Grid Mount(Reconciler reconciler, NavigationHostElement element)
    {
        var grid = new Grid();
        MountIntoGrid(reconciler, grid, element, ComposeRerender(reconciler));
        return grid;
    }

    public static void Update(
        Reconciler reconciler,
        NavigationHostElement oldElement, NavigationHostElement newElement,
        Grid grid)
    {
        if (!reconciler._navigationHostNodes.TryGetValue(grid, out var node))
        {
            // 丢失跟踪——就地重建（见文件头适配清单第 7 条）。
            // 清掉可能残留的子控件再按首次挂载走一遍完整接线。
            grid.Children.Clear();
            MountIntoGrid(reconciler, grid, newElement, ComposeRerender(reconciler));
            return;
        }

        var handle = (INavigationHandle)newElement.NavigationHandle;
        var currentRoute = handle.CurrentRoute;

        // RouteMap 的委托引用可能变（父组件每次渲染都新建 lambda 时就会），照官方刷新。
        node.RouteMap = newElement.RouteMap;

        // 换了句柄（接了另一套栈）：重新订阅 + 重新接生命周期守卫。
        if (!ReferenceEquals(node.Handle, handle))
        {
            if (node.RouteChangedHandler is not null)
            {
                node.Handle.RouteChanged -= node.RouteChangedHandler;
            }

            node.Handle.Detach();

            node.Handle = handle;
            WireRouteChanged(reconciler, node, handle);
        }

        // 每次 update 重新解析重渲染入口（宿主可能被挪到另一个组件子树里）。
        node.RequestRerender = ComposeRerender(reconciler);

        if (Equals(currentRoute, node.LastRenderedRoute) && node.CurrentChildElement is not null)
        {
            // 路由没变——就地 reconcile 现有子元素。
            var newChildElement = node.RouteMap(currentRoute);
            var replacement = node.CurrentChildControl is not null
                ? reconciler.UpdateChildControl(node.CurrentChildElement, newChildElement, node.CurrentChildControl)
                : reconciler.MountChild(newChildElement);

            if (replacement is not null && node.CurrentChildControl is not null)
            {
                // 子控件类型变了——在 Grid 里换掉。
                var idx = grid.Children.IndexOf(node.CurrentChildControl);
                if (idx >= 0)
                {
                    grid.Children[idx] = replacement;
                }
                else
                {
                    grid.Children.Add(replacement);
                }

                reconciler.UnmountChildControl(node.CurrentChildControl, node.CurrentChildElement);
                node.CurrentChildControl = replacement;
            }
            else if (replacement is not null)
            {
                grid.Children.Add(replacement);
                node.CurrentChildControl = replacement;
            }

            node.CurrentChildElement = newChildElement;
        }
        else
        {
            // 路由变了——从旧页过渡到新页。官方注释里的生命周期顺序：
            //   1. onNavigatingFrom（栈变更前已由 LifecycleGuard 完成）
            //   2-3. 栈变更（已完成）
            //   4-5. 解出 + 挂载新元素（或从缓存恢复）
            //   6. 播过渡动画
            //   7. onNavigatedTo（新页）
            //   8. onNavigatedFrom（旧页）
            //   9. 卸载或缓存旧元素

            var oldChildControl = node.CurrentChildControl;
            var oldChildElement = node.CurrentChildElement;
            var previousRoute = node.LastRenderedRoute;
            var pendingMode = node.PendingNavigationMode;
            var pendingPreviousRoute = node.PendingPreviousRoute;
            node.PendingNavigationMode = null;
            node.PendingPreviousRoute = null;

            // 旧页的 hook 在摘/卸载之前收集（官方原注）。
            var oldHooks = pendingMode is not null
                ? reconciler.CollectLifecycleHooks(oldChildControl)
                : null;

            // 过渡优先级：单次导航的覆盖 > 宿主默认（官方原序）。
            var transitionOverride = handle.PendingTransitionOverride;
            handle.PendingTransitionOverride = null;
            var transition = transitionOverride ?? node.HostTransition;
            var mode = pendingMode ?? NavigationMode.Push;

            // 新子控件：先查缓存，未命中才现挂。
            UIElement? newChildControl;
            Element? newChildElement;

            var wasCacheHit = false;
            if (node.Cache is not null && node.Cache.TryGet(currentRoute, out var cached))
            {
                // 缓存命中——恢复挂载着的控件。
                newChildControl = cached.MountedControl;
                newChildElement = cached.LastElement;
                node.Cache.Remove(currentRoute);
                wasCacheHit = true;
            }
            else
            {
                // 缓存未命中——现挂。
                newChildElement = node.RouteMap(currentRoute);
                newChildControl = reconciler.MountChild(newChildElement);
            }

            // 目的地侧守卫：在新页上调用 onNavigatingTo，被取消则回退到旧页。
            if (!reconciler.InvokeNavigatingTo(newChildControl, currentRoute, pendingPreviousRoute, mode))
            {
                if (!wasCacheHit && newChildControl is not null)
                {
                    reconciler.UnmountChildControl(newChildControl, newChildElement);
                }

                return;
            }

            // 立即更新节点状态。
            node.CurrentChildElement = newChildElement;
            node.CurrentChildControl = newChildControl;
            node.LastRenderedRoute = currentRoute;

            // 旧页的收尾（缓存或卸载）。
            void FinalizeOldPage(UIElement? oldCtrl, Element? oldElem, object? oldRoute)
            {
                if (oldCtrl is null)
                {
                    return;
                }

                grid.Children.Remove(oldCtrl);

                if (node.Cache is not null && node.CacheMode != NavigationCacheMode.Disabled
                    && oldRoute is not null)
                {
                    // 存进缓存而不是卸载。
                    node.Cache.Add(oldRoute, new CachedPage
                    {
                        MountedControl = oldCtrl,
                        LastElement = oldElem,
                        LastAccessed = DateTime.UtcNow,
                        CacheMode = node.CacheMode,
                    });
                }
                else
                {
                    reconciler.UnmountChildControl(oldCtrl, oldElem);
                }
            }

            // 是否播动画过渡。
            var useAnimation = transition is not SuppressTransition
                && oldChildControl is not null
                && newChildControl is not null;

            if (useAnimation)
            {
                // 新内容以 Opacity 0 挂在旧内容旁边。
                var inVisual = ElementCompositionPreview.GetElementVisual(newChildControl!);
                CompositorTaint.Mark(newChildControl!);
                inVisual.Opacity = 0;
                grid.Children.Add(newChildControl!);
                node.TransitionInProgress = true;

                // 为完成回调留住引用。
                var capturedOldControl = oldChildControl;
                var capturedOldElement = oldChildElement;
                var capturedOldRoute = previousRoute;
                var capturedNewControl = newChildControl!;
                var capturedMode = mode;
                var capturedCurrentRoute = currentRoute;
                var capturedPreviousRoute = pendingPreviousRoute;
                var capturedOldHooks = oldHooks;

                TransitionEngine.RunTransition(
                    capturedOldControl!, capturedNewControl, transition, capturedMode,
                    onComplete: () =>
                    {
                        node.TransitionInProgress = false;
                        FinalizeOldPage(capturedOldControl, capturedOldElement, capturedOldRoute);

                        reconciler.InvokePostNavigationLifecycle(
                            capturedNewControl, capturedOldHooks,
                            capturedCurrentRoute, capturedPreviousRoute, capturedMode);
                    });
            }
            else
            {
                // 即时切换。两边都在时仍然走一遍 RunTransition（官方原注）：
                // 那一步会认领过渡所有权戳并把两个视觉体归位；跳过它会让一次
                // suppress 导航与在途的前任重叠，而前任的完成回调稍后会把
                // 本次已经翻过去的页面复位。
                if (oldChildControl is not null && newChildControl is not null)
                {
                    grid.Children.Add(newChildControl);

                    var capturedOldControl = oldChildControl;
                    var capturedOldElement = oldChildElement;
                    var capturedOldRoute = previousRoute;
                    var capturedNewControl = newChildControl;
                    var capturedOldHooks = oldHooks;
                    var capturedMode = mode;
                    var capturedCurrentRoute = currentRoute;
                    var capturedPreviousRoute = pendingPreviousRoute;

                    TransitionEngine.RunTransition(
                        capturedOldControl, capturedNewControl, transition, capturedMode,
                        onComplete: () =>
                        {
                            FinalizeOldPage(capturedOldControl, capturedOldElement, capturedOldRoute);

                            reconciler.InvokePostNavigationLifecycle(
                                capturedNewControl, capturedOldHooks,
                                capturedCurrentRoute, capturedPreviousRoute, capturedMode);
                        });
                }
                else
                {
                    // 有一侧不存在——没有配对可以交给过渡引擎。
                    FinalizeOldPage(oldChildControl, oldChildElement, previousRoute);

                    if (newChildControl is not null)
                    {
                        grid.Children.Add(newChildControl);
                    }

                    reconciler.InvokePostNavigationLifecycle(
                        newChildControl, oldHooks,
                        currentRoute, pendingPreviousRoute, mode);
                }
            }
        }

        // 宿主属性变了就更新（官方尾部原序）。
        node.HostTransition = newElement.Transition;
        if (node.CacheMode != newElement.CacheMode)
        {
            node.CacheMode = newElement.CacheMode;
            if (newElement.CacheMode == NavigationCacheMode.Disabled && node.Cache is not null)
            {
                node.Cache.Clear();
                node.Cache = null;
            }
            else if (newElement.CacheMode != NavigationCacheMode.Disabled && node.Cache is null)
            {
                node.Cache = new NavigationCache(newElement.CacheSize,
                    page => reconciler.UnmountChildControl(page.MountedControl, page.LastElement));
            }
        }

        if (node.Cache is not null)
        {
            node.Cache.MaxSize = newElement.CacheSize;
        }
    }

    // ── 内部实现 ────────────────────────────────────────────

    /// <summary>首次挂载（含丢失跟踪后的重建）的完整接线，官方全在 Mount 里。</summary>
    private static void MountIntoGrid(
        Reconciler reconciler, Grid grid, NavigationHostElement element, Action requestRerender)
    {
        var handle = (INavigationHandle)element.NavigationHandle;
        var routeMap = element.RouteMap;
        var currentRoute = handle.CurrentRoute;

        // 解出并挂载初始路由的元素。
        var childElement = routeMap(currentRoute);
        var childControl = reconciler.MountChild(childElement);
        if (childControl is not null)
        {
            grid.Children.Add(childControl);
        }

        // 登记 update / unmount 用的状态。
        var node = new Reconciler.NavigationHostNode
        {
            Handle = handle,
            LastRenderedRoute = currentRoute,
            CurrentChildElement = childElement,
            CurrentChildControl = childControl,
            RouteMap = routeMap,
            RequestRerender = requestRerender,
            HostTransition = element.Transition,
            CacheMode = element.CacheMode,
        };

        // 开了缓存才建页面缓存。
        if (element.CacheMode != NavigationCacheMode.Disabled)
        {
            node.Cache = new NavigationCache(element.CacheSize,
                page => reconciler.UnmountChildControl(page.MountedControl, page.LastElement));
        }

        WireRouteChanged(reconciler, node, handle);

        // 生命周期守卫：栈变更前在新页组件树上调用 onNavigatingFrom。
        // 记下导航模式与来源路由，供切换后的 onNavigatedTo/onNavigatedFrom 使用。
        handle.LifecycleGuard = ctx =>
        {
            reconciler.InvokeNavigatingFrom(node.CurrentChildControl, ctx);
            if (!ctx.IsCancelled)
            {
                node.PendingNavigationMode = ctx.Mode;
                node.PendingPreviousRoute = ctx.Route;
            }
        };

        reconciler._navigationHostNodes[grid] = node;
    }

    /// <summary>订阅路由变更：即使中间组件的 props 没变、挡住了重渲染传播，宿主也会更新。</summary>
    private static void WireRouteChanged(Reconciler reconciler, Reconciler.NavigationHostNode node, INavigationHandle handle)
    {
        void OnRouteChanged() => node.RequestRerender?.Invoke();
        handle.RouteChanged += OnRouteChanged;
        node.RouteChangedHandler = OnRouteChanged;
    }

    /// <summary>
    /// 合成重渲染入口（见文件头适配清单第 6 条）：
    /// 拥有本宿主的组件的重渲染 + 宿主整树重渲染。两者都走批处理，同源时合并成一次。
    /// </summary>
    private static Action ComposeRerender(Reconciler reconciler)
    {
        var componentRerender = reconciler.RenderingNode?.RequestRerender;
        var hostRerender = reconciler.HostRerender;
        return () =>
        {
            componentRerender?.Invoke();
            hostRerender?.Invoke();
        };
    }
}
