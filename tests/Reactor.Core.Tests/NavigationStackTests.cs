using System.Collections.Generic;
using Microsoft.UI.Reactor.Navigation;

namespace Reactor.Core.Tests;

/// <summary>
/// 自包含导航栈（官方 <c>NavigationStack</c>，从 microsoft/microsoft-ui-reactor
/// 移植到 UWP 侧）的回归网。
/// </summary>
/// <remarks>
/// 这个栈是"自包含"路线的地基：整个框架里<b>只有这一个</b>导航真相源，不再同时依赖
/// XAML <c>Frame.BackStack</c> 和组件自己记的深度——两套栈对不上时只能靠兜底
/// Navigate 去模拟返回，观感和栈语义都会错。
/// <para>
/// 这组把最容易退化的三条钉死：
/// <b>①</b> 空栈 <c>Pop</c> 只返回 false 且不触发任何变更通知（不允许退化成 Navigate）；
/// <b>②</b> <c>Guard</c> 取消后栈<b>原样不动</b>、不触发通知；
/// <b>③</b> <c>LifecycleGuard</c> 先于 <c>Guard</c>，且它单独取消即可拦下导航。
/// </para>
/// <para>
/// 句柄层（<c>NavigationHandle</c>）的测试进不了这里——它间接依赖
/// <c>NavigationTransition</c>，而后者需要 WinUI 3 才有的
/// <c>Windows.UI.Composition</c>。那部分靠 UwpApp 内的自检页覆盖。
/// </para>
/// </remarks>
internal static class NavigationStackTests
{
    public static void Run()
    {
        Program.Section("NavigationStack 基础语义");

        var nav = NewStack("home");

        Program.Expect("起始页不可退", false, nav.CanGoBack);
        Program.Expect("起始深度为 1", 1, nav.Depth);

        Program.Expect("前进成功", true, nav.Push("settings"));
        Program.Expect("当前页已切换", "settings", nav.Current);
        Program.Expect("此时可退", true, nav.CanGoBack);
        Program.Expect("深度变 2", 2, nav.Depth);

        Program.Expect("返回成功", true, nav.Pop());
        Program.Expect("回到起始页", "home", nav.Current);
        Program.Expect("栈空后不可退", false, nav.CanGoBack);
        Program.Expect("深度回到 1", 1, nav.Depth);

        Program.Section("空栈的 Pop / Forward：只返回 false，不做任何替代动作");

        // 对齐官方的唯一守卫：`if (_backStack.Count == 0) return false;` —— 没有第二条路。
        // 早先的兜底分支正是在这里"退化成 Navigate 模拟返回"，那是错路。
        //
        // 用独立实例：前面的往返已在 nav 上留下 forward 残留，共用会把"空栈"前提搞坏。
        var empty = NewStack("home");
        var changes = 0;
        empty.OnChanged = () => changes++;

        Program.Expect("空栈 Pop 返回 false", false, empty.Pop());
        Program.Expect("空栈 Pop 不触发变更通知", 0, changes);
        Program.Expect("空栈 Pop 后当前页不变", "home", empty.Current);
        Program.Expect("空栈 Forward 同样返回 false", false, empty.Forward());
        Program.Expect("空栈 Forward 后当前页不变", "home", empty.Current);
        Program.Expect("空栈 Forward 同样不触发变更", 0, changes);

        Program.Section("前进栈");

        var fwd = NewStack("home");
        fwd.Push("a");
        fwd.Push("b");
        fwd.Pop();
        fwd.Pop();

        Program.Expect("退回起点后可前进", true, fwd.CanGoForward);
        Program.Expect("前进成功", true, fwd.Forward());
        Program.Expect("前进回到栈顶 a", "a", fwd.Current);
        Program.Expect("前进后深度为 2", 2, fwd.Depth);
        Program.Expect("再前进一次回到 b", true, fwd.Forward() ? fwd.Current == "b" : false);
        Program.Expect("前进栈耗尽后不可再前进", false, fwd.CanGoForward);

        Program.Section("Guard 可取消，且取消后栈原样不动");

        var guarded = NewStack("home");
        var notified = 0;
        guarded.OnChanged = () => notified++;

        // 官方的守卫是 Action + ctx.Cancel()（不是 Func<bool>）：取消走同一套语义。
        guarded.Guard = context =>
        {
            if ((string)context.TargetRoute! != "home")
            {
                context.Cancel();
            }
        };

        Program.Expect("被 Guard 拒绝时 Push 返回 false", false, guarded.Push("settings"));
        Program.Expect("拒绝后当前页不变", "home", guarded.Current);
        Program.Expect("拒绝后不触发变更通知", 0, notified);
        Program.Expect("拒绝后不可退（没压过栈）", false, guarded.CanGoBack);

        Program.Section("LifecycleGuard 先于 Guard");

        var order = new List<string>();
        var ordered = NewStack("home");
        ordered.LifecycleGuard = _ => order.Add("lifecycle");
        ordered.Guard = context =>
        {
            order.Add("guard");
            context.Cancel();
        };

        ordered.Push("x");
        Program.Expect("两条守卫都跑过", 2, order.Count);
        Program.Expect("生命周期守卫先跑", "lifecycle", order[0]);
        Program.Expect("应用守卫后跑", "guard", order[1]);

        Program.Section("LifecycleGuard 单独取消也能拦住");

        var cancelled = NewStack("home");
        var guardRan = false;
        cancelled.LifecycleGuard = context => context.Cancel();
        cancelled.Guard = _ => guardRan = true;

        Program.Expect("生命周期取消后 Push 返回 false", false, cancelled.Push("y"));
        Program.Expect("生命周期取消时 Guard 不再跑", false, guardRan);
        Program.Expect("生命周期取消后当前页不变", "home", cancelled.Current);

        Program.Section("Replace / Reset");

        var r = NewStack("home");
        r.Push("a");
        r.Push("b");

        var depthBeforeReplace = r.Depth;
        Program.Expect("Replace 成功", true, r.Replace("c"));
        Program.Expect("Replace 后当前页", "c", r.Current);

        // Replace 是"顶掉当前页"，回退栈不动 —— 深度**保持不变**（不是回到 1）。
        Program.Expect("Replace 保持深度不变", depthBeforeReplace, r.Depth);
        Program.Expect("Replace 清空前进栈", false, r.CanGoForward);

        Program.Expect("Reset 成功", true, r.Reset("fresh"));
        Program.Expect("Reset 后深度为 1", 1, r.Depth);
        Program.Expect("Reset 后不可退", false, r.CanGoBack);
        Program.Expect("Reset 后不可前进", false, r.CanGoForward);

        Program.Section("PopTo");

        var popTo = NewStack("home");
        popTo.Push("a");
        popTo.Push("b");
        popTo.Push("c");

        Program.Expect("PopTo 成功", true, popTo.PopTo(route => (string)route == "a"));
        Program.Expect("PopTo 后当前页", "a", popTo.Current);
        Program.Expect("PopTo 后深度为 2", 2, popTo.Depth);

        Program.Expect("找不到目标时 PopTo 返回 false", false, popTo.PopTo(route => (string)route == "不存在"));
        Program.Expect("失败的 PopTo 不改变当前页", "a", popTo.Current);

        Program.Section("只读视图：BackStack / ForwardStack");

        // 快照语义（GetState / SetState）挂在 NavigationHandle 上，不在栈本身——
        // 快照的原料就是下面这两个只读视图，所以先把原料钉死。
        var snapshot = NewStack("home");
        snapshot.Push("a");
        snapshot.Push("b");

        // home → a → b：回退栈 [home, a]（栈顶在最后），当前页 b 自己不在里面。
        Program.Expect("回退栈内容", "home,a", string.Join(",", snapshot.BackStack));
        Program.Expect("前进栈此刻为空", string.Empty, string.Join(",", snapshot.ForwardStack));
        Program.Expect("深度 = 回退条数 + 1", snapshot.BackStack.Count + 1, snapshot.Depth);

        snapshot.Pop();
        Program.Expect("退栈后前进栈拿到旧当前页", "b", string.Join(",", snapshot.ForwardStack));

        Program.Section("Detach 解绑");

        var detach = NewStack("home");
        var hits = 0;
        detach.OnChanged = () => hits++;
        detach.Push("a");
        Program.Expect("解绑前变更会被收到", 1, hits);

        detach.Detach();
        detach.Push("b");
        Program.Expect("Detach 后不再收到变更", 1, hits);
    }

    private static NavigationStack<string> NewStack(string initial) => new(initial);
}