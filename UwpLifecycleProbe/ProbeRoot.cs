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

    /// <summary>由 <c>Program.Main</c> 按 LocalState\multiview.flag 置位。</summary>
    public static bool MultiView;

    /// <summary>诊断开关：LocalState\stayopen.flag 存在时窗口不自退，便于真机抓帧。</summary>
    public static bool StayOpen;

    /// <summary>
    /// 自动退出模式：启动参数含 "autoexit"（run-probe.ps1 -AutoExit 经 ActivateApplication
    /// 传入）时，时间线跑完主动关窗（CI / 回归用）。否则默认常驻（交互调试用），窗口不会
    /// 自己关 —— 这样从开始菜单点开（无参）永远常驻，不会闪退。不再依赖 LocalState 里的
    /// 持久 flag 文件（那类文件会跨启动残留，牵连开始菜单启动）。
    /// </summary>
    public static bool AutoExit;

    /// <summary>自动调试模式：启动参数含 "debugauto" 时挂载后自动跑 5 个调试动作。</summary>
    public static bool DebugAuto;

    /// <summary>第一视图的线程，供第二视图做对照。</summary>
    public static int PrimaryThread { get; private set; }

    /// <summary>
    /// 供自动探针模拟「点击任意调试按钮」：调试按钮的 onClick 都会写 debugStatus，
    /// 状态更新会触发 ReactorHost 重渲染并重写 Window.Content。用户反馈的
    /// 「点一下内容就没了」必须走这条真实链路才能复现，光切材质不够。
    /// 每次 Render 重新绑定到当轮的 setter（上一轮的 setter 已失效）。
    /// </summary>
    internal static Action? ForceStateChange;

    public override Element Render()
    {
        var render = Interlocked.Increment(ref s_renderCount);
        if (PrimaryThread == 0)
        {
            PrimaryThread = Environment.CurrentManagedThreadId;
        }
        Evidence.Log($"ROOT_RENDER#{render}");

        var (tick, setTick) = UseState(0);
        var (showChild, setShowChild) = UseState(true);
        var (debugStatus, setDebugStatus) = UseState("调试面板：窗口默认常驻，可直接点按钮；回归/CI 用 run-probe.ps1 -AutoExit");

        // 每次 render 绑到本轮的 setter：自动探针调用它等价于用户点了任意调试按钮。
        ForceStateChange = () => setDebugStatus("click-probe@" + DateTime.UtcNow.Ticks);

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
                        if (ticks == 1) ProbeLayout();
                        setTick(ticks);
                        break;

                    case 4:
                        if (AutoExit)
                        {
                            Evidence.Log("STATE_SET showChild=false（请求子树卸载）");
                            setShowChild(false);
                        }
                        else
                        {
                            // 交互常驻模式：保留 UI，不主动摘掉子树（调试时要看稳定界面）。
                            Evidence.Log("INTERACTIVE skip child-unmount（常驻模式，保留 UI）");
                        }
                        break;

                    case 5:
                        if (MultiView) OpenSecondView();
                        else Evidence.Log("MV2_SKIPPED multiview=False");
                        break;

                    case 6:
                        if (MultiView)
                        {
                            // 关主窗口会让进程退出，第二视图的收尾就没机会跑了。
                            // 多视图模式下关窗动作交给 OpenSecondView（先关第二视图、
                            // 再关主窗口）。
                            Evidence.Log("CLOSE_DEFERRED multiview");
                            break;
                        }
                        timer.Stop();
                        if (AutoExit && !StayOpen)
                        {
                            Evidence.Log("TIMER_STOP");
                            ProbeGcAfterUnmount();
                            RequestClose();
                        }
                        else
                        {
                            // 交互常驻：时间线到点只停表，不关窗；窗口由用户手动关闭
                            // （调试面板的"关闭窗口"按钮）或显式 -AutoExit 才退出。
                            Evidence.Log($"TIMER_STOP interactive（AutoExit={AutoExit} StayOpen={StayOpen}，窗口常驻）");
                        }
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

        // 自动调试模式：启动参数含 "debugauto"（run-probe.ps1 -DebugAuto 经 ActivateApplication
        // 传入）时，挂载后把全量桥接动作依次跑一遍并写进证据日志（无界面环境验证新桥接 API
        // 真的执行了）；末尾再挂一个 1.5s 延迟的布局度量复采。DebugAuto 由
        // HookAppLifecycle 从启动参数落到静态位，此处不再读盘。
        UseEffect(() =>
        {
            if (!DebugAuto) return () => { };
            DispatcherTimer? lateTimer = null;
            try
            {
                Evidence.Log("DBG_AUTO_BEGIN");
                // 平台变更事件是一次性异步信号，必须在任何会改变窗口状态的动作之前挂钩。
                // 详见 ProbeDebug.SubscribeWindowEventsEarly 的注释。
                ProbeDebug.SubscribeWindowEventsEarly();
                ProbeDebug.DumpHwnd(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.SetTitle(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.Resize(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.SetPresenter(PresenterKind.FullScreen, s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.SetPresenter(PresenterKind.CompactOverlay, s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.RestorePresenter(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.SetExtendTitleBar(true, s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.SetTitleBarColors(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.DumpMetrics(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.SubscribeMetrics(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.SetExtendTitleBar(false, s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.ResetTitleBarColors(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.ProbeExtendOwnership(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.ProbeTitleBarTheme(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.ProbeTitleBarColorCommit(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.ProbePreferredLaunch(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                // 材质自检放在窗口 API 探针之前：它会临时包一层 Mica 宿主，结束时
                // 还原。放到后面会让标题栏显隐/VisibleBounds 这类平台异步事件落在
                // 被改过的内容树上，干扰既有判据的时序基线。
                ProbeDebug.ProbeBackdrop(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                ProbeDebug.ProbeRemainingWindowApis(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                // 放在最后一步：Cancel 演练只否决一次 Close()，随后 tick 6 的正式关闭
                // 会补上第二次，用来核对事件计数与关闭理由不串味。
                ProbeDebug.ProbeCloseChain(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                // 稳态取样放最后：它要临时切到 Mica 并保持一个布局周期，不能让
                // 这层宿主影响前面的窗口几何 / 标题栏 / 关闭链读数。
                ProbeDebug.ProbeMicaSteady(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                Evidence.Log("DBG_AUTO_END");

                // 首采（挂载瞬间）CoreApplicationViewTitleBar 的 Height/inset 全是 0，
                // 分不清是"API 不可用"还是"布局还没算出来"。延迟 1.5s 复采一次，
                // 两次读数都留在证据里，不拿首采的 PASS 冒充度量已验证。
                lateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                lateTimer.Tick += (_, _) =>
                {
                    lateTimer.Stop();
                    ProbeDebug.DumpMetricsLate(s => Evidence.Log("DBG_AUTO_STATUS " + s));
                };
                lateTimer.Start();
            }
            catch (Exception ex) { Evidence.Log($"DBG_AUTO_THROW {Evidence.Flatten(ex)}"); }
            return () => lateTimer?.Stop();
        });

        return VStack(12,
            TextBlock("迁移后 Reactor · UWP 生命周期探针"),
            TextBlock($"tick = {tick}"),
            TextBlock($"child = {(showChild ? "mounted" : "unmounted")}"),
            showChild ? (Element)Component<ChildProbe>() : null,

            // ── 调试面板（新版）：手动驱动新桥接的 CoreWindow/ApplicationView API，
            //    配合 run-probe.ps1 -StayOpen 在真机检视黑块是否消失 + 抓 HWND 链证据。
            Border(
                VStack(8,
                    TextBlock("调试面板"),
                    TextBlock(debugStatus),
                    HStack(8,
                        Button("Dump HWND", () => ProbeDebug.DumpHwnd(setDebugStatus)),
                        Button("Set Title", () => ProbeDebug.SetTitle(setDebugStatus)),
                        Button("Resize 640×480", () => ProbeDebug.Resize(setDebugStatus)),
                        Button("FullScreen", () => ProbeDebug.SetPresenter(PresenterKind.FullScreen, setDebugStatus)),
                        Button("CompactOverlay", () => ProbeDebug.SetPresenter(PresenterKind.CompactOverlay, setDebugStatus)),
                        Button("还原窗口", () => ProbeDebug.RestorePresenter(setDebugStatus))),
                    HStack(8,
                        Button("扩展标题栏", () => ProbeDebug.SetExtendTitleBar(true, setDebugStatus)),
                        Button("收起标题栏", () => ProbeDebug.SetExtendTitleBar(false, setDebugStatus)),
                        Button("标题栏配色", () => ProbeDebug.SetTitleBarColors(setDebugStatus)),
                        Button("颜色重置", () => ProbeDebug.ResetTitleBarColors(setDebugStatus)),
                        Button("主题配色", () => ProbeDebug.ProbeTitleBarTheme(setDebugStatus))),
                    HStack(8,
                        Button("几何度量", () => ProbeDebug.DumpMetrics(setDebugStatus)),
                        Button("订阅度量事件", () => ProbeDebug.SubscribeMetrics(setDebugStatus)),
                        Button("启动几何", () => ProbeDebug.ProbePreferredLaunch(setDebugStatus)),
                        Button("扩展所有权", () => ProbeDebug.ProbeExtendOwnership(setDebugStatus)),
                        Button("剩余窗口 API", () => ProbeDebug.ProbeRemainingWindowApis(setDebugStatus)),
                        Button("关闭链演练", () => ProbeDebug.ProbeCloseChain(setDebugStatus))),
                    HStack(8,
                        Button("标题栏配色检查", () => ProbeDebug.ProbeTitleBarColorCommit(setDebugStatus)),
                        Button("关闭窗口", () => RequestCloseForce(setDebugStatus))),
                    HStack(8,
                        Button("材质自检", () => ProbeDebug.ProbeBackdrop(setDebugStatus)),
                        Button("云母", () => ProbeDebug.SetBackdrop(BackdropKind.Mica, setDebugStatus)),
                        Button("桌面亚克力", () => ProbeDebug.SetBackdrop(BackdropKind.DesktopAcrylic, setDebugStatus)),
                        Button("关闭材质", () => ProbeDebug.ClearBackdrop(setDebugStatus))))));
    }

    /// <summary>
    /// 应用级生命周期面：UWP 的挂起/恢复没有 WinUI 3 对应物，这里只把挂点接通并留痕，
    /// 本探针（三秒内自退）不会真触发挂起——不冒充已验证。
    /// </summary>
    private static void HookAppLifecycle()
    {
        try
        {
            try
            {
                // 窗口模式一律由启动参数决定（run-probe.ps1 通过
                // IApplicationActivationManager.ActivateApplication 的 arguments 传入，
                // 框架经 ParseLaunchActivation 落到 ReactorApp.AppContext.LaunchActivation.Arguments）。
                // 不再读 LocalState 里的 autoclose.flag / debugauto.flag —— 那两个是持久文件，
                // 某次 -AutoExit / -DebugAuto 跑完若没清掉，之后从开始菜单点开仍会读到、
                // 走自动退出而闪退。改为启动参数后：开始菜单（无参）= 常驻，永不闪退；
                // CI / 调试用参数才触发自动退出。残留 flag 由 Program.Main 启动时清掉。
                var local = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
                var launchArgs = ReactorApp.AppContext?.LaunchActivation?.Arguments ?? "";
                AutoExit = launchArgs.Contains("autoexit") || launchArgs.Contains("debugauto");
                DebugAuto = launchArgs.Contains("debugauto");
                // stayopen.flag 仍是可选手动开关（无参启动默认即常驻，此标志仅用于显式覆盖）。
                StayOpen = System.IO.File.Exists(System.IO.Path.Combine(local, "stayopen.flag"));
                Evidence.Log($"MODE_WINDOW args='{launchArgs}' autoExit={AutoExit} debugAuto={DebugAuto} stayOpen={StayOpen}");
            }
            catch (Exception ex) { Evidence.Log($"MODE_WINDOW_THROW {Evidence.Flatten(ex)}"); }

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

            // 首次激活的载荷：protocol/file 冷启动时 OnLaunched 根本没被调用，
            // 走的是 ReactorApplication.OnActivated → StartPrimaryUi。
            // 这一行是"非 Launch 激活真的能把界面拉起来"的判据。
            var launch = ReactorApp.AppContext?.LaunchActivation;
            Evidence.Log($"ACT_MOUNT kind={launch?.Kind} args={launch?.Arguments} files={launch?.Files.Count}");

            // 框架侧生命周期事件（本轮新增）：挂上就证明 ReactorApplication 已经把
            // Application 的挂起/恢复事件转出来了；真触发要系统下手，探针不冒充。
            ReactorApp.Suspending += (_, __) => Evidence.Log("APP_SUSPENDING_REACTOR");
            ReactorApp.Resuming += (_, __) => Evidence.Log("APP_RESUMING_REACTOR");
            ReactorApp.EnteredBackground += (_, __) => Evidence.Log("APP_ENTERED_BACKGROUND_REACTOR");
            ReactorApp.LeavingBackground += (_, __) => Evidence.Log("APP_LEAVING_BACKGROUND_REACTOR");
            ReactorApp.Activated += (_, a) => Evidence.Log($"APP_ACTIVATED kind={a.Kind} args={a.Arguments}");
            Evidence.Log("REACTOR_LIFECYCLE_EVENTS_HOOKED");

            ProbeDispatcherQueue();
        }
        catch (Exception ex)
        {
            Evidence.Log($"HOOK_APP_LIFECYCLE_THROW {Evidence.Flatten(ex)}");
        }
    }

    /// <summary>
    /// DispatcherQueue 验证：UWP 从 16299 起就有 <c>Windows.System.DispatcherQueue</c>
    /// （<c>HasThreadAccess</c> 需 18362+，本仓 MinVersion 19041），此前把它误改成
    /// <c>CoreDispatcher</c> 是没必要的。这里验两件事：当前线程有队列且归属当前线程；
    /// 从线程池 <c>TryEnqueue</c> 的活必须回到 UI 线程执行。
    /// </summary>
    private static void ProbeDispatcherQueue()
    {
        var queue = Windows.System.DispatcherQueue.GetForCurrentThread();
        var uiThread = Environment.CurrentManagedThreadId;
        Evidence.Log($"DQ_CURRENT nonNull={queue is not null} hasThreadAccess={queue?.HasThreadAccess}");

        var target = ReactorApp.UIDispatcher;
        if (target is null) { Evidence.Log("DQ_ENQUEUE skipped=noUIDispatcher"); return; }

        System.Threading.Tasks.Task.Run(() =>
        {
            var from = Environment.CurrentManagedThreadId;
            var accepted = target.TryEnqueue(() => Evidence.Log(
                $"DQ_ENQUEUE landed=True onUiThread={Environment.CurrentManagedThreadId == uiThread} from={from}"));
            if (!accepted) Evidence.Log($"DQ_ENQUEUE rejected from={from}");
        });
    }

    /// <summary>
    /// 多视图验证：走 <c>ReactorApp.OpenWindowAsync</c>（CreateNewView + 新视图 Dispatcher），
    /// 打印第二窗口的 id、所在线程、ApplicationView.Id，并与第一视图对照。
    /// </summary>
    private static async void OpenSecondView()
    {
        try
        {
            Evidence.Log($"MV2_CREATE_BEGIN windows={ReactorApp.Windows.Count} primaryThread={PrimaryThread}");
            var spec = new WindowSpec { Title = "Second View", Width = 560, Height = 420 };
            var window = await ReactorApp.OpenWindowAsync(spec, static () => (Component)new MultiViewRoot());
            Evidence.Log($"MV2_OPENED id={window.Id} windows={ReactorApp.Windows.Count}");

            await System.Threading.Tasks.Task.Delay(700);

            // 跨视图关闭是"请求"：Close() 把动作排到目标视图线程，返回时窗口还在。
            window.Close();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (ReactorApp.Windows.Count > 1 && sw.ElapsedMilliseconds < 3000)
                await System.Threading.Tasks.Task.Delay(50);
            Evidence.Log($"MV2_CLOSED windows={ReactorApp.Windows.Count} waited={sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            Evidence.Log("MV2_FAILED " + Evidence.Flatten(ex));
        }
        finally
        {
            // 第二视图收完再关主窗口：主窗口一关整进程就退出，之前的证据会丢。
            ProbeGcAfterUnmount();
            RequestClose();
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

    /// <summary>布局诊断：把窗口尺寸与根控件实际尺寸/对齐打进证据，定位"内容是否铺满"。</summary>
    private static void ProbeLayout()
    {
        try
        {
            var win = Windows.UI.Xaml.Window.Current;
            var bounds = win?.Bounds;
            var root = win?.Content as Windows.UI.Xaml.FrameworkElement;
            var dq = Windows.System.DispatcherQueue.GetForCurrentThread();
            if (dq is null) { Evidence.Log("LAYOUT dq=null"); return; }
            dq.TryEnqueue(() =>
            {
                try
                {
                    var fe = Windows.UI.Xaml.Window.Current?.Content as Windows.UI.Xaml.FrameworkElement;
                    if (fe is null) { Evidence.Log("LAYOUT root=null"); return; }
                    Evidence.Log(
                        $"LAYOUT winBounds={bounds?.Width}x{bounds?.Height} " +
                        $"rootType={fe.GetType().Name} " +
                        $"rootSize={fe.ActualWidth}x{fe.ActualHeight} " +
                        $"hAlign={fe.HorizontalAlignment} vAlign={fe.VerticalAlignment} " +
                        $"hwndContent={(fe.Parent is null ? "noParent" : fe.Parent.GetType().Name)}");
                }
                catch (Exception ex) { Evidence.Log($"LAYOUT_THROW {Evidence.Flatten(ex)}"); }
            });
        }
        catch (Exception ex) { Evidence.Log($"LAYOUT_THROW {Evidence.Flatten(ex)}"); }
    }

    private static void RequestClose()
    {
        if (StayOpen || !AutoExit)
        {
            Evidence.Log($"CLOSE_DEFERRED {(StayOpen ? "stayopen" : "interactive")}");
            return;
        }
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

    /// <summary>
    /// 调试面板"关闭窗口"按钮：无视 AutoExit 直接请求关窗（按钮点击是合法关闭时机，
    /// 不像 timer tick 处在窗口自身事件派发中会被平台拒绝）。
    /// </summary>
    private static void RequestCloseForce(Action<string> status)
    {
        var window = ReactorApp.PrimaryWindow;
        if (window is null) { status("PrimaryWindow=null"); return; }
        Evidence.Log($"FORCE_CLOSE_REQUEST id={window.Id} windows={ReactorApp.Windows.Count}");
        try
        {
            window.Close();
            status("已请求关闭窗口");
        }
        catch (Exception ex)
        {
            Evidence.Log($"FORCE_CLOSE_THROW {Evidence.Flatten(ex)}");
            status("关闭失败：" + ex.Message);
        }
    }
}

/// <summary>
/// 第二视图的根组件。它在**新视图自己的 UI 线程**上渲染 —— 这一行就是"独立 ASTA"的判据。
/// </summary>
public sealed class MultiViewRoot : Component
{
    public override Element Render()
    {
        var tid = Environment.CurrentManagedThreadId;
        var appViewId = -1;
        try { appViewId = Windows.UI.ViewManagement.ApplicationView.GetForCurrentView().Id; }
        catch (Exception ex) { Evidence.Log("MV2_APPVIEW_FAILED " + Evidence.Flatten(ex)); }

        Evidence.Log(
            $"MV2_ROOT_RENDER thread={tid} sameThread={tid == ProbeRoot.PrimaryThread} appViewId={appViewId}");

        UseEffect(() =>
        {
            Evidence.Log("MV2_MOUNT");
            return () => Evidence.Log("MV2_CLEANUP");
        });

        return VStack(12,
            TextBlock("第二个视图（独立 ASTA）"),
            TextBlock($"thread = {tid}"),
            TextBlock($"ApplicationView.Id = {appViewId}"));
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
