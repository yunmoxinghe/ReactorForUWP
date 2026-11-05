using System;
using System.Threading;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;

namespace UwpLifecycleProbe;

/// <summary>
/// 迁移后 Reactor（<c>src/Reactor</c>）的 UWP 生命周期探针入口。
/// </summary>
/// <remarks>
/// <para>
/// 与 <c>UwpSmoke</c> 的区别只有一个，但很关键：那个工程引用的是旧仓
/// <c>Reactor.uwp</c>，本工程引用的是**迁移后的官方源码**。它存在的意义是让
/// 阶段 3（平台适配）/ 阶段 4（功能验证）有一条真实的 UWP 全链路：
/// </para>
/// <code>
/// Main → ReactorApp.Run&lt;ProbeRoot&gt;
///      → RunOnSta / InitProcess
///      → Application.Start → new ReactorApplication
///      → OnLaunched（UIDispatcher / TakeOwnershipOfDispatcherLifetime / OpenWindowCore）
///      → ReactorWindow 构造（Window.Current / SetWindowText / ApplyChrome）
///      → MountAndActivate → 首帧
///      → 状态更新 → 增量更新 → 子树卸载（cleanup）
///      → Window.Close → OnNativeClosed → UnregisterWindow → EvaluateShutdownPolicy
///      → SafeExit → RequestEventLoopExit → 进程退出
/// </code>
/// <para>
/// 每一步都往证据日志写一行。判定一律以日志为准，不靠"看起来没问题"。
/// </para>
/// <para>
/// 启动链刻意走框架自己的 <see cref="ReactorApp.Run{TRoot}(WindowSpec, Action{ReactorHost}?)"/>，
/// 而不是像旧仓那样自己写 <c>Application</c> 子类：这样测到的才是迁移后框架
/// 真实的启动/关停路径，包括它自己决定何时退出进程。
/// </para>
/// </remarks>
public static class Program
{
    public static void Main(string[] args)
    {
        Evidence.Start();
        Evidence.Log(
            $"MAIN thread={Environment.CurrentManagedThreadId} " +
            $"apartment={Thread.CurrentThread.GetApartmentState()} args={args?.Length ?? 0}");

        // 清理历史上可能残留的"自动退出类"flag 文件（autoclose.flag / debugauto.flag）。
        // 这两类是持久化的 LocalState 文件：若某次 -AutoExit / -DebugAuto 跑完没清掉，
        // 之后从开始菜单点开（无参）仍会读到并走自动退出而闪退。现在窗口模式改由启动
        // 参数决定（见 ProbeRoot.HookAppLifecycle），这两个文件不再参与决策，这里顺手
        // 清掉，保证无参启动恒为常驻、永不闪退。放最早期，连 Run 崩了也能先清干净。
        try
        {
            var local = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
            foreach (var f in new[] { "autoclose.flag", "debugauto.flag" })
            {
                var p = System.IO.Path.Combine(local, f);
                if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
            }
        }
        catch { /* 清不掉也不影响本次启动（模式改由启动参数决定） */ }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Evidence.Log($"APPDOMAIN_UNHANDLED isTerminating={e.IsTerminating} {Evidence.Flatten(e.ExceptionObject as Exception)}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            Evidence.Log("PROCESS_EXIT");
        // UWP 里 CLR 的 ProcessExit 未必跑：Application.Exit()/CoreApplication.Exit() 走的是
        // 平台关闭路径，托管侧可能直接被拆掉。CoreApplication.Exiting 才是平台侧的
        // "事件循环正在关闭"的唯一可靠信号，判定进程干净退出以它为准。
        try
        {
            Windows.ApplicationModel.Core.CoreApplication.Exiting += (_, _) =>
                Evidence.Log("APP_EXITING CoreApplication.Exiting");
        }
        catch (Exception ex)
        {
            Evidence.Log($"APP_EXITING_HOOK_FAILED {Evidence.Flatten(ex)}");
        }
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
            Evidence.Log($"UNOBSERVED_TASK {Evidence.Flatten(e.Exception)}");

        // 首过异常：XAML 的 stowed exception（0xc000027b）会把托管异常的堆栈吞掉，
        // 只留一个原生 fail-fast。FirstChance 是唯一能在它被吞之前把现场写下来的钩子。
        // 只记前 8 条，避免启动期噪音把日志刷爆。
        var firstChanceCount = 0;
        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            if (Interlocked.Increment(ref firstChanceCount) > 8) return;
            Evidence.Log($"FIRST_CHANCE {e.Exception.GetType().Name}(0x{e.Exception.HResult:X8}) {e.Exception.Message}");
            // ex.StackTrace 在 ThrowExceptionForHR 抛出的异常上只有一帧（栈在建异常时定死），
            // 真正有用的是"当前调用栈"——它包含发起这次 COM 调用的托管帧。
            Evidence.Log("  STACK " + Evidence.Compact(Environment.StackTrace, 12));
        };

        // 进程级窗口账本：关闭链是"窗口 → 应用"的方向，只有在这里才能看到
        // UnregisterWindow 是否真的把窗口从拓扑里摘掉。
        ReactorApp.WindowOpened += (_, w) =>
        {
            Evidence.Log($"EVT_WINDOW_OPENED id={w.Id} title='{w.Spec.Title}'");
            HwndChain.Log("WINDOW_OPENED");
            // 默认就显示桌面亚克力，便于直接验证「窗口根 ContentControl→Frame」修复：
            // 之前 ContentControl 不绘制 Background，亚克力刷虽被赋值却永不显示，露出黑窗体；
            // 换成 Frame 后亚克力应正常渲染为磨砂（而非纯黑空洞）。
            try
            {
                w.Backdrop = BackdropChoice.Of(BackdropKind.DesktopAcrylic);
                Evidence.Log("DBG_DEFAULT_BACKDROP DesktopAcrylic");
            }
            catch (Exception ex)
            {
                Evidence.Log($"DBG_DEFAULT_BACKDROP_THROW {ex.Message}");
            }
        };
        ReactorApp.WindowClosed += (_, w) =>
            Evidence.Log($"EVT_WINDOW_CLOSED id={w.Id} windowsLeft={ReactorApp.Windows.Count}");

        var spec = new WindowSpec
        {
            Title = "Lifecycle Probe",
            Width = 900,
            Height = 620,
        };

        // A/B 开关：LocalState\minimal.flag 存在就跑对照组（不走 Reactor 启动链）。
        // 用途见 PlainApp 的注释：把"框架启动链"与"包布局"两类原因分开。
        try
        {
            var local = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
            if (System.IO.File.Exists(System.IO.Path.Combine(local, "minimal.flag")))
            {
                Evidence.Log("MODE=minimal（对照组：不走 Reactor 启动链）");
                PlainApp.Start();
                Evidence.Log("MINIMAL_START_RETURNED");
                return;
            }
        }
        catch (Exception ex)
        {
            Evidence.Log($"MODE_SWITCH_THROW {Evidence.Flatten(ex)}");
        }

        // 多视图开关：LocalState\multiview.flag 存在时，根组件会在 tick 5 开第二个视图
        // （走 ReactorApp.OpenWindowAsync → CoreApplication.CreateNewView）。
        try
        {
            var local = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
            ProbeRoot.MultiView = System.IO.File.Exists(System.IO.Path.Combine(local, "multiview.flag"));
            if (ProbeRoot.MultiView) Evidence.Log("MODE_MULTIVIEW=on");
        }
        catch (Exception ex)
        {
            Evidence.Log($"MODE_MULTIVIEW_THROW {Evidence.Flatten(ex)}");
        }

        Evidence.Log("MODE=reactor");
        try
        {
            // 阻塞直到事件循环退出（与官方 WinUI 3 语义一致）。
            ReactorApp.Run<ProbeRoot>(spec);
            Evidence.Log("RUN_RETURNED 事件循环已退出");
        }
        catch (Exception ex)
        {
            // 启动/运行期异常：先落日志再干净退出（不再向上抛），避免 UWP 的
            // Windows Error Reporting 弹"应用已停止工作"窗口——开始菜单点开时尤其要稳。
            Evidence.Log($"MAIN_THROW {Evidence.Flatten(ex)}");
        }
    }
}
