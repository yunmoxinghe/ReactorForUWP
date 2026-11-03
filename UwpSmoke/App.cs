using System;
using Microsoft.UI.Reactor.Core;
using Reactor.Uwp.Hosting;

namespace UwpSmoke;

/// <summary>
/// 冒烟宿主：官方样例 ReactorHostControlDemo 的 UWP 承载改写。
///
/// 官方样例是 WinUI 3 写法：<c>sealed partial class MainWindow : Window</c>
/// （App.xaml.cs 建窗口、XAML 里放 ReactorHostControl）。UWP 的 <c>Window</c>
/// 是 sealed，这条继承 CS0509 编译不过。按 UWP 惯例改写：
/// 纯 C# Application 子类 + 手写 Main，OnLaunched 里由 Reactor.uwp 的
/// <see cref="ReactorApplication"/> 把根组件挂到 <c>Window.Current</c> 内容上
/// （先建窗口、后挂根、再首帧）。<b>不改 Reactor.uwp 的任何公共语义</b>，
/// 只用它已有的入口链。
/// </summary>
public sealed partial class App : ReactorApplication
{
    private static int s_onLaunchedCount;
    private static int s_rootFactoryCount;
    private static int s_unhandledCount;

    // 等价于经典 UWP App.g.cs 生成的入口。没有 App.xaml 就没有 XAML 编译器
    // 生成的 Main，这里手写：启动 XAML 框架并创建 Application 实例，
    // 随后系统回调 OnLaunched。
    public static void Main(string[] args)
    {
        Windows.UI.Xaml.Application.Start(_ => new App());
    }

    /// <summary>
    /// 根工厂埋点：每次调用记一笔。启动派发应恰好一次（ROOT_FACTORY#1），
    /// 出现 #2 即"重复挂载"。
    /// </summary>
    protected override Component CreateRootComponent()
    {
        s_rootFactoryCount++;
        Evidence.Log($"ROOT_FACTORY#{s_rootFactoryCount}");
        return new SmokeRoot();
    }

    protected override void OnLaunched(Windows.ApplicationModel.Activation.LaunchActivatedEventArgs args)
    {
        s_onLaunchedCount++;
        Evidence.Start();

        // "无异常抛出"的直接证据通道：XAML 布局/渲染期的异常都汇到这里。
        UnhandledException += (_, e) =>
        {
            s_unhandledCount++;
            Evidence.Log($"UNHANDLED#{s_unhandledCount} {e.Exception.GetType().FullName}: {e.Exception.Message}");
        };

        try
        {
            // 基类完成：WinUI2 引导 -> Window.Current -> PrimaryWindow 登记
            // -> MountAndActivate(CreateRootComponent)（先有窗口再挂根，首帧在后）。
            base.OnLaunched(args);
        }
        catch (Exception ex)
        {
            Evidence.Log("FATAL OnLaunched: " + ex);
            throw;
        }

        var pw = Microsoft.UI.Reactor.ReactorApp.PrimaryWindow;
        Evidence.Log(
            $"ONLAUNCHED_DONE#{s_onLaunchedCount} primaryWindow={(pw is null ? "null" : "non-null")} title='{pw?.Spec.Title}'");
        StartAutoSummary();
    }

    /// <summary>
    /// 2.5 秒后汇总并自退出。进程无异常活到这一刻本身就是证据；
    /// 退出走 <c>ReactorApp.Exit(0)</c>（UI 线程上的官方关停链：
    /// 收尾打开的窗口 -> Application.Exit 让事件循环退出）。
    /// </summary>
    private static void StartAutoSummary()
    {
        var timer = new Windows.UI.Xaml.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(2500),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var pw = Microsoft.UI.Reactor.ReactorApp.PrimaryWindow;
            Evidence.Log(
                $"SUMMARY onLaunched={s_onLaunchedCount} rootFactory={s_rootFactoryCount} " +
                $"renders={SmokeRoot.RenderCount} unhandled={s_unhandledCount} " +
                $"primaryWindow={(pw is null ? "null" : "non-null")}");
            Evidence.Log("EXITING code=0");
            Microsoft.UI.Reactor.ReactorApp.Exit(0);
        };
        timer.Start();
    }
}
