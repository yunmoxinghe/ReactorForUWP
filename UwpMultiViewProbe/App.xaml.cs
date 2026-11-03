using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel.Activation;
using Windows.ApplicationModel.Core;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace UwpMultiViewProbe;

/// <summary>
/// 验证 UWP 的多视图 / 多 UI 线程能力，回答四个决定框架设计的问题：
/// <list type="number">
/// <item><c>CoreApplication.CreateNewView</c> 在桌面 UWP 上是否可用；</item>
/// <item>新视图是否带**独立 UI 线程**（Dispatcher 不同、<c>HasThreadAccess</c> 各异）；</item>
/// <item><c>Window.Current</c> 是否 **per-view**（同进程两个视图取到两个不同 Window）；</item>
/// <item>两个视图的 HWND 是否真的不同（决定"多个 ReactorWindow 是不是同一个物理窗口"）。</item>
/// </list>
/// 另外验证跨线程构造 XAML 与 Application 级 <c>XamlControlsResources</c> 在新视图上是否可用。
/// </summary>
public sealed partial class App : Application
{
    private Window? _viewAWindow;
    private nint _viewAHwnd;
    private int _viewAId = -1;
    private int _viewAThread = -1;

    private int _firstChanceBudget = 12;

    public App()
    {
        Evidence.Init();
        Evidence.Log($"APP_CTOR thread={Environment.CurrentManagedThreadId}");

        // XAML 编译器生成：装载 App.xaml（含 XamlControlsResources）。
        InitializeComponent();
        Evidence.Log("INITIALIZE_COMPONENT_OK");

        UnhandledException += (_, e) =>
        {
            Evidence.Log("APP_UNHANDLED " + Evidence.Flatten(e.Exception));
            e.Handled = true;
        };

        AppDomain.CurrentDomain.ProcessExit += (_, _) => Evidence.Log("PROCESS_EXIT");
        CoreApplication.Exiting += (_, _) => Evidence.Log("APP_EXITING CoreApplication.Exiting");

        // 首过异常是 stowed exception（0xc000027b）之前唯一能留下现场的钩子。限量记录。
        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            if (Interlocked.Decrement(ref _firstChanceBudget) < 0) return;
            Evidence.Log("FIRST_CHANCE " + Evidence.Flatten(e.Exception));
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Evidence.Log($"ONLAUNCHED kind={args.Kind} thread={Environment.CurrentManagedThreadId}");

        var viewA = Window.Current;
        if (viewA is null)
        {
            Evidence.Log("VIEW_A_NO_WINDOW_CURRENT");
            return;
        }
        _viewAWindow = viewA;

        try
        {
            viewA.Content = new TextBlock { Text = "View A", FontSize = 28 };
            viewA.Activate();
            Evidence.Log("VIEW_A_CONTENT_OK");
        }
        catch (Exception ex)
        {
            Evidence.Log("VIEW_A_CONTENT_FAILED " + Evidence.Flatten(ex));
        }

        var avA = ApplicationView.GetForCurrentView();
        _viewAId = avA.Id;
        _viewAThread = Environment.CurrentManagedThreadId;
        _viewAHwnd = CoreWindowHwnd.TryGetHwnd();
        Evidence.Log(
            $"VIEW_A appViewId={_viewAId} hwnd=0x{_viewAHwnd:X} " +
            $"coreWindow={(CoreWindow.GetForCurrentThread() is null ? "null" : "ok")} " +
            $"isMain={CoreApplication.GetCurrentView().IsMain}");

        _ = RunScenarioAsync(viewA.Dispatcher);
    }

    /// <summary>
    /// 按官方文档的形态先建视图再显示：<c>CreateNewView</c> → 在新视图的 Dispatcher 上
    /// 构造内容并 <c>Window.Current.Activate()</c> → 取 <c>ApplicationView.Id</c> →
    /// <c>ApplicationViewSwitcher.TryShowAsStandaloneAsync</c>。
    /// </summary>
    private async Task RunScenarioAsync(CoreDispatcher mainDispatcher)
    {
        try
        {
            var viewBId = await CreateViewBAsync();
            if (viewBId > 0)
            {
                var shown = await ApplicationViewSwitcher.TryShowAsStandaloneAsync(viewBId);
                Evidence.Log($"MV_SHOW viewId={viewBId} shown={shown}");
            }
            else
            {
                Evidence.Log($"MV_SHOW_SKIPPED viewBId={viewBId}");
            }
        }
        catch (Exception ex)
        {
            Evidence.Log("SCENARIO_FAILED " + Evidence.Flatten(ex));
        }

        ScheduleExit(mainDispatcher, delayMs: 6000);
    }

    private async Task<int> CreateViewBAsync()
    {
        Evidence.Log("MV_CREATE_BEGIN");

        CoreApplicationView newView;
        try
        {
            newView = CoreApplication.CreateNewView();
        }
        catch (Exception ex)
        {
            Evidence.Log("MV_CREATE_FAILED " + Evidence.Flatten(ex));
            return -1;
        }

        // CoreApplicationView 的属性（IsHosted / IsMain / CoreWindow）只能在该视图自己的
        // 线程上读：在调用方线程直接读会 RPC_E_WRONG_THREAD（实测 0x8000001F
        // "The application called an interface that was marshalled for a different thread"）。
        // 所以这里只留一句，属性全部推迟到 RunAsync 里再读。
        Evidence.Log("MV_NEWVIEW_CREATED ok=True（属性读取推迟到新视图线程）");

        var viewBId = 0;
        await newView.Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
        {
            try
            {
                Evidence.Log(
                    $"MV_B_IDENTITY isHosted={newView.IsHosted} isMain={newView.IsMain} " +
                    $"coreWindow={(newView.CoreWindow is null ? "null" : "ok")}");
                Evidence.Log(
                    $"MV_B_THREAD thread={Environment.CurrentManagedThreadId} " +
                    $"apartment={Thread.CurrentThread.GetApartmentState()} " +
                    $"sameThreadAsA={Environment.CurrentManagedThreadId == _viewAThread} (A={_viewAThread})");

                var b = Window.Current;
                Evidence.Log($"MV_B_WINDOW_CURRENT null={b is null} sameRefAsA={ReferenceEquals(b, _viewAWindow)}");
                Evidence.Log($"MV_B_COREWINDOW {(CoreWindow.GetForCurrentThread() is null ? "null" : "ok")}");

                var hwndB = CoreWindowHwnd.TryGetHwnd();
                Evidence.Log($"MV_B_HWND b=0x{hwndB:X} a=0x{_viewAHwnd:X} sameAsA={hwndB == _viewAHwnd}");

                // 跨线程构造 XAML + 用 WinUI 2 控件，验证 Application 级资源字典在新视图可见。
                var panel = new StackPanel { Spacing = 12 };
                panel.Children.Add(new TextBlock { Text = "View B", FontSize = 28 });
                panel.Children.Add(new Button { Content = "WinUI 2 Button in view B" });
                b!.Content = panel;
                // 必须先 Activate，否则后面 TryShowAsStandaloneAsync 显示不出来。
                b.Activate();
                Evidence.Log("MV_B_CONTENT_OK");

                viewBId = ApplicationView.GetForCurrentView().Id;
                Evidence.Log($"MV_B_READY appViewId={viewBId} sameAsA={viewBId == _viewAId}");
            }
            catch (Exception ex)
            {
                Evidence.Log("MV_B_FAILED " + Evidence.Flatten(ex));
            }
        });

        return viewBId;
    }

    private void ScheduleExit(CoreDispatcher dispatcher, int delayMs)
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(delayMs).ConfigureAwait(false);
            Evidence.Log("EXIT_REQUEST");
            try
            {
                await dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    Evidence.Log("EXIT_INVOKED");
                    // 主视图的 Window.Close() 会抛 InvalidOperationException，必须走 Exit()。
                    Current?.Exit();
                });
            }
            catch (Exception ex)
            {
                Evidence.Log("EXIT_FAILED " + Evidence.Flatten(ex));
            }
        });
    }
}
