using System;
using System.Threading;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace UwpLifecycleProbe;

/// <summary>
/// 根组件：把"挂载 → 首帧 → 状态更新 → 增量更新 → 子树卸载 → 关窗"压进一条
/// 4 秒左右的时间线，每一步留证据。
/// </summary>
/// <remarks>
/// 时间线（<see cref="DispatcherTimer"/> 250ms 一跳，UI 线程）：
/// <list type="number">
/// <item>tick 1..3 —— <c>setTick</c>：验证状态更新 + 增量更新（不重建整棵树）。</item>
/// <item>tick 4 —— <c>setShowChild(false)</c>：验证子树卸载与 cleanup 是否真跑。</item>
/// <item>tick 6 —— 关窗：验证 OnNativeClosed → UnregisterWindow → 关停策略 → 退出。</item>
/// </list>
/// 卸载后还做一次 <c>GC.Collect</c> + 弱引用存活检查：框架若把已卸载的组件
/// 攥在静态表/池里，弱引用就会活着——这正是"生命周期"最容易漏掉的一面。
/// </remarks>
public sealed class ProbeRoot : Component
{
    private static int s_renderCount;

    public override Element Render()
    {
        var render = Interlocked.Increment(ref s_renderCount);
        Evidence.Log($"ROOT_RENDER#{render}");

        var (tick, setTick) = UseState(0);
        var (showChild, setShowChild) = UseState(true);

        // 空依赖：只在挂载时跑一次、卸载时跑 cleanup。这等价于"组件生命周期"的
        // 两个端点，与 WinUI 3 下的行为必须完全一致。
        UseEffect(() =>
        {
            Evidence.Log("ROOT_MOUNT_EFFECT");
            HookAppLifecycle();
            return () => Evidence.Log("ROOT_CLEANUP");
        });

        UseEffect(() =>
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            var ticks = 0;
            timer.Tick += (_, _) =>
            {
                ticks++;
                switch (ticks)
                {
                    case 1:
                    case 2:
                    case 3:
                        Evidence.Log($"STATE_SET tick={ticks}");
                        setTick(ticks);
                        break;

                    case 4:
                        Evidence.Log("STATE_SET showChild=false（请求子树卸载）");
                        setShowChild(false);
                        break;

                    case 6:
                        timer.Stop();
                        Evidence.Log("TIMER_STOP");
                        ProbeGcAfterUnmount();
                        RequestClose();
                        break;
                }
            };
            timer.Start();
            Evidence.Log("TIMER_START interval=250ms");
            return () =>
            {
                timer.Stop();
                Evidence.Log("TIMER_CLEANUP");
            };
        });

        return VStack(12,
            TextBlock("迁移后 Reactor · UWP 生命周期探针"),
            TextBlock($"tick = {tick}"),
            TextBlock($"child = {(showChild ? "mounted" : "unmounted")}"),
            showChild ? (Element)Component<ChildProbe>() : null);
    }

    /// <summary>
    /// 应用级生命周期面：UWP 的挂起/恢复没有 WinUI 3 对应物，这里只把挂点接通并留痕，
    /// 本探针（三秒内自退）不会真触发挂起——不冒充已验证。
    /// </summary>
    private static void HookAppLifecycle()
    {
        try
        {
            if (Application.Current is { } app)
            {
                app.Suspending += (_, e) =>
                    Evidence.Log($"APP_SUSPENDING 挂起中（探针仅记录，不阻止）");
                Evidence.Log("APP_SUSPENDING_HOOKED");
            }

            var dispatcher = Window.Current?.Dispatcher;
            Evidence.Log(
                $"UI_THREAD dispatcher={(dispatcher is null ? "null" : "non-null")} " +
                $"hasThreadAccess={dispatcher?.HasThreadAccess} " +
                $"uiDispatcherMatches={ReferenceEquals(ReactorApp.UIDispatcher, Windows.System.DispatcherQueue.GetForCurrentThread())}");
        }
        catch (Exception ex)
        {
            Evidence.Log($"HOOK_APP_LIFECYCLE_THROW {Evidence.Flatten(ex)}");
        }
    }

    /// <summary>
    /// 卸载后的泄漏探针：先收两轮垃圾，再看子组件是否仍被框架攥着。
    /// 判定口径写在日志里——<c>childAlive=False</c> 才算干净。
    /// </summary>
    private static void ProbeGcAfterUnmount()
    {
        Evidence.Log("GC_BEGIN");
        GC.Collect();
        Evidence.Log("GC_COLLECT#1");
        // 刻意**不**调 GC.WaitForPendingFinalizers()：在 UWP 的 XAML UI 线程上它会死锁
        // （实测 2026-11-03：GC_COLLECT#1 之后没有任何后续证据，进程被运行器等超时杀掉）。
        // 待终结队列里的 WinRT 对象终结器要回到 UI 线程释放，而 UI 线程正卡在这里等它们。
        // 探针检查的是托管 Component 的存活，它没有终结器，两轮 Collect 足够。
        GC.Collect();
        Evidence.Log($"GC_PROBE childAlive={ChildProbe.IsLastInstanceAlive()}");
    }

    private static void RequestClose()
    {
        var window = ReactorApp.PrimaryWindow;
        if (window is null)
        {
            Evidence.Log("CLOSE_SKIPPED primaryWindow=null");
            return;
        }

        Evidence.Log($"CLOSE_REQUEST id={window.Id} windows={ReactorApp.Windows.Count}");
        try
        {
            window.Close();
            Evidence.Log("CLOSE_RETURNED（关闭调用已返回）");
        }
        catch (Exception ex)
        {
            Evidence.Log($"CLOSE_THROW {Evidence.Flatten(ex)}");
        }
    }
}

/// <summary>
/// 一个会被条件渲染摘掉的子组件：只为证明"卸载时 cleanup 真的跑了"。
/// </summary>
public sealed class ChildProbe : Component
{
    private static WeakReference? s_last;

    public override Element Render()
    {
        s_last = new WeakReference(this);
        Evidence.Log("CHILD_RENDER");

        UseEffect(() =>
        {
            Evidence.Log("CHILD_MOUNT_EFFECT");
            return () => Evidence.Log("CHILD_CLEANUP");
        });

        return TextBlock("child（1.0s 后被摘掉）");
    }

    public static bool IsLastInstanceAlive() => s_last?.IsAlive == true;
}
