using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.UI.Reactor.Navigation;

namespace Reactor.Core.Tests;

/// <summary>
/// 导航句柄层（官方 <c>NavigationHandle&lt;TRoute&gt;</c> / <c>NavigationCache</c> /
/// <c>DeepLinkMap</c> 的移植）的回归网。
/// </summary>
/// <remarks>
/// 句柄层曾经进不了这个无头项目：它间接引用 <c>NavigationTransition</c>，
/// 后者持 <c>Windows.UI.Composition</c> 的投影类型。测试项目的 TFM 带上
/// windows 之后编译期能引用这些投影——但<b>运行期仍然不碰 WinRT</b>：
/// 本组测试从不实例化任何 WinRT 对象，组合类型只以"可空字段 / 对象槽"出现，
/// UI 线程锚点由 <see cref="Microsoft.UI.Reactor.ReactorApp"/> 测试桩（恒 null）提供。
/// <para>
/// 覆盖的是官方源码逐字节移植、但长期零断言的三块：
/// <b>①</b> 句柄的事件契约（Navigated / RouteChanged 的触发时机与载荷）；
/// <b>②</b> 快照语义（GetState / SetState 往返、副本隔离、入参校验）；
/// <b>③</b> 诊断打点与深链解析（DeepLinkMap 的模式 / 占位符 / 通配符 / 返回栈）。
/// 栈本身的基础语义（守卫顺序、取消后原样不动、空栈不作为）在
/// <see cref="NavigationStackTests"/>，那组不因本组存在而松懈。
/// <para>
/// <b>没覆盖的</b>：<c>NavigationCache</c> 的 LRU 语义。它持 <c>UIElement</c>
/// （Windows.UI.Xaml），与元素树同边界——裸 windows TFM 不给这个命名空间，
/// 引 Contracts 包又会破坏本项目"无 NuGet 依赖"的性质。理由与去向写在
/// csproj 的注释里，别因为这里没测就以为它没人管。
/// </para>
/// </para>
/// </remarks>
internal static class NavigationHandleTests
{
    public static void Run()
    {
        Program.Section("Navigate 事件契约");

        var nav = NewHandle();
        var events = new List<NavigationEventArgs<string>>();
        nav.Navigated += e => events.Add(e);

        Program.Expect("起始路由", "home", nav.CurrentRoute);
        Program.Expect("Navigate 成功", true, nav.Navigate("a"));

        Program.Expect("每次成功导航抛一次事件", 1, events.Count);
        Program.Expect("事件带目的地", "a", events[0].Route);
        Program.Expect("事件带来源", "home", events[0].PreviousRoute);
        Program.Expect("默认走 Push 模式", NavigationMode.Push, events[0].Mode);
        Program.Expect("未传选项时 Options 为 null", true, events[0].Options is null);

        Program.Section("Push 不去重 —— 样本侧必须自己去重的那条契约");

        // 四个示例的 onSelectedIndexChanged 都带"同页不进栈"的判断，
        // 依据就是这条：句柄的 Push 是栈原语，同值再推照样进栈。
        var dup = NewHandle();
        dup.Navigate("a");
        dup.Navigate("a");

        Program.Expect("同值再推照样成功", true, dup.CanGoBack);
        Program.Expect("深度 3（初始 + 两次同值）", 3, dup.Depth);
        // 初始路由在第一次 Push 时进回退栈；第二次推同值时进栈的是"上一条当前页"，
        // 于是回退栈末尾与当前页同值——重复就体现在这里。
        Program.Expect("回退栈末尾与当前页同值", "a", dup.BackStack[^1]);

        // 病症钉死：连点两次同一个菜单项后，第一次返回"看起来没换页"（路由相同），
        // 但栈已经浅了一级——这就是四个示例的 onSelectedIndexChanged 都要带
        // "同页不进栈"去重的原因（句柄不管这件事，栈原语不去重）。
        dup.GoBack();
        Program.Expect("第一次返回后路由没变（看着像没反应）", "a", dup.CurrentRoute);
        Program.Expect("但栈确实浅了一级", 2, dup.Depth);

        Program.Section("NavigateOptions —— 替换与单次过渡覆盖");

        var opt = NewHandle();
        opt.Navigate("a");

        NavigationMode replaceMode = NavigationMode.Push;
        opt.Navigated += e => replaceMode = e.Mode;

        Program.Expect("PushToBackStack=false 成功", true,
            opt.Navigate("b", new NavigateOptions { PushToBackStack = false }));
        Program.Expect("替换走 Replace 模式", NavigationMode.Replace, replaceMode);
        // 替换只动当前页：回退栈仍是初始那一层（home），深度 = 1 + 1。
        Program.Expect("替换后回退栈原样", "home", string.Join(",", opt.BackStack));
        Program.Expect("替换后深度仍为 2", 2, opt.Depth);
        Program.Expect("当前页已是 b", "b", opt.CurrentRoute);

        // 单次导航的过渡覆盖优先于宿主默认；记在句柄上，由协调器读取后清掉。
        // 这里只钉"设进去 / 被普通导航清掉"两端——中间的读取方是
        // NavigationHostLifecycle（UWP 侧，不在这组）。
        var gate = (INavigationHandle)opt;
        var transition = NavigationTransition.Default;

        opt.Navigate("c", new NavigateOptions { Transition = transition });
        Program.Expect("单次过渡覆盖被记下", true,
            ReferenceEquals(gate.PendingTransitionOverride, transition));

        opt.Navigate("d");
        Program.Expect("下一次普通导航清掉覆盖", true, gate.PendingTransitionOverride is null);

        Program.Section("GoBack / GoForward / Replace / Reset / PopTo");

        var move = NewHandle();
        move.Navigate("a");
        move.Navigate("b");

        NavigationMode lastMode = NavigationMode.Push;
        move.Navigated += e => lastMode = e.Mode;

        Program.Expect("GoBack 成功", true, move.GoBack());
        Program.Expect("回退走 Pop 模式", NavigationMode.Pop, lastMode);
        Program.Expect("当前回到 a", "a", move.CurrentRoute);
        Program.Expect("此时可前进", true, move.CanGoForward);

        Program.Expect("GoForward 成功", true, move.GoForward());
        Program.Expect("前进走 Forward 模式", NavigationMode.Forward, lastMode);
        Program.Expect("当前回到 b", "b", move.CurrentRoute);

        var empty = NewHandle();
        var emptyFired = 0;
        empty.Navigated += _ => emptyFired++;

        Program.Expect("空栈 GoBack 返回 false", false, empty.GoBack());
        Program.Expect("空栈 GoBack 不触发事件", 0, emptyFired);

        var rep = NewHandle();
        rep.Navigate("a");
        NavigationMode repMode = NavigationMode.Push;
        rep.Navigated += e => repMode = e.Mode;

        Program.Expect("Replace 成功", true, rep.Replace("z"));
        Program.Expect("Replace 走 Replace 模式", NavigationMode.Replace, repMode);
        // 回退栈里躺着的是初始页（Navigate("a") 时 home 进的栈），Replace 不动它。
        Program.Expect("Replace 不动回退栈", "home", string.Join(",", rep.BackStack));

        var rst = NewHandle();
        rst.Navigate("a");
        rst.Navigate("b");
        NavigationMode rstMode = NavigationMode.Push;
        rst.Navigated += e => rstMode = e.Mode;

        Program.Expect("Reset 成功", true, rst.Reset("root"));
        Program.Expect("Reset 走 Reset 模式", NavigationMode.Reset, rstMode);
        Program.Expect("Reset 清空回退栈", false, rst.CanGoBack);
        Program.Expect("Reset 清空前进栈", false, rst.CanGoForward);
        Program.Expect("Reset 后当前页", "root", rst.CurrentRoute);

        var pt = NewHandle();
        pt.Navigate("a");
        pt.Navigate("b");
        pt.Navigate("c");

        Program.Expect("PopTo 命中", true, pt.PopTo(r => r == "a"));
        Program.Expect("PopTo 后当前页", "a", pt.CurrentRoute);
        Program.Expect("PopTo 后深度为 2", 2, pt.Depth);
        // 弹出的条目按"后进先出"进前进栈：先收旧当前页 c，再收被越过的 b。
        Program.Expect("PopTo 收集前进栈", "c,b", string.Join(",", pt.ForwardStack));

        var ptMiss = NewHandle();
        ptMiss.Navigate("a");
        var ptFired = 0;
        ptMiss.Navigated += _ => ptFired++;

        Program.Expect("PopTo 未命中返回 false", false, ptMiss.PopTo(r => r == "不存在"));
        Program.Expect("PopTo 未命中不触发事件", 0, ptFired);
        Program.Expect("PopTo 未命中当前页不动", "a", ptMiss.CurrentRoute);

        Program.Section("RouteChanged —— 框架重渲染信号的次数");

        var watch = NewHandle();
        var changed = 0;
        watch.RouteChanged += () => changed++;

        watch.Navigate("a");
        watch.GoBack();
        watch.Navigate("b", new NavigateOptions { PushToBackStack = false });
        watch.Reset("home");

        Program.Expect("四次成功导航四次通知", 4, changed);

        Program.Section("GetState / SetState —— 快照往返");

        var snapNav = NewHandle();
        snapNav.Navigate("a");
        snapNav.Navigate("b");

        var snap = snapNav.GetState();
        Program.Expect("快照当前页", "b", snap.Current);
        Program.Expect("快照回退栈", "home,a", string.Join(",", snap.BackStack));
        Program.Expect("快照前进栈为空", 0, snap.ForwardStack.Count);

        // 快照必须是副本：官方用 ToArray 交出，改返回值动不了活栈。
        // 篡第一个位置——若快照与活栈是同一份，这里会读到 "tampered"。
        ((string[])snap.BackStack)[0] = "tampered";
        Program.Expect("改快照动不了活栈（首项）", "home", snapNav.BackStack[0]);
        Program.Expect("活栈回退栈完整如初", "home,a", string.Join(",", snapNav.BackStack));

        var restoreNav = NewHandle("x");
        NavigationMode restoreMode = NavigationMode.Push;
        restoreNav.Navigated += e => restoreMode = e.Mode;

        restoreNav.SetState(new NavigationState<string>(
            new[] { "p", "q" }, "r", new[] { "s" }));

        Program.Expect("恢复后当前页", "r", restoreNav.CurrentRoute);
        Program.Expect("恢复后回退栈", "p,q", string.Join(",", restoreNav.BackStack));
        Program.Expect("恢复后前进栈", "s", string.Join(",", restoreNav.ForwardStack));
        Program.Expect("恢复走 Reset 模式", NavigationMode.Reset, restoreMode);

        var validate = NewHandle();
        Program.Throws<ArgumentNullException>("SetState 拒绝 null 状态",
            () => validate.SetState(null!));
        Program.Throws<ArgumentException>("SetState 拒绝 null 当前页",
            () => validate.SetState(new NavigationState<string>(new[] { "a" }, null!, Array.Empty<string>())));
        Program.Throws<ArgumentException>("SetState 拒绝 null 回退栈",
            () => validate.SetState(new NavigationState<string>(null!, "a", Array.Empty<string>())));
        Program.Throws<ArgumentException>("SetState 拒绝 null 前进栈",
            () => validate.SetState(new NavigationState<string>(Array.Empty<string>(), "a", null!)));
        Program.Expect("校验失败不改栈", "home", validate.CurrentRoute);

        Program.Section("Guard 取消 —— 通过句柄的视角");

        var guardStack = new NavigationStack<string>("home");
        var guardNav = new NavigationHandle<string>(guardStack);
        guardNav.Navigate("a");

        var guardFired = 0;
        guardNav.Navigated += _ => guardFired++;
        guardStack.Guard = ctx => ctx.Cancel();

        Program.Expect("守卫取消时 Navigate 返回 false", false, guardNav.Navigate("b"));
        Program.Expect("取消后当前页不动", "a", guardNav.CurrentRoute);
        Program.Expect("取消不触发事件", 0, guardFired);

        guardStack.Guard = null;
        Program.Expect("摘掉守卫后恢复通行", true, guardNav.Navigate("b"));

        Program.Section("跨线程闸门 —— 无调度器按官方契约抛，不静默");

        var offNav = NewHandle();
        Exception? caught = null;

        var task = Task.Run(() =>
        {
            try
            {
                offNav.Navigate("a");
            }
            catch (Exception ex)
            {
                caught = ex;
            }
        });

        task.Wait();
        Program.Check("异线程无调度器抛 InvalidOperationException",
            caught is InvalidOperationException, caught?.GetType().Name);
        Program.Expect("被拦下的导航没有改栈", "home", offNav.CurrentRoute);

        Program.Section("NavigationDiagnostics —— 打点与导航同源");

        // 句柄每次成功导航都会抛 OnNavigationCompleted（官方原序）。
        // 静态事件必须成对摘除：这个程序集里所有测试共用一个进程，
        // 漏摘会让后续分组平白多收打点。
        var diag = NewHandle();
        var completed = new List<NavigationDiagnosticEvent>();

        void OnCompleted(object? sender, NavigationDiagnosticEvent e) => completed.Add(e);
        NavigationDiagnostics.NavigationCompleted += OnCompleted;

        try
        {
            diag.Navigate("a");
            diag.Navigate("b");

            Program.Expect("两次成功导航两条打点", 2, completed.Count);
            Program.Expect("打点带来源", "home", completed[0].From);
            Program.Expect("打点带目的地", "a", completed[0].To);
            Program.Expect("打点带模式", NavigationMode.Push, completed[0].Mode);

            // 上游事实（本移植与官方逐字节一致，别"顺手修"）：OnNavigationCompleted
            // 只在 Navigate 里调，GoBack / GoForward / Reset 都不打点。
            // 钉住它——谁给我们的副本补上这一行，这里就会红，那就是漂移。
            diag.GoBack();
            Program.Expect("GoBack 不打完成点（官方原样）", 2, completed.Count);
        }
        finally
        {
            NavigationDiagnostics.NavigationCompleted -= OnCompleted;
        }

        Program.Section("DeepLinkMap —— 模式匹配与参数提取");

        // 模式带前导斜杠：Resolve 会把路径经 Uri 规范化（AbsolutePath 带斜杠），
        // 正则按 `^模式$` 全匹配，少了斜杠一条都命中不了。
        var links = new DeepLinkMap<string>();

        links.Map("/home", _ => "home");
        links.Map("/item/{id:int}", args => $"item:{args.Get<int>("id")}");
        links.Map("/search/**", args => $"search:{args.GetWildcard()}");
        links.Map("/opt/{id?}", args => args.GetString("id") is { } id ? $"opt:{id}" : "opt:none");
        links.Map("/q/{id}", args => $"q:{args.Query<string>("ref")}");
        links.Map("/stack/{id}", args => $"detail:{args.Get<string>("id")}",
            () => new[] { "home" });

        Program.Expect("静态模式命中", "home", links.Resolve("/home").Routes[0]);
        Program.Expect("静态模式 Matched", true, links.Resolve("/home").Matched);

        var item = links.Resolve("/item/42");
        Program.Expect("占位符提取（int 型）", "item:42", item.Routes[0]);

        // int 位的类型约束：非数字喂进去同一条模式不命中（不会掉到 string 兜底）。
        Program.Expect("int 占位符拒收非数字", false, links.Resolve("/item/abc").Matched);

        var wild = links.Resolve("/search/a/b/c");
        Program.Expect("通配符提取", "search:a/b/c", wild.Routes[0]);

        Program.Expect("可选参数缺省", "opt:none", links.Resolve("/opt").Routes[0]);
        Program.Expect("可选参数命中", "opt:7", links.Resolve("/opt/7").Routes[0]);

        // 查询参数只走 Uri 重载（路径重载的 ? 兜底分支见实现注释）。
        var query = links.Resolve(new Uri("http://invalid.local/q/1?ref=share"));
        Program.Expect("查询参数提取", "q:share", query.Routes[0]);

        var stack = links.Resolve("/stack/7");
        Program.Expect("带返回栈的深链", "home,detail:7", string.Join(",", stack.Routes));

        var miss = links.Resolve("/nope");
        Program.Expect("未命中 Matched 为 false", false, miss.Matched);
        Program.Expect("未命中路由为空", 0, miss.Routes.Length);
    }

    private static NavigationHandle<string> NewHandle(string initial = "home") =>
        new(new NavigationStack<string>(initial));
}
